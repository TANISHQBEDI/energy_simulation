using Microsoft.EntityFrameworkCore;
using Simulator.Core.Data;

namespace Simulator.Core.Ingestion;

/// <summary>Saves one trading day to the database. Loading the same day twice is safe.</summary>
public class PriceLoader(SimulatorDbContext db)
{
    public async Task<int> LoadDayAsync(string folder, string region, DateOnly tradingDay)
    {
        List<PriceInterval> rows = PriceFileReader.ReadDay(folder, region, tradingDay);
        DateTime first = rows.Min(r => r.SettlementDate);
        DateTime last = rows.Max(r => r.SettlementDate);

        // Replace the day inside one transaction: either all 288 rows are saved, or nothing changes.
        await using var transaction = await db.Database.BeginTransactionAsync();

        await db.PriceIntervals
            .Where(p => p.Region == region && p.SettlementDate >= first && p.SettlementDate <= last)
            .ExecuteDeleteAsync();

        db.PriceIntervals.AddRange(rows);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        return rows.Count;
    }
}