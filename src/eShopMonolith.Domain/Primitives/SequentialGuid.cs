using System.Buffers.Binary;
using System.Security.Cryptography;

namespace eShopMonolith.Domain.Primitives;

/// <summary>
/// Ids that SQL Server keeps in creation order. SQL Server compares a <c>uniqueidentifier</c> starting with bytes
/// 10–15, so the time goes there (a version 7 GUID puts it at the front and sorts randomly). Why: ADR 0009.
/// <code>
/// bytes 10–15  milliseconds since 1970, big-endian   → SQL Server orders by time
/// bytes  8–9   counter within the same millisecond   → ids made in one millisecond stay in order
/// bytes  0–7   random                                → unique across instances and restarts
/// </code>
/// </summary>
public static class SequentialGuid
{
    // SQL Server's comparison order of the 16 bytes (System.Data.SqlTypes.SqlGuid uses the same table).
    private static readonly int[] SqlServerByteOrder = [10, 11, 12, 13, 14, 15, 8, 9, 6, 7, 4, 5, 0, 1, 2, 3];

    private static readonly Lock Gate = new();
    private static long _lastMilliseconds;
    private static ushort _counter;

    /// <summary>
    /// Compares two ids the way SQL Server does. For ids from <see cref="New"/> this is creation order, also in memory
    /// (.NET's own <see cref="Guid.CompareTo(Guid)"/> starts with the random bytes).
    /// </summary>
    public static IComparer<Guid> CreationOrder { get; } = Comparer<Guid>.Create(CompareAsSqlServer);

    public static Guid New()
    {
        Span<byte> bytes = stackalloc byte[16];
        RandomNumberGenerator.Fill(bytes[..8]);

        long milliseconds;
        ushort counter;
        lock (Gate)
        {
            milliseconds = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (milliseconds > _lastMilliseconds)
            {
                _lastMilliseconds = milliseconds;
                _counter = 0;
            }
            else
            {
                // Same millisecond, or the clock went back: never hand out a smaller id than the previous one.
                _counter++;
                if (_counter == 0)
                    _lastMilliseconds++; // 65,536 ids in one millisecond: borrow the next one
                milliseconds = _lastMilliseconds;
            }

            counter = _counter;
        }

        BinaryPrimitives.WriteUInt16BigEndian(bytes[8..10], counter);
        for (var i = 0; i < 6; i++)
            bytes[15 - i] = (byte)(milliseconds >> (8 * i));

        return new Guid(bytes);
    }

    private static int CompareAsSqlServer(Guid x, Guid y)
    {
        Span<byte> left = stackalloc byte[16];
        Span<byte> right = stackalloc byte[16];
        x.TryWriteBytes(left);
        y.TryWriteBytes(right);

        foreach (var index in SqlServerByteOrder)
        {
            var difference = left[index].CompareTo(right[index]);
            if (difference != 0)
                return difference;
        }

        return 0;
    }
}
