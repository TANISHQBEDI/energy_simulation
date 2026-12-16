
using System;
using System.Buffers;
using System.Buffers.Text;
using System.Globalization;
using System.IO;
using System.Text;
using Simulator.Core.Ingestion;

namespace Simulator.Core.Ingestion
{
    /// <summary>
    /// Reads AEMO price files straight from bytes, without creating a string for every line.
    ///
    /// Each line of an AEMO file starts with a letter:
    ///   C = comment,  I = table header (column names),  D = data row.
    /// One file can hold several tables, so we look for the one we want and skip the rest.
    /// </summary>
    public static class CsvFileParser
    {
        private const int BufferSize = 64 * 1024;

        private static ReadOnlySpan<byte> Utf8Bom =>
            [0xEF, 0xBB, 0xBF];

        // Remembers which position each column is in. Read from the header row, so the parser
        // keeps working if AEMO adds or reorders columns.
        private struct ColumnMap
        {
            public int SettlementDate;
            public int RegionID;
            public int Intervention;
            public int RRP;
            public int TotalDemand;
            public int DispatchableGeneration;
            public int DispatchableLoad;
            public int NetInterchange;
        }

        /// <summary>Adds every row of one table (name, qualifier and version) to <paramref name="table"/>.</summary>
        /// <exception cref="InvalidDataException">The table is missing, or a row cannot be read.</exception>
        public static void ProcessCsv(
            string filePath,
            DispatchTable table,
            string dataset = "DREGION",
            string qualifier = "*",
            int version = 3)
        {
            byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferSize);

            int remainingBytes = 0;
            bool isFirstChunk = true;
            bool headerFound = false;

            ColumnMap columns = default;

            try
            {
                using var fs = new FileStream(
                    filePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    bufferSize: 1,
                    FileOptions.SequentialScan
                );

                // Read the file in 64 KB chunks and handle every complete line in each chunk.
                while (true)
                {
                    int bytesRead = fs.Read(
                        buffer,
                        remainingBytes,
                        buffer.Length - remainingBytes
                    );

                    if (bytesRead == 0)
                        break;

                    int totalBytes = remainingBytes + bytesRead;

                    ReadOnlySpan<byte> window =
                        buffer.AsSpan(0, totalBytes);

                    if (isFirstChunk)
                    {
                        isFirstChunk = false;

                        if (window.StartsWith(Utf8Bom))
                            window = window.Slice(Utf8Bom.Length);
                    }

                    int newlineIndex;

                    while ((newlineIndex = window.IndexOf((byte)'\n')) >= 0)
                    {
                        ReadOnlySpan<byte> record =
                            window.Slice(0, newlineIndex);

                        if (record.Length > 0 &&
                            record[^1] == (byte)'\r')
                        {
                            record = record.Slice(0, record.Length - 1);
                        }

                        if (!headerFound)
                        {
                            if (TryReadHeader(
                                record,
                                dataset,
                                qualifier,
                                version,
                                out columns))
                            {
                                headerFound = true;
                            }
                        }
                        else
                        {
                            ProcessRecord(
                                record,
                                table,
                                dataset,
                                qualifier,
                                version,
                                columns
                            );
                        }

                        window = window.Slice(newlineIndex + 1);
                    }

                    // The chunk usually ends partway through a line.
                    // Move that piece to the front so the next read completes it.
                    remainingBytes = window.Length;

                    if (remainingBytes > 0)
                    {
                        if (remainingBytes == buffer.Length)
                        {
                            throw new InvalidDataException(
                                "Record exceeds maximum buffer capacity."
                            );
                        }

                        window.CopyTo(buffer);
                    }
                }

                // Process the last record if there is no trailing newline.
                if (remainingBytes > 0)
                {
                    ReadOnlySpan<byte> finalRecord =
                        buffer.AsSpan(0, remainingBytes);

                    if (finalRecord[^1] == (byte)'\r')
                    {
                        finalRecord =
                            finalRecord.Slice(0, finalRecord.Length - 1);
                    }

                    if (!headerFound)
                    {
                        if (TryReadHeader(
                            finalRecord,
                            dataset,
                            qualifier,
                            version,
                            out columns))
                        {
                            headerFound = true;
                        }
                    }
                    else
                    {
                        ProcessRecord(
                            finalRecord,
                            table,
                            dataset,
                            qualifier,
                            version,
                            columns
                        );
                    }
                }

                if (!headerFound)
                {
                    throw new InvalidDataException(
                        $"Header not found for {dataset},{qualifier},{version}."
                    );
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        private static bool TryReadHeader(
            ReadOnlySpan<byte> record,
            string dataset,
            string qualifier,
            int version,
            out ColumnMap columns)
        {
            columns = default;

            if (record.IsEmpty)
                return false;

            // Example header (the third field is empty in AEMO price files):
            // I,DREGION,,3,SETTLEMENTDATE,RUNNO,REGIONID,...

            if (!FieldEquals(GetField(record, 0), "I"))
                return false;

            if (!FieldEquals(GetField(record, 1), dataset))
                return false;

            if (!FieldEquals(GetField(record, 2), qualifier))
                return false;

            if (!FieldEquals(GetField(record, 3), version))
                return false;

            int settlementDate = -1;
            int regionID = -1;
            int intervention = -1;
            int rrp = -1;
            int totalDemand = -1;
            int generation = -1;
            int load = -1;
            int interchange = -1;

            int fieldIndex = 4;
            int columnIndex = 0;

            while (fieldIndex < CountFields(record))
            {
                ReadOnlySpan<byte> field =
                    GetField(record, fieldIndex);

                // Some AEMO headers prefix column names with '_'.
                if (!field.IsEmpty && field[0] == (byte)'_')
                    field = field.Slice(1);

                if (FieldEquals(field, "SETTLEMENTDATE"))
                    settlementDate = columnIndex;
                else if (FieldEquals(field, "REGIONID"))
                    regionID = columnIndex;
                else if (FieldEquals(field, "INTERVENTION"))
                    intervention = columnIndex;
                else if (FieldEquals(field, "RRP"))
                    rrp = columnIndex;
                else if (FieldEquals(field, "TOTALDEMAND"))
                    totalDemand = columnIndex;
                else if (FieldEquals(field, "DISPATCHABLEGENERATION"))
                    generation = columnIndex;
                else if (FieldEquals(field, "DISPATCHABLELOAD"))
                    load = columnIndex;
                else if (FieldEquals(field, "NETINTERCHANGE"))
                    interchange = columnIndex;

                fieldIndex++;
                columnIndex++;
            }

            if (settlementDate < 0 ||
                regionID < 0 ||
                intervention < 0 ||
                rrp < 0 ||
                totalDemand < 0 ||
                generation < 0 ||
                load < 0 ||
                interchange < 0)
            {
                throw new InvalidDataException(
                    "One or more required CSV columns are missing."
                );
            }

            columns = new ColumnMap
            {
                SettlementDate = settlementDate,
                RegionID = regionID,
                Intervention = intervention,
                RRP = rrp,
                TotalDemand = totalDemand,
                DispatchableGeneration = generation,
                DispatchableLoad = load,
                NetInterchange = interchange
            };

            return true;
        }

        private static void ProcessRecord(
            ReadOnlySpan<byte> record,
            DispatchTable table,
            string dataset,
            string qualifier,
            int version,
            ColumnMap columns)
        {
            if (record.IsEmpty)
                return;

            // Only process data records belonging to our dataset/version.
            if (!FieldEquals(GetField(record, 0), "D"))
                return;

            if (!FieldEquals(GetField(record, 1), dataset))
                return;

            if (!FieldEquals(GetField(record, 2), qualifier))
                return;

            if (!FieldEquals(GetField(record, 3), version))
                return;

            // Metadata occupies the first four CSV fields.
            const int DataOffset = 4;

            ReadOnlySpan<byte> dateField =
                GetField(record, DataOffset + columns.SettlementDate);

            ReadOnlySpan<byte> regionField =
                GetField(record, DataOffset + columns.RegionID);

            ReadOnlySpan<byte> interventionField =
                GetField(record, DataOffset + columns.Intervention);

            ReadOnlySpan<byte> rrpField =
                GetField(record, DataOffset + columns.RRP);

            ReadOnlySpan<byte> demandField =
                GetField(record, DataOffset + columns.TotalDemand);

            ReadOnlySpan<byte> generationField =
                GetField(record, DataOffset + columns.DispatchableGeneration);

            ReadOnlySpan<byte> loadField =
                GetField(record, DataOffset + columns.DispatchableLoad);

            ReadOnlySpan<byte> interchangeField =
                GetField(record, DataOffset + columns.NetInterchange);

            if (!TryParseDate(dateField, out DateTime settlementDate))
                throw new InvalidDataException("Invalid settlement date.");

            if (!TryParseByte(interventionField, out byte intervention))
                throw new InvalidDataException("Invalid intervention value.");

            if (!TryParseDouble(rrpField, out double rrp))
                throw new InvalidDataException("Invalid RRP value.");

            if (!TryParseDouble(demandField, out double totalDemand))
                throw new InvalidDataException("Invalid total demand.");

            if (!TryParseDouble(generationField, out double generation))
                throw new InvalidDataException("Invalid dispatchable generation.");

            if (!TryParseDouble(loadField, out double load))
                throw new InvalidDataException("Invalid dispatchable load.");

            if (!TryParseDouble(interchangeField, out double interchange))
                throw new InvalidDataException("Invalid net interchange.");

            // Convert the region name to string and use the table's lookup.
            string regionName = Encoding.UTF8.GetString(regionField);

            byte regionCode = table.AddOrGetRegion(regionName);

            table.AddRow(
                settlementDate,
                regionCode,
                intervention,
                rrp,
                totalDemand,
                generation,
                load,
                interchange
            );
        }

        private static bool TryParseDouble(
            ReadOnlySpan<byte> field,
            out double value)
        {
            field = TrimField(field);

            return Utf8Parser.TryParse(
                field,
                out value,
                out int consumed
            ) && consumed == field.Length;
        }

        private static bool TryParseByte(
            ReadOnlySpan<byte> field,
            out byte value)
        {
            field = TrimField(field);

            return Utf8Parser.TryParse(
                field,
                out value,
                out int consumed
            ) && consumed == field.Length;
        }

        private static bool TryParseDate(
            ReadOnlySpan<byte> field,
            out DateTime value)
        {
            field = TrimField(field);

            value = default;

            // Expected format: yyyy/MM/dd HH:mm:ss
            if (field.Length != 19)
                return false;

            if (field[4] != '/' ||
                field[7] != '/' ||
                field[10] != ' ' ||
                field[13] != ':' ||
                field[16] != ':')
            {
                return false;
            }

            if (!TryParseInt(field.Slice(0, 4), out int year) ||
                !TryParseInt(field.Slice(5, 2), out int month) ||
                !TryParseInt(field.Slice(8, 2), out int day) ||
                !TryParseInt(field.Slice(11, 2), out int hour) ||
                !TryParseInt(field.Slice(14, 2), out int minute) ||
                !TryParseInt(field.Slice(17, 2), out int second))
            {
                return false;
            }

            try
            {
                value = new DateTime(
                    year, month, day,
                    hour, minute, second,
                    DateTimeKind.Unspecified
                );

                return true;
            }
            catch (ArgumentOutOfRangeException)
            {
                return false;
            }
        }

        private static bool TryParseInt(
            ReadOnlySpan<byte> field,
            out int value)
        {
            return Utf8Parser.TryParse(
                field,
                out value,
                out int consumed
            ) && consumed == field.Length;
        }

        // Returns one field of a line. Commas inside quotes do not split a field.
        // It scans from the start of the line each time: simple, and fast enough for these files.
        private static ReadOnlySpan<byte> GetField(
            ReadOnlySpan<byte> record,
            int targetIndex)
        {
            int fieldStart = 0;
            int fieldIndex = 0;
            bool insideQuotes = false;

            for (int i = 0; i <= record.Length; i++)
            {
                if (i < record.Length && record[i] == (byte)'"')
                {
                    if (insideQuotes &&
                        i + 1 < record.Length &&
                        record[i + 1] == (byte)'"')
                    {
                        i++;
                        continue;
                    }

                    insideQuotes = !insideQuotes;
                    continue;
                }

                bool atEnd = i == record.Length;

                if (atEnd ||
                    (record[i] == (byte)',' && !insideQuotes))
                {
                    if (fieldIndex == targetIndex)
                    {
                        return TrimField(
                            record.Slice(fieldStart, i - fieldStart)
                        );
                    }

                    fieldIndex++;
                    fieldStart = i + 1;
                }
            }

            return ReadOnlySpan<byte>.Empty;
        }

        private static int CountFields(ReadOnlySpan<byte> record)
        {
            int count = 1;
            bool insideQuotes = false;

            for (int i = 0; i < record.Length; i++)
            {
                if (record[i] == (byte)'"')
                {
                    if (insideQuotes &&
                        i + 1 < record.Length &&
                        record[i + 1] == (byte)'"')
                    {
                        i++;
                        continue;
                    }

                    insideQuotes = !insideQuotes;
                }
                else if (record[i] == (byte)',' && !insideQuotes)
                {
                    count++;
                }
            }

            return count;
        }

        private static ReadOnlySpan<byte> TrimField(
            ReadOnlySpan<byte> field)
        {
            field = TrimWhitespace(field);

            if (field.Length >= 2 &&
                field[0] == (byte)'"' &&
                field[^1] == (byte)'"')
            {
                field = field.Slice(1, field.Length - 2);
            }

            return TrimWhitespace(field);
        }

        private static ReadOnlySpan<byte> TrimWhitespace(
            ReadOnlySpan<byte> field)
        {
            while (!field.IsEmpty &&
                   (field[0] == (byte)' ' ||
                    field[0] == (byte)'\t'))
            {
                field = field.Slice(1);
            }

            while (!field.IsEmpty &&
                   (field[^1] == (byte)' ' ||
                    field[^1] == (byte)'\t'))
            {
                field = field.Slice(0, field.Length - 1);
            }

            return field;
        }

        private static bool FieldEquals(
            ReadOnlySpan<byte> field,
            string expected)
        {
            return field.SequenceEqual(
                Encoding.ASCII.GetBytes(expected)
            );
        }

        private static bool FieldEquals(
            ReadOnlySpan<byte> field,
            int expected)
        {
            return Utf8Parser.TryParse(
                field,
                out int value,
                out int consumed
            ) && consumed == field.Length && value == expected;
        }
    }
}
