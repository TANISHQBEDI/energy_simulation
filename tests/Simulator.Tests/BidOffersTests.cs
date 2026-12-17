using System.IO.Compression;
using Simulator.Core.Dispatch;
using Simulator.Core.Ingestion;

namespace Simulator.Tests;

public class BidOffersTests
{
    [Fact]
    public void A_bid_stops_at_what_the_unit_can_supply()
    {
        // The unit bids 300 + 100 + 100 MW, but only 350 MW is available.
        List<Offer> offers = BidOffers.ToOffers("UNIT", FuelType.Wind, prices: [-900, 10, 50], megawatts: [300, 100, 100], availableMw: 350);

        Assert.Equal([new("UNIT", FuelType.Wind, 300, -900), new("UNIT", FuelType.Wind, 50, 10)], offers);
    }

    [Fact]
    public void Negative_bids_can_set_a_negative_price()
    {
        List<Offer> offers =
        [
            .. BidOffers.ToOffers("COAL", FuelType.BrownCoal, prices: [-900, 20], megawatts: [100, 100], availableMw: 200),
            .. BidOffers.ToOffers("WIND", FuelType.Wind, prices: [-50], megawatts: [200], availableMw: 200)
        ];

        // Coal's first 100 MW is cheapest. Wind supplies the last 100 MW, so wind sets the price.
        Assert.Equal(-50, DispatchModel.Solve(offers, requiredMw: 200).Price, precision: 6);
    }

    [Fact]
    public void The_zip_reader_handles_commas_inside_quotes()
    {
        string folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            using (ZipArchive zip = ZipFile.Open(Path.Combine(folder, "REPORT.zip"), ZipArchiveMode.Create))
            using (var writer = new StreamWriter(zip.CreateEntry("REPORT.CSV").Open()))
            {
                writer.WriteLine("I,BID,OTHER,1,DUID");
                writer.WriteLine("D,BID,OTHER,1,WRONG_TABLE");
                writer.WriteLine("I,BID,BIDDAYOFFER_D,3,DUID,REBIDEXPLANATION,PRICEBAND1");
                writer.WriteLine("D,BID,BIDDAYOFFER_D,3,LYA1,\"Plant limit, see log\",-983.4");
            }

            AemoRow row = Assert.Single(AemoZipReader.ReadTable(folder, "REPORT.zip", "BIDDAYOFFER_D", keep: _ => true));
            Assert.Equal("LYA1", row["DUID"]);
            Assert.Equal("-983.4", row["PRICEBAND1"]);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
