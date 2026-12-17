using System.Globalization;
using System.IO.Compression;

namespace Simulator.Core.Dispatch;

/// <summary>Actual MW output per unit, read from AEMO's 5-minute SCADA files.</summary>
public static class Scada
{
    /// <summary>Returns each unit's MW at the END of the interval.</summary>
    public static Dictionary<string, double> LoadEndOfInterval(string scadaFolder, DateTime settlementDate)
    {
        // A file stamped 04:10 is measured at about 04:05, the start of its interval.
        // So output at the end of the 04:05 interval is in the file stamped 04:10.
        DateTime stamp = settlementDate.AddMinutes(5);

        // Daily folders run 00:05 to 00:00, so a 00:00 stamp belongs to the previous day's folder.
        string folder = Path.Combine(scadaFolder, $"PUBLIC_DISPATCHSCADA_{stamp.AddMinutes(-5):yyyyMMdd}");
        string[] files = Directory.Exists(folder)
            ? Directory.GetFiles(folder, $"PUBLIC_DISPATCHSCADA_{stamp:yyyyMMddHHmm}_*.zip")
            : [];
        if (files.Length != 1)
            throw new FileNotFoundException($"Expected one SCADA file for {stamp:yyyy-MM-dd HH:mm}, found {files.Length}.");

        using ZipArchive zip = ZipFile.OpenRead(files[0]);
        using var reader = new StreamReader(zip.Entries.Single().Open());

        // D,DISPATCH,UNIT_SCADA,1,SETTLEMENTDATE,DUID,SCADAVALUE,LASTCHANGED
        var output = new Dictionary<string, double>();
        while (reader.ReadLine() is { } line)
        {
            string[] cols = line.Split(',');
            if (cols[0] == "D" && cols[2] == "UNIT_SCADA")
                output[cols[5]] = double.Parse(cols[6], CultureInfo.InvariantCulture);
        }
        return output;
    }
}
