# Restored SQLite parity features

The requested original sections **1, 3, 6, 7, 8, 9, 11, 12 and 13** are implemented.
All **386** previously skipped cases now run against the pinned SQLite 3.54.0 oracle.
[RestoredTests.json](../../tests/PumaDB.SqliteParityTests/RestoredTests.json) records every
case ID and its original section. No source fixtures or assertions were removed, and
this work adds no diagnostic, row-order or internal-result comparison allowances.
The import audit checks that each restored ID exists, is unique and is absent from
the skip manifest.

| Original section | Restored cases | Implementation and SQLite comparison |
| --- | ---: | --- |
| 1: math functions | 67 | `SqliteMath` follows `func.c`: numeric conversion, INTEGER-preserving rounding, REAL results, domain-to-NULL behavior, and two-argument log coercion. |
| 3: percentiles | 121 | `PercentileAccumulator` follows `func.c` fraction validation and tolerance, numeric input rules, partial rank selection, and continuous/discrete interpolation. Windows maintain a sorted buffer with inverse updates; FILTER, partitions, frames and EXCLUDE retain their existing semantics. |
| 6: live table/index cursors | 132 | General planner iterators restore their position after pager image changes, following `btree.c` cursor save/restore behavior. Table scans retain the rowid; index scans reuse the already owned decoded key. |
| 7: live RTREE cursors | 2 | A per-table rollback epoch invalidates an affected live cursor with SQLITE_ABORT, matching `rtree.c` rollback behavior. Ordinary commits and unrelated tables do not invalidate it. |
| 8: backup page sizes | 60 | `OnlineBackup` stages source pages and `BtreeDatabase.CopyTo` rebuilds tables/indexes into the destination geometry, preserving stored records, encoding, metadata, rowids and schema roots. See the WAL adaptation below. |
| 9: read-only BLOB rollback | 1 | Read-only handles refresh the restored row payload after data rollback. Writable handles and schema-invalidated handles still expire, following the distinction in `vdbeblob.c` and rollback handling. |
| 11: VACUUM INTO page size | 1 | `PRAGMA page_size` retains a pending request. `VACUUM INTO` creates the output at that size and repacks encoded B-trees, following the output-size handling in `vacuum.c`. |
| 12: generated-column transfer | 1 | The `insert.c/xferOptimization` compatibility checks permit raw `INSERT INTO destination SELECT * FROM source` for compatible generated-column tables. Encoded table/index records are copied without re-evaluating generated expressions. |
| 13: malformed JSONB traversal | 1 | `JsonTableModule` follows `json.c/jsonSkipLabel` for the truncated trailing object member. The label supplies the permissive traversal value; strict `json_valid(...,8)` still rejects the document. |

## Scope and contracts

Math and percentile/median are explicit additions to the original default-amalgamation
scope. The enabled native profile and SQL benchmark helpers now define
`SQLITE_ENABLE_MATH_FUNCTIONS` and `SQLITE_ENABLE_PERCENTILE` alongside FTS4/FTS5/RTREE.
The bare-default build remains unchanged. Generated function catalogs, compile options,
the feature inventory and scope-policy tests reflect the additions. Ordered-set
`WITHIN GROUP` syntax remains excluded. The 188 remaining skips are the previously
excluded journal-mode and legacy PRAGMA cases; their full names remain in
[SkippedTests.md](../../tests/PumaDB.SqliteParityTests/SkippedTests.md).

Cross-page-size backup is a deliberate WAL API adaptation. SQLite cannot change an
existing WAL destination's page size during backup; a native rollback-mode destination
adopts the source size. PumaDB retains the destination size and atomically replaces its
logical contents through WAL. Matching sizes keep the existing direct page-copy path.
`PageCount` and `RemainingPages` count source pages. The final `Step(pages)` also rebuilds
the destination, so its conversion work is not bounded by `pages`. Cancellation before
publication restores the old destination. The rebuild uses the existing bulk B-tree
builders and materializes one source tree at a time; bounded streaming conversion is
a future memory/latency target. `VACUUM INTO` honors the requested output size without
changing the source file's page size.

Generated-column transfer requires compatible column affinities, collations, constraints,
generated expressions/storage modes and destination indexes. Triggers, relevant enabled
foreign keys, WITHOUT ROWID tables and SQLite's empty-destination fallback cases keep
the ordinary INSERT validation path. Duplicate INTEGER PRIMARY KEY values preserve
ABORT/ROLLBACK semantics. Implicit rowids come from the destination; the maximum-integer
case retains random allocation. Change counters, last rowid, sequences and update hooks
use the existing connection machinery. The append path avoids redundant rowid probes
and reuses a decoded index-key buffer.

The malformed JSONB case also needs deferred value rendering: BINARY scalar `key = ?`
constraints are passed into the JSON cursor, which skips unmatched keys before rendering
their values. IN and non-BINARY comparisons remain outside this optimization. This
preserves the requested permissive traversal without relaxing strict JSON validation.

## Verification

The subsequent [median/transfer optimization](../performance/performance-median-transfer.md)
passes **3,446 engine tests** and the same **13,611 parity tests**, retaining all 188
existing exclusions. It adds 46 focused cases for direct aggregate scans, record
validation, cursor restoration, streaming transfer and bounded spill snapshots/faults.
Its validation record (`benchmarks/results/median-transfer-validation.json`)
contains the newer binary/TRX hashes. The counts below preserve this feature-addition
checkpoint.

The full Release parity suite passes **13,611 tests**, with **188 explicit skips** and
zero failures. The full engine suite passes **3,400 tests**, with no skips or failures.
This includes **67 new focused cases** in
[ParityFeatureTests.cs](../../tests/PumaDB.Tests/ParityFeatureTests.cs). The obsolete
advanced-math exclusion test was removed; the retained-feature test and native-profile
checks now require math and percentile support.

Additional cases cover numeric domains/storage classes and coercion; percentile rank
boundaries, duplicate values, filtered/excluded windows and exact REAL interpolation;
transfer compatibility, duplicate keys, rollback and extreme rowids; cross-page backup
cancellation, source mutation/restart, reader atomicity, UTF-16, indexes, WITHOUT ROWID,
stored generated columns and auto-vacuum; read-only BLOB payload refresh; and all four
JSON/JSONB traversal modules. A backup regression explicitly opens a 512-byte-page file
with default options so staging must use the actual file geometry.

The pinned macOS arm64 C compiler contracts percentile interpolation into FMADD.
`Math.FusedMultiplyAdd` preserves the same final bits; the 2,048-row sliding-window
regression and benchmark checksum verify this. Other architectures still require their
own numerical and performance qualification.

The solution now explicitly includes the parity worker project, ensuring a Release
solution build produces the Release worker with the tested engine. The complete TRX
ownership audit still verifies all original source, harness and provider checks.
[Validation.json](../../tests/PumaDB.SqliteParityTests/Validation.json) records final
counts, timestamps and binary/TRX hashes.

See the [performance report](../performance/performance-parity-features.md) for native
slowdown ratios, before/after regression controls, allocation evidence and remaining
targets. Test-run durations are not used as benchmark evidence.
