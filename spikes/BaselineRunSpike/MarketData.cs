using Spike.IO;
using Spike.Models;

namespace Spike.Baseline;

/// <summary>One 5-minute interval: what had to be generated, and what the market actually paid.</summary>
public sealed record MarketInterval(DateTime SettlementDate, double RequiredMw, double ActualPrice);

/// <summary>Reads demand and actual prices from AEMO's daily price files.</summary>
public static class MarketData
{
    public const int IntervalsPerDay = 288;

    /// <summary>Loads one trading day (04:05 to 04:00 the next day) in time order.</summary>
    public static List<MarketInterval> LoadDay(string pricesFolder, string region, DateOnly tradingDay)
    {
        string[] files = Directory.GetFiles(pricesFolder, $"PUBLIC_PRICES_{tradingDay:yyyyMMdd}0000_*.CSV");
        if (files.Length != 1)
            throw new FileNotFoundException($"Expected one price file for {tradingDay:yyyy-MM-dd}, found {files.Length}.");

        using var table = new DispatchTable(2_000);
        CsvFileParser.ProcessCsv(files[0], table, dataset: "DREGION", qualifier: "", version: 3);

        if (!table.TryGetRegionId(region, out byte regionId))
            throw new InvalidDataException($"Region {region} is not in {files[0]}.");

        // SortedDictionary.Add throws on a duplicate interval, so duplicates cannot slip through.
        var byTime = new SortedDictionary<DateTime, MarketInterval>();
        for (int i = 0; i < table.RowCount; i++)
        {
            // INTERVENTION = 1 marks an extra row added when AEMO steps in. Keep the normal row only.
            if (table.RegionID[i] != regionId || table.Intervention[i] != 0)
                continue;

            // Spike A finding: demand, net exports and scheduled load must all be supplied.
            double required = table.TotalDemand[i] + table.NetInterchange[i] + table.DispatchableLoad[i];
            byTime.Add(table.SettlementDate[i], new MarketInterval(table.SettlementDate[i], required, table.RRP[i]));
        }

        // Refuse an incomplete day. Simulating part of a day would give misleading results.
        DateTime first = tradingDay.ToDateTime(new TimeOnly(4, 5));
        for (int i = 0; i < IntervalsPerDay; i++)
        {
            if (!byTime.ContainsKey(first.AddMinutes(5 * i)))
                throw new InvalidDataException($"{tradingDay:yyyy-MM-dd}: interval {first.AddMinutes(5 * i):yyyy-MM-dd HH:mm} is missing.");
        }
        if (byTime.Count != IntervalsPerDay)
            throw new InvalidDataException($"{tradingDay:yyyy-MM-dd}: expected {IntervalsPerDay} intervals, found {byTime.Count}.");

        return byTime.Values.ToList();
    }
}
