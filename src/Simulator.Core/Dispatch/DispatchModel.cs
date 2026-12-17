using Google.OrTools.LinearSolver;

namespace Simulator.Core.Dispatch;

/// <summary>A unit's offer for one interval: how much it can supply, and at what cost.</summary>
public sealed record Offer(string Duid, FuelType Fuel, double AvailableMw, double Cost);

/// <summary>The answer for one interval: the price ($/MWh), the running cost ($/h) and who generated.</summary>
public sealed record DispatchResult(double Price, double CostPerHour, double UnservedMw, Dictionary<FuelType, double> MwByFuel);

/// <summary>
/// The heart of the simulator: a small linear programme, solved once per 5-minute interval.
///
///   Choose:    the MW each unit produces
///   Minimise:  total running cost
///   Subject to: total MW = required MW, and no unit exceeds what it has available
/// </summary>
public static class DispatchModel
{
    public const double MarketPriceCap = 23_200; // $/MWh, FY 2026-27

    /// <summary>Decides how much each unit could have supplied in this interval.</summary>
    public static List<Offer> BuildOffers(IEnumerable<GeneratingUnit> fleet, IReadOnlyDictionary<string, double> scada)
    {
        var offers = new List<Offer>();
        foreach (GeneratingUnit unit in fleet)
        {
            // Below zero means a battery is charging; that is already in demand via DISPATCHABLELOAD.
            double actual = Math.Max(0, scada.GetValueOrDefault(unit.Duid));

            double available = unit.Fuel switch
            {
                // Gas can start quickly, so it is available whether or not it ran.
                FuelType.Gas => unit.CapacityMw,

                // Coal takes many hours to start, so a unit that was not running is treated as offline.
                FuelType.BrownCoal => actual > 1 ? unit.CapacityMw : 0,

                // Limited by weather, water or stored energy, so capped at what they actually produced.
                _ => actual
            };

            offers.Add(new Offer(unit.Duid, unit.Fuel, available, unit.Srmc));
        }
        return offers;
    }

    /// <summary>Finds the cheapest way to supply the required MW.</summary>
    public static DispatchResult Solve(IReadOnlyList<Offer> offers, double requiredMw)
    {
        using Solver solver = Solver.CreateSolver("GLOP")
            ?? throw new InvalidOperationException("Could not create the GLOP solver.");

        // One variable per unit: its output, between 0 and what it has available.
        var supply = new LinearExpr();
        var cost = new LinearExpr();
        var output = new Variable[offers.Count];

        for (int i = 0; i < offers.Count; i++)
        {
            output[i] = solver.MakeNumVar(0, offers[i].AvailableMw, offers[i].Duid);
            supply += output[i];
            cost += output[i] * offers[i].Cost;
        }

        // Demand we fail to meet, priced at the market cap so it is only used as a last resort.
        Variable unserved = solver.MakeNumVar(0, requiredMw, "unserved");

        Constraint balance = solver.Add(supply + unserved == requiredMw);
        solver.Minimize(cost + unserved * MarketPriceCap);

        Solver.ResultStatus status = solver.Solve();
        if (status != Solver.ResultStatus.OPTIMAL)
            throw new InvalidOperationException($"Solver returned {status} for {requiredMw:F1} MW.");

        // Add the results up by fuel type, for the generation mix.
        var mwByFuel = new Dictionary<FuelType, double>();
        double costPerHour = 0;
        for (int i = 0; i < offers.Count; i++)
        {
            double mw = output[i].SolutionValue();
            mwByFuel[offers[i].Fuel] = mwByFuel.GetValueOrDefault(offers[i].Fuel) + mw;
            costPerHour += mw * offers[i].Cost;
        }

        // The price is the shadow price of the balance constraint: the cost of one more MW.
        return new DispatchResult(balance.DualValue(), costPerHour, unserved.SolutionValue(), mwByFuel);
    }
}
