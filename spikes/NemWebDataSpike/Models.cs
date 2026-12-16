using System.Buffers;
using Spike.HighPerformance;



/*
    1. Use a Struct of Arrays (SoA) over an Array of Structs (AoS) following Data-Oriented Design (DOD) principles:
       Storing each field in its own contiguous array ensures high CPU cache locality. When scanning or filtering 
       a single column (such as RegionCodes), the CPU loads only that column into cache lines—avoiding the wasted 
       memory bandwidth of fetching unused fields from an entire row struct.

    2. Implement IDisposable for deterministic memory cleanup (similar to C++ destructors and RAII):
       Because C# relies on a Garbage Collector, heap memory is normally freed non-deterministically. Implementing 
       IDisposable provides a deterministic Dispose() hook to immediately return rented ArrayPool buffers back to 
       the runtime—just like calling delete[] in C++—as soon as the object exits a 'using' block.

    3. Store timestamps as 64-bit integers (long) rather than DateTime structs:
       Using raw 8-byte Unix timestamps (seconds or ticks) eliminates DateTime kind/timezone metadata overhead, 
       keeps arithmetic and range comparisons down to single CPU instructions, and serializes compactly 
       (~10-digit integer vs. a 24+ byte ISO-8601 string).

*/

namespace Spike.Models
{
    public sealed class DispatchTable : IDisposable
    {
        public int RowCount { get; private set; }
        public int Capacity { get; private set; }

        private DateTime[] _settlementDate;
        private byte[] _regionID;
        private byte[] _intervention;
        private double[] _rrp;
        private double[] _totalDemand;
        private double[] _dispatchableGeneration;
        private double[] _dispatchableLoad;
        private double[] _netInterchange;

        private bool _disposed;

        // Expose arrays for high-performance sequential access.
        public DateTime[] SettlementDate => _settlementDate;
        public byte[] RegionID => _regionID;
        public byte[] Intervention => _intervention;
        public double[] RRP => _rrp;
        public double[] TotalDemand => _totalDemand;
        public double[] DispatchableGeneration => _dispatchableGeneration;
        public double[] DispatchableLoad => _dispatchableLoad;
        public double[] NetInterchange => _netInterchange;

        private readonly Dictionary<string, byte> _regionToCode =
            new(StringComparer.Ordinal);

        private readonly List<string> _regionLookup = new();

        public DispatchTable(int capacity = 100_000)
        {
            if (capacity <= 0)
                throw new ArgumentOutOfRangeException(nameof(capacity));

            Capacity = capacity;

            _settlementDate = ArrayPool<DateTime>.Shared.Rent(capacity);
            _regionID = ArrayPool<byte>.Shared.Rent(capacity);
            _intervention = ArrayPool<byte>.Shared.Rent(capacity);
            _rrp = ArrayPool<double>.Shared.Rent(capacity);
            _totalDemand = ArrayPool<double>.Shared.Rent(capacity);
            _dispatchableGeneration = ArrayPool<double>.Shared.Rent(capacity);
            _dispatchableLoad = ArrayPool<double>.Shared.Rent(capacity);
            _netInterchange = ArrayPool<double>.Shared.Rent(capacity);
        }

        // Register a region or return its existing code.
        public byte AddOrGetRegion(string regionID)
        {
            EnsureNotDisposed();

            if (!_regionToCode.TryGetValue(regionID, out byte code))
            {
                if (_regionLookup.Count > byte.MaxValue)
                    throw new InvalidOperationException(
                        "Maximum number of regions exceeded.");

                code = (byte)_regionLookup.Count;

                _regionLookup.Add(regionID);
                _regionToCode.Add(regionID, code);
            }

            return code;
        }

        // Look up an existing region without registering a new one.
        public bool TryGetRegionId(string regionName, out byte regionId)
        {
            EnsureNotDisposed();
            return _regionToCode.TryGetValue(regionName, out regionId);
        }

        public string GetRegionName(int rowIndex)
        {
            EnsureValidIndex(rowIndex);
            return _regionLookup[_regionID[rowIndex]];
        }

        public byte GetRegionId(int index)
        {
            EnsureValidIndex(index);
            return _regionID[index];
        }

        public void AddRow(
            DateTime settlementDate,
            byte regionID,
            byte intervention,
            double rrp,
            double totalDemand,
            double dispatchableGeneration,
            double dispatchableLoad,
            double netInterchange)
        {
            EnsureNotDisposed();

            if (RowCount >= Capacity)
                GrowTable();

            _settlementDate[RowCount] = settlementDate;
            _regionID[RowCount] = regionID;
            _intervention[RowCount] = intervention;
            _rrp[RowCount] = rrp;
            _totalDemand[RowCount] = totalDemand;
            _dispatchableGeneration[RowCount] = dispatchableGeneration;
            _dispatchableLoad[RowCount] = dispatchableLoad;
            _netInterchange[RowCount] = netInterchange;

            RowCount++;
        }

        // Returns a new table containing only rows for the requested region.
        public DispatchTable FilterByRegion(byte regionId)
        {
            EnsureNotDisposed();

            // First pass: count matching rows so we can allocate appropriate capacity.
            int matchingRows = 0;

            for (int i = 0; i < RowCount; i++)
            {
                if (_regionID[i] == regionId)
                    matchingRows++;
            }

            // ArrayPool requires a positive requested size.
            var filtered = new DispatchTable(Math.Max(1, matchingRows));

            try
            {
                // Preserve the original region-code-to-name mapping.
                for (int i = 0; i < _regionLookup.Count; i++)
                {
                    filtered._regionLookup.Add(_regionLookup[i]);
                    filtered._regionToCode.Add(_regionLookup[i], (byte)i);
                }

                // Second pass: copy matching rows.
                for (int i = 0; i < RowCount; i++)
                {
                    if (_regionID[i] != regionId)
                        continue;

                    filtered.AddRow(
                        _settlementDate[i],
                        _regionID[i],
                        _intervention[i],
                        _rrp[i],
                        _totalDemand[i],
                        _dispatchableGeneration[i],
                        _dispatchableLoad[i],
                        _netInterchange[i]
                    );
                }

                return filtered;
            }
            catch
            {
                filtered.Dispose();
                throw;
            }
        }

        // Rent larger arrays, copy existing data, and return old arrays.
        private void GrowTable()
        {
            int newCapacity = checked(Capacity * 2);

            DateTime[]? newSettlementDate = null;
            byte[]? newRegionID = null;
            byte[]? newIntervention = null;
            double[]? newRRP = null;
            double[]? newTotalDemand = null;
            double[]? newDispatchableGeneration = null;
            double[]? newDispatchableLoad = null;
            double[]? newNetInterchange = null;

            try
            {
                newSettlementDate = ArrayPool<DateTime>.Shared.Rent(newCapacity);
                newRegionID = ArrayPool<byte>.Shared.Rent(newCapacity);
                newIntervention = ArrayPool<byte>.Shared.Rent(newCapacity);
                newRRP = ArrayPool<double>.Shared.Rent(newCapacity);
                newTotalDemand = ArrayPool<double>.Shared.Rent(newCapacity);
                newDispatchableGeneration = ArrayPool<double>.Shared.Rent(newCapacity);
                newDispatchableLoad = ArrayPool<double>.Shared.Rent(newCapacity);
                newNetInterchange = ArrayPool<double>.Shared.Rent(newCapacity);

                Array.Copy(_settlementDate, newSettlementDate, RowCount);
                Array.Copy(_regionID, newRegionID, RowCount);
                Array.Copy(_intervention, newIntervention, RowCount);
                Array.Copy(_rrp, newRRP, RowCount);
                Array.Copy(_totalDemand, newTotalDemand, RowCount);
                Array.Copy(_dispatchableGeneration, newDispatchableGeneration, RowCount);
                Array.Copy(_dispatchableLoad, newDispatchableLoad, RowCount);
                Array.Copy(_netInterchange, newNetInterchange, RowCount);
            }
            catch
            {
                if (newSettlementDate != null)
                    ArrayPool<DateTime>.Shared.Return(newSettlementDate);

                if (newRegionID != null)
                    ArrayPool<byte>.Shared.Return(newRegionID);

                if (newIntervention != null)
                    ArrayPool<byte>.Shared.Return(newIntervention);

                if (newRRP != null)
                    ArrayPool<double>.Shared.Return(newRRP);

                if (newTotalDemand != null)
                    ArrayPool<double>.Shared.Return(newTotalDemand);

                if (newDispatchableGeneration != null)
                    ArrayPool<double>.Shared.Return(newDispatchableGeneration);

                if (newDispatchableLoad != null)
                    ArrayPool<double>.Shared.Return(newDispatchableLoad);

                if (newNetInterchange != null)
                    ArrayPool<double>.Shared.Return(newNetInterchange);

                throw;
            }

            // Return old arrays only after all new arrays are ready.
            ArrayPool<DateTime>.Shared.Return(_settlementDate);
            ArrayPool<byte>.Shared.Return(_regionID);
            ArrayPool<byte>.Shared.Return(_intervention);
            ArrayPool<double>.Shared.Return(_rrp);
            ArrayPool<double>.Shared.Return(_totalDemand);
            ArrayPool<double>.Shared.Return(_dispatchableGeneration);
            ArrayPool<double>.Shared.Return(_dispatchableLoad);
            ArrayPool<double>.Shared.Return(_netInterchange);

            _settlementDate = newSettlementDate!;
            _regionID = newRegionID!;
            _intervention = newIntervention!;
            _rrp = newRRP!;
            _totalDemand = newTotalDemand!;
            _dispatchableGeneration = newDispatchableGeneration!;
            _dispatchableLoad = newDispatchableLoad!;
            _netInterchange = newNetInterchange!;

            Capacity = newCapacity;
        }

        private void EnsureValidIndex(int index)
        {
            EnsureNotDisposed();

            if ((uint)index >= (uint)RowCount)
                throw new ArgumentOutOfRangeException(nameof(index));
        }

        private void EnsureNotDisposed()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;

            ArrayPool<DateTime>.Shared.Return(_settlementDate);
            ArrayPool<byte>.Shared.Return(_regionID);
            ArrayPool<byte>.Shared.Return(_intervention);
            ArrayPool<double>.Shared.Return(_rrp);
            ArrayPool<double>.Shared.Return(_totalDemand);
            ArrayPool<double>.Shared.Return(_dispatchableGeneration);
            ArrayPool<double>.Shared.Return(_dispatchableLoad);
            ArrayPool<double>.Shared.Return(_netInterchange);

            _settlementDate = Array.Empty<DateTime>();
            _regionID = Array.Empty<byte>();
            _intervention = Array.Empty<byte>();
            _rrp = Array.Empty<double>();
            _totalDemand = Array.Empty<double>();
            _dispatchableGeneration = Array.Empty<double>();
            _dispatchableLoad = Array.Empty<double>();
            _netInterchange = Array.Empty<double>();

            RowCount = 0;
            Capacity = 0;
        }
    }
}



