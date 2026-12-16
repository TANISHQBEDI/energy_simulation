using Microsoft.EntityFrameworkCore;

namespace Simulator.Core.Data;

/// <summary>The app's connection to the database. Each table becomes one DbSet property here.</summary>
public class SimulatorDbContext(DbContextOptions<SimulatorDbContext> options) : DbContext(options)
{
    public DbSet<PriceInterval> PriceIntervals => Set<PriceInterval>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        var price = model.Entity<PriceInterval>();

        // One row per region per interval. The database rejects duplicates.
        price.HasKey(p => new { p.Region, p.SettlementDate });

        price.Property(p => p.Region).HasMaxLength(10);
        price.Property(p => p.Price).HasPrecision(18, 5); // AEMO prices have up to 5 decimal places
    }
}
