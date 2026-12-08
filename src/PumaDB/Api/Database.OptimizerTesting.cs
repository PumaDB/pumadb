namespace PumaDB.Api;

public sealed partial class Database
{
    // Test-only replacement for date.c's OS-localtime boundary. SQL date
    // parsing, out-of-range year mapping and UTC iteration remain unchanged.
    internal Func<long, DateTimeOffset>? TestLocalTime;
    // SQLITE_TEST's FTS4 node-size control is available only to owned test
    // fixtures. Ordinary connections retain the production SQL surface.
    internal bool TestFtsConfiguration;
    // SQLITE_TEST's EXTRA_SCHEMA_CHECKS lets damaged-image fixtures reach
    // their original reader boundary. Ordinary connections always validate.
    internal bool TestSkipExtraSchemaChecks;
    // Test-only counterparts of sqlite3_test_control(OPTIMIZATIONS). Bits use
    // sqliteInt.h values so the Tcl fixture can preserve its returned mask.
    // Each call replaces the mask; it is neither cumulative nor a public API.
    [Flags]
    internal enum TestOptimizations : uint
    {
        None = 0,
        QueryFlattener = 0x00000001,
        GroupByOrder = 0x00000004,
        CoveringIndexScan = 0x00000020,
        OrderByIndexJoin = 0x00000040,
        Transitive = 0x00000080,
        OmitNoopJoin = 0x00000100,
        PushDown = 0x00001000,
        SimplifyJoin = 0x00002000,
        SkipScan = 0x00004000,
        OrderBySubquery = 0x10000000,
        StarQuery = 0x20000000,
        ExistsLookup = 0x40000000,
        Supported = QueryFlattener | GroupByOrder | CoveringIndexScan | OrderByIndexJoin | Transitive | OmitNoopJoin | PushDown | SimplifyJoin | SkipScan | OrderBySubquery | StarQuery | ExistsLookup
    }

    private TestOptimizations _disabledTestOptimizations;
    // The original Tcl affinity(column) fixture inspects resolved expression
    // metadata. It is unavailable to ordinary connections and user functions
    // still take precedence. No runtime value is used as a proxy for affinity.
    internal bool TestColumnAffinity { get; set; }

    internal void DisableTestOptimizations(TestOptimizations disabled)
    {
        if ((disabled & ~TestOptimizations.Supported) != 0)
            throw new ArgumentOutOfRangeException(nameof(disabled), "Unmapped optimizer control");
        lock (Gate)
        {
            ObjectDisposedException.ThrowIf(_closed || _closing, this);
            _disabledTestOptimizations = disabled;
        }
    }

    private bool OptimizationEnabled(TestOptimizations option) => (_disabledTestOptimizations & option) == 0;
}
