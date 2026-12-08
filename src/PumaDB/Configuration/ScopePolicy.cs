using PumaDB.Core;
using PumaDB.Storage;

namespace PumaDB.Configuration;

public enum JournalMode { Delete, Persist, Off, Memory, Truncate, Wal }
public enum SynchronousMode { Off = 0, Normal = 1, Full = 2, Extra = 3 }
public enum DevelopmentPlatform { MacOS, Linux, Windows }

/// <summary>Feature scope, not implementation availability. SQL/extension execution has later milestones.</summary>
public enum EngineFeature
{
    DefaultSql, Json, ForeignKeys, RecursiveTriggers, AutoVacuum, MappedReads, QueryPlannerStability,
    WorkerThreads, Fts4, Fts5, RTree, ManagedFunctions, ManagedVirtualTables,
    NativeExtensions, NativePointerApi, SharedCache, ReadUncommitted, DoubleQuotedStrings,
    LegacyAlter, LegacySchema, Fts3PublicAlias, HotJournalRecovery, SuperJournals,
    DeprecatedApi, AncientPlatform, SessionChangesets, PreupdateHooks, SnapshotApi,
    UnlockNotify, Stat4, Icu, Geopoly, Rbu, RecoveryExtension, ExpertExtension,
    DbStat, DbPage, StatementVirtualTable, BytecodeVirtualTable, ScanStatus,
    ColumnOriginMetadata, UpdateDeleteLimit, OrderedSetAggregates, Percentile,
    AdvancedMath, Carray, OptionalFtsVariants,
}

/// <summary>Stable product diagnostic plus a standard SQLite result code, without invented native codes.</summary>
public readonly record struct ScopeDecision(bool Retained, ResultCode Code, string DiagnosticId, string Reason)
{
    public void ThrowIfExcluded()
    {
        if (!Retained) throw new EngineException(Code, $"{DiagnosticId}: {Reason}");
    }
}

public static class ScopePolicy
{
    private static ScopeDecision Accepted(string reason) => new(true, ResultCode.Ok, "PUMA_SCOPE_RETAINED", reason);
    private static ScopeDecision Excluded(string id, string reason) => new(false, ResultCode.Error, id, reason);
    private static ScopeDecision Invalid(string setting) => new(false, ResultCode.Misuse, "PUMA_INVALID_CONFIGURATION", $"Unknown {setting} value.");

    public static ScopeDecision PersistentJournal(JournalMode mode) => mode switch
    {
        JournalMode.Wal => Accepted("Persistent databases use WAL."),
        JournalMode.Delete or JournalMode.Persist or JournalMode.Off or JournalMode.Memory or JournalMode.Truncate =>
            Excluded("PUMA_JOURNAL_MODE_UNSUPPORTED", "Persistent databases require journal_mode=WAL; rollback-journal modes are excluded. TRUNCATE remains a supported WAL checkpoint operation."),
        _ => Invalid("journal mode"),
    };

    public static ScopeDecision PersistentSynchronous(SynchronousMode mode) => mode switch
    {
        SynchronousMode.Normal or SynchronousMode.Full => Accepted("WAL supports NORMAL and FULL synchronization."),
        SynchronousMode.Off or SynchronousMode.Extra => Excluded("PUMA_SYNCHRONOUS_UNSUPPORTED", "Persistent WAL accepts synchronous=NORMAL or FULL; OFF and EXTRA are excluded and are never silently substituted."),
        _ => Invalid("synchronous mode"),
    };

    public static Durability GetDurability(SynchronousMode mode)
    {
        PersistentSynchronous(mode).ThrowIfExcluded();
        return mode == SynchronousMode.Normal ? Durability.Normal : Durability.Full;
    }

    public static ScopeDecision Platform(DevelopmentPlatform platform) => platform switch
    {
        DevelopmentPlatform.MacOS or DevelopmentPlatform.Linux or DevelopmentPlatform.Windows =>
            Accepted("Host adapters are implemented. Qualified architectures, operating systems and filesystems are recorded in docs/testing/m12-qualification.md."),
        _ => Invalid("platform"),
    };

    public static ScopeDecision Feature(EngineFeature feature) => feature switch
    {
        EngineFeature.DefaultSql or EngineFeature.Json or EngineFeature.ForeignKeys or EngineFeature.RecursiveTriggers or
        EngineFeature.AutoVacuum or EngineFeature.MappedReads or EngineFeature.QueryPlannerStability or EngineFeature.WorkerThreads or
        EngineFeature.Fts4 or EngineFeature.Fts5 or EngineFeature.RTree or EngineFeature.AdvancedMath or EngineFeature.Percentile or EngineFeature.ManagedFunctions or EngineFeature.ManagedVirtualTables =>
            Accepted("Retained engine scope; this classification does not imply the feature is already implemented or runtime-enabled."),
        EngineFeature.NativeExtensions or EngineFeature.NativePointerApi =>
            Excluded("PUMA_NATIVE_ABI_EXCLUDED", "Native extension loading and raw pointer/allocator/mutex registration are excluded; use managed registration and resource lifetimes."),
        EngineFeature.SharedCache or EngineFeature.ReadUncommitted =>
            Excluded("PUMA_SHARED_CACHE_EXCLUDED", "Shared cache, cache=shared and shared-cache read-uncommitted behavior are excluded; use independent private-cache connections."),
        EngineFeature.DoubleQuotedStrings or EngineFeature.LegacyAlter or EngineFeature.LegacySchema or EngineFeature.DeprecatedApi or EngineFeature.AncientPlatform =>
            Excluded("PUMA_LEGACY_FEATURE_EXCLUDED", "This legacy SQL, schema, API or platform compatibility behavior is explicitly excluded."),
        EngineFeature.Fts3PublicAlias =>
            Excluded("PUMA_FTS3_ALIAS_EXCLUDED", "The public FTS3 alias is excluded. FTS3/4 shared internals and required FTS4 auxiliary behavior remain in scope."),
        EngineFeature.HotJournalRecovery or EngineFeature.SuperJournals =>
            Excluded("PUMA_ROLLBACK_RECOVERY_EXCLUDED", "Persistent rollback-journal recovery and super-journal coordination are excluded; preserve the files and recover/convert with native SQLite before writable use."),
        EngineFeature.SessionChangesets or EngineFeature.PreupdateHooks or EngineFeature.SnapshotApi or EngineFeature.UnlockNotify or
        EngineFeature.Stat4 or EngineFeature.Icu or EngineFeature.Geopoly or EngineFeature.Rbu or EngineFeature.RecoveryExtension or
        EngineFeature.ExpertExtension or EngineFeature.DbStat or EngineFeature.DbPage or EngineFeature.StatementVirtualTable or
        EngineFeature.BytecodeVirtualTable or EngineFeature.ScanStatus or EngineFeature.ColumnOriginMetadata or EngineFeature.UpdateDeleteLimit or
        EngineFeature.OrderedSetAggregates or EngineFeature.Carray or EngineFeature.OptionalFtsVariants =>
            Excluded("PUMA_OPTIONAL_FEATURE_EXCLUDED", "This optional capability is disabled in the bare-default amalgamation and is not one of the requested FTS4, FTS5, RTREE, math or percentile additions."),
        _ => Invalid("feature"),
    };
}
