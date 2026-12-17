using Simulator.Core.Dispatch;

namespace Simulator.Tests;

public class BatteryModelTests
{
    private static readonly DateTime Start = new(2026, 12, 12, 4, 5, 0);

    // A made-up day of 24 intervals (2 hours). Cheap coal covers the first hour.
    // In the second hour demand is higher, so expensive gas is needed as well.
    private static List<IntervalInput> CheapThenExpensive() =>
        Enumerable.Range(0, 24)
            .Select(t => new IntervalInput(Start.AddMinutes(5 * t), RequiredMw: t < 12 ? 100 : 250, Offers:
            [
                new("COAL", FuelType.BrownCoal, AvailableMw: 200, Cost: 20),
                new("GAS", FuelType.Gas, AvailableMw: 200, Cost: 200)
            ]))
            .ToList();

    [Fact]
    public void A_battery_of_zero_size_changes_nothing()
    {
        List<IntervalInput> day = CheapThenExpensive();
        BatteryDayResult result = BatteryModel.SolveDay(day, new Battery(0, 0));

        List<DispatchResult> separate = day.Select(i => DispatchModel.Solve(i.Offers, i.RequiredMw)).ToList();
        Assert.Equal(separate.Sum(r => r.CostPerHour) / 12, result.TotalCost, precision: 4);
        for (int t = 0; t < day.Count; t++)
            Assert.Equal(separate[t].Price, result.Intervals[t].Price, precision: 4);
    }

    [Fact]
    public void A_battery_saves_the_amount_worked_out_by_hand()
    {
        double before = BatteryModel.SolveDay(CheapThenExpensive(), new Battery(0, 0)).TotalCost;
        double after = BatteryModel.SolveDay(CheapThenExpensive(), new Battery(10, 100)).TotalCost;

        // Charge 10 MW for 1 hour:  10 MWh of coal at $20   = $200 extra.
        // Get back 10 x 0.92 x 0.92 = 8.464 MWh, replacing gas at $200 = $1,692.80 less.
        Assert.Equal(1692.80 - 200, before - after, precision: 4);
    }

    [Fact]
    public void The_battery_stays_within_its_limits()
    {
        var battery = new Battery(PowerMw: 30, CapacityMwh: 12);
        List<BatteryInterval> intervals = BatteryModel.SolveDay(CheapThenExpensive(), battery).Intervals;

        Assert.All(intervals, i => Assert.InRange(i.StoredMwh, -1e-6, battery.CapacityMwh + 1e-6));
        Assert.All(intervals, i => Assert.InRange(i.ChargeMw, -1e-6, battery.PowerMw + 1e-6));
        Assert.All(intervals, i => Assert.InRange(i.DischargeMw, -1e-6, battery.PowerMw + 1e-6));
        Assert.All(intervals, i => Assert.True(i.ChargeMw < 1e-6 || i.DischargeMw < 1e-6, "Charging and discharging at once"));
        Assert.Equal(12, intervals.Max(i => i.StoredMwh), precision: 4); // it fills up
        Assert.Equal(0, intervals[^1].StoredMwh, precision: 4);          // and ends empty
    }
}
