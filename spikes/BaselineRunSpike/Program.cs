// Simulates Victoria's electricity market for a range of days and compares the simulated
// price with the price the market actually paid.
//
// Run from this folder:  dotnet run -c Release [first day] [last day]

using System.Diagnostics;
using System.Globalization;
using Spike.Baseline;

// Always print numbers as 1234.5, whatever the computer's language settings.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

const string Region = "VIC1";
DateOnly firstDay = DateOnly.Parse(args.ElementAtOrDefault(0) ?? "2026-12-08");
DateOnly lastDay = DateOnly.Parse(args.ElementAtOrDefault(1) ?? "2026-12-12");

string data = Path.GetFullPath("../../data");
string prices = Path.Combine(data, "public_prices");
string scada = Path.Combine(data, "scada");

// Step 1: find out which power stations exist, how big they are and what they cost to run.
List<GeneratingUnit> fleet = Fleet.Load(
    Path.Combine(data, "NEM Registration and Exemption List.xlsx"),
    Path.Combine(AppContext.BaseDirectory, "assumptions", "vic1_srmc.csv"),
    Region);

Console.WriteLine($"{Region} fleet: {fleet.Count} units");
foreach (var group in fleet.GroupBy(u => u.Fuel).OrderBy(g => g.Key))
    Console.WriteLine($"  {group.Key,-10} {group.Count(),3} units {group.Sum(u => u.CapacityMw),7:F0} MW   SRMC ${group.Min(u => u.Srmc):F2} to ${group.Max(u => u.Srmc):F2}");

// Every interval is also saved to a CSV file, ready for charts.
string resultsFolder = Directory.CreateDirectory(Path.Combine(data, "results")).FullName;
using var csv = new StreamWriter(Path.Combine(resultsFolder, "baseline.csv"));
csv.WriteLine("settlement_date,required_mw,actual_price,simulated_price,unserved_mw," + string.Join(',', Enum.GetNames<FuelType>()));

Console.WriteLine($"\n{"Day",-11}{"Actual",9}{"Simulated",11}{"MAE",8}{"RMSE",8}{"Bias",8}{"Corr",7}{"Load ms",9}{"Solve ms",10}");

var allSimulated = new List<double>();
var allActual = new List<double>();

for (DateOnly day = firstDay; day <= lastDay; day = day.AddDays(1))
{
    // Step 2: load the day's demand, and what each unit could have supplied.
    var clock = Stopwatch.StartNew();
    List<MarketInterval> intervals = MarketData.LoadDay(prices, Region, day);
    List<List<Offer>> offers = intervals
        .Select(i => DispatchModel.BuildOffers(fleet, Scada.LoadEndOfInterval(scada, i.SettlementDate)))
        .ToList();
    double loadMs = clock.Elapsed.TotalMilliseconds;

    // Step 3: find the cheapest dispatch for each of the 288 intervals.
    clock.Restart();
    List<DispatchResult> results = intervals.Select((x, i) => DispatchModel.Solve(offers[i], x.RequiredMw)).ToList();
    double solveMs = clock.Elapsed.TotalMilliseconds;

    for (int i = 0; i < intervals.Count; i++)
    {
        csv.WriteLine(FormattableString.Invariant(
            $"{intervals[i].SettlementDate:yyyy-MM-dd HH:mm},{intervals[i].RequiredMw:F2},{intervals[i].ActualPrice:F2},{results[i].Price:F2},{results[i].UnservedMw:F2},")
            + string.Join(',', Enum.GetValues<FuelType>().Select(f => results[i].MwByFuel.GetValueOrDefault(f).ToString("F1"))));
    }

    // Step 4: compare simulated prices with actual prices.
    List<double> simulated = results.Select(r => r.Price).ToList();
    List<double> actual = intervals.Select(i => i.ActualPrice).ToList();
    allSimulated.AddRange(simulated);
    allActual.AddRange(actual);
    Print($"{day:yyyy-MM-dd}", simulated, actual, $"{loadMs,9:F0}{solveMs,10:F0}");
}

Print("All days", allSimulated, allActual, "");
Console.WriteLine($"\nIntervals with a negative price: actual {allActual.Count(p => p < 0)}, simulated {allSimulated.Count(p => p < 0)}");

static void Print(string label, List<double> simulated, List<double> actual, string timing)
{
    ErrorMetrics m = ErrorMetrics.Compare(simulated, actual);
    Console.WriteLine($"{label,-11}{actual.Average(),9:F2}{simulated.Average(),11:F2}{m.Mae,8:F1}{m.Rmse,8:F1}{m.Bias,8:F1}{m.Correlation,7:F2}{timing}");
}
