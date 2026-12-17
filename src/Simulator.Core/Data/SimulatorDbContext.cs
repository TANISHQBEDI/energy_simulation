using Microsoft.EntityFrameworkCore;

namespace Simulator.Core.Data;

/// <summary>The app's connection to the database. Each table becomes one DbSet property here.</summary>
public class SimulatorDbContext(DbContextOptions<SimulatorDbContext> options) : DbContext(options)
{
    public DbSet<PriceInterval> PriceIntervals => Set<PriceInterval>();
    public DbSet<SimulationRun> SimulationRuns => Set<SimulationRun>();
    public DbSet<SimulatedPrice> SimulatedPrices => Set<SimulatedPrice>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        var price = model.Entity<PriceInterval>();

        // One row per region per interval. The database rejects duplicates.
        price.HasKey(p => new { p.Region, p.SettlementDate });

        price.Property(p => p.Region).HasMaxLength(10);
        price.Property(p => p.Price).HasPrecision(18, 5); // AEMO prices have up to 5 decimal places

        var run = model.Entity<SimulationRun>();
        run.Property(r => r.Region).HasMaxLength(10);
        run.Property(r => r.PriceModel).HasConversion<string>().HasMaxLength(10); // stored as text, so it is readable in SQL

        // One run has many prices. Deleting a run deletes its prices too.
        run.HasMany(r => r.Prices).WithOne().HasForeignKey(p => p.RunId);

        var simulated = model.Entity<SimulatedPrice>();
        simulated.HasKey(p => new { p.RunId, p.SettlementDate });
        simulated.Property(p => p.Price).HasPrecision(18, 5);
    }
}
