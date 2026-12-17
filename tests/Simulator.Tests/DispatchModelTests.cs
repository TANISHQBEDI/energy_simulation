using Simulator.Core.Dispatch;

namespace Simulator.Tests;

/// <summary>Checks the model against an example solved by hand (see docs/research/DOMAIN.md).</summary>
public class DispatchModelTests
{
    // Five made-up generators, 650 MW in total. The fuel types do not affect the answer.
    private static readonly List<Offer> Offers =
    [
        new("W", FuelType.Wind, AvailableMw: 50, Cost: 0),
        new("B", FuelType.BrownCoal, AvailableMw: 285, Cost: 6),
        new("A", FuelType.Hydro, AvailableMw: 140, Cost: 7.5),
        new("D", FuelType.Gas, AvailableMw: 85, Cost: 10),
        new("C", FuelType.Gas, AvailableMw: 90, Cost: 14)
    ];

    [Fact]
    public void The_last_generator_needed_sets_the_price()
    {
        DispatchResult result = DispatchModel.Solve(Offers, requiredMw: 410);

        Assert.Equal(7.50, result.Price, precision: 6);
        Assert.Equal(2272.50, result.CostPerHour, precision: 6);
        Assert.Equal(75, result.MwByFuel[FuelType.Hydro], precision: 6); // generator A is only partly used
        Assert.Equal(0, result.UnservedMw, precision: 6);
    }

    [Fact]
    public void A_shortage_sets_the_price_to_the_market_cap()
    {
        DispatchResult result = DispatchModel.Solve(Offers, requiredMw: 700);

        Assert.Equal(23_200, result.Price, precision: 6);
        Assert.Equal(50, result.UnservedMw, precision: 6); // 700 needed, only 650 available
    }
}
