# Imported SQLite parity suite

The suite under [tests/PumaDB.SqliteParityTests](../../tests/PumaDB.SqliteParityTests/README.md)
ports every supplied named test from `tmp/PumaDB.SqliteParityTests` to PumaDB's
current public API. It is included in `PumaDB.slnx` and qualified on local macOS.
The original input directory was not modified. There is no dependency on the
alternative project's production assembly or provider.

The [M19.14 qualification record](m19-three-platform-qualification.md) tracks
the expanded original-source corpus on macOS, Windows and Ubuntu. Its totals
and host exclusions are separate from the historical import counts below.
The Tcl bridge now builds and executes on all three platforms.

The [M19.12 public fuzz and sample corpus](m19-public-fuzz-implementation.md)
adds all 46,391 driver-selected fuzzdata combinations, the complete retained
Tcl fuzz populations, original sample databases and deterministic optimizer
companions. Its source/identity ledgers document every profile boundary and
the six defects fixed by this work. Local Debug/Release and both WAL durability
modes pass; its counts are separate from the historical import totals below.

The [M19.11 complete SQL Logic Test corpus](m19-sqllogictest-implementation.md)
adds full execution of all 622 acquired original SLT files in WAL/NORMAL and
WAL/FULL. Its 5,729,093 queries and 210,786 statements include the historical
4,031 selected owners below; those populations must not be added together.

The later [M19.9 RTREE coverage record](m19-rtree-implementation.md) adds complete
owners for all 27 pinned upstream RTREE scripts, including both WAL durabilities,
unsampled randomized generators, callbacks, corruption and fault schedules.
Its accounting is separate from the historical import totals below.
The [RTREE review ledger](../../tests/PumaDB.SqliteParityTests/UpstreamM19/rtree-reviews.json)
and `tools/m19/audit_rtree.py` reject missing sources, guards and original
assertion occurrences.

The [M19.5–M19.9 verification](m19-feature-verification.md) distinguishes these
passing populations from source-scope completeness. It reopens the omitted
standalone formatting regression and two mixed FTS4 parser sources, and adds
an auxiliary-deletion fault follow-up for a defective upstream RTREE fixture.
The [corrected implementation](m19-feature-corrections.md) closes these gaps
with 2,438 new passing NUnit parameter owners and the complete deletion fault
supplement, retaining every prior fast result and the existing skip set.

## Coverage and verification

| Imported group | Discovered cases |
| --- | ---: |
| General SQLite source ports | 9,531 |
| SQL Logic Test cases | 4,031 |
| Additional FTS4 fixtures | 145 |
| Original scalar starter cases | 7 |
| macOS process/concurrency/crash schedules | 29 |
| **Source-traceable cases** | **13,743** |
| Original harness/provider checks | 53 |
| Added import completeness audits | 3 |
| **Total** | **13,799** |

The completeness audits compare discovery with the original case ledger, reject
orphan/duplicate adaptation entries, verify every exclusion owns a discovered
test, and check the imported fixture/provenance hashes. The manifest accounts
for all 125 supplied source files. Original upstream attribution and selection
records remain intact; their 3.53.4 version describes the imported inputs.

The independent oracle is the repository's pinned SQLite 3.54.0 build with FTS4,
FTS5, RTREE, math and percentile functions. Both engines execute the same admitted scenarios. The bridge
uses public `Database`/`Statement`, callback, backup and BLOB APIs; it retains
separate live readers and typed values. See the project's README for exact
commands, resource limits, execution profiles, and reviewed API adaptations.

The final Release runs passed **13,611 parity/harness/audit tests**, with **188
explicit skips** and **zero failures**, and **3,400 engine tests** with no
skips or failures. The TRX audit independently confirmed every original source,
harness, and provider test was accounted for. The
[validation record](../../tests/PumaDB.SqliteParityTests/Validation.json) includes
the SDK/platform, native binary hash, run timestamps, and TRX hashes.

## Exclusions

Every skipped name is enumerated in the
[complete skipped-test list](../../tests/PumaDB.SqliteParityTests/SkippedTests.md).
The machine-readable [skip manifest](../../tests/PumaDB.SqliteParityTests/SkippedTests.json)
controls discovery; unsupported cases remain visible as skipped tests.

| Reason | Skipped |
| --- | ---: |
| Rollback journal modes, transitions, locking and recovery schedules | 167 |
| Excluded legacy PRAGMA behavior | 21 |
| **Total** | **188** |

The 386 cases in original sections 1, 3, 6, 7, 8, 9, 11, 12 and 13 have been
restored. Math and percentile functions are now explicit additions to the original
scope. See [restored features and verification](sqlite-parity-features.md) for source
comparisons, test coverage, remaining limits and controlled performance evidence.

WAL checkpointing, WAL/FULL crash cuts, WAL backup schedules, matched-page-size
backup, ordinary transactions/savepoints, FTS4/FTS5, and RTREE tests remain active.
Native images are explicitly converted to WAL at fixture handoff before opening
with PumaDB. Two change-counter setups no longer request `journal_mode=OFF`;
their counter assertions remain. Seven source goldens were explicitly rebased
against the pinned native version/platform, retaining the old assertions for audit.
Two unaliased column-label differences and empty internal ALTER result sets are
recorded as API presentation adaptations; row data and error codes stay checked.

## Engine fixes exercised by the imported cases

The suite exposed real engine defects in addition to API differences. Fixes
follow the corresponding SQLite paths in `expr.c`, `resolve.c`, `insert.c`,
`update.c`, `trigger.c`, `fkey.c`, `build.c`, `backup.c`, `json.c`, and extension
sources. The imported cases now provide regression coverage for:

- Tuple comparison short-circuiting, correlated affinity, CASE collation,
  compound-query ordering/deduplication, LIKE ranges containing BLOBs, and
  aggregate binding in trigger WHEN subqueries.
- UPDATE FROM source-column retention and view-trigger multiplicity, UPSERT
  target aliases, REPLACE conflict precedence, lazy VALUES evaluation, trigger
  conflict inheritance, and statement/trigger change counters.
- Schema grammar, generated/strict/WITHOUT ROWID metadata, CHECK validation,
  trigger schema restrictions, DROP foreign-key effects, statistics cleanup,
  custom-collation REINDEX scope, and records shortened by ALTER ADD COLUMN.
- Read-only error precedence, schema-rollback cursor invalidation, incremental
  BLOB invalidation/locking, encoding/page-size inheritance, and backup schema
  cookies observed by other connections.
- FTS5 configuration, Porter stemming, snippets, secure-delete version metadata,
  RTREE integer bounds/declarations/check functions, and malformed JSONB guards.
- Accounting for unmanaged memory-backed storage with GC memory pressure, so
  thousands of independent fixtures stay within the worker's RSS ceiling.

Prepared insert/update fast paths remain available. The shorter-record lookup
runs only when normal WITHOUT ROWID deletion cannot find the physical record;
LIKE retains index ranges and adds the required BLOB range. Trigger bodies bind
before row mutation while preserving PumaDB's Step-time error contract.

Test durations and per-case native/managed timings are diagnostics, not benchmark
slowdown ratios. The subsequent [feature performance report](../performance/performance-parity-features.md)
uses controlled native comparisons and unchanged-workload regression checks;
benchmark instructions remain in [benchmarks/README.md](../../benchmarks/README.md).
