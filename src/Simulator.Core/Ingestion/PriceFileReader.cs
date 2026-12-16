using Simulator.Core.Data;

namespace Simulator.Core.Ingestion;

/// <summary>Reads one trading day (04:05 to 04:00 the next day) from an AEMO price file.</summary>
public static class PriceFileReader
{
    public const int IntervalsPerDay = 288;

    public static List<PriceInterval> ReadDay(string folder, string region, DateOnly tradingDay)
    {
        string[] files = Directory.GetFiles(folder, $"PUBLIC_PRICES_{tradingDay:yyyyMMdd}0000_*.CSV");
        if (files.Length != 1)
            throw new FileNotFoundException($"Expected one price file for {tradingDay:yyyy-MM-dd}, found {files.Length}.");

        using var table = new DispatchTable(2_000);
        CsvFileParser.ProcessCsv(files[0], table, dataset: "DREGION", qualifier: "", version: 3);

        if (!table.TryGetRegionId(region, out byte regionId))
            throw new InvalidDataException($"Region {region} is not in the file.");

        var rows = new List<PriceInterval>();
        for (int i = 0; i < table.RowCount; i++)
        {
            // INTERVENTION = 1 marks an extra row added when AEMO steps in. Keep the normal row only.
            if (table.RegionID[i] != regionId || table.Intervention[i] != 0)
                continue;

            rows.Add(new PriceInterval
            {
                Region = region,
                SettlementDate = table.SettlementDate[i],
                Price = (decimal)table.RRP[i],
                TotalDemandMw = table.TotalDemand[i],
                NetInterchangeMw = table.NetInterchange[i],
                DispatchableLoadMw = table.DispatchableLoad[i]
            });
        }

        CheckComplete(rows, tradingDay);
        return rows;
    }

    /// <summary>Throws unless the rows are exactly the 288 intervals of the trading day.</summary>
    public static void CheckComplete(IEnumerable<PriceInterval> rows, DateOnly tradingDay)
    {
        DateTime first = tradingDay.ToDateTime(new TimeOnly(4, 5));
        var expected = Enumerable.Range(0, IntervalsPerDay).Select(i => first.AddMinutes(5 * i));
        var actual = rows.Select(r => r.SettlementDate).Order();

        if (!actual.SequenceEqual(expected))
            throw new InvalidDataException($"{tradingDay:yyyy-MM-dd} does not have exactly one row for each of its {IntervalsPerDay} intervals.");
    }
}