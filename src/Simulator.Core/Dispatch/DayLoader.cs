using Microsoft.EntityFrameworkCore;
using Simulator.Core.Data;

namespace Simulator.Core.Dispatch;

/// <summary>What the model needs to know about one interval: the MW needed, and what each unit can supply.</summary>
public sealed record IntervalInput(DateTime SettlementDate, double RequiredMw, List<Offer> Offers);

/// <summary>Gathers everything needed to simulate one trading day.</summary>
public class DayLoader(SimulatorDbContext db)
{
    /// <summary>Returns the day's 288 intervals in time order, or null if its prices have not been loaded yet.</summary>
    public async Task<List<IntervalInput>?> LoadAsync(string dataFolder, string region, DateOnly tradingDay, PriceModel model)
    {
        // Step 1: get the day's demand from the database. Only complete days are ever saved there.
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

        // Step 3: work out what each unit offers in each interval, and at what price.
        Func<DateTime, List<Offer>> offersAt;
        if (model == PriceModel.Bids)
        {
            Dictionary<DateTime, List<Offer>> bids = BidOffers.LoadDay(dataFolder, fleet, tradingDay);
            offersAt = time => bids[time];
        }
        else
        {
            string scadaFolder = Path.Combine(dataFolder, "scada");
            offersAt = time => DispatchModel.BuildOffers(fleet, Scada.LoadEndOfInterval(scadaFolder, time));
        }

        return intervals
            .Select(i => new IntervalInput(i.SettlementDate, i.GenerationNeededMw, offersAt(i.SettlementDate)))
            .ToList();
    }
}
