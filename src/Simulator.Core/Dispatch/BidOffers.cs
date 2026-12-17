using System.Globalization;
using Simulator.Core.Ingestion;

namespace Simulator.Core.Dispatch;

/// <summary>
/// Builds offers from the bids that generators really sent to AEMO.
///
/// A bid splits a unit's output into 10 price bands, for example "300 MW at -$983, then 55 MW at $10".
/// The prices are fixed for the day, but the MW in each band can change every 5 minutes.
/// Each band becomes one Offer, so the same solver works for costs and for bids.
/// </summary>
public static class BidOffers
{
    private const int BandCount = 10;

    /// <summary>Returns the offers for each interval of one trading day.</summary>
    public static Dictionary<DateTime, List<Offer>> LoadDay(string dataFolder, IEnumerable<GeneratingUnit> fleet, DateOnly tradingDay)
    {
        Dictionary<string, FuelType> fuelByDuid = fleet.ToDictionary(u => u.Duid, u => u.Fuel);
        string bidFolder = Path.Combine(dataFolder, "bids");
        string bidFile = $"PUBLIC_BIDMOVE_COMPLETE_{tradingDay:yyyyMMdd}_*.zip";

        // Keep bids to generate energy. Skip bids for backup services (FCAS) and for batteries charging.
        static bool IsEnergy(string line) => line.Contains(",ENERGY,");
        bool IsWanted(AemoRow row) => row["DIRECTION"] == "GEN" && fuelByDuid.ContainsKey(row["DUID"]);

        // Step 1: the 10 prices each unit set for the day.
        var bandPrices = new Dictionary<string, double[]>();
        foreach (AemoRow row in AemoZipReader.ReadTable(bidFolder, bidFile, "BIDDAYOFFER_D", IsEnergy))
        {
            if (IsWanted(row))
                bandPrices.Add(row["DUID"], ReadBands(row, "PRICEBAND"));
        }

        // Step 2: how much each unit was able to supply. Wind and solar depend on the weather here.
        var available = new Dictionary<(DateTime, string), double>();
        foreach (AemoRow row in AemoZipReader.ReadTable(
            Path.Combine(dataFolder, "dispatch"), $"PUBLIC_NEXT_DAY_DISPATCH_{tradingDay:yyyyMMdd}_*.zip",
            "UNIT_SOLUTION", line => line.StartsWith("D,DISPATCH,UNIT_SOLUTION,")))
        {
            if (fuelByDuid.ContainsKey(row["DUID"]) && row["INTERVENTION"] == "0")
                available.Add((ParseTime(row["SETTLEMENTDATE"]), row["DUID"]), ParseNumber(row["AVAILABILITY"]));
        }

        // Step 3: the MW in each band, for every interval.
        var offers = new Dictionary<DateTime, List<Offer>>();
        foreach (AemoRow row in AemoZipReader.ReadTable(bidFolder, bidFile, "BIDPEROFFER_D", IsEnergy))
        {
            if (!IsWanted(row))
                continue;

            string duid = row["DUID"];
            DateTime time = ParseTime(row["INTERVAL_DATETIME"]);
            if (!offers.TryGetValue(time, out List<Offer>? list))
                offers[time] = list = [];

            list.AddRange(ToOffers(duid, fuelByDuid[duid], bandPrices[duid], ReadBands(row, "BANDAVAIL"), available[(time, duid)]));
        }
        return offers;
    }

    /// <summary>Turns one bid into offers, cheapest band first, stopping at what the unit can really supply.</summary>
    public static List<Offer> ToOffers(string duid, FuelType fuel, double[] prices, double[] megawatts, double availableMw)
    {
        var offers = new List<Offer>();
        double left = availableMw;

        for (int band = 0; band < prices.Length && left > 0; band++)
        {
            double mw = Math.Min(megawatts[band], left);
            if (mw > 0)
                offers.Add(new Offer(duid, fuel, mw, prices[band]));
            left -= mw;
        }
        return offers;
    }

    private static double[] ReadBands(AemoRow row, string columnPrefix) =>
        Enumerable.Range(1, BandCount).Select(band => ParseNumber(row[columnPrefix + band])).ToArray();

    private static double ParseNumber(string text) =>
        text == "" ? 0 : double.Parse(text, CultureInfo.InvariantCulture);

    private static DateTime ParseTime(string text) =>
        DateTime.ParseExact(text, "yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture);
}
