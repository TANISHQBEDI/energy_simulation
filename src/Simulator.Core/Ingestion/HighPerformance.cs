using System.Buffers;

namespace Simulator.Core.Ingestion
{
    public static class ArrayPoolExtensions
    {
        /*
            <summary>
            Changes the number of  elements of a rented one-dimensional array to the specified new size.
            </summary>
            <typeparam name="T">The type of items into the target array to resize.</typeparam>
            <param name="pool">The target instance to use to resize the array.</param>
            <param name="array">The rented array to resize, or to create a new array.</param>
            <param name="newSize">The size of the new array.</param>
            <param name="clearArray">Indicates whether the contents of the array should be cleared before reuse.</param>
            <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="newSize"/> is less than 0.</exception>
        */
        public static void Resize<T>(this ArrayPool<T> pool, ref T[]? array, int newSize, bool clearArray = false)
        {
            if (array is null)
            {
                array = pool.Rent(newSize);
                return;
            }

            if (array.Length == newSize)
            {
                return;
            }

            T[] newArray = pool.Rent(newSize);
            int itemsToCopy = Math.Min(array.Length, newSize);
            Array.Copy(array, 0, newArray, 0, itemsToCopy);
            pool.Return(array, clearArray);
            array = newArray;

        }
    }
}
