namespace Simulator.Core.Data;

/// <summary>What generators are assumed to ask for: their running cost, or the bid they really sent to AEMO.</summary>
public enum PriceModel { Costs, Bids }

/// <summary>One simulation of one trading day. Running the same day again adds a new run.</summary>
public class SimulationRun
{
    public int Id { get; set; } // set by the database
    public required string Region { get; set; }
    public DateOnly TradingDay { get; set; }
    public PriceModel PriceModel { get; set; }
    public DateTime CreatedUtc { get; set; }

    public List<SimulatedPrice> Prices { get; set; } = [];
}

/// <summary>The simulated price for one 5-minute interval of a run.</summary>
public class SimulatedPrice
{
    public int RunId { get; set; }
    public DateTime SettlementDate { get; set; } // interval END, in market time (AEST)
    public decimal Price { get; set; } // $/MWh
}
