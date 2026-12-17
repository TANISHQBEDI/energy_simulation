using Google.OrTools.LinearSolver;

namespace Simulator.Core.Dispatch;

/// <summary>A new battery: how fast it can charge or discharge (MW), and how much it can hold (MWh).</summary>
public sealed record Battery(double PowerMw, double CapacityMwh);

/// <summary>What happened in one interval. StoredMwh is the energy left at the end of it.</summary>
public sealed record BatteryInterval(DateTime SettlementDate, double Price, double ChargeMw, double DischargeMw, double StoredMwh);

/// <summary>The answer for the whole day. TotalCost is in dollars.</summary>
public sealed record BatteryDayResult(double TotalCost, List<BatteryInterval> Intervals);

/// <summary>
/// Finds the cheapest way to run a whole day when one extra battery is added.
///
/// Without a battery, every interval can be solved on its own. A battery links them together:
/// energy stored at noon can be used at 6 pm. So all 288 intervals go into ONE linear programme.
///
///   Choose:     the MW of each unit, and the battery's charge and discharge, in every interval
///   Minimise:   total running cost over the day
///   Subject to: supply = demand in every interval, and the battery's limits
/// </summary>
public static class BatteryModel
{
    // 92% in and 92% out, so about 84% of the energy survives a round trip.
    // Source: AEMO 2025 Inputs and Assumptions Workbook, "Storage properties", 2-hour battery.
    public const double ChargeEfficiency = 0.92;
    public const double DischargeEfficiency = 0.92;

    private const double HoursPerInterval = 5.0 / 60.0;

    public static BatteryDayResult SolveDay(IReadOnlyList<IntervalInput> intervals, Battery battery)
    {
        using Solver solver = Solver.CreateSolver("GLOP")
            ?? throw new InvalidOperationException("Could not create the GLOP solver.");

        int count = intervals.Count;
        var balance = new Constraint[count];
        var charge = new Variable[count];
        var discharge = new Variable[count];
        var stored = new Variable[count];
        Objective cost = solver.Objective();

        for (int t = 0; t < count; t++)
        {
            double required = intervals[t].RequiredMw;

            charge[t] = solver.MakeNumVar(0, battery.PowerMw, $"charge_{t}");
            discharge[t] = solver.MakeNumVar(0, battery.PowerMw, $"discharge_{t}");

            // The battery starts and ends the day empty, so it cannot give away free energy.
            bool lastInterval = t == count - 1;
            stored[t] = solver.MakeNumVar(0, lastInterval ? 0 : battery.CapacityMwh, $"stored_{t}");

            // Rule 1: generation + discharge + unserved - charge = demand
            balance[t] = solver.MakeConstraint(required, required, $"balance_{t}");
            balance[t].SetCoefficient(discharge[t], 1);
            balance[t].SetCoefficient(charge[t], -1);

            Variable unserved = solver.MakeNumVar(0, required, $"unserved_{t}");
            balance[t].SetCoefficient(unserved, 1);
            cost.SetCoefficient(unserved, DispatchModel.MarketPriceCap);

            foreach (Offer offer in intervals[t].Offers.Where(o => o.AvailableMw > 0))
            {
                Variable output = solver.MakeNumVar(0, offer.AvailableMw, $"{offer.Duid}_{t}");
                balance[t].SetCoefficient(output, 1);
                cost.SetCoefficient(output, offer.Cost);
            }

            // Rule 2: stored now = stored before + energy put in - energy taken out
            Constraint storage = solver.MakeConstraint(0, 0, $"storage_{t}");
            storage.SetCoefficient(stored[t], 1);
            if (t > 0)
                storage.SetCoefficient(stored[t - 1], -1);
            storage.SetCoefficient(charge[t], -ChargeEfficiency * HoursPerInterval);
            storage.SetCoefficient(discharge[t], HoursPerInterval / DischargeEfficiency);
        }

        cost.SetMinimization();
        Solver.ResultStatus status = solver.Solve();
        if (status != Solver.ResultStatus.OPTIMAL)
            throw new InvalidOperationException($"Solver returned {status} for the battery day.");

        var results = new List<BatteryInterval>(count);
        for (int t = 0; t < count; t++)
        {
            results.Add(new BatteryInterval(
                intervals[t].SettlementDate,
                balance[t].DualValue(), // the price: the cost of one more MW in this interval
                charge[t].SolutionValue(),
                discharge[t].SolutionValue(),
                stored[t].SolutionValue()));
        }

        // Costs above are per hour ($/MWh x MW), and each interval lasts 1/12 of an hour.
        return new BatteryDayResult(cost.Value() * HoursPerInterval, results);
    }
}
