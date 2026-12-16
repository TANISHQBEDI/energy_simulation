using Simulator.Core.Data;
using Simulator.Core.Ingestion;

namespace Simulator.Tests;

public class PriceFileReaderTests
{
    private static readonly DateOnly Day = new(2026, 12, 12);

    private static List<PriceInterval> FullDay() =>
        Enumerable.Range(0, 288)
            .Select(i => new PriceInterval { Region = "VIC1", SettlementDate = new DateTime(2026, 12, 12, 4, 5, 0).AddMinutes(5 * i) })
            .ToList();

    [Fact]
    public void A_full_day_is_accepted() => PriceFileReader.CheckComplete(FullDay(), Day);

    [Fact]
    public void A_missing_interval_is_rejected()
    {
        List<PriceInterval> rows = FullDay();
        rows.RemoveAt(100);
        Assert.Throws<InvalidDataException>(() => PriceFileReader.CheckComplete(rows, Day));
    }

    [Fact]
    public void Generation_needed_adds_demand_exports_and_scheduled_load()
    {
        var row = new PriceInterval { Region = "VIC1", TotalDemandMw = 6000, NetInterchangeMw = 500, DispatchableLoadMw = 300 };
        Assert.Equal(6800, row.GenerationNeededMw);
    }
    [Fact]
    public void A_duplicated_interval_is_rejected()
    {
        List<PriceInterval> rows = FullDay();
        rows[100].SettlementDate = rows[99].SettlementDate; // still 288 rows, but one time appears twice
        Assert.Throws<InvalidDataException>(() => PriceFileReader.CheckComplete(rows, Day));
    }
}