using PumaDB.Values;

namespace PumaDB.Storage;

internal static class QueryMemory
{
    internal static long ValueBytes(ReadOnlySpan<SqlValue> values)
    {
        long bytes=32L*values.Length;
        foreach(ref readonly var value in values)bytes+=value.ByteLength;
        return bytes;
    }
}
