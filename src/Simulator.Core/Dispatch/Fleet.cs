using System.Globalization;
using System.Text;
using ExcelDataReader;

namespace Simulator.Core.Dispatch;

public enum FuelType { BrownCoal, Gas, Hydro, Wind, Solar, Battery }

/// <summary>One generating unit. SRMC is the cost, in $/MWh, of producing a little more energy.</summary>
public sealed record GeneratingUnit(string Duid, string Station, FuelType Fuel, double CapacityMw, double Srmc);

/// <summary>Builds the list of generating units in a region.</summary>
public static class Fleet
{
    /// <summary>Builds a region's fleet from AEMO's registration list and the SRMC assumptions.</summary>
    public static List<GeneratingUnit> Load(string registrationFile, string srmcFile, string region)
    {
        Dictionary<string, double> srmc = LoadSrmc(srmcFile);
        var units = new List<GeneratingUnit>();

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); // required by ExcelDataReader
        using var stream = File.OpenRead(registrationFile);
        using var reader = ExcelReaderFactory.CreateReader(stream);

        while (reader.Name != "PU and Scheduled Loads")
        {
            if (!reader.NextResult())
                throw new InvalidDataException("Sheet 'PU and Scheduled Loads' was not found.");
        }

        // The first row holds the column names. Look columns up by name, not by position.
        reader.Read();
        var column = new Dictionary<string, int>();
        for (int i = 0; i < reader.FieldCount; i++)
            column[Text(reader, i)] = i;

        while (reader.Read())
        {
            string Field(string name) => Text(reader, column[name]);

            // Non-scheduled units are already netted off TOTALDEMAND, so including them would double count.
            if (Field("Region") != region || Field("Classification") is not ("Scheduled" or "Semi-Scheduled"))
                continue;

            string duid = Field("DUID");
            FuelType fuel = ToFuelType(Field("Fuel Source - Primary"), Field("Fuel Source - Descriptor"), duid);
            double capacity = double.Parse(Field("Max Cap generation (MW)"), CultureInfo.InvariantCulture);

            // Wind, solar and batteries have no fuel cost, so they stay at $0.
            double cost = 0;
            if (fuel is FuelType.BrownCoal or FuelType.Gas or FuelType.Hydro && !srmc.TryGetValue(duid, out cost))
                throw new InvalidDataException($"No SRMC for {duid}.");

            units.Add(new GeneratingUnit(duid, Field("Station Name"), fuel, capacity, cost));
        }

        return units;
    }

    private static FuelType ToFuelType(string primary, string descriptor, string duid) => (primary, descriptor) switch
    {
        ("Fossil", "Brown Coal") => FuelType.BrownCoal,
        ("Fossil", "Natural Gas") => FuelType.Gas,
        ("Hydro", _) => FuelType.Hydro,
        ("Wind", _) => FuelType.Wind,
        ("Solar", _) => FuelType.Solar,
        ("Battery Storage", _) => FuelType.Battery,
        _ => throw new InvalidDataException($"{duid}: unmapped fuel '{primary}' / '{descriptor}'.")
    };

    private static Dictionary<string, double> LoadSrmc(string path) =>
        File.ReadLines(path)
            .Skip(1)
            .Select(line => line.Split(','))
            .ToDictionary(cols => cols[0], cols => double.Parse(cols[1], CultureInfo.InvariantCulture));

    private static string Text(IExcelDataReader reader, int i) =>
        Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture)?.Trim() ?? "";
}
