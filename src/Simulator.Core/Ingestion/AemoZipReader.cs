using System.IO.Compression;
using System.Text;

namespace Simulator.Core.Ingestion;

/// <summary>One data row of an AEMO table. Read a value by its column name, for example row["DUID"].</summary>
public readonly struct AemoRow(Dictionary<string, int> columns, List<string> values)
{
    public string this[string column] => values[columns[column]];
}

/// <summary>Reads one table from a zipped AEMO report, one row at a time, so huge files never fill the memory.</summary>
public static class AemoZipReader
{
    /// <param name="keep">A quick check on the raw line. Lines that fail it are skipped before any real work.</param>
    public static IEnumerable<AemoRow> ReadTable(string folder, string filePattern, string table, Func<string, bool> keep)
    {
        string[] files = Directory.Exists(folder) ? Directory.GetFiles(folder, filePattern) : [];
        if (files.Length != 1)
            throw new FileNotFoundException($"Expected one file named {filePattern} in {folder}, found {files.Length}.");

        using ZipArchive zip = ZipFile.OpenRead(files[0]);
        using var reader = new StreamReader(zip.Entries.Single().Open());

        // Lines look like "I,BID,BIDDAYOFFER_D,3,..." (column names) or "D,BID,BIDDAYOFFER_D,3,..." (data).
        Dictionary<string, int>? columns = null;
        while (reader.ReadLine() is { } line)
        {
            bool isHeader = line.StartsWith("I,");
            if (!isHeader && (!line.StartsWith("D,") || !keep(line)))
                continue;

            List<string> values = SplitLine(line);
            if (values[2] != table)
                continue;

            if (isHeader)
            {
                columns = new Dictionary<string, int>();
                for (int i = 4; i < values.Count; i++)
                    columns[values[i]] = i;
            }
            else
            {
                if (columns is null)
                    throw new InvalidDataException($"{table} has data before its header row.");
                yield return new AemoRow(columns, values);
            }
        }

        if (columns is null)
            throw new InvalidDataException($"{table} was not found in {Path.GetFileName(files[0])}.");
    }

    /// <summary>Splits a line at its commas, except commas inside "quotes".</summary>
    private static List<string> SplitLine(string line)
    {
        var values = new List<string>();
        var value = new StringBuilder();
        bool insideQuotes = false;

        foreach (char c in line)
        {
            if (c == '"')
                insideQuotes = !insideQuotes;
            else if (c == ',' && !insideQuotes)
            {
                values.Add(value.ToString());
                value.Clear();
            }
            else
                value.Append(c);
        }

        values.Add(value.ToString());
        return values;
    }
}
