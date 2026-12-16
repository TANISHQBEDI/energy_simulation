namespace Simulator.Core.Data
{
    public class PriceInterval
    {
        public required string Region { get; set; }
        public DateTime SettlementDate { get; set; } // interval END, in market time (AEST)

        public decimal Price { get; set; } // $/MWh

        public double TotalDemandMw { get; set; }
        public double NetInterchangeMw { get; set; } // positive = exporting
        public double DispatchableLoadMw { get; set; }

        // Calculated, so it can never disagree with the three numbers above. Not a column.
        public double GenerationNeededMw => TotalDemandMw + NetInterchangeMw + DispatchableLoadMw;
    }
}