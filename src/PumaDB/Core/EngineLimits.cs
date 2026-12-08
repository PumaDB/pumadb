namespace PumaDB.Core;

// Source: sqliteLimit.h and main.c aHardLimit / sqlite3_limit (SQLite 3.54.0).
public enum LimitCategory
{
    Length, SqlLength, Column, ExpressionDepth, CompoundSelect, VdbeOperations,
    FunctionArguments, Attached, LikePatternLength, VariableNumber, TriggerDepth,
    WorkerThreads, ParserDepth, Schema, TriggerSteps
}

/// <summary>Connection-local limits, bounded by the pinned default build's hard limits.</summary>
public sealed class EngineLimits
{
    internal const int MaximumSchemaObjects = 10_000_000;
    private static ReadOnlySpan<int> HardLimits =>
        [1_000_000_000, 1_000_000_000, 2000, 1000, 500, 250_000_000, 1000,
         10, 50_000, 32766, 1000, 8, 2500, MaximumSchemaObjects, 65_000];
    private readonly int[] values = HardLimits.ToArray();
    internal Action? CheckAccess;
    internal long Revision { get; private set; }
    internal int ValueLength => values[(int)LimitCategory.Length];
    internal int ParserDepth => values[(int)LimitCategory.ParserDepth];

    public EngineLimits() => values[(int)LimitCategory.WorkerThreads] = 0;
    public int this[LimitCategory category] => values[Validate(category)];

    /// <summary>Returns the previous limit. Negative values only query.</summary>
    public int Set(LimitCategory category, int value)
    {
        CheckAccess?.Invoke();
        int i = Validate(category), previous = values[i];
        if (value >= 0)
        {
            int next = Math.Clamp(value, category == LimitCategory.Length ? 30 : 0, HardLimits[i]);
            if (next != previous) { values[i] = next; Revision++; }
        }
        return previous;
    }

    private static int Validate(LimitCategory category)
    {
        if ((uint)category >= (uint)HardLimits.Length) throw new ArgumentOutOfRangeException(nameof(category));
        return (int)category;
    }
}

public static class DatabaseConstants
{
    public static ReadOnlySpan<byte> Magic => "SQLite format 3\0"u8;
    public const int HeaderSize = 100;
    public const int DefaultPageSize = 4096;
    public const int MinimumPageSize = 512;
    public const int MaximumPageSize = 65536;
    public const uint MaximumPageCount = 0xfffffffe;
    public const int SchemaFormat = 4;
    public const int DefaultCacheKiB = 2000;
    public const int DefaultAutoCheckpointFrames = 1000;
    public const int MaximumAllocationSize = 2147483391;
    public const uint PendingByte = 0x40000000;
    public const int WalHeaderSize = 32;
    public const int WalFrameHeaderSize = 24;
    public const uint WalVersion = 3007000;
    public const uint WalMagic = 0x377f0682;

    public static bool IsPageSize(int size) => size is >= MinimumPageSize and <= MaximumPageSize && (size & (size - 1)) == 0;
}
