using Microsoft.EntityFrameworkCore;
using Simulator.Core.Data;

namespace Simulator.Core.Dispatch;

/// <summary>Simulates one trading day and saves the prices as a new run.</summary>
public class DaySimulator(SimulatorDbContext db)
{
    /// <summary>Returns the saved run, or null if the day's prices have not been loaded yet.</summary>
    public async Task<SimulationRun?> SimulateDayAsync(string dataFolder, string region, DateOnly tradingDay)
    {
        // Step 1: get the day's demand from the database. The loader only saves complete days.
        DateTime first = tradingDay.ToDateTime(new TimeOnly(4, 5));
        List<PriceInterval> intervals = await db.PriceIntervals
            .Where(p => p.Region == region && p.SettlementDate >= first && p.SettlementDate < first.AddDays(1))
            .OrderBy(p => p.SettlementDate)
            .ToListAsync();

        if (intervals.Count == 0)
            return null;

        // Step 2: find out which units exist, how big they are and what they cost to run.
        List<GeneratingUnit> fleet = Fleet.Load(
            Path.Combine(dataFolder, "NEM Registration and Exemption List.xlsx"),
            Path.Combine(AppContext.BaseDirectory, "Dispatch", "assumptions", "vic1_srmc.csv"),
            region);

        // Step 3: find the cheapest dispatch for each interval, and keep its price.
        var run = new SimulationRun { Region = region, TradingDay = tradingDay, CreatedUtc = DateTime.UtcNow };
        foreach (PriceInterval interval in intervals)
        {
            var scada = Scada.LoadEndOfInterval(Path.Combine(dataFolder, "scada"), interval.SettlementDate);
            List<Offer> offers = DispatchModel.BuildOffers(fleet, scada);
            DispatchResult result = DispatchModel.Solve(offers, interval.GenerationNeededMw);

            run.Prices.Add(new SimulatedPrice
            {
                SettlementDate = interval.SettlementDate,
                Price = Math.Round((decimal)result.Price, 5) // removes tiny solver rounding errors
            });
        }

        // Step 4: save the run and its prices together. SaveChanges is one transaction.
        db.SimulationRuns.Add(run);
        await db.SaveChangesAsync();
        return run;
    }
}
