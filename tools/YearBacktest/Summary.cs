/// <summary>Prints how close each model was to the real prices.</summary>
static class Summary
{
    private sealed record Row(string Day, string Time, double Actual, double Costs, double Bids);

    public static void Print(string resultsFile)
    {
        List<Row> rows = File.ReadLines(resultsFile)
            .Select(line => line.Split(','))
            .Select(c => new Row(c[0], c[1], double.Parse(c[2]), double.Parse(c[3]), double.Parse(c[4])))
            .OrderBy(r => r.Time)
            .ToList();

        Console.WriteLine($"{rows.Select(r => r.Day).Distinct().Count()} days, {rows.Count:N0} intervals, {rows[0].Day} to {rows[^1].Day}");
        Console.WriteLine($"Actual price: average {rows.Average(r => r.Actual):F2}, lowest {rows.Min(r => r.Actual):F2}, highest {rows.Max(r => r.Actual):F2}");

        Report("Running costs", rows, r => r.Costs);
        Report("Real bids", rows, r => r.Bids);

        // A simple guess to beat: the same time yesterday. Only possible where yesterday was simulated too.
        Dictionary<string, double> actual = rows.ToDictionary(r => r.Time, r => r.Actual);
        string Yesterday(Row r) => DateTime.Parse(r.Time).AddDays(-1).ToString("yyyy-MM-dd HH:mm");
        Report("Same time yesterday", rows.Where(r => actual.ContainsKey(Yesterday(r))).ToList(), r => actual[Yesterday(r)]);

        Console.WriteLine("\nMonth     Avg price  Error: costs    bids  Median: costs    bids");
        foreach (var month in rows.GroupBy(r => r.Day[..7]))
            Console.WriteLine($"{month.Key}  {month.Average(r => r.Actual),10:F1} {month.Average(r => Error(r.Costs, r)),13:F1} {month.Average(r => Error(r.Bids, r)),7:F1}"
                + $" {Median(month.Select(r => Error(r.Costs, r))),14:F1} {Median(month.Select(r => Error(r.Bids, r))),7:F1}");
    }

    private static void Report(string name, List<Row> rows, Func<Row, double> simulated)
    {
        double meanS = rows.Average(simulated), meanA = rows.Average(r => r.Actual);
        double cov = rows.Sum(r => (simulated(r) - meanS) * (r.Actual - meanA));
        double correlation = cov / Math.Sqrt(rows.Sum(r => Math.Pow(simulated(r) - meanS, 2)) * rows.Sum(r => Math.Pow(r.Actual - meanA, 2)));

        Console.WriteLine($"\n{name} ({rows.Count:N0} intervals)");
        Console.WriteLine($"  average price       {meanS:F2}");
        Console.WriteLine($"  average error (MAE) {rows.Average(r => Error(simulated(r), r)):F1}");
        Console.WriteLine($"  median error        {Median(rows.Select(r => Error(simulated(r), r))):F1}");
        Console.WriteLine($"  RMSE                {Math.Sqrt(rows.Average(r => Math.Pow(Error(simulated(r), r), 2))):F1}");
        Console.WriteLine($"  correlation         {correlation:F2}");
        Console.WriteLine($"  within $10          {100.0 * rows.Count(r => Error(simulated(r), r) <= 10) / rows.Count:F0}%");
        Console.WriteLine($"  negative prices     found {rows.Count(r => r.Actual < 0 && simulated(r) < 0):N0} of {rows.Count(r => r.Actual < 0):N0}, false {rows.Count(r => r.Actual >= 0 && simulated(r) < 0):N0}");
        Console.WriteLine($"  prices above $100   found {rows.Count(r => r.Actual > 100 && simulated(r) > 100):N0} of {rows.Count(r => r.Actual > 100):N0}, false {rows.Count(r => r.Actual <= 100 && simulated(r) > 100):N0}");
        Console.WriteLine($"  at the price cap    {rows.Count(r => simulated(r) >= 20_000):N0}");
    }

    private static double Error(double simulated, Row row) => Math.Abs(simulated - row.Actual);

    private static double Median(IEnumerable<double> values)
    {
        double[] sorted = values.Order().ToArray();
        return sorted[sorted.Length / 2];
    }
}
