using Simulator.Core.Data;
using Simulator.Core.Ingestion;

namespace Simulator.Tests;

/// <summary>Uses real AEMO prices for Victoria, 12 December 2026.</summary>
public class RealDataTests
{
    private static readonly DateOnly Day = new(2026, 12, 12);
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "TestData");

    [Fact]
    public void A_real_day_is_read_correctly()
    {
        List<PriceInterval> rows = PriceFileReader.ReadDay(Folder, "VIC1", Day);

        Assert.Equal(288, rows.Count);
        Assert.Equal(131.10m, Math.Round(rows.Average(r => r.Price), 2));
    }

    [Fact]
    public void A_real_file_with_a_repeated_row_is_rejected()
    {
        // Copy the real file to a temporary folder, with one data row written twice.
        string realFile = Directory.GetFiles(Folder, "*.CSV").Single();
        List<string> lines = File.ReadAllLines(realFile).ToList();
        lines.Add(lines.Last(line => line.StartsWith("D,")));

        string tempFolder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            File.WriteAllLines(Path.Combine(tempFolder, Path.GetFileName(realFile)), lines);
            Assert.Throws<InvalidDataException>(() => PriceFileReader.ReadDay(tempFolder, "VIC1", Day));
        }
        finally
        {
            Directory.Delete(tempFolder, recursive: true);
        }
    }

}