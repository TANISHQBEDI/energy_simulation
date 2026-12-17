using Simulator.Core.Data;

namespace Simulator.Core.Dispatch;

/// <summary>Simulates one trading day and saves the prices as a new run.</summary>
public class DaySimulator(SimulatorDbContext db, DayLoader loader)
{
    /// <summary>Returns the saved run, or null if the day's prices have not been loaded yet.</summary>
    public async Task<SimulationRun?> SimulateDayAsync(string dataFolder, string region, DateOnly tradingDay, PriceModel model)
    {
        List<IntervalInput>? intervals = await loader.LoadAsync(dataFolder, region, tradingDay, model);
        if (intervals is null)
            return null;

        // Find the cheapest dispatch for each interval, and keep its price.
        var run = new SimulationRun { Region = region, TradingDay = tradingDay, PriceModel = model, CreatedUtc = DateTime.UtcNow };
        foreach (IntervalInput interval in intervals)
        {
            DispatchResult result = DispatchModel.Solve(interval.Offers, interval.RequiredMw);

            run.Prices.Add(new SimulatedPrice
            {
                SettlementDate = interval.SettlementDate,
                Price = Math.Round((decimal)result.Price, 5) // removes tiny solver rounding errors
            });
        }

        // Save the run and its prices together. SaveChanges is one transaction.
        db.SimulationRuns.Add(run);
        await db.SaveChangesAsync();
        return run;
    }
}
