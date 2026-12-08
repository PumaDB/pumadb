using System.Diagnostics;

namespace PumaDB.Core;

// Bounded process totals for isolated attribution builds. Conditional calls and
// argument evaluation disappear from ordinary Release IL (zero disabled cost).
internal enum WorkCounter
{
    RecordDecodes, DecodedFields, CursorSeeks, AccessPlans, JoinFrames,
    OwnedRows, HashAdmissions, SortAdmissions, RtreeNodeBytes,
    PendingPostingBytes, MergeOutputBytes, WalFrames, CountPages, ChecksEvaluated,
    OwnedKeys, AutomaticPayloadBytes, NumericAttempts, NumericFallbacks, NumericOperations, GroupInputs, GroupAdmissions, GroupStateBytes, RtreeCacheHits, RtreeCacheEvictions, RtreeCacheAdmissions, RtreeCoordinateArrays, RtreeVisits, DeferredFieldBytes, SetLeafReuses, KeyComparisons, SortComparisons, SortResidentPeak, RtreeCachePeak, RtreeCoordinateReads, DecodedPayloadBytes,
    JsonParsedBytes, JsonCacheHits, ForeignChildEntries, Fts4MergeSegments, Fts4MergeInputEstimate,
    FtsDoclistIndexProbes, FtsSameLeafAdvances,
    SqlSourceCopiedBytes, SqlDecodedBytes, SqlSourceCacheHits, JsonBufferCopiedBytes,
    SchemaTableParses, SchemaTableCacheHits,
    FtsShortLeafAdvances, FtsShortPositions, FtsStructureReads, FtsTokenBytes, FtsTokens,
    FtsContentReads, FtsPositionBytes, FtsMergedRows,
    RtreeShadowReads, RtreeShadowWrites, RtreePublishedNodes, RtreePublishedBytes,
    RtreeEncodedCellBytes, RtreeUnchangedBounds, RtreeCursorReuses,
    AggregateSteps, AggregateInverses, DirectAggregateArguments, CopiedAggregateArguments,
    CustomCollationComparisons, CustomCollationConvertedBytes,
    IndexTransferRecords, IndexTransferRecordBytes, IndexTransferSourcePages,
    IndexTransferOverflowBytes, IndexTransferPromotions, IndexTransferBufferPeak,
    IndexTransferScratchPeak, IndexTransferOwnershipPeak, BackupCopiedPages,
    IndexTransferAncestorBytesPeak, RtreeChooseCells, RtreeSplits, RtreeReinsertedCells,
    RtreePublicationSlots, FtsValidatedPositionBytes, FtsAdmissionPositionBytes, FtsCachedPositionBytes
}
internal static class WorkDiagnostics
{
#if PUMADB_WORK_DIAGNOSTICS
    private static readonly long[] Counts=new long[Enum.GetValues<WorkCounter>().Length];
    static WorkDiagnostics()
    {
        AppDomain.CurrentDomain.ProcessExit+=(_,_)=>
        {
            string? path=Environment.GetEnvironmentVariable("PUMADB_WORK_DIAGNOSTICS");
            if(path is not null)File.WriteAllText(path,System.Text.Json.JsonSerializer.Serialize(new
            {
                kind="instrumented-process-work-totals",
                scope="All calls in this process, including fixture setup, preparation, warmups, nested execution and disposal. Not native VM-step equivalents. Use clean builds for elapsed acceptance.",
                counters=Enum.GetValues<WorkCounter>().ToDictionary(c=>c.ToString(),c=>Counts[(int)c])
            },new System.Text.Json.JsonSerializerOptions{WriteIndented=true})+"\n");
        };
    }
#endif
    [Conditional("PUMADB_WORK_DIAGNOSTICS")]
    internal static void Maximum(WorkCounter counter,long value)
    {
#if PUMADB_WORK_DIAGNOSTICS
        long prior=Volatile.Read(ref Counts[(int)counter]);
        while(value>prior){long observed=Interlocked.CompareExchange(ref Counts[(int)counter],value,prior);if(observed==prior)break;prior=observed;}
#endif
    }
    [Conditional("PUMADB_WORK_DIAGNOSTICS")]
    internal static void Count(WorkCounter counter,long amount=1)
    {
#if PUMADB_WORK_DIAGNOSTICS
        Interlocked.Add(ref Counts[(int)counter],amount);
#endif
    }
}
