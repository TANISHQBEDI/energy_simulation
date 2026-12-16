
using Spike.Models;
using Spike.IO;

namespace Spike
{
    internal class Program
    {
        private const int ExpectedIntervals = 288;
        private const int IntervalMinutes = 5;

        static void Main(string[] args)
        {
            using var table = new DispatchTable(100_000);

            string filePath =
                "../../data/public_prices/PUBLIC_PRICES_202612120000_20261213040502.CSV";

            // The file holds the same table twice, as versions 2 and 3. Reading both would
            // duplicate every row. The fields used here are identical in both versions.
            CsvFileParser.ProcessCsv(
                filePath,
                table,
                dataset: "DREGION",
                qualifier: "",
                version: 2
            );

            Console.WriteLine($"Total rows loaded: {table.RowCount}");

            DateOnly tradingDay = new DateOnly(2026, 12, 12);

            if (!table.TryGetRegionId("VIC1", out byte vicId))
            {
                Console.WriteLine("VIC1 not found.");
                return;
            }

            DateTime start = tradingDay.ToDateTime(new TimeOnly(4, 5));
            DateTime end = start.AddMinutes(
                (ExpectedIntervals - 1) * IntervalMinutes
            );

            // Collect all VIC1 rows for the trading day.
            var candidateRows = new List<int>();

            for (int i = 0; i < table.RowCount; i++)
            {
                if (table.RegionID[i] == vicId &&
                    table.SettlementDate[i] >= start &&
                    table.SettlementDate[i] <= end)
                {
                    candidateRows.Add(i);
                }
            }

            Console.WriteLine(
                $"\nVIC1 raw records for {tradingDay}: {candidateRows.Count}"
            );

            // ------------------------------------------------
            // 1. VALIDATE REAL DAY
            // ------------------------------------------------

            Console.WriteLine("\n========== REAL DAY VALIDATION ==========");

            ValidationResult result = ValidateTradingDay(
                table,
                candidateRows,
                tradingDay
            );

            PrintValidationResult(result);

            // A failed day must never reach analysis.
            if (!result.IsValid)
            {
                Console.WriteLine(
                    "\nStopping: trading day failed validation."
                );

                Environment.ExitCode = 1;
                return;
            }

            // ------------------------------------------------
            // 2. TEST TRUNCATED DATA
            // ------------------------------------------------

            Console.WriteLine("\n========== TRUNCATED DATA TEST ==========");

            var truncatedRows = new List<int>(candidateRows);

            if (truncatedRows.Count > 0)
            {
                truncatedRows.RemoveAt(truncatedRows.Count - 1);
            }

            ValidationResult truncatedResult = ValidateTradingDay(
                table,
                truncatedRows,
                tradingDay
            );

            PrintValidationResult(truncatedResult);

            if (truncatedResult.IsValid)
            {
                Console.WriteLine(
                    "ERROR: Truncated dataset unexpectedly passed validation."
                );

                Environment.ExitCode = 1;
                return;
            }

            Console.WriteLine(
                "PASS: Truncated dataset correctly rejected."
            );

            // ------------------------------------------------
            // 3. ANALYSE ONLY VALIDATED PRICING ROWS
            // ------------------------------------------------

            Console.WriteLine(
                "\n========== DEMAND / GENERATION ANALYSIS =========="
            );

            AnalyzeDemandAndGeneration(
                table,
                result.SelectedRows
            );
        }

        // ====================================================
        // VALIDATION
        // ====================================================

        private static ValidationResult ValidateTradingDay(
            DispatchTable table,
            List<int> candidateRows,
            DateOnly tradingDay)
        {
            var result = new ValidationResult();

            DateTime expectedStart =
                tradingDay.ToDateTime(new TimeOnly(4, 5));

            var expectedTimestamps = new HashSet<DateTime>();

            for (int i = 0; i < ExpectedIntervals; i++)
            {
                expectedTimestamps.Add(
                    expectedStart.AddMinutes(i * IntervalMinutes)
                );
            }

            // Group records by timestamp.
            var rowsByTimestamp =
                new Dictionary<DateTime, List<int>>();

            foreach (int row in candidateRows)
            {
                DateTime timestamp = table.SettlementDate[row];
                byte intervention = table.Intervention[row];

                if (intervention != 0 && intervention != 1)
                {
                    result.AddProblem(
                        "INT-001",
                        $"Invalid INTERVENTION value {intervention} at {timestamp}."
                    );

                    continue;
                }

                if (!expectedTimestamps.Contains(timestamp))
                {
                    result.AddProblem(
                        "TIME-001",
                        $"Unexpected timestamp outside the expected 5-minute grid: {timestamp}."
                    );

                    continue;
                }

                if (!rowsByTimestamp.TryGetValue(
                    timestamp,
                    out List<int>? rows))
                {
                    rows = new List<int>();
                    rowsByTimestamp.Add(timestamp, rows);
                }

                rows.Add(row);
            }

            // Select exactly one pricing-run row per interval.
            foreach (DateTime timestamp in expectedTimestamps)
            {
                if (!rowsByTimestamp.TryGetValue(
                    timestamp,
                    out List<int>? rows))
                {
                    result.AddProblem(
                        "TIME-002",
                        $"Missing pricing interval: {timestamp}."
                    );

                    continue;
                }

                int pricingRow = -1;
                int pricingRowCount = 0;
                int physicalRowCount = 0;

                foreach (int row in rows)
                {
                    if (table.Intervention[row] == 0)
                    {
                        pricingRow = row;
                        pricingRowCount++;
                    }
                    else
                    {
                        physicalRowCount++;
                    }
                }

                if (pricingRowCount == 0)
                {
                    result.AddProblem(
                        "INT-002",
                        $"No pricing-run row (INTERVENTION=0) for {timestamp}. " +
                        $"Found {physicalRowCount} physical-run row(s)."
                    );

                    continue;
                }

                if (pricingRowCount > 1)
                {
                    result.AddProblem(
                        "TIME-003",
                        $"Found {pricingRowCount} pricing-run rows for {timestamp}."
                    );

                    continue;
                }

                // Keep only the pricing-run row.
                // Any corresponding physical-run row is ignored.
                result.SelectedRows.Add(pricingRow);
            }

            // Verify selected interval count.
            if (result.SelectedRows.Count != ExpectedIntervals)
            {
                result.AddProblem(
                    "TIME-004",
                    $"Expected {ExpectedIntervals} pricing intervals, " +
                    $"found {result.SelectedRows.Count}."
                );
            }

            // Verify selected timestamps are unique.
            var selectedTimestamps = new HashSet<DateTime>();

            foreach (int row in result.SelectedRows)
            {
                DateTime timestamp = table.SettlementDate[row];

                if (!selectedTimestamps.Add(timestamp))
                {
                    result.AddProblem(
                        "TIME-005",
                        $"Duplicate selected timestamp: {timestamp}."
                    );
                }
            }

            // Verify first and last timestamps.
            DateTime expectedEnd =
                expectedStart.AddMinutes(
                    (ExpectedIntervals - 1) * IntervalMinutes
                );

            if (!selectedTimestamps.Contains(expectedStart))
            {
                result.AddProblem(
                    "TIME-006",
                    $"First interval missing. Expected {expectedStart}."
                );
            }

            if (!selectedTimestamps.Contains(expectedEnd))
            {
                result.AddProblem(
                    "TIME-007",
                    $"Last interval missing. Expected {expectedEnd}."
                );
            }

            return result;
        }

        private static void PrintValidationResult(
            ValidationResult result)
        {
            Console.WriteLine(
                $"\nValidation: {(result.IsValid ? "PASSED" : "FAILED")}"
            );

            Console.WriteLine(
                $"Selected pricing rows: {result.SelectedRows.Count}"
            );

            Console.WriteLine(
                $"Problems: {result.Problems.Count}"
            );

            foreach (ValidationProblem problem in result.Problems)
            {
                Console.WriteLine(
                    $"[{problem.Code}] {problem.Message}"
                );
            }
        }

        // ====================================================
        // DEMAND / GENERATION ANALYSIS
        // ====================================================

        private static void AnalyzeDemandAndGeneration(
            DispatchTable table,
            List<int> selectedRows)
        {
            var gap1 = new GapStatistics();
            var gap2 = new GapStatistics();
            var gap3 = new GapStatistics();

            int includedRows = 0;

            foreach (int row in selectedRows)
            {
                double totalDemand = table.TotalDemand[row];
                double netInterchange = table.NetInterchange[row];
                double generation = table.DispatchableGeneration[row];
                double load = table.DispatchableLoad[row];

                if (!double.IsFinite(totalDemand) ||
                    !double.IsFinite(netInterchange) ||
                    !double.IsFinite(generation) ||
                    !double.IsFinite(load))
                {
                    continue;
                }

                double demandPlusInterchange =
                    totalDemand + netInterchange;

                double netGeneration =
                    generation - load;

                double generationPlusLoad =
                    generation + load;

                gap1.Add(demandPlusInterchange - generation);

                gap2.Add(demandPlusInterchange - netGeneration);

                gap3.Add(demandPlusInterchange - generationPlusLoad);

                includedRows++;
            }

            Console.WriteLine($"Validated pricing intervals: {selectedRows.Count}");
            Console.WriteLine($"Valid numeric observations: {includedRows}");

            Console.WriteLine(
                "\nGap = (TOTALDEMAND + NETINTERCHANGE) - comparison value"
            );

            PrintStatistics(
                "Hypothesis 1: DISPATCHABLEGENERATION",
                gap1
            );

            PrintStatistics(
                "Hypothesis 2: DISPATCHABLEGENERATION - DISPATCHABLELOAD",
                gap2
            );

            PrintStatistics(
                "Hypothesis 3: DISPATCHABLEGENERATION + DISPATCHABLELOAD",
                gap3
            );
        }

        private static void PrintStatistics(
            string title,
            GapStatistics stats)
        {
            Console.WriteLine($"\n{title}");

            if (stats.Count == 0)
            {
                Console.WriteLine("No valid observations.");
                return;
            }

            Console.WriteLine($"Observations: {stats.Count}");
            Console.WriteLine($"Minimum gap:  {stats.Min:F5} MW");
            Console.WriteLine($"Maximum gap:  {stats.Max:F5} MW");
            Console.WriteLine($"Average gap:  {stats.Average:F5} MW");
        }
    }

    // ========================================================
    // VALIDATION RESULT TYPES
    // ========================================================

    public sealed class ValidationResult
    {
        public bool IsValid => Problems.Count == 0;

        public List<int> SelectedRows { get; } = new();

        public List<ValidationProblem> Problems { get; } = new();

        public void AddProblem(string code, string message)
        {
            Problems.Add(new ValidationProblem(code, message));
        }
    }

    public sealed record ValidationProblem(
        string Code,
        string Message
    );

    // ========================================================
    // STATISTICS
    // ========================================================

    internal sealed class GapStatistics
    {
        public int Count { get; private set; }

        public double Min { get; private set; } =
            double.PositiveInfinity;

        public double Max { get; private set; } =
            double.NegativeInfinity;

        private double _sum;

        public double Average =>
            Count == 0 ? 0 : _sum / Count;

        public void Add(double value)
        {
            Min = Math.Min(Min, value);
            Max = Math.Max(Max, value);

            _sum += value;
            Count++;
        }
    }
}
