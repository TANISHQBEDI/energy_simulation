// Runs both price models over many days and measures the error. Used for the results in the README.
//
//   dotnet run -c Release -- run <data folder> <results.csv>    simulate every day that has files
//   dotnet run -c Release -- summary <results.csv>              print the results
//
// Days already in the results file are skipped, so a stopped run can simply be started again.

using System.Globalization;
using Simulator.Core.Data;
using Simulator.Core.Dispatch;
using Simulator.Core.Ingestion;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
const string Region = "VIC1";

if (args is ["run", var dataFolder, var resultsFile])
    Run(dataFolder, resultsFile);
else if (args is ["summary", var file])
    Summary.Print(file);
else
    Console.WriteLine("Use: run <data folder> <results.csv>   or   summary <results.csv>");

static void Run(string dataFolder, string resultsFile)
{
    List<GeneratingUnit> fleet = Fleet.Load(
        Path.Combine(dataFolder, "NEM Registration and Exemption List.xlsx"),
        Path.Combine(AppContext.BaseDirectory, "Dispatch", "assumptions", "vic1_srmc.csv"), Region);

    HashSet<string> done = File.Exists(resultsFile)
        ? File.ReadLines(resultsFile).Select(line => line[..10]).ToHashSet()
        : [];

    // File names look like PUBLIC_BIDMOVE_COMPLETE_20261212_0000000553699383.zip
    IEnumerable<DateOnly> days = Directory.GetFiles(Path.Combine(dataFolder, "bids"), "*.zip")
        .Select(path => DateOnly.ParseExact(Path.GetFileName(path).Split('_')[3], "yyyyMMdd"))
        .Order();

    foreach (DateOnly day in days.Where(d => !done.Contains($"{d:yyyy-MM-dd}")))
    {
        try
        {
            List<PriceInterval> intervals = PriceFileReader.ReadDay(Path.Combine(dataFolder, "public_prices"), Region, day);
            Dictionary<DateTime, List<Offer>> bids = BidOffers.LoadDay(dataFolder, fleet, day);
            Dictionary<DateTime, Dictionary<string, double>> output = LoadOutput(dataFolder, day);

            // Columns: trading day, interval end, actual price, price from costs, price from bids
            List<string> lines = intervals.OrderBy(i => i.SettlementDate).Select(i =>
            {
                double costs = DispatchModel.Solve(DispatchModel.BuildOffers(fleet, output[i.SettlementDate]), i.GenerationNeededMw).Price;
                double bid = DispatchModel.Solve(bids[i.SettlementDate], i.GenerationNeededMw).Price;
                return $"{day:yyyy-MM-dd},{i.SettlementDate:yyyy-MM-dd HH:mm},{i.Price:F5},{costs:F5},{bid:F5}";
            }).ToList();

            File.AppendAllLines(resultsFile, lines);
            Console.WriteLine($"{day:yyyy-MM-dd} done");
        }
        catch (Exception problem)
        {
            // Skip the day, but say so. Skipped days must be reported with the results.
            Console.WriteLine($"{day:yyyy-MM-dd} SKIPPED: {problem.GetType().Name}: {problem.Message}");
        }
    }
}

// Each unit's output at the end of every interval. AEMO records the output at the START of each
// interval (INITIALMW), so the end of one interval is the start of the next. The day's last interval
// has no next one in the file, so it uses AEMO's target for that interval (TOTALCLEARED).
static Dictionary<DateTime, Dictionary<string, double>> LoadOutput(string dataFolder, DateOnly day)
{
    DateTime last = day.ToDateTime(new TimeOnly(4, 0)).AddDays(1);
    var output = new Dictionary<DateTime, Dictionary<string, double>>();

    foreach (AemoRow row in AemoZipReader.ReadTable(
        Path.Combine(dataFolder, "dispatch"), $"PUBLIC_NEXT_DAY_DISPATCH_{day:yyyyMMdd}_*.zip",
        "UNIT_SOLUTION", line => line.StartsWith("D,DISPATCH,UNIT_SOLUTION,")))
    {
        if (row["INTERVENTION"] != "0")
            continue;

        DateTime time = DateTime.ParseExact(row["SETTLEMENTDATE"], "yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture);
        Save(time.AddMinutes(-5), row["DUID"], row["INITIALMW"]);
        if (time == last)
            Save(time, row["DUID"], row["TOTALCLEARED"]);
    }
    return output;

    void Save(DateTime time, string duid, string mw)
    {
        if (!output.TryGetValue(time, out Dictionary<string, double>? units))
            output[time] = units = [];
        units[duid] = mw == "" ? 0 : double.Parse(mw, CultureInfo.InvariantCulture);
    }
}
