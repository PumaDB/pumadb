# M1–M7 optimization toward 1.2× native SQLite

Updated 2026-10-15. The target is approximately **1.2× native time for common
local macOS workloads**. It is **not yet achieved overall**. Prepared read
execution and ordinary preparation approach the measured target, as do the
round-27 original indexed-write fixtures. Owned subsystem reads and raw growing
NORMAL commits remain above it; single SQL commits and CREATE INDEX still have
edge-of-target repeats. These paths have not been granted blanket exceptions.
Latest retained evidence is the [full round-27 report](performance-round27.md),
covering 179 scenarios and 1,341 passing tests. Dense and alternating wide-record
decoding now approaches or beats native; encoding, owned reads and long UTF-8
tails remain above target. [Current status](performance-status.md) summarizes the
remaining work. Earlier sections retain their historical measurements. The looser gate in
[the first audit](performance-reanalysis.md) is historical.

## Measurement controls

Baseline: `03d168a` (`perf M1-M7 round 1`), production DLL SHA-256
`233c6ac73f10d8848c0e6019e4a31c592cadd56b40d55fe997358079bb52744e`.
The ignored local archive `artifacts/performance/target12-before` retains that
engine for comparisons with the current harness. Pinned native SQLite is 3.54.0,
source ID `2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`.
The native SQL reference library through round 3 was
`7b759cf88373113c7096d26f92695608748a781f7f24be2955169908f3a15bed`.
Round 4 expanded only the benchmark helpers (shuffled index creation, all-values-
changed updates, and an unaffected-index control); unmodified SQLite and compiler
flags are unchanged. The current helper library is
`abbcd2b863a8132c8d8c85a00712c0eb27d6667cd3e7c03fed05bf379a95d4e7`.

The complete round-3 reports use managed DLL
`5202d2dab53d3bf576f860bd5e22e124d9b3e15ea69c9c3d05b2030a2e042e27`.
They live under [benchmarks/results](../../benchmarks/results) with the
`target12-round3-*` prefix. Previous reports remain intact; abandoned experiments
such as `target12-short-varint-*` do not describe the final implementation.

Use Release .NET 10.0.12 / SDK 10.0.401, macOS arm64,
`DOTNET_TieredCompilation=0`, and serial benchmarks with builds/tests idle.
The SQL profiles use four warmups and seven alternating native/managed samples;
the raw B-tree profile uses three warmups. Reports record exact fixture, timing
boundaries, hashes, allocations and individual samples. Slowdown is **managed
median / native median**, not a speedup percentage or the sum of layer ratios.
Native batches avoid charging a P/Invoke per operation. Both engines perform
untimed result, metadata and committed-file verification.

FULL reports retain separate native-default and conservative `psow=0` controls.
A synchronization outlier is not evidence of an algorithmic speedup. Public owned
records and page leases also have different lifetime contracts from native
caller-provided buffers; reports expose this difference rather than hiding it.

## Round-3 SQL checkpoint

The baseline and round-3 SQL/DML fixtures have unchanged operation counts and
semantics. DML times exclude initial prepare, BEGIN and final COMMIT; ordinary
SQL insert times include their documented commit boundaries.

| Workload | Baseline slowdown | Round-3 slowdown | Managed median before → now |
| --- | ---: | ---: | ---: |
| Batch INSERT, NORMAL, 1,000 rows | 29.709× | 1.375× | 5.541 → 0.252 ms |
| Batch INSERT, FULL, 1,000 rows | 24.645× | 1.225× | 5.557 → 0.284 ms |
| Single INSERT commits, NORMAL, 100 rows | 1.981× | 1.373× | 1.200 → 0.782 ms |
| Single INSERT commits, FULL, 100 rows | 1.255× | 1.182× | 4.287 → 3.858 ms |
| STRICT/CHECK/generated/unique INSERT, 1,024 rows | 51.571× | 2.279× | 12.899 → 0.585 ms |
| AFTER INSERT audit trigger, 1,024 rows | 22.484× | 1.952× | 12.378 → 1.041 ms |
| Indexed UPDATE, same rowid, 1,024 rows | 38.895× | 2.170× | 10.957 → 0.607 ms |
| Indexed UPDATE, changed rowid, 1,024 rows | 37.858× | 2.313× | 13.143 → 0.782 ms |
| Immediate FK INSERT, 512 rows / 128 parents | 168.399× | 1.401× | 16.208 → 0.134 ms |
| Prepared point lookup, 10,000 operations | 4.545× | 1.099× | 7.115 → 1.818 ms |
| Prepare/finalize, 2,500 operations | 4.013× | 2.229× | 3.982 → 2.296 ms |

Sources: SQL (`benchmarks/results/target12-round3-sql.json`) and
DML (`benchmarks/results/target12-round3-m7-dml.json`), compared with
`target12-before-sql.json` and `target12-before-dml.json`.
Simple batch INSERT now allocates about **64 B/row**, versus 14.3 KiB at baseline.
Trigger INSERT allocates 165 B/row; indexed UPDATE with unchanged rowid allocates
59 B/row. Allocation is managed GC allocation, not a native malloc comparison.

## Round-4 structural fixes and broader controls

Round-4 managed DLL:
`9bcd2d8e09180c4e29237ecc5fffd1250fa78e3b4bd3dbcc285966c492c6a316`.
The ignored `artifacts/performance/round4-before-append` archive retains this engine
and its harness. These measurements precede the subsequent dense index append,
keyword hash and row-expression changes.

| Workload | Before fix | Round 4 | Managed median before → after |
| --- | ---: | ---: | ---: |
| CREATE INDEX, ordered 1,000-key input | 3.740× (round 3) | 1.237× | See individual reports |
| CREATE INDEX, shuffled 1,000-key input | New control | 1.505× | 0.154 ms after |
| Indexed UPDATE, all 16,384 values change / 8,192 seed rows | 9.881× | 2.427× | 65.070 → 15.778 ms |
| UPDATE with an unaffected secondary index, 1,024 rows | 4.506× | 1.848× | 0.734 → 0.304 ms |
| Original large same-rowid UPDATE | 2.546× | 1.687× | 15.982 → 10.696 ms |

Sources: before selective updates (`benchmarks/results/target12-round4-before-selective-dml.json`),
after selective updates and local interior deletion (`benchmarks/results/target12-round4-m7-dml.json`),
and maintenance (`benchmarks/results/target12-round4-m7-maintenance.json`).
Raw B-tree inserts are **1.180× NORMAL / 1.220× FULL** in
the round-4 B-tree report (`benchmarks/results/target12-round4-m4-btree.json`).
Prepared scalar/point/narrow-scan execution remains **1.052–1.158×** in
the execution report (`benchmarks/results/target12-round4-m6-execution.json`).

The original same-rowid fixtures assign existing values on their first pass;
they remain unchanged for historical comparability. New negative-value fixtures
force every timed assignment to change its value. The unaffected-index fixture
updates `value` while indexing `tag`. Verification checks all rows, SQL changes,
forced native index scans, foreign keys and committed-file integrity. These added
controls prevent a no-op improvement from concealing real index-mutation costs.

Source comparisons found three substantial avoidable costs:

- `build.c sqlite3RefillIndex` uses one sorter. Managed CREATE INDEX previously
  materialized full rows, encoded before comparison, and sorted unique keys twice.
  It now streams eligible table rows, selectively decodes indexed fields, sorts
  unpacked keys once (skipping already ordered input), checks adjacent uniqueness,
  then encodes once. A first-integer comparator mirrors `vdbeSorterCompareInt`.
  Leaf construction writes records directly into final pages, avoiding per-key
  cell arrays and repeated page-header reads. Expression/partial/generated and
  WITHOUT ROWID indexes retain their general path.
- `update.c indexColumnIsBeingUpdated` excludes unaffected indexes. Prepared
  updates now bind only affected ordinary indexes, and avoid physical rewrites
  when the stored row/key bytes are unchanged. Write transactions, change counts
  and BLOB expiration still occur. A cache-size-1 regression exposed a header read
  recycling a borrowed table leaf; header metadata is now fetched before borrowing.
- `sqlite3BtreeDelete` can replace an interior key with its predecessor locally.
  A fixed-size local replacement previously took the allocation-heavy structural
  path. The new path applies only to local payloads, an equal-size separator and
  a predecessor leaf that stays nonempty. Temporary diagnostic counters on the
  all-changed fixture fell from **7,974 to 75** heavy structural deletions and
  **16,245 to 447** owned node reads; neither run rebuilt the whole index. These
  are operation counts, not sampled CPU percentages. Instrumentation was removed.

Later work preserves dense left pages when appending beyond the final index key,
using SQLite's bulk `balance_nonroot` packing pattern. It retains ordinary repair
for parent overflow, overflow payloads and auto-vacuum root splits. Compared with
an archived round-4 control, allocation fell **245 → 105 B/row** for the constrained
insert and **636 → 360 B/row** for the all-changed large update. The first timing
run was noisy; repeat/control reports are retained under ignored local artifacts.
No single fast repeat establishes the final performance gate.

## Round-5 checkpoint: registers, cursors, preparation and WAL I/O

All `target12-round5-*` reports below use managed DLL SHA-256
`1d78694f3cdd318f5101922bcf7b45faa6d885db1cd8dd05ff9d4772ade08b06`.
The local `artifacts/performance/round5-checkpoint` archive retains the SQL harness
and this engine. The native helper hash and fixtures are unchanged from round 4.
**1,085 tests pass**, generated parser verification passes, and the Release build
has no warnings/errors. The overall common-workload gate remains open.

| Workload | Round-5 slowdown | Managed median |
| --- | ---: | ---: |
| Numeric record encode / decode | 0.888× / 0.992× | See M1 report |
| Text/BLOB record encode / decode | 0.593× / 0.548× | See M1 report |
| Decimal affinity, UTF-8 / UTF-16LE | 1.257× / 1.263× | See M1 report |
| Actual WAL checksums, 24 bytes through 64 KiB | 0.731–1.116× | See M1 report |
| Raw 4 KiB pread / pwrite / file length / identity | 0.989× / 1.147× / 1.070× / 1.009× | See M2 report |
| Pager cache misses | 1.106× | 2.776 ms |
| Pager 16-page NORMAL commits | 0.941× | 3.445 ms |
| Pager 300 / 3,000 growing NORMAL commits | 1.356× / 1.331× | 2.139 / 23.386 ms |
| Raw table INSERT, NORMAL / FULL | 1.105× / 1.060× | 0.429 / 0.478 ms |
| Scalar prepare, string / preencoded UTF-8 | 1.536–1.561× / 1.466–1.550× | Per 1,000 prepares |
| Table-point prepare, string / preencoded UTF-8 | 1.744–1.806× / 1.796–1.861× | Per 1,000 prepares |
| Wide 16-column prepare | 1.914–1.939× | 6.545–6.623 ms / 1,000 |
| Prepared scalar / point / narrow scans | 1.063–1.194× | See M6 report |
| Simple SQL batch INSERT, NORMAL / FULL | 1.379× / 1.264× | 0.265 / 0.279 ms |
| Simple single-row commits, NORMAL / FULL | 1.211× / 1.052× | 0.689 / 3.576 ms |
| STRICT/CHECK/generated/unique INSERT | 1.780× | 0.455 ms |
| AFTER INSERT audit trigger | 1.641× | 0.912 ms |
| Immediate FK INSERT | 1.201× | 0.120 ms |
| Indexed UPDATE, same / changed rowid, 128 seed rows | 1.771× / 2.169× | 0.504 / 0.746 ms |
| Indexed UPDATE, same / changed rowid, 8,192 seed rows | 1.404× / 1.728× | 8.856 / 14.259 ms |
| Indexed UPDATE, all values change, small / large | 1.953× / 2.020× | 0.544 / 12.881 ms |
| UPDATE with an unaffected index | 1.694× | 0.275 ms |
| CREATE INDEX, ordered / shuffled keys | 1.209× / 1.447× | 0.113 / 0.157 ms |

Reports: M1 records (`benchmarks/results/target12-round5-m1-records.json`),
M1 values (`benchmarks/results/target12-round5-m1-values.json`),
M1 checksums (`benchmarks/results/target12-round5-m1-checksums.json`),
M2 (`benchmarks/results/target12-round5-m2-vfs.json`),
M3 (`benchmarks/results/target12-round5-m3-pager.json`),
M4 (`benchmarks/results/target12-round5-m4-btree.json`),
M5 (`benchmarks/results/target12-round5-m5-prepare.json`),
M6 (`benchmarks/results/target12-round5-m6-execution.json`),
M7 DML (`benchmarks/results/target12-round5-m7-dml.json`),
M7 maintenance (`benchmarks/results/target12-round5-m7-maintenance.json`),
and SQL commit workloads (`benchmarks/results/target12-round5-sql.json`).
The table is a checkpoint, not a sum of independent layer contributions.

Source comparisons and changes retained in this round:

- `vdbe.c applyAffinity`, `OP_IdxDelete` and `OP_MakeRecord/OP_IdxInsert`:
  bind applicable column affinities once, preserve already-correct value cells,
  skip absent row constraints, pass old index keys as unpacked registers, and
  avoid revalidating internal RecordCodec output. Public insertion and resident
  on-disk record validation remain checked. Schema-expression programs load only
  referenced columns; immutable literal defaults need no expression execution.
- `btree.c sqlite3BtreeTableMoveto`, `sqlite3BtreeIndexMoveto` and
  `vdbeaux.c vdbeRecordCompareWithSkip`: consecutive-rowid seeks try the next
  proven slot, exact full-index-key searches stop on equality, and equal first
  integers are not decoded twice while comparing suffixes. Short cell headers
  use direct one-byte decoding with the same page-bound checks.
- A moving-rowid UPDATE repeatedly switches between old and new leaves of one
  table. Two bounded positions now retain both leaves, including their parent
  bounds. Only successful local edits advance the other leaf's image proof;
  structural edits, direct writes and rollback invalidate it. The isolated
  pre-change archive measured **18.376 ms / 2.219×**, versus **14.248–14.838 ms /
  1.741–1.793×** in repeat runs. One-page-cache tests cover moves, splits, rollback
  and corruption of the root while both positions exist.
- `resolve.c` and native `VList`: small parameter maps keep two entries inline;
  single-result/single-source SELECTs avoid temporary lists; empty ORDER BY lists
  and unchanged command copies are omitted. Name resolution loads qualified-name
  parts once per lookup, and sole-source scopes share immutable schema symbols.
  The lexer omits the context-keyword pass when its relevant tokens are absent.
- Native `hash.c` hashes names in one pass. The managed comparer previously mixed
  a `HashCode` item per UTF-16 character; it now uses the runtime's randomized
  bulk ordinal-ignore-case hash. **Equality remains ASCII-only**. Extra Unicode
  case collisions cannot merge distinct identifiers; native differential tests
  cover accented, Turkish, Greek, Kelvin-sign and long-s names. Trigger timing
  fell from roughly **1.9× to 1.64–1.67×**, alongside lower table-prepare costs.
- Generated Lemon numeric tables use the smallest fitting primitive spans, as
  the native generated tables do; their static footprint shrinks without changing
  any of the 412 productions. A batched parser-loop rewrite and forced Feed
  inlining showed no reliable timing gain and were reverted.
- `wal.c walWriteToLog` writes a frame header and page separately. The macOS VFS
  now combines these into `pwritev` when no crash observer is installed, saving
  one syscall per ordinary frame. Retry/partial-vector accounting preserves the
  write contract. Other VFS implementations use the default two-write adapter;
  crash observers retain the exact header and payload event boundaries. WAL
  checksum, sync, publication and error recovery ordering are unchanged.

Preparation allocation per operation fell from **1,920 → 1,400 B** for the
scalar expression and **2,168 → 1,496 B** for the point query since the earlier
main-schema checkpoint. Wide projection still allocates **13,160 B**. Diagnostic
phase runs (isolated allocating operations, not additive CPU attribution) measured
scalar tokenization around **180 ns**, tokenize/grammar/parameters around
**390–410 ns**, and semantic/program construction **274 → 170 ns** after removing
temporary collections. Grammar plus a separate semantic pass and owned tokens/AST
remain concrete targets; no SQL-text plan cache or skipped syntax check is used.

Residuals are explicit. Generic varint decode is **1.391–2.943×**, 143-column
record encoding **1.530×**, reverse UTF-16 conversion **1.408×**, public owned pager
hits **2.654×**, public owned B-tree seeks/scans **1.809× / 1.762×**, and owned integer
index-prefix seeks **2.305×**. These have different ownership or uncommon-input
costs; internal SQL read paths meet the measured target. They remain documented
exception candidates, not evidence of SQL throughput parity. The 8-byte checksum
control is **1.349×**, while actual WAL input sizes meet the target.

NORMAL raw-pager commits still have identity/transaction-entry and private-cache
costs. Native `databaseIsUnmoved` in `pager.c` guards rollback-journal opening,
not every WAL commit; this port deliberately retains its moved-file persistence
contract. Do not remove that contract to manufacture parity. FULL conservative
`psow=0` controls are **0.913–1.051×**; the native-default 3,000-commit result is
**0.499×** because the native median grew to **230 ms**, so it is retained as a
synchronization outlier, not claimed as a twofold algorithmic advantage.
Long-tail UTF-8 preparation remains **3.724–3.860×**. The below-1× 24-index prepare
control still excludes the unfinished M8 planner and is not planner parity.

## Round-6 checkpoint: bounded index repairs and prepare overhead

Reports with prefix `target12-round6-*` use managed DLL SHA-256
`da273a0726e57922451326f4c1a5278396e9938f665375545af88a51cabfa5af`.
The ignored `artifacts/performance/round6-checkpoint` archive retains both harnesses.
Native engine, helpers, compiler flags and timed fixtures are unchanged.
**1,108 tests pass** (`target12-round6-final.trx`); the Release build has no warnings
or errors. M1–M3 implementations are unchanged from round 5; their reports above
remain the applicable evidence. The common-workload target is still open.

| Workload | Round-6 slowdown | Managed median |
| --- | ---: | ---: |
| Raw table INSERT, NORMAL / FULL | 1.155× / 1.077× | 0.438 / 0.484 ms |
| Owned integer index-prefix seek | 1.916× | 0.490 ms |
| Scalar prepare, string / preencoded UTF-8 | 1.309–1.343× / 1.346–1.410× | 0.602–0.669 ms / 1,000 |
| Table-point prepare, string / preencoded UTF-8 | 1.570–1.669× / 1.703–1.859× | 0.728–0.851 ms / 1,000 |
| Wide 16-column prepare | 1.705–1.768× | 5.813–6.033 ms / 1,000 |
| Prepared scalar / point / narrow scans | 1.087–1.158× | See execution report |
| Simple SQL batch INSERT, NORMAL / FULL | 1.326× / 1.254× | 0.265 / 0.284 ms |
| Simple single-row commits, NORMAL / FULL | 1.272× / 1.134× | 0.722 / 3.675 ms |
| STRICT/CHECK/generated/unique INSERT | 1.719× | 0.446 ms |
| AFTER INSERT audit trigger | 1.671× | 0.940 ms |
| Immediate FK INSERT | 1.220× | 0.120 ms |
| Indexed UPDATE, same / changed rowid, 128 seed rows | 1.685× / 2.143× | 0.472 / 0.735 ms |
| Indexed UPDATE, same / changed rowid, 8,192 seed rows | 1.262× / 1.668× | 7.986 / 13.495 ms |
| Indexed UPDATE, all values change, small / large | 1.791× / 1.618× | 0.506 / 11.676 ms |
| UPDATE with an unaffected index | 1.621× | 0.263 ms |
| CREATE INDEX, ordered / shuffled keys | 1.273× / 1.439× | 0.120 / 0.155 ms |

Reports: B-tree (`benchmarks/results/target12-round6-m4-btree.json`),
index seeks (`benchmarks/results/target12-round6-m4-indexes.json`),
prepare (`benchmarks/results/target12-round6-m5-prepare.json`),
execution (`benchmarks/results/target12-round6-m6-execution.json`),
DML (`benchmarks/results/target12-round6-m7-dml.json`),
maintenance (`benchmarks/results/target12-round6-m7-maintenance.json`),
and SQL/commits (`benchmarks/results/target12-round6-sql.json`).
Long-tail UTF-8 preparation is **3.555–3.686×**; the 24-index prepare control still
omits the unfinished M8 planner and cannot establish planner parity.

Source comparisons and measured changes:

- Native `vdbeRecordCompareInt` reads the leading integer efficiently. The port
  now uses a bounded eight-byte big-endian load when the containing page has
  enough bytes, shifting away bytes beyond the serial width. Page-end inputs use
  exact-width reads. Equal first integers continue directly with the suffix,
  preserving collation, descending/NULL order and prefix/full-key distinctions.
  Owned index-prefix seeks fell from **0.563 to 0.490 ms** since round 5.
- Native `btreeOverwriteContent` updates positioned payload bytes. Same-size
  local table replacements now retain the proven position and patch only those
  bytes. Resizing uses bounded header/pointer/content patches; deletion scratch
  holds only initialized changed ranges instead of a whole page. Retained-page,
  savepoint, spill, freeblock-coalescing and page-size tests cover these paths.
- Diagnostic operation counts located a large contribution in rare structural
  index deletes: approximately **0.3%** of large all-changed updates entered a
  roughly **20 microsecond** fallback, contributing about **68 ns/update**.
  These are instrumented phase measurements, not native slowdown evidence.
  A bounded `balance_nonroot`-style merge now packs an empty index leaf, sibling
  and parent divider directly, including a directly adjacent predecessor case.
  It avoids owned node/cell materialization when local payloads fit. Full siblings,
  overflow, deeper repair, root collapse and auto-vacuum retain general repair.
  The all-changed workload fell from **12.412 ms** immediately before this fix to
  **10.840–11.197 ms** in repeats. Final checkpoint timing is **11.676 ms** with
  a slower native median too; the samples are retained. Allocation fell from
  round-5 **360.2 to 190.8 B/update**. Generic mutation tags let the JIT eliminate
  unrelated table/index and insert/delete branches from this shared code.
- Native `IdChar` and the completeness DFA motivated one ASCII identifier scan
  and skipping ordinary-statement self-loop transitions. `sqlite3ExprAssignVarNumber`
  motivated the parameter high-water shortcut, two-word name bitmap, and direct
  single-digit parameter parsing. Numeric aliases, anonymous slots and bitmap
  boundaries have native differential tests. Statement ownership now uses native
  VDBE-style intrusive links; finalization calls reset under its existing mutex.
  Tests exercise deferred close and finalization in different list orders.

Rejected experiments remain under ignored local artifacts. Borrowing private undo
images directly instead of copying into cache passed tests but added version and
metadata overhead: large all-changed updates rose from **10.840 to 11.583–11.942 ms**
and small moving-rowid updates from **0.756 to 0.793–0.809 ms**. Both variants were
reverted. Skipping repeated owned-node validation and unchecked generated-parser
table reads also produced no reliable benefit and were reverted. Private/cache
duplication is therefore a hypothesis to measure further, not an established
dominant cost. No durability or public ownership contract was weakened.

Remaining common targets include storage search/mutation work on small indexed
updates, bound constraint/trigger execution, shuffled index sorting, duplicate
grammar/semantic traversal during prepare, and NORMAL commit overhead. No common
workload has been waived. The following layer narratives describe the earlier
source audit; their round-3 values are historical.

## Round-7 checkpoint: bound validation and resident page references

The `target12-round7-*` reports use managed DLL SHA-256
`17226861fcd8fcdb7b15a62a600d938ddc3f4e68a8543bd858c272b4e8a1934f`.
**1,122 tests pass** (`target12-round7-final.trx`), with a clean Release rebuild.
Both benchmark binaries are archived under `artifacts/performance/round7-checkpoint`.
The native engine/helpers are unchanged. Prepare now also measures 16 and 64
named parameters; existing fixtures are unchanged. M1–M3 code is unchanged from
round 5. These results still leave the common-workload target open.

| Workload | Round-7 slowdown | Managed median |
| --- | ---: | ---: |
| Raw table INSERT, NORMAL / FULL | 1.100× / 1.135× | 0.407 / 0.460 ms |
| Owned rowid / index-prefix seek | 1.642× / 1.690× | 3.736 / 0.421 ms |
| Scalar / table-point prepare | 1.318–1.404× / 1.548–1.670× | 0.578–0.609 / 0.722–0.769 ms |
| Wide numeric / named 16-column prepare | 1.567–1.647× / 1.473–1.555× | 5.403–5.634 / 5.600–5.859 ms |
| Prepared scalar / point / narrow scans | 1.054–1.199× | See execution report |
| SQL batch INSERT, NORMAL / FULL | 1.246× / 1.248× | 0.252 / 0.299 ms |
| Single-row commits, NORMAL / FULL | 1.189× / 1.144× | 0.688 / 3.671 ms |
| STRICT/CHECK/generated/unique INSERT | 1.621× | 0.432 ms |
| AFTER INSERT audit trigger / immediate FK INSERT | 1.654× / 1.154× | 0.875 / 0.111 ms |
| Indexed UPDATE, same / changed rowid, small | 1.719× / 2.228× | 0.480 / 0.741 ms |
| Indexed UPDATE, same / changed rowid, large | 1.273× / 1.654× | 7.985 / 13.355 ms |
| Indexed UPDATE, all values change, small / large | 1.852× / 1.802× | 0.514 / 12.938 ms |
| UPDATE with an unaffected index | 1.486× | 0.246 ms |
| CREATE INDEX, ordered / shuffled | 1.183× / 1.451× | 0.107 / 0.160 ms |

Reports: B-tree (`benchmarks/results/target12-round7-m4-btree.json`),
index seeks (`benchmarks/results/target12-round7-m4-indexes.json`),
prepare (`benchmarks/results/target12-round7-m5-prepare.json`),
execution (`benchmarks/results/target12-round7-m6-execution.json`),
DML (`benchmarks/results/target12-round7-m7-dml.json`),
maintenance (`benchmarks/results/target12-round7-m7-maintenance.json`),
and SQL/commits (`benchmarks/results/target12-round7-sql.json`).
The large all-changed result is slower than the preceding retained-code trials
(10.85–10.98 ms); both native and managed checkpoint samples are preserved. A
64-named-parameter prepare measures 0.693–0.701×, but neither it nor the 24-index
control establishes parity with SQLite's full planner: M8 remains unfinished.

Source comparisons and retained changes:

- `sqlite3GenerateConstraintChecks` binds constraint actions at preparation.
  The port now binds storage-class masks, conflict actions, CHECK expressions,
  sparse defaults and generated-column order once. Runtime validation no longer
  resolves expression strings through a dictionary for each row. Comparing
  `sqlite3ComputeGeneratedColumns` and `OP_TypeCheck` also exposed a correctness
  difference: STRICT input types must be checked before generated columns and
  subsequent NOT NULL handling. Native differential tests now cover that ordering
  with IGNORE, REPLACE defaults, ANY, BLOB, generated columns and rollback, for
  both bound programs and the general path. Strict-insert time fell from round-6
  0.446 ms to 0.429–0.432 ms; this is an incremental improvement, not parity.
- Native cursors retain `MemPage` references. Eight bounded managed resident-page
  hints now avoid repeated cache lookups when alternating table/index/FK pages.
  They carry no ownership or pins and check page identity, content version and
  layout proof before use. One-page cache recycling, direct pager corruption,
  retained public leases and spilled rollback tests still pass. FK inserts fell
  from about 0.120 ms to 0.107–0.112 ms in trials, 0.111 ms at this checkpoint.
- Token dispatch now uses the ASCII half of native `aiClass`, retaining Unicode
  identifier/BOM behavior. Native tests for every ASCII token start exposed the
  vertical-tab distinction: illegal as the first whitespace byte, accepted inside
  a whitespace run or named-parameter suffix. Parameter metadata appends names
  whose uniqueness is already established; only wider named lookup builds a
  dictionary. Bitmap boundaries, leading-zero aliases, enumeration and concurrent
  published-map lookup are tested. Exact-spelling name comparison and identifier
  expression dispatch remove small additional costs. Wide numeric preparation
  fell from round-6 5.813–6.033 ms to 5.403–5.634 ms.

Two experiments were rejected. Additional cross-root cursor preservation was
redundant: existing outer mutation wrappers already preserve those positions.
A dense 224,400-byte Lemon terminal table exactly matched all 112,200 native
state/token actions, but had no reliable ordinary-prepare gain and slowed the
64-parameter control. Both were reverted; compact checked parser tables remain.
Future work remains common indexed mutation, prepare traversal/allocation,
constraint/trigger dispatch, shuffled index sorting and growing NORMAL commits.

## Round-8 checkpoint: patch specialization, page checks and trigger dispatch

The `target12-round8-*` reports use managed DLL SHA-256
`54435a0f047798fc8ebbe4e11058f422eb9c91192cec149527075a9ffc31d3b8`.
**1,134 tests pass** (`target12-round8-checkpoint.trx`), with a clean Release
rebuild and generated Lemon verification. Archived harnesses are under
`artifacts/performance/round8-checkpoint`. Native helpers and workloads are
unchanged from round 7. M1–M2 implementations remain unchanged from round 5.

| Workload | Round-8 slowdown | Managed median |
| --- | ---: | ---: |
| Raw table INSERT, NORMAL / FULL | 1.144× / 1.029× | 0.430 / 0.429 ms |
| Owned rowid / index-prefix seek | 1.671× / 1.522× | 3.716 / 0.384 ms |
| Scalar / table-point prepare | 1.266–1.338× / 1.577–1.627× | 0.599–0.614 / 0.726–0.748 ms |
| Wide numeric / named 16-column prepare | 1.570–1.668× / 1.433–1.498× | 5.498–5.651 / 5.470–5.596 ms |
| Prepared scalar / point / narrow scans | 1.011–1.186× | See execution report |
| SQL batch INSERT, NORMAL / FULL | 1.343× / 1.200× | 0.271 / 0.285 ms |
| Single-row commits, NORMAL / FULL | 1.291× / 0.970× | 0.729 / 3.753 ms |
| STRICT/CHECK/generated/unique INSERT | 1.630× | 0.408 ms |
| AFTER INSERT audit trigger / immediate FK INSERT | 1.529× / 1.137× | 0.827 / 0.111 ms |
| Indexed UPDATE, same / changed rowid, small | 1.558× / 2.013× | 0.444 / 0.709 ms |
| Indexed UPDATE, same / changed rowid, large | 1.210× / 1.574× | 7.707 / 12.730 ms |
| Indexed UPDATE, all values change, small / large | 1.702× / 1.634× | 0.471 / 11.213 ms |
| UPDATE with an unaffected index | 1.513× | 0.244 ms |
| CREATE INDEX, ordered / shuffled | 1.234× / 1.500× | 0.114 / 0.160 ms |

Reports: pager (`benchmarks/results/target12-round8-m3-pager.json`),
pager repeat (`benchmarks/results/target12-round8-m3-pager-repeat.json`),
B-tree (`benchmarks/results/target12-round8-m4-btree.json`),
index seeks (`benchmarks/results/target12-round8-m4-indexes.json`),
prepare (`benchmarks/results/target12-round8-m5-prepare.json`),
execution (`benchmarks/results/target12-round8-m6-execution.json`),
DML (`benchmarks/results/target12-round8-m7-dml.json`),
maintenance (`benchmarks/results/target12-round8-m7-maintenance.json`),
and SQL/commits (`benchmarks/results/target12-round8-sql.json`).

Source comparisons and retained changes:

- Native `btreeOverwriteContent` copies a single payload range. Constrained
  ref-struct patches now specialize one shared pager/undo/cache publication path
  for one or three ranges. Single payload writes no longer validate, pass and
  copy two empty ranges. Captured versions still use copy-on-write, pinned cache
  versions are retired, and spill/failure paths are unchanged. New tests cover
  overlapping patches, untouched bytes, nested rollback, retained pins, invalid
  ranges and both stack/pool fallback sizes. Isolated small indexed updates
  improved about 3–5%, with smaller gains in later control repeats.
- Native initialized `MemPage` access does not independently revalidate the
  same page three times. `TryGetBtreeSpan` now checks identity, version, layout,
  page-count bounds and optional index-record proof together, returning bytes
  only after all checks pass. It adds no unchecked accessor. Existing corruption,
  direct-write, recycling, public-pin and rollback regressions cover reuse.
  Indexed updates improved another roughly 4–6% in repeats; index-prefix seeks
  fell from round-7 0.421 ms to 0.384 ms at the checkpoint.
- Native `OP_Program` consults active frames and retains its subprogram pointer.
  The port now keeps an invocation stack instead of hashing trigger identities
  for every entry/exit, retains the cached program reference in the trigger
  binding, and indexes statement bodies without allocating an enumerator.
  Prepared INSERT programs also bind the relevant trigger timings, omitting
  empty BEFORE/AFTER dispatch. Per-fire authorizer, schema/limit/FK guards and
  independent recursive register frames remain. Native tests cover repeated
  nested failures, frame unwinding and reuse with recursion enabled/disabled.
  Audit-trigger time fell from about 0.875–0.880 ms to 0.823–0.827 ms.
- Unlike native token pointers, the retained managed token vector can repeatedly
  allocate/copy while growing. A bounded prefix estimate now sizes it initially,
  stopping at the first possible statement boundary and capping capacity at 256.
  The unused-tail allocation contract still passes. Numeric 16-column prepare
  allocation fell from 12,176 to 9,032 B/operation; named 16-column allocation is
  9,176 B/operation. Timing improvement is small and variable. A separate runtime
  ASCII keyword-comparison experiment showed no reliable gain and was reverted.

The refreshed instrumented update diagnostic is under ignored
`artifacts/performance/round8-dml-phases.json`. Small moving-rowid updates spend
about 131 ns in read/decode/assignment/validation, 137 ns in enlist/index deletion,
97 ns deleting the old row, 111 ns inserting the index and 101 ns inserting the
table row. Probe overhead is roughly 9–10 ns per phase; these values are not
native slowdown ratios. Index search/mutation remains the largest combined target.
Preparation still traverses both the Lemon grammar and a separate semantic
parser. Neither common workload is waived. Growing NORMAL pager commits remain
about 1.33–1.37×. FULL device timing is unstable: the first serial 3,000-commit
default-profile result was 2.590× with several large managed I/O stalls; the
repeat was 1.349× with elevated medians in both engines (326/441 ms). The matched
`psow=0` 3,000-commit controls were 1.063× and 1.046×. Both serial reports and
their samples are retained. Overlapped preliminary runs were
excluded and preserved only under ignored artifacts.

## Round-9 checkpoint: source metadata, local page edits and statement ownership

The serial `target12-round9-*` reports use managed DLL SHA-256
`7a888010d8c12926c6adcff6729e3b31980c56b7ac887fa2c263ca3df6b0a28e`.
**1,146 tests pass** (`target12-round9-checkpoint.trx`); the Release build and
generated Lemon verification pass. The exact harnesses are archived under
`artifacts/performance/round9-checkpoint`. Native helpers are unchanged. The
prepare harness adds an unaliased-expression control; existing cases are unchanged.
M1–M2 implementation and their round-5 reports remain unchanged.

| Workload | Round-9 slowdown | Managed median |
| --- | ---: | ---: |
| Raw table INSERT, NORMAL / FULL | 1.151× / 1.119× | 0.391 / 0.460 ms |
| Owned rowid / index-prefix seek | 1.739× / 1.586× | 3.652 / 0.390 ms |
| Aliased / unaliased scalar prepare | 1.193–1.235× / 1.127–1.164× | 0.519–0.553 / 0.458–0.474 ms |
| Table-point / wide numeric prepare | 1.436–1.467× / 1.443–1.498× | 0.673–0.693 / 5.017–5.103 ms |
| Named 16-column prepare | 1.333–1.395× | 5.106–5.229 ms |
| Prepared scalar / point / narrow scans | 1.026–1.188× | See execution report |
| SQL batch INSERT, NORMAL / FULL | 1.179× / 1.174× | 0.224 / 0.260 ms |
| Single-row commits, NORMAL / FULL | 1.182× / 1.120× | 0.695 / 3.817 ms |
| STRICT/CHECK/generated/unique INSERT | 1.478× | 0.381 ms |
| AFTER INSERT audit trigger / immediate FK INSERT | 1.517× / 1.010× | 0.839 / 0.098 ms |
| Indexed UPDATE, same / changed rowid, small | 1.416× / 1.895× | 0.412 / 0.654 ms |
| Indexed UPDATE, same / changed rowid, large | 1.125× / 1.426× | 7.216 / 11.611 ms |
| Indexed UPDATE, all values change, small / large | 1.588× / 1.499× | 0.439 / 9.895 ms |
| UPDATE with an unaffected index | 1.289× | 0.226 ms |
| CREATE INDEX, ordered / shuffled | 1.093× / 1.530× | 0.226 / 0.167 ms |

Reports: pager (`benchmarks/results/target12-round9-m3-pager.json`),
B-tree (`benchmarks/results/target12-round9-m4-btree.json`),
index seeks (`benchmarks/results/target12-round9-m4-indexes.json`),
prepare (`benchmarks/results/target12-round9-m5-prepare.json`),
execution (`benchmarks/results/target12-round9-m6-execution.json`),
DML (`benchmarks/results/target12-round9-m7-dml.json`),
maintenance (`benchmarks/results/target12-round9-m7-maintenance.json`),
and SQL/commits (`benchmarks/results/target12-round9-sql.json`).
The ordered CREATE INDEX sample has elevated native and managed times compared
with round 8; its lower ratio alone is not evidence of a sorting improvement.
Growing NORMAL pager commits remain 1.301×/1.318× at 300/3,000 commits; FULL
3,000-commit controls measure 1.131× default and 1.014× matched `psow=0`.

Source comparisons and retained changes:

- Native result names retain expression source spans. The port had reconstructed
  unaliased names by joining token strings, adding spaces and allocations. It
  now slices the original UTF-8 span, with a direct ASCII substring path.
  Native differential tests cover comments, whitespace, Unicode, qualified
  columns, BLOBs, statement tails and RETURNING. The default prepare fixture
  fell from 1,616 to 1,288 B/operation and 1.647 to 1.234 ms across the combined
  preparation changes; this is not an isolated source-name timing claim.
- Native token pointers avoid managed collection traversal. The semantic token
  cursor is now a ref struct over one span, passed by reference, removing a
  cursor allocation and repeated interface/span extraction. ASCII space runs
  bypass general token dispatch while preserving trivia and vertical-tab rules.
  Immutable null, decimal-digit and first-32-parameter expression leaves share
  bounded representations. Bindings and source names remain statement-owned;
  independent statements/connections and parameter 32/33 boundaries are tested.
  These changes retain the complete Lemon validation pass and semantic pass.
- Native `dropCell`/`insertCell` move pointers within the writable page. Local
  deletion and insertion now publish typed patches which shift the pointer
  suffix in each private page image, without staging and recopying the whole
  prefix. Only new cell bytes require scratch storage. Freeblock coalescing,
  erased-byte behavior, undo capture, spill, immutable public pins and failure
  handling remain. Existing tests cover 512–65,536-byte pages, randomized reuse,
  nested rollback, direct writes and one-page caches. Large same-rowid updates
  improved from 7.707 to 7.216 ms; moving-rowid updates from 12.730 to 11.611 ms
  after the combined local-edit and statement changes.
- Native statement bookkeeping tracks participating databases without a fresh
  collection on each operation. A managed scope now holds its first schema
  directly and uses lists only for additional schemas; transaction ownership
  remembers its last retained schema, and LIFO scope removal avoids a search.
  A three-schema trigger test covers success, repeated abort, explicit rollback,
  ownership release and DETACH. Numeric/null binds construct values directly
  inside the existing connection lock, preserving misuse/range precedence.

Rejected experiments remain under ignored `artifacts/performance`: compact
insertion staging, integer register comparison shortcuts, an extra right-edge
index probe, mutable table-position objects and cached table-cell metadata.
They passed focused correctness checks but did not improve repeat measurements.
Native B-tree function probes identify seek and mutation costs, but their timer
overhead and overlapping inclusive intervals prevent additive cost claims.
A runtime-default tiering diagnostic exposed insufficient warmup in short cases;
it is not substituted for the fixed `DOTNET_TieredCompilation=0` comparison.

Common indexed writes, constraint/trigger inserts, table/wide preparation and
shuffled index construction remain open. The overall 1.2× gate is **not closed**.

## Round-10 checkpoint: replacement cells and write-expression results

The serial `target12-round10-*` reports use managed DLL SHA-256
`723396650ddab141c549437fe088742cdcc25b1aa27aadf0c47f9c2892038f7b`.
**1,164 tests pass** (`target12-round10-checkpoint.trx`), with zero Release build
warnings/errors and verified generated Lemon tables. The exact SQL/B-tree
harnesses are archived under `artifacts/performance/round10-checkpoint`.
Native helpers and timed fixtures are unchanged. M1–M3 production code is
unchanged from round 9; the earlier reports for those layers still apply.

| Workload | Round-10 slowdown | Managed median |
| --- | ---: | ---: |
| Raw table INSERT, NORMAL / FULL | 1.108× / 1.046× | 0.393 / 0.427 ms |
| Owned rowid seek / owned scan / index-prefix seek | 1.645× / 1.942× / 1.543× | 3.726 / 0.411 / 0.383 ms |
| Aliased / unaliased scalar prepare | 1.173–1.237× / 1.068–1.119× | 0.535–0.591 / 0.463–0.488 ms |
| Table-point / wide numeric prepare | 1.428–1.491× / 1.490–1.532× | 0.677–0.784 / 5.161–5.317 ms |
| Named 16-column prepare | 1.436–1.462× | 5.407–5.494 ms |
| Prepared scalar / point / narrow scans | 1.000–1.180× | See execution report |
| SQL batch INSERT, NORMAL / FULL | 1.269× / 1.155× | 0.242 / 0.265 ms |
| Single-row commits, NORMAL / FULL | 1.189× / 1.144× | 0.675 / 3.686 ms |
| STRICT/CHECK/generated/unique INSERT | 1.499× | 0.376 ms |
| AFTER INSERT audit trigger / immediate FK INSERT | 1.443× / 1.080× | 0.785 / 0.105 ms |
| Indexed UPDATE, same / changed rowid, small | 1.451× / 1.882× | 0.442 / 0.633 ms |
| Indexed UPDATE, same / changed rowid, large | 1.068× / 1.415× | 6.830 / 11.649 ms |
| Indexed UPDATE, all values change, small / large | 1.542× / 1.440× | 0.427 / 9.515 ms |
| UPDATE with an unaffected index | 1.319× | 0.208 ms |
| CREATE INDEX, ordered / shuffled | 1.180× / 1.436× | 0.108 / 0.154 ms |

Reports: B-tree (`benchmarks/results/target12-round10-m4-btree.json`),
index seeks (`benchmarks/results/target12-round10-m4-indexes.json`),
prepare (`benchmarks/results/target12-round10-m5-prepare.json`),
execution (`benchmarks/results/target12-round10-m6-execution.json`),
DML (`benchmarks/results/target12-round10-m7-dml.json`),
maintenance (`benchmarks/results/target12-round10-m7-maintenance.json`),
and SQL/commits (`benchmarks/results/target12-round10-sql.json`).
The small same-rowid sample has elevated native and managed times. Earlier
isolated repeats measured approximately 0.39 ms managed. NORMAL batch INSERT
also exceeds 1.2× in this checkpoint despite round 9 meeting the target; keep
its gate open pending stable repeats. Lower owned-seek ratios partly reflect
native timing changes, not lower managed latency.

Retained changes and evidence:

- Native `dropCell`/`allocateSpace` modify freeblock links and the replacement
  cell. The managed resize path copied a complete page into scratch and then
  republished the interval between old and new cells, including unrelated
  payloads. It now computes the coalesced free list and allocation location
  before publication, then applies a compact resize patch to each private
  image. Defragmentation retains the full-page fallback. Five new tests cover
  fragmented growth/shrink, 512–65,536-byte pages, retained pins, nested rollback
  and spilled undo. Instrumented local table publication fell from about
  135–138 to 97 ns per successful resize-containing mutation; timestamp costs
  make this diagnostic, not a standalone native ratio. The complete large
  same-rowid workload improved from 7.216 to 6.830 ms, with isolated repeats at
  6.761–6.812 ms. All-values-changed large updates improved 9.895 → 9.515 ms
  across the combined round-10 changes.
- Native write instructions consume register values directly. Bound assignments
  and trigger inputs now borrow contiguous result registers. Scalar schema
  expressions return their register directly; output arrays are materialized
  only for callers requiring rows. Existing simultaneous-assignment, recursive
  trigger and reset tests cover the changed lifetimes.
- SELECT authorization now precedes table resolution as in `sqlite3Select`,
  and the compiler reuses semantic source/star resolution. Four native tests
  cover denial precedence with present and absent sources. Token spellings
  reuse two recent statement-local identifiers and bounded canonical numbered
  parameters, retaining exact spelling and leading-zero aliases. Wide numeric
  preparation allocates 7,624 B/operation versus 8,584 in round 9; default
  prepare/finalize allocates 1,232 versus 1,288 B/operation. Preparation latency
  remains above target; allocation reduction is not a claim of a timing win.
- Native metadata tests exposed a pre-existing column-name mismatch. Direct
  unaliased columns now use their schema declaration, including rowid aliases;
  explicit aliases retain their spelling. SELECT and RETURNING are covered,
  including stars, case, quoted names and Unicode. Expression source spans
  continue to preserve comments and whitespace.

Rejected experiments remain archived under ignored `artifacts/performance`:

- Balancing an index predecessor once more than two thirds of its page was
  free reduced repeated interior replacements. Across seven all-changed large
  loops, successful ordinary leaf deletions increased from 59,003 to 93,023
  out of 114,688 operations. However, allocating survivor cells was slower,
  and pooled serialized staging with refreshed validation proofs still did
  not improve total update latency reliably. All variants were removed.
- Reusing admitted parser stack slots for nonempty reductions passed parser
  tests but did not improve a longer phase comparison; wide prepare was
  4.894 versus 5.049 microseconds in that diagnostic. Capturing page counts
  once per traversal, direct cache array spans, patch descriptors passed by
  readonly reference and an extra table insertion bias also failed to produce
  a repeatable broad timing improvement. They were removed.

The remaining common-workload targets are indexed search/mutation, separate
cache/private-image publication, preparation's lexer/grammar/semantic passes,
constraint/trigger execution and shuffled index construction. Private-page
ownership changes must retain pin immutability, bounded memory, savepoint/spill
behavior and native file checks. The overall **1.2× gate remains open**; no new
common-path exceptions are claimed.

## Round-11 checkpoint: combined leaf replacements and sustained updates

Managed DLL SHA-256:
`e56f24c1c6c75b2b40a96d89de304e0b063a590721dcbf6f39084c23c25e0419`.
The ignored `artifacts/performance/round11-checkpoint` directory retains the exact
SQL, B-tree and pager harnesses. **1,186 tests pass**; the Release build has no
warnings/errors, generated-parser verification passes, and the native SQL helper
is unchanged. M1 codec and M2 I/O implementations are unchanged; their prior
reports remain applicable. The overall common-workload gate is still open.

| Original workload | Round 10 | Round 11 | Managed median, round 11 |
| --- | ---: | ---: | ---: |
| Indexed UPDATE, same rowid / 128 seed rows | 1.451× | 1.152× | 0.324 ms |
| Indexed UPDATE, changed rowid / 128 seed rows | 1.882× | 1.469× | 0.497 ms |
| Indexed UPDATE, all values change / 128 seed rows | 1.542× | 1.263× | 0.350 ms |
| Indexed UPDATE, same / changed rowid / 8,192 seed rows | 1.068× / 1.415× | 1.078× / 1.389× | 6.717 / 11.301 ms |
| Indexed UPDATE, all values change / 8,192 seed rows | 1.440× | 1.420× | 9.242 ms |
| STRICT/CHECK/generated/unique INSERT | 1.499× | 1.458× | 0.366 ms |
| AFTER INSERT audit trigger | 1.443× | 1.409× | 0.776 ms |
| Immediate FK INSERT | 1.080× | 1.065× | 0.101 ms |
| UPDATE with an unaffected index | 1.319× | 1.177× | 0.198 ms |
| Simple SQL batch INSERT, NORMAL / FULL | 1.269× / 1.155× | 1.126× / 1.170× | 0.229 / 0.267 ms |
| Simple single-row commits, NORMAL / FULL | 1.189× / 1.144× | 1.187× / 1.109× | 0.680 / 3.468 ms |
| Owned random table seek | 1.645× | 1.511× | 3.459 ms |

Sources: original DML (`benchmarks/results/target12-round11-m7-dml.json`),
SQL (`benchmarks/results/target12-round11-sql.json`), and
B-tree (`benchmarks/results/target12-round11-m4-btree.json`). Round-10 small
same-rowid native timing was elevated; the longer controls below are stronger
attribution evidence than comparing that one sub-millisecond ratio.

`SqlBench --dml-long` adds **131,072 updates per sample**, with the same 128/8,192
seed-row counts, four warmups and seven alternating native/managed pairs. Every
result is verified, including native scans of committed indexes. Longer loops
cross more integer-width boundaries and change page occupancy; they supplement
rather than replace the original fixtures. They exclude BEGIN/COMMIT like the
original DML profile and do not measure durability latency.

| Sustained update | Round-11 slowdown | Managed median |
| --- | ---: | ---: |
| Same rowid / 128 seed rows | 1.237× | 41.695 ms |
| Changed rowid / 128 seed rows | 1.318× | 54.146 ms |
| All values change / 128 seed rows | 1.236× | 41.900 ms |
| Same rowid / 8,192 seed rows | 1.261× | 58.820 ms |
| Changed rowid / 8,192 seed rows | 1.272× | 81.770 ms |
| All values change / 8,192 seed rows | 1.301× | 60.822 ms |
| Unaffected secondary index | 1.164× | 23.968 ms |

Source: sustained DML (`benchmarks/results/target12-round11-m7-dml-long.json`).
A subsequent serial round-10 control (`benchmarks/results/target12-round10-control-m7-dml-long.json`)
and round-11 repeat (`benchmarks/results/target12-round11-repeat-m7-dml-long.json`)
measured small same-rowid **51.895 → 42.068 ms (1.501× → 1.246×)**,
small moving-rowid **77.032 → 54.393 ms (1.865× → 1.316×)**, and
small all-changed **51.188 → 42.088 ms (1.482× → 1.263×)**. Larger-tree
repeat ratios were 1.262–1.313×, with only modest absolute gains.

The original same-rowid workload includes an unchanged first pass, explaining
part of its lower ratio than the sustained control. These are distinct workloads,
not interchangeable samples.

Source comparisons and retained changes:

- `btree.c dropCell`, `insertCell`, `freeSpace`, `allocateSpace` and
  `btreeOverwriteContent`: the port previously published deletion and insertion
  separately even when replacing one equal-size local cell in a root leaf.
  Prepared UPDATE can now reorder the cell pointer and overwrite the same extent
  in one patch. The root leaf proves the entire key range; changing the allocation
  size, an overflow record, an interior root or a conflicting destination takes
  the existing path. Table rowid moves and index-key changes share this operation.
  Version-bound nonleaf rejection hints avoid repeatedly reading a large tree's
  root just to decline the optimization. This is a deliberate managed
  specialization of the existing B-tree design, not a claim that SQLite combines
  these two operations in the same way.
- The first combined-index trial reduced sustained small updates from about
  50 to 43 ms. Reusing the existing rightmost-index shortcut reduced them to
  about 42 ms. Combining the table rowid move reduced the moving-rowid workload
  from about 64 to 54 ms. Large trees retain the existing mutation path.
- Native initialized `MemPage`/cursor reads do not rebuild checked cell metadata
  after every successful seek. Exact managed table lookups now consume local
  payloads directly from the version-validated span and parse overflow metadata
  only when needed. They skip the actual rowid varint width, including valid
  noncanonical encodings. Owned random seeks improved from 3.726 to 3.459 ms;
  public ownership and complete first-visit corruption checks remain intact.
- `pager.c` keeps writable page objects. The separate managed undo image now
  has eight bounded page hints, avoiding repeated map lookups when table/index
  mutations alternate. Generation changes invalidate them on copy-on-write,
  restore, truncate and buffer reuse; capture/reference checks still run.
  Isolated sustained comparisons showed only about a 1–2% gain from this change.
- `vdbeaux.c releaseMemArray` uses a tight value-cell loop. Managed reset now
  clears small register arrays directly, including their tags and GC references;
  wide arrays keep bulk clearing. Scalar output shared with its projection is
  cleared once. This gave modest update gains; all value/reset behavior remains
  checked by the compatibility suite.
- Parameter numbering now traverses completed token storage by reference and
  decodes lexer-proven two-digit numeric slots directly. Parameter aliases,
  leading zeros, limits, public syntax trees and error offsets are unchanged.

New regressions cover reordering in both directions, duplicate/size-change
fallbacks, 512/4,096/65,536-byte pages, 9 KiB local payloads, immutable pins,
nested rollback, spilled versions, direct-write invalidation, and failure during
both combined page writes. Existing tests and benchmark handoff verify native
file integrity, index contents, unique/NOCASE constraints and SQL change counts.
The fault matrix retains separate growing-cell delete/insert failures: a combined
replacement naturally performs fewer storage writes.

Rejected experiments: bounded SIMD pointer shifts (including unrolled blocks)
did not improve whole-update latency. Overlapping span copies do enter the
[.NET runtime's native helper](https://raw.githubusercontent.com/dotnet/runtime/v10.0.0/src/libraries/System.Private.CoreLib/src/System/SpanHelpers.ByteMemOps.cs),
but removing those calls was not an observed win. A broader mutation-cell parsing
rewrite also failed its archived sustained control and was removed. Both are
retained only as ignored diagnostic artifacts, not production optimizations.

Other checkpoint evidence:

- M3 (`benchmarks/results/target12-round11-m3-pager.json`): cache misses 1.099×,
  16-page NORMAL batches 0.940×, growing NORMAL 1.298–1.351×. Public pinned hot
  reads remain 2.588×. FULL controls and synchronization outliers remain visible.
- M4 indexes (`benchmarks/results/target12-round11-m4-indexes.json`): integer
  prefix seeks 1.529×; public owned scans are 1.891× in the B-tree report.
- M5 (`benchmarks/results/target12-round11-m5-prepare.json`): table-point
  prepare 1.396–1.465×, wide numeric 1.452–1.491×, named 16-column 1.413–1.426×.
  Preparation still has separate lexical, grammar and semantic passes.
- M6 (`benchmarks/results/target12-round11-m6-execution.json`): prepared scalar,
  point and narrow scans 0.919–1.048×; wide projected scan 0.599×.
- Maintenance (`benchmarks/results/target12-round11-m7-maintenance.json`):
  shuffled index creation 1.510×. The ordered-index and BLOB native samples were
  elevated, so their low ratios do not establish new implementation gains.

Next targets remain the larger-tree search/publication path, duplicated private
and cache page images, preparation passes, constraints/triggers, growing NORMAL
commits and shuffled index construction. No common-path exception is claimed.

## Round-12 checkpoint: private resident pages and snapshot counters

Managed DLL SHA-256:
`520914488eedf5b1ade1b8bbff73eafba477c57554db692d2555a9ae34ff08cf`.
All final `target12-round12-*` reports use this engine. The local
`artifacts/performance/round12-checkpoint` archive retains its SQL, B-tree and
pager harnesses. **1,203 tests pass**; Release builds and generated-parser
verification pass. Native SQLite and its helper library are unchanged.
The overall common-workload gate remains open.

| Original workload | Round 11 | Round 12 | Managed median, round 12 |
| --- | ---: | ---: | ---: |
| AFTER INSERT audit trigger | 1.409× | 1.062× | 0.583 ms |
| STRICT/CHECK/generated/unique INSERT | 1.458× | 1.382× | 0.349 ms |
| Indexed UPDATE, same / changed rowid, 128 seed rows | 1.152× / 1.469× | 1.091× / 1.267× | 0.317 / 0.443 ms |
| Indexed UPDATE, all values change, 128 seed rows | 1.263× | 1.178× | 0.320 ms |
| Indexed UPDATE, same / changed rowid, 8,192 seed rows | 1.078× / 1.389× | 0.979× / 1.273× | 6.151 / 10.224 ms |
| Indexed UPDATE, all values change, 8,192 seed rows | 1.420× | 1.351× | 8.764 ms |
| UPDATE with unaffected index | 1.177× | 1.187× | 0.194 ms |
| Immediate FK INSERT | 1.065× | 0.980× | 0.095 ms |
| Simple SQL batch INSERT, NORMAL / FULL | 1.126× / 1.170× | 1.116× / 1.115× | 0.225 / 0.253 ms |
| Single INSERT commits, NORMAL / FULL | 1.187× / 1.109× | 1.223× / 1.142× | 0.693 / 3.631 ms |

Sources: original DML (`benchmarks/results/target12-round12-m7-dml.json`)
and SQL (`benchmarks/results/target12-round12-sql.json`).
Short batch samples vary; isolated NORMAL batch ratios ranged from 1.155× to
1.366× with the same final engine. Keep those local trial reports instead of
selecting only favorable samples. The final checkpoint and unchanged-binary
controls do not show a repeatable batch regression.

| Sustained update | Round-12 slowdown / repeat | Managed median / repeat |
| --- | ---: | ---: |
| Same rowid, 128 seed rows | 1.131× / 1.116× | 38.272 / 37.688 ms |
| Changed rowid, 128 seed rows | 1.202× / 1.188× | 49.817 / 48.870 ms |
| All values change, 128 seed rows | 1.122× / 1.139× | 38.291 / 37.690 ms |
| Same rowid, 8,192 seed rows | 1.184× / 1.178× | 54.823 / 55.117 ms |
| Changed rowid, 8,192 seed rows | 1.166× / 1.151× | 74.132 / 73.816 ms |
| All values change, 8,192 seed rows | 1.220× / 1.225× | 57.470 / 57.750 ms |
| Unaffected secondary index | 1.177× / 1.147× | 24.074 / 24.360 ms |

Sources: sustained DML (`benchmarks/results/target12-round12-m7-dml-long.json`)
and serial repeat (`benchmarks/results/target12-round12-repeat-m7-dml-long.json`).
These longer profiles supplement the original gates; their additional passes
change key widths and page occupancy.

Source comparisons and retained changes:

- `btree.c sqlite3BtreeIndexMoveto/sqlite3BtreeDelete`: a guarded deletion
  position reuses the vacated leaf slot when the next complete key matches.
  The database-image proof rejects changed ancestry even if the old leaf remains
  resident. A separate diagnostic found nearly all eligible sequential probes
  hit, but large-update gains from this shortcut alone were modest. It explains
  only part of the remaining mutation cost.
- `pager.c` writable `PgHdr` images and initialized `MemPage` metadata:
  managed local edits previously patched both private undo bytes and an
  independent cache copy. Internal readers now use version-checked descriptors
  over the existing private image. This removes the duplicate patch without
  aliasing public pinned buffers. Descriptors are retired before bytes are
  released or cease being current; snapshot, spill and hard-budget semantics
  remain unchanged. Spilled versions retain their cache-update path.
- `pager.c subjRequiresPage` and savepoint bitsets avoid a general map lookup
  for every small page-tracking operation. The port needs reference counts for
  independently retained private versions; its first 16 storage-slot counts
  now live inline, with the sparse map covering larger offsets. Offsets remain
  valid after spill migration. The isolated trigger trial fell from about
  **0.809 to 0.575 ms**, and the final run measured **0.583 ms / 1.062×**.
  This gain concerns snapshot bookkeeping, not relaxed trigger semantics.
- The first private-image prototype discarded cache buffers on every write.
  Single-row commits regressed to **0.763 ms / 1.326×** and **237 B/operation**.
  Retaining stale unpinned buffers reduced allocation to **85 B/operation**,
  but latency remained about 0.746 ms because commit discarded layout validation.
  Transferring proof only from the exact current copied image removed that
  repeated page validation: isolated/repeat commits were **0.683–0.689 ms /
  1.190–1.207×**; the final checkpoint was 0.693 ms / 1.223×.
  Pinned copies remain immutable, and stale or unrelated proofs never transfer.

The archived pre-private-image DML control (`benchmarks/results/target12-private-resident-control-dml.json`)
and sustained control (`benchmarks/results/target12-private-resident-control-long-dml.json`)
use DLL `932bc59289782a143195dbffb4bdf3a56c4c384c64298be57c37bc53995cb3e2`,
which includes the deletion shortcut but precedes private resident pages and
inline snapshot counts. Large sustained moving updates fell from 80.121 to
73.816–74.132 ms; all-changed large updates from 61.453 to 57.470–57.750 ms.
The earlier round-6 raw private-borrow experiment remains rejected: it lacked
the resident metadata and publication lifecycle implemented here.

New regressions cover current/reference expiration, reused slots, nested and
out-of-order snapshot release, mixed low/high offsets, failed/successful spill,
immutable public pins with a one-page cache, stale reload failure, and exact-image
validation transfer at commit. Existing native handoff, corruption, storage-fault
and concurrency checks also pass. A lexer shortcut for recently seen identifiers
showed no repeatable preparation benefit and was removed.

Other checkpoint evidence and open work:

- M3 (`benchmarks/results/target12-round12-m3-pager.json`): growing NORMAL
  commits remain 1.306–1.349×; cache misses 1.138×, NORMAL page batches 0.949×.
  Public pinned hot reads are 2.783×; their added stale-state check and ownership
  costs remain visible. FULL default and conservative controls are retained.
- M4 (`benchmarks/results/target12-round12-m4-btree.json`) and
  indexes (`benchmarks/results/target12-round12-m4-indexes.json`): raw table
  inserts 1.094–1.157×, owned random seek/scan 1.620× / 1.784×, index-prefix
  seeks 1.587×. Internal read execution remains within target.
- M5 (`benchmarks/results/target12-round12-m5-prepare.json`): table prepare
  1.334–1.453×, wide numeric 1.438–1.542×, named 16-column 1.383–1.453×.
  Separate grammar and semantic passes remain a common-path target.
- M6 (`benchmarks/results/target12-round12-m6-execution.json`): scalar,
  point and narrow scans 0.912–1.076×; wide projection 0.614×.
- Maintenance (`benchmarks/results/target12-round12-m7-maintenance.json`):
  ordered CREATE INDEX 1.211× and shuffled CREATE INDEX 1.531×.
  Common constrained inserts, short moving/all-changed updates and shuffled
  index construction remain open; no exception is claimed for them.

## Round-13 checkpoint: cell resizing and direct register/page operations

The retained engine is
`ca43437a8cd21ccf5420774bb0ac137e8a15264830ba7787a607d0a6aedd93b1`,
archived in `artifacts/performance/round13-checkpoint`. All round-13 reports below
use that engine and the unchanged native SQL helper. **1,225 tests pass**; Release
builds, generated-parser verification and whitespace checks pass. The common
workload target remains open.

| Workload | Round-12 slowdown | Round-13 slowdown | Round-13 managed median |
| --- | ---: | ---: | ---: |
| STRICT/CHECK/generated/unique INSERT, 1,024 rows | 1.382× | 1.237× | 0.324 ms |
| Audit trigger INSERT, 1,024 rows | 1.062× | 1.050× | 0.578 ms |
| Small indexed UPDATE, same / moving rowid | 1.091× / 1.267× | 1.008× / 1.187× | 0.289 / 0.410 ms |
| Large indexed UPDATE, same / moving rowid | 0.979× / 1.273× | 0.990× / 1.229× | 6.340 / 10.145 ms |
| All-values-changed UPDATE, small / large | 1.178× / 1.351× | 1.084× / 1.376× | 0.308 / 8.924 ms |
| Immediate FK INSERT | 0.980× | 0.947× | 0.093 ms |
| Simple SQL batch INSERT, NORMAL / FULL | 1.116× / 1.115× | 1.201× / 1.154× | 0.224 / 0.267 ms |
| Single SQL commits, NORMAL / FULL | 1.223× / 1.142× | 1.227× / 1.185× | 0.691 / 3.619 ms |

Sources: DML (`benchmarks/results/target12-round13-m7-dml.json`) and
SQL (`benchmarks/results/target12-round13-sql.json`). These are unchanged
workloads; the table is a checkpoint comparison, not isolated causal attribution.
The slower all-changed large control is retained and remains an optimization target.

Sustained updates (`benchmarks/results/target12-round13-m7-dml-long.json`) and
their repeat (`benchmarks/results/target12-round13-repeat-m7-dml-long.json`)
span **1.08–1.26×**. The all-changed large case is 59.184 / 57.351 ms,
**1.258× / 1.218×**. Additional passes change key widths and occupancy; these
continue to supplement, not replace, the original two-pass large-write gate.

Source comparisons and retained changes:

- **M5, `parse.y` expression actions:** ordinary binary expressions now use a
  smaller recursive path, with list/subquery/postfix forms in a separate helper.
  Lemon validation, precedence and depth checks are unchanged. A 100,000-operation
  phase diagnostic measured wide semantic construction/binding at 1,657.5 →
  1,596.2 ns and complete preparation at 4,894.2 → 4,751.6 ns. These allocating
  phase measurements are not additive native attribution. The paired standard
  preparation reports still show a substantial gap.
- **M4, `btree.c` `freeSpace`, `allocateSpace`, `dropCell` and `insertCell`:**
  root-leaf replacements no longer require equal encoded sizes. Integer-width
  changes can coalesce/reuse freeblocks and move the pointer in one publication.
  A controlled small moving-rowid comparison was 0.445 → 0.413 ms, 1.300× →
  1.176×. Overflow, insufficient contiguous room and interior roots still use
  the checked fallback. No partial freeblock update is published on decline.
- **M6/M7, `vdbe.c` comparison and arithmetic operations:** comparison affinity
  is bound once into a compact 16-byte operation. Integer pairs bypass conversion
  as in VDBE. Simple generated/CHECK operations read the current row directly;
  complex expressions keep their private intermediate registers. Direct parameter
  assignments skip a call into the arithmetic interpreter when its operation
  list is empty. The first comparison prototype regressed empty-operation updates;
  the guard removed that regression before retention. All input/reference cleanup
  remains in place.
- **M4, `insertCell` and the `OP_NoConflict` → `OP_IdxInsert` cursor handoff:**
  contiguous table appends encode into the private writable page instead of a
  4 KB scratch buffer. A proven absent unique prefix can also supply the exact
  index slot for direct insertion, avoiding general traversal setup. Both use
  the existing pager publication, savepoint, spill and immutable-pin rules.
  The index proof retains its root/image/field/value checks. Random insertion,
  other-root writes and rollback invalidate or re-establish it normally.

An isolated insert probe attributed about 66 ns/row to generated values and
validation, 66 ns to index encoding/uniqueness, 70 ns to index insertion and
58 ns to table insertion before the direct operations. Timestamp/counter overhead
is included; nested trigger phases overlap and are not additive. The new index
shortcut handled 7,154 of 7,168 measured STRICT insertions; 14 page-boundary cases
used fallback. Probe sources/results remain under
`artifacts/performance/round13-insert-phases*`.

To resolve sub-millisecond noise, an extra harness repeats the **same 1,024-row
STRICT fixture and operation sequence** with 16 warmups and 31 measured pairs.
The control (`benchmarks/results/target12-direct-append-strict-control.json`)
and control repeat (`benchmarks/results/target12-direct-append-repeat-strict-control.json`)
contain direct table append but precede positioned index insertion, using engine
`9257e705f51342884f5858ef248cd89492342d2b8733827fd6e85fec429854e2`.
They measured 0.324 / 0.321 ms. The
retained build (`benchmarks/results/target12-round13-strict-sampling.json`) and
repeat (`benchmarks/results/target12-round13-repeat-strict-sampling.json`)
measured 0.311 / 0.311 ms, **1.216× / 1.230×**. Both absolute medians and ratios
are retained; these supplemental samples do not erase the standard report or
slower exploratory runs.

Regression coverage adds variable-width table/index moves across fragmented pages,
512–65,536-byte pages, in-memory and spilled undo, nested savepoints, immutable pins,
no-space/overflow fallback, and faults at each actual combined/fallback write.
Generated arithmetic/comparisons are checked against native over NULL, integer
boundaries, REAL, numeric/non-numeric text and BLOB values. Direct table writes
also consume locally borrowed payloads through rollback; shuffled NOCASE indexes
exercise non-tail insertion slots, splits and intervening writes.

Remaining measurements:

- M5 (`benchmarks/results/target12-round13-m5-prepare.json`): table prepare
  **1.438–1.453×**, wide numeric **1.400–1.476×**, named 16-column
  **1.384–1.421×**; long UTF-8 tails **3.453–3.651×**. Next compare the local
  tokenizer scan with `sqlite3GetToken`, then grammar/semantic traversal and
  repeated scope lookup. Do not remove validation to meet the timing target.
- M6 (`benchmarks/results/target12-round13-m6-execution.json`): prepared
  scalar/point/narrow/wide read profiles remain **0.627–1.107×**.
- M4 (`benchmarks/results/target12-round13-m4-btree.json`) and
  index seeks (`benchmarks/results/target12-round13-m4-indexes.json`): inserts
  **1.03–1.07×**, public owned seek/scan **1.62–1.77×**, integer index-prefix
  seek **1.562×**. Preserve ownership differences and these raw controls.
- M7 maintenance (`benchmarks/results/target12-round13-m7-maintenance.json`):
  ordered CREATE INDEX **1.183×**, shuffled CREATE INDEX **1.468×**. General
  index search/sorting/balancing and large all-changed writes remain common work.
- M3 (`benchmarks/results/target12-round13-m3-pager.json`) and its
  serial repeat (`benchmarks/results/target12-round13-repeat-m3-pager.json`):
  growing NORMAL commits remain about **1.31–1.34×**. Native FULL synchronization
  produced a 234 ms outlier for 3,000 commits versus 122 ms managed; this is not
  evidence of a 0.52× algorithmic result. Keep the repeat and conservative-PSOW
  controls alongside it. The native-default 3,000-commit repeat is 111.857 ms
  native / 119.263 ms managed, **1.066×**.

### Follow-up preparation experiments

A local lexer-cursor prototype, matching the scan/return organization of
`sqlite3GetToken`, passed 297 focused regressions but was **reverted**.
Wide tokenization was 1,472.8 → 1,468.4 ns; complete wide preparation was
4,765.2 → 4,745.4 ns, with no consistent paired-prepare benefit. Scalar phase
improvements did not carry through reliably. Controls, sources and binaries are
retained under `artifacts/performance/local-lexer-cursor*`. The production
scanner keeps the round-13 implementation; source-level aliasing alone was not
sufficient evidence of a meaningful bottleneck.

## Round-14 affinity, expression leaves and index sorting

Retained engine SHA-256:
`7790dc83d2ce1fa7270ac986f24638b869d14b5d7b8473231dfae4e60199589e`.
The ten `target12-round14-*` result reports use this engine; the three explicitly
named `*-control.json` reports preserve their earlier hashes. The complete
SQL/primitive harness binaries are archived under
`artifacts/performance/round14-checkpoint`. **1,241 tests pass**
(`target12-round14-retained.trx`); Release builds and generated-parser verification pass.

Compared `build.c sqlite3AffinityType`, the expression productions in `parse.y`,
`resolve.c`, and `vdbesort.c vdbeSorterCompareInt` with the corresponding managed
paths. Four changes survived testing and paired measurements:

- Classify declared types from the first bounded four-byte word. After a text
  marker, search only for a later `INT`, which has higher priority; retain the
  rolling scanner for BLOB/REAL/numeric declarations. The independent byte-boundary
  tests cover case folding, marker overlap and all byte values. No numeric parsing
  or encoding algorithm changed in this round.
- Store an internally owned unqualified name directly in its AST node, removing
  its separate one-element array and repeated interface dispatch. Public caller
  lists, deconstruction, record copies and ambiguity checks retain their behavior.
  Wide preparation allocation falls **7,552 → 7,144 B**, table preparation
  **1,432 → 1,384 B**; scalar allocation is unchanged.
- Separate ordinary expression prefixes (identifiers, parameters, small integers
  and NULL) from complex forms, matching the small leaf actions in `parse.y`.
  The depth check and complete grammar validation remain. An isolated wide
  semantic phase falls **1,591 → 1,421 ns** across the retained changes; complete
  preparation improves much less because tokenization/grammar work remains.
  Independent phase loops are not additive and do not establish an exact share
  of end-to-end time.
- For an unsorted CREATE INDEX whose first field is always integer, sort a pooled
  contiguous integer prefix alongside the owned keys, then compare complete
  suffixes only within equal-prefix runs. DESC transforms signed prefixes with
  bitwise complement. Ordered input, mixed/NULL prefixes and general record
  comparison keep their existing paths. Signed extrema, duplicate prefixes,
  NOCASE/NULL suffixes, DESC, unique failure/rollback and committed native order
  are covered. This removes repeated value-array access and general comparator
  dispatch from the common integer sorting loop.

| Workload | Earlier control | Round 14 | Managed median |
| --- | ---: | ---: | ---: |
| Long declared-type classification, 200,000 calls | 1.005× | 0.454× | 5.664 → 2.579 ms |
| `INTEGER` declaration, 200,000 calls | 1.706× | 0.700× | 0.756 → 0.310 ms |
| `TEXT` declaration, 200,000 calls | 2.585× | 0.916× | 1.375 → 0.488 ms |
| Shuffled CREATE INDEX, 1,000 rows | 1.509× | 1.222×; repeat 1.273× | 0.154 → 0.132 / 0.138 ms |
| SQL prepare/finalize, 2,500 calls | round 13: 1.273× | 1.192× | 1.220 ms |
| SQL batch INSERT, NORMAL / FULL | round 13: 1.201× / 1.154× | 1.108× / 1.006× | 0.214 / 0.238 ms |
| SQL single commits, NORMAL / FULL | round 13: 1.227× / 1.185× | 1.214× / 1.137× | 0.691 / 3.489 ms |
| STRICT generated/checked/unique INSERT, 1,024 rows | round 13: 1.237× | 1.223× | 0.316 ms |
| Original large all-changed indexed UPDATE | round 13: 1.376× | **1.372×** | 9.113 ms |
| Sustained large all-changed UPDATE, 131,072 operations | round 13: 1.218–1.258× | **1.218×** | 57.568 ms |

Sources: values (`benchmarks/results/target12-round14-m1-values.json`),
affinity control (`benchmarks/results/target12-round14-affinity-control.json`),
maintenance (`benchmarks/results/target12-round14-m7-maintenance.json`),
maintenance repeat (`benchmarks/results/target12-round14-repeat-m7-maintenance.json`),
sort control (`benchmarks/results/target12-round14-sort-control.json`),
SQL (`benchmarks/results/target12-round14-sql.json`),
original DML (`benchmarks/results/target12-round14-m7-dml.json`), and
sustained DML (`benchmarks/results/target12-round14-m7-dml-long.json`).
The sustained result does **not** replace the original two-pass large-update gap.
Unchanged storage code and ordinary SQL write variation are not attributed to the
preparation or sorting changes.

Supplemental STRICT sampling uses the unchanged fixture with 16 warmups and
31 alternating pairs. Current results are **1.227× / 1.218×**, managed
**0.311 / 0.307 ms**, versus the designated round-13 control **1.206× / 0.309 ms**.
See sampling (`benchmarks/results/target12-round14-strict-sampling.json`),
repeat (`benchmarks/results/target12-round14-repeat-strict-sampling.json`), and
control (`benchmarks/results/target12-round14-strict-round13-control.json`).
The diagnostic build initially retained a stale copied engine; those mismatched
runs were archived separately and excluded from this checkpoint. Reported hashes
were checked against the retained engine after explicitly refreshing that copy.

M5 preparation (`benchmarks/results/target12-round14-m5-prepare.json`) still
measures **1.370–1.412×** for table lookups, **1.384–1.426×** for wide numeric
parameters and **1.331–1.397×** for 16 named parameters. Long UTF-8 tails remain
**3.085–3.298×**. M6 reads (`benchmarks/results/target12-round14-m6-execution.json`)
remain **0.620–1.049×**. M1 decimal UTF-8 affinity is **1.244×**; UTF-16 numeric
conversion and reverse transcoding remain **1.320–1.377×**. M2–M4 storage code is
unchanged from round 13; its **1.31–1.34×** raw growing NORMAL commit gap remains
open. These are remaining measurements, not newly approved exceptions.

Rejected experiments are preserved under `artifacts/performance`: a concrete
struct sorting comparer regressed shuffled index creation; predecessor-neighbor
and interior-parent deletion hints did not reliably reduce complete indexed-write
time. A single-table unique-scope shortcut saved about 61 ns in the wide semantic
phase, but added scope allocation and showed slower repeated STRICT timings.
It was reverted; the cause of that write regression is not established. The
retained implementation continues checking ambiguity across all visible columns.
The overall common-workload gate remains **open**.

## Round-15 numeric, preparation and resident-page overhead

Retained engine SHA-256:
`f64ef80d7012441fc8cdd618e098ad0b1b3339514f413eda25eb87be24c7af88`.
All fourteen current `target12-round15-*` reports use this engine. Six explicitly
named control reports preserve their earlier engines. SQL, primitive, VFS, pager
and B-tree binaries are archived under `artifacts/performance/round15-checkpoint`.
**1,255 tests pass** (`target12-round15-retained.trx`), the Release build has no
warnings/errors, and generated-parser verification passes. Measurements ran
serially with tiered compilation disabled; no test/build work overlapped them.

Compared `util.c sqlite3AtoF`, `utf.c`, `os_unix.c unixLock`, `parse.y` expression
actions/`ExprList`, `resolve.c`/`auth.c`, and `pager.c sqlite3PagerWrite` with the
managed paths. Retained changes:

- M1 numeric parsing reuses each digit subtraction, handles the first digit
  before the whitespace/sign path and uses inline range tests for ASCII space.
  ARM64 inspection confirmed that the previous space predicate called a helper.
  A bounded first-18-digit loop avoids rematerializing/testing the 64-bit mantissa
  threshold on every ordinary digit. Longer integers retain the original
  truncation rules; decimal-to-binary rounding is unchanged. The benchmark now
  also includes signed, whitespace-padded, exponent, boundary and long decimals.
- M1 UTF-16→UTF-8 conversion reserves three bytes per complete input code unit
  instead of twice the input byte length plus one. This is a tighter bound than
  native `utf.c`, not a claim that SQLite already uses this allocation. Exhaustive
  code-unit batches, permissive surrogate combinations, odd tails and vector
  boundaries compare against native conversion. The mixed workload falls
  **248 → 192 B/operation**; its remaining latency gap is explicit below.
- M2 tracks the exact kind of an already-held full database lock range. An exact
  repeated generic request can return before registry/range work. Partial edits
  mark the proof mixed or invalidate it; downgrades still change the kernel lock.
  In-process peers and separate Python `fcntl` probes test these transitions.
- M5 builds projection expressions and names together in a 16-entry inline
  buffer, with cleared pooled overflow and independently owned result arrays.
  The ordinary 16-column fixture saves **800 B/prepare**. Tests retain statements
  across other preparations at 2/16/17/33/129 columns and compare native metadata
  and values. Token whitespace/digit predicates use bounded range tests.
- M5 recursive expression parsing borrows immutable 24-byte tokens, including
  prefix/infix helpers. The ARM64 `ParseCore` frame shrinks **192 → 96 bytes**
  and code shrinks from 1,376 to 1,276 bytes. Literal/parameter binding avoids the
  general resolver frame while retaining depth checks. A null authorizer guard
  skips request construction and callback exception machinery; installed
  callbacks retain their ordering and behavior. These smaller changes have
  modest timing effects, not a new parsing algorithm.
- M3/M4 resident page patches check for active snapshots before reference work;
  captured-page copies and first-write/spill staging are separate helpers.
  For a single-range patch, common pager code shrinks **1,276 → 656 bytes** and
  undo code **1,260 → 880 bytes**; these counts exclude the outlined fallbacks.
  Copy-on-write, failure retirement, public pin immutability and spill behavior
  remain. Overlapping rollback tests now also cover 160-page images. Sustained
  update improvements are about 1–2% in the paired control; short samples vary.

| Workload | Earlier control | Round 15 | Managed median |
| --- | ---: | ---: | ---: |
| Decimal UTF-8 affinity, 200,000 calls | 1.242× | 1.037×; repeat 0.986× | 2.678 → 2.358 / 2.096 ms |
| Signed decimal UTF-8, 200,000 calls | 1.277× | 1.112–1.172× | 2.762 → 2.399 / 2.535 ms |
| Whitespace-padded decimal | 1.594× | **1.233–1.320×** | 3.598 → 2.751 / 2.946 ms |
| Exponent decimal | 1.472× | 1.190–1.192× | 2.910 → 2.355 / 2.372 ms |
| UTF-16LE decimal affinity | round 14: 1.320× | 1.041–1.109× | 3.176 / 3.071 ms |
| Repeated generic held database lock, 2,000,000 calls | 8.607× | 2.237× | 15.491 → 4.011 ms |
| Wide numeric-parameter prepare, 1,000 calls | 1.308–1.359× | **1.214–1.252×** | 4.591–4.652 → 4.141–4.331 ms |
| Named 16-column prepare | 1.185–1.302× | 1.130–1.184× | 4.866–4.985 → 4.337–4.421 ms |
| SQL prepare/finalize, 2,500 calls | round 14: 1.192× | 1.149× | 1.138 ms |
| SQL batch INSERT, NORMAL / FULL | round 14: 1.108× / 1.006× | 1.129× / 1.114× | 0.221 / 0.254 ms |
| SQL single commits, NORMAL / FULL | round 14: 1.214× / 1.137× | 1.193× / 1.107× | 0.730 / 3.575 ms |
| Original large all-changed indexed UPDATE | round 14: 1.372× | **1.350×** | 8.737 ms |
| Sustained large all-changed UPDATE, 131,072 operations | patch control: 1.218× | **1.194×** | 57.152 → 56.069 ms |

Sources: values (`benchmarks/results/target12-round15-m1-values.json`),
value repeat (`benchmarks/results/target12-round15-repeat-m1-values.json`),
numeric control (`benchmarks/results/target12-round15-numeric-control.json`),
VFS (`benchmarks/results/target12-round15-m2-vfs.json`),
VFS control (`benchmarks/results/target12-round15-vfs-control.json`),
prepare (`benchmarks/results/target12-round15-m5-prepare.json`),
prepare repeat (`benchmarks/results/target12-round15-repeat-m5-prepare.json`),
projection control (`benchmarks/results/target12-round15-projection-control.json`),
token-copy control (`benchmarks/results/target12-round15-token-control.json`),
SQL (`benchmarks/results/target12-round15-sql.json`),
DML (`benchmarks/results/target12-round15-m7-dml.json`),
DML control (`benchmarks/results/target12-round15-patch-control.json`),
sustained DML (`benchmarks/results/target12-round15-m7-dml-long.json`), and
sustained control (`benchmarks/results/target12-round15-patch-control-long.json`).
Final checkpoint/control comparisons include the other retained changes; isolated
trial sources, JIT dumps and phase/control reports remain under local artifacts.

Remaining measurements and causes:

- Ordinary UTF-8/UTF-16 integer affinity is **0.699–0.988×**. Reverse UTF-16
  conversion remains **1.327–1.338×** despite the allocation reduction. The padded
  decimal above also remains variable; neither residual is hidden by the faster
  plain-decimal workload. Explicit UTF-16 storage conversion and unusual codec
  shapes remain candidates for narrower exceptions, not blanket M1 exemptions.
- M2 pread/pwrite/length/identity and first database lock cycles are
  **0.980–1.088×**. Already-held lock calls are only about **1.8–2.0 ns/call**
  managed but retain **2.01–2.24×** ratios. Generic owner churn remains **57×**
  under its arbitrary-range contract; the database-specific operation is
  **2.29×**, about 20 ns/cycle. These microbenchmarks do not substitute for SQL
  transaction measurements or justify dropping synchronization.
- M3 pager (`benchmarks/results/target12-round15-m3-pager.json`): 300/3,000
  growing NORMAL commits remain **1.331× / 1.328×**. This raw public copy/write
  workload retains its separate owned cache image and immediate public
  `BeginWrite` identity check; SQL's internal staged writer has a different
  contract. Hot public lease reads are **2.632×**, cache misses **1.100×** and
  16-page NORMAL batches **0.952×**. FULL sync results remain I/O-sensitive:
  native-default 3,000 commits are **135.179 / 118.846 ms**, **0.879×**, while
  the conservative PSOW control is **111.778 / 129.605 ms**, **1.159×**.
- M4 table (`benchmarks/results/target12-round15-m4-btree.json`) insertion is
  **1.05× NORMAL / 1.02× FULL**; public owned seek/scan remain **1.65–1.68×**.
  Index-prefix seeks (`benchmarks/results/target12-round15-m4-indexes.json`)
  remain **1.543×**. Cursor ownership, general search and balancing remain targets.
- M5 table-point preparation remains **1.298–1.398×**, with **1.313–1.352×** in
  the repeat. Long unused UTF-8 tails remain **3.10–3.45×** because the byte API
  decodes/retains the entire SQL input. Fixing that requires an explicit SQL-text
  lifetime design, not silently truncating `Statement.Sql`. Ordinary table
  preparation still performs separate lexical, grammar and binding traversals.
- M6 reads (`benchmarks/results/target12-round15-m6-execution.json`) are
  **0.626–1.032×**. M7 constraints/triggers/FK inserts are
  **1.197× / 1.041× / 0.915×**; original small/large moving-rowid updates both
  measure **1.213×**. All sustained update fixtures are **1.060–1.194×**.
  The original two-pass large all-changed **1.350×** gap remains a common-workload
  target. Earlier counters attribute much of its distinctive work to repeated
  interior-key replacement; early balancing prototypes have not yet produced a
  reliable end-to-end win.
- Maintenance (`benchmarks/results/target12-round15-m7-maintenance.json`) and
  repeat (`benchmarks/results/target12-round15-repeat-m7-maintenance.json`):
  shuffled CREATE INDEX is **1.203× / 1.143×**. Ordered creation is
  **1.917× / 1.108×**. The first run's native samples change from about 0.20 to
  0.10 ms while managed samples change from about 0.22 to 0.11 ms at different
  points; the repeat has both engines around 0.20–0.23 ms. Preserve both runs.
  Their timing variation does not establish an algorithmic regression or gain.

Rejected trials remain archived under `artifacts/performance`: a 24-byte Lemon
semantic stack constructing SELECT AST nodes during reductions passed 302 tests
but made scalar/table/wide preparation slower; separate common name/binary binding
saved less than 1% in the phase comparison; expanding inline undo counts to 128
did not help prepared updates, which already avoid statement snapshots; and a
leading-UTF-16-unit check slowed the mixed transcoding fixture. All were reverted.
**The overall common-workload gate remains open.** No common-path exception is
claimed for table preparation, growing NORMAL pager commits or the original large
all-changed update.

## Round-16 parser passes and cache reference writes

Retained engine SHA-256:
`18a246264e81ddeb94741801c135199f899e4b03b9b331be4bf5ad7384964c34`.
Eleven current `target12-round16-*` reports use this engine; the five explicitly
named control/trial reports retain their earlier engines. Binaries are archived
under `artifacts/performance/round16-checkpoint`. **1,269 tests pass**
(`target12-round16-retained.trx`); generated-parser verification and diff checks
pass. Measurements ran serially, with tiering disabled and no overlapping builds
or tests. M1/M2 production code is unchanged from round 15; their previous results
remain the baseline, not new measurements with the round-16 engine.

Source comparisons and retained changes:

- M5 execution feeds the generated grammar while validating/numbering tokens,
  removing a second token traversal. A grammar error is retained while the
  remaining token/parameter checks run, preserving the original error priority.
  The public lossless parser remains a separate oracle. As in `tool/lempar.c`
  `yy_reduce`, only empty reductions need a stack-growth check; nonempty
  reductions cannot exceed the previous stack height. Seven additional cases
  exercise later parameter/lexical errors, configured variable limits, and
  recovery after pooled-stack growth.
- M3 cache lookup now follows `pcache1.c`'s power-of-two bucket mask and intrusive
  collision chain, initially 256 buckets. Integer LRU links retain the exact
  eviction order while removing several GC reference-write barriers per hit.
  A reusable slot table separates LRU membership from the lifetime of retained
  public leases. Two new tests cover long collision chains across hash growth,
  slot reuse, held old versions, failure during recycling and failed reload.
- `PagePager.CopyPageRange` copies directly into caller-owned storage. It checks
  page/range/snapshot state and exposes no borrow that can outlive a cache access.
  It avoids the allocating public lease when the caller only needs a copy.
  Five new cases cover boundaries, interruption/disposal, one-page caches,
  retained copies/pins, private writes, spill and rollback. Original lease
  fixtures remain unchanged; two additional fixtures measure the copy API.

| Workload | Earlier control | Round 16 / repeat | Managed median |
| --- | ---: | ---: | ---: |
| Hot caller-buffer reads, 200,000 calls | dictionary 1.863×; reference LRU 1.507× | **0.960× / 1.080×** | 1.588 / 1.261 → 0.805 / 0.904 ms |
| Original hot pinned reads, 200,000 calls | round 15 2.632×; reference LRU 2.289× | **1.983× / 2.038×** | 2.259 / 2.180 → 1.847 / 1.953 ms |
| Caller-buffer cache misses | dictionary 1.073× | 1.054× / 1.057× | 2.597 / 2.623 ms |
| Wide numeric-parameter prepare, 1,000 calls | 1.237–1.277× | **1.140–1.208×** | 4.207–4.290 → 3.898–4.077 ms |
| Named 16-column prepare | 1.180–1.215× | 1.096–1.144× | 4.468–5.218 → 4.098–4.258 ms |
| Table-point prepare | 1.338–1.394× | **1.305–1.363×** | 0.605–0.638 → 0.607–0.639 ms |
| Original large all-changed indexed UPDATE | round 15 1.350× | **1.299×** | 8.737 → 8.466 ms |
| Sustained large all-changed UPDATE, 131,072 operations | round 15 1.194× | 1.175× | 56.069 → 55.042 ms |
| SQL single commits, NORMAL / FULL | round 15 1.193× / 1.107× | 1.213× / 1.154× | 0.700 / 3.751 ms |

Sources: pager (`benchmarks/results/target12-round16-m3-pager.json`),
pager repeat (`benchmarks/results/target12-round16-repeat-m3-pager.json`),
dictionary control (`benchmarks/results/target12-round16-cache-dictionary-control.json`),
reference-LRU control (`benchmarks/results/target12-round16-cache-reference-lru-control.json`),
prepare (`benchmarks/results/target12-round16-m5-prepare.json`),
prepare repeat (`benchmarks/results/target12-round16-repeat-m5-prepare.json`),
parser control (`benchmarks/results/target12-round16-parser-control.json`),
DML (`benchmarks/results/target12-round16-m7-dml.json`),
sustained DML (`benchmarks/results/target12-round16-m7-dml-long.json`), and
SQL (`benchmarks/results/target12-round16-sql.json`).
The parser change improves wider preparations; table-point preparation has no
established latency improvement. Cache-only gains do not establish the cause of
every small change in complete SQL workloads.

Remaining measurements:

- Raw 300/3,000 growing NORMAL commits are **1.347–1.348× / 1.313–1.338×**.
  They still perform the public writer identity check and maintain independent
  private/cache page ownership. NORMAL 16-page batches are **0.931–0.938×**.
  FULL 3,000-commit results are native/managed **129.025 / 123.285 ms (0.956×)**
  and **97.604 / 120.278 ms (1.232×)**; conservative PSOW controls are
  **1.031× / 1.065×**. Preserve the earlier
  hash trial (`benchmarks/results/target12-round16-hash-trial-pager.json`)
  **99.923 / 422.769 ms (4.231×)** and
  inline trial (`benchmarks/results/target12-round16-inline-trial-pager.json`)
  **333.445 / 125.510 ms (0.376×)** as well. Both engines have variable sync
  timings; these outliers do not demonstrate cache-related I/O speedups.
- M4 owned table seek/scan (`benchmarks/results/target12-round16-m4-btree.json`)
  remain **1.483× / 1.773×**; ordinary insertion is **1.093× NORMAL / 1.015× FULL**.
  Owned index-prefix lookup (`benchmarks/results/target12-round16-m4-indexes.json`)
  is **1.620×**. Returned byte-array ownership and general search remain targets.
- M5 table preparation remains open. Long unused tails are **1.669–1.707×** for
  string input and **3.235–3.362×** for UTF-8 input; the latter retains the full
  decoded SQL string. M6 reads (`benchmarks/results/target12-round16-m6-execution.json`)
  are **0.602–1.071×**. M7 STRICT/trigger/FK inserts are
  **1.213× / 1.017× / 0.942×**, moving-rowid updates **1.169–1.192×**, and sustained
  updates **1.040–1.175×**. The original large all-changed case remains open.
  Ordered/shuffled CREATE INDEX (`benchmarks/results/target12-round16-m7-maintenance.json`)
  measure **1.139× / 1.206×**.

Rejected experiments and future targets:

- Generic parser-mode specialization and local-state-span variations did not
  reliably improve preparation and were reverted. Cached array segments/direct
  array spans did not improve complete reads or updates; the existing `Memory`
  representation remains. A fixed two-byte SIMD cell-pointer shift again failed
  to improve complete updates and was reverted.
- Native-style successor replacement for interior index deletes rarely applied:
  the exact-size trial found 36 candidate successors, all of different sizes.
  Allowing smaller separator replacement reduced predecessor operations, but
  did not improve complete update latency. All variants were reverted; future
  balancing work needs more than fewer predecessor visits. Trial sources,
  controls and counters remain under `artifacts/performance`.
- Managed sampling traces overwhelmingly stop in GC polling, memmove, clear and
  monitor helpers. They are biased toward runtime safepoints and are not precise
  CPU-share measurements. Phase timing and native/managed operation counters are
  needed before attributing the remaining large-update gap to an individual
  helper. The profiles do not establish that reducing reference copies alone
  will fix it.

**The common-workload gate remains open.** Copy-API results do not erase the
original lease results, and the sustained update does not replace the original
all-changed fixture. No new common-path exception is claimed.

## Round-17 sibling balancing, predecessor reuse and alias boundaries

Retained engine SHA-256:
`aebf57417a1ae516f3218fa909f4824ee5416c8bbe3707a82cf53273fa988ccf`.
Thirteen current reports, including repeated preparation and original DML runs,
use this engine. Earlier trials/controls have their own hashes. All five benchmark
binaries are archived under `artifacts/performance/round17-checkpoint`.
**1,286 tests pass** (`target12-round17-retained.trx`), Release builds without
warnings, and generated-parser/diff checks pass. All timings ran serially without
overlapping builds or tests, with tiering disabled and normal macOS file access.

The M4/M7 change follows `btree.c`'s `balance_nonroot` and `balance`: when removing
an interior index key would leave its predecessor leaf more than two-thirds free,
the local path redistributes three neighboring leaves and their remaining divider.
It stages all input/output images before mutation, packs left then redistributes
right-to-left, and frees unneeded siblings. This remains bounded to eight page
images plus cell descriptors. Overflow, auto-vacuum and parent split/collapse
cases retain the general path. A remembered deletion position may also test the
immediately preceding slot, but only with the same image/layout/version guards
and complete key comparison as the original successor test.

**Retain these changes together.** Balancing alone was slower: 8.734 ms / 1.377×
against 8.482 ms / 1.320×. Predecessor reuse alone was also slower: 8.700 ms /
1.361× against 8.599 ms / 1.336×. Together they measured 8.161 ms / 1.277×,
then 8.114 ms / 1.267×, and 8.029–8.131 ms / 1.253–1.267× in the final checkpoint.
The interaction reduces repeated interior-delete work after redistribution;
neither component independently establishes a speedup. Instrumented warm runs
counted 1,839 interior-deletion entries, 20 balances and 8,849 redistributed cells
per 16,384-update round. Inclusive balance timing was 156–188 µs; instrumentation
is diagnostic and is not a native ratio. Original, sustained and component-control
workloads remain separate.

M5 now recognizes optional-alias boundaries by the grammar's token codes instead
of a string hash set. `JOIN_KW` keeps its previous supported spelling subset;
quoted identifiers and original source names remain intact. Common SELECT and
qualified-name punctuation also use token kinds. Paired table preparations moved
from 0.619–0.639 ms to 0.604–0.625 ms per 1,000 calls in the trial/repeat, but the
final table gate remains above target. The new tests compare native aliases,
column names, unused tails and results, including quoted keywords and Unicode.
Storage tests cover descending keys, duplicate prefixes with different suffixes,
one-page caches, direct writes, immutable pins and spilled rollback.

| Workload | Native median | Managed median | Slowdown |
| --- | ---: | ---: | ---: |
| Original large all-changed UPDATE / repeat | 6.409 / 6.417 ms | 8.029 / 8.131 ms | **1.253× / 1.267×** |
| Sustained large all-changed UPDATE | 46.718 ms | 54.628 ms | **1.169×** |
| Original moving-rowid UPDATE / repeat | 8.155 / 8.104 ms | 9.746 / 9.918 ms | 1.195× / 1.224× |
| STRICT / trigger / FK insert | 0.259 / 0.551 / 0.099 ms | 0.295 / 0.550 / 0.090 ms | 1.137× / 1.000× / 0.905× |
| Growing NORMAL commits, 300 / 3,000 | 1.568 / 17.438 ms | 2.108 / 23.145 ms | **1.344× / 1.327×** |
| Caller-buffer hot reads, 200,000 | 0.836 ms | 0.861 ms | 1.030× |
| Original owned table seek / scan | 2.239 / 0.227 ms | 3.303 / 0.422 ms | **1.475× / 1.861×** |
| Original owned index-prefix seek | 0.263 ms | 0.424 ms | **1.613×** |
| SQL single NORMAL / FULL commits | 0.551 / 3.100 ms | 0.672 / 3.381 ms | 1.220× / 1.091× |
| Ordered / shuffled CREATE INDEX | 0.090 / 0.101 ms | 0.107 / 0.122 ms | 1.195× / 1.214× |

Sources: DML (`benchmarks/results/target12-round17-m7-dml.json`),
DML repeat (`benchmarks/results/target12-round17-repeat-m7-dml.json`),
sustained DML (`benchmarks/results/target12-round17-m7-dml-long.json`),
pager (`benchmarks/results/target12-round17-m3-pager.json`),
B-tree (`benchmarks/results/target12-round17-m4-btree.json`),
index (`benchmarks/results/target12-round17-m4-indexes.json`),
SQL (`benchmarks/results/target12-round17-sql.json`), and
maintenance (`benchmarks/results/target12-round17-m7-maintenance.json`).
The prepare (`benchmarks/results/target12-round17-m5-prepare.json`) and
repeat (`benchmarks/results/target12-round17-repeat-m5-prepare.json`) show table
preparation **1.297–1.365×** (0.594–0.623 ms), wide numeric preparation
**1.153–1.206×** (3.907–4.027 ms), and named-16 preparation **1.092–1.138×**.
M6 reads (`benchmarks/results/target12-round17-m6-execution.json`) are
**0.646–1.086×**, excluding the separately measured sparse-parameter lookup.
M1 values (`benchmarks/results/target12-round17-m1-values.json`) retain reverse
UTF-16 conversion at **1.342×**; decimal whitespace is 1.025× in this run, with
earlier slower runs preserved. M2 (`benchmarks/results/target12-round17-m2-vfs.json`)
ordinary I/O/lock operations are 1.015–1.096×. Held-lock and owner-churn nanosecond
microbenchmarks still exceed target. Raw FULL commits retain 1.228× default-device
results and 1.021–1.080× conservative-PSOW controls; earlier sync outliers remain.

Root-cause checks and rejected trials:

- An unrestricted pager phase diagnostic (`benchmarks/results/target12-round17-pager-phases.json`)
  measures 7.397–7.798 µs per growing NORMAL commit. Its two file-identity calls
  take 1.945–1.948 µs combined; one gathered write takes 2.631–2.761 µs. The VFS
  timings are nested within phase timings and **must not be added** to them.
  `pager.c` checks `databaseIsUnmoved` at rollback-journal opening and close, not
  every WAL commit. The port deliberately checks at writer entry and persistence
  boundaries, so these probes explain much of this contract difference. They
  remain enabled: caching pathname identity can miss an external rename or
  ancestor-directory replacement. The separate restricted-sandbox diagnostic
  takes about 10 µs, largely from slower identity probes; it is not an engine
  regression or a comparable benchmark baseline.
- A native `getattrlist` device/inode probe was slower than `stat` on the same
  path (roughly 452–468 ns versus 428–468 ns). No native implementation changed.
  Replacing small register `CopyTo` operations with loops and mutating resident
  reference versions in place also lacked a repeatable complete-workload gain;
  both were reverted. Sources, logs, controls and identity/phase harnesses remain
  under `artifacts/performance`.
- Next targets are the remaining lexer/grammar/binding work, validated general
  cursor search and owned-read costs, and the original large all-changed update.
  The 20 balance operations are too small a share to explain the entire residual.
  The overall gate remains **open**; no common-workload exception is claimed.

## Round-18 ordinary sparse index leaves

Retained engine SHA-256:
`d03185addcb3645ea01f1226870796015e33df45961f72b44c32fb7f733240e1`.
Eleven current M4–M7 reports and two explicitly named round-17 controls are
published. Five benchmark binaries are archived in
`artifacts/performance/round18-checkpoint`. **1,292 tests pass**
(`target12-round18-retained.trx`); Release, generated-parser and diff checks pass.
M1–M3 code is unchanged from round 17, so those measurements remain the baseline.

`sqlite3BtreeDelete` checks the two-thirds-free threshold after ordinary leaf
deletions as well as after moving an interior predecessor. The C# local path
previously only redistributed the latter. It now retains a deletion cursor's
proven immediate parent/child slot, under the existing whole-image and resident
version guards, and can redistribute a sparse leaf before deleting its cell.
The same bounded three-sibling routine either omits the target leaf cell or the
target interior divider. Its staged output, general fallback and rollback
boundaries remain intact. Four new text-index cases cover collated duplicate
prefixes with distinct rowids, ascending/descending ordering, disjoint deletion
ranges, one-page caches, retained pins and spilled rollback. SQLite verifies the
committed index ordering and database integrity. Two additional comparator tests
cover every signed-integer suffix width and missing-metadata error behavior.

Separate instrumentation on the pinned native source explains the change.
For 16,384 updates of the same 8,192-row negative-key fixture, SQLite performs
**343 interior index deletions** and **79 index balances during deletion**
(434 total index balances including insertion). C# interior-deletion entries
fall from **1,839 to 871**, with **71 ordinary-leaf and 5 interior balances**.
The native counts repeat identically across three fresh fixtures; managed counts
repeat across eight rollback/replay rounds. These are operation counts, not
timing or slowdown evidence. Different insertion/balancing policies still create
different page layouts, so fewer interior calls alone do not prove a speedup.
Instrumented copies and raw output are in `artifacts/performance/native-index-counts`
and `leaf-underfill-counts.txt`; production has no diagnostic counters.

The uninstrumented trial measured the original large all-changed UPDATE at
**7.865 ms / 1.205×**, against **7.993 ms / 1.238×** in its immediate round-17
control. Its sustained variant measured **51.626 ms / 1.112×**. Checkpoint results
are deliberately reported with the slower run and both repeats:

| Original large all-changed UPDATE | Native median | Managed median | Slowdown |
| --- | ---: | ---: | ---: |
| First checkpoint run | 6.684 ms | 8.827 ms | **1.321×** |
| First repeat | 6.438 ms | 8.008 ms | **1.244×** |
| Immediate prior-engine control | 6.429 ms | 8.243 ms | **1.282×** |
| Second repeat | 6.491 ms | 7.753 ms | **1.194×** |

The first checkpoint run also slows small/unaffected updates whose algorithms
did not change; its cause is unproven. It remains published rather than being
discarded. Sustained large all-changed runs are **53.281 / 52.052 ms** at
**1.134× / 1.121×**, against **55.029 ms / 1.142×** for the prior-engine control.
Absolute time improves more than that last ratio suggests because native time
also varies. Sustained large same-rowid updates improve from **52.778 ms** to
**51.123 / 49.666 ms**. The original fixture approaches target in two trials,
but the 1.244× repeat and slower first run prevent claiming a stable closed gate.

Sources: original DML (`benchmarks/results/target12-round18-m7-dml.json`),
first repeat (`benchmarks/results/target12-round18-repeat-m7-dml.json`),
second repeat (`benchmarks/results/target12-round18-repeat2-m7-dml.json`),
prior-engine control (`benchmarks/results/target12-round18-repeat-control-m7-dml.json`),
sustained (`benchmarks/results/target12-round18-m7-dml-long.json`),
sustained repeat (`benchmarks/results/target12-round18-repeat-m7-dml-long.json`),
and sustained control (`benchmarks/results/target12-round18-control-m7-dml-long.json`).

Other checkpoint measurements:

- B-tree (`benchmarks/results/target12-round18-m4-btree.json`) insertion is
  **1.057× NORMAL / 0.926× FULL**. Original owned seek/scan remain **1.524× / 1.768×**;
  owned index seeks (`benchmarks/results/target12-round18-m4-indexes.json`) are
  **1.588×**. The common SQL read paths remain faster than these ownership-heavy
  subsystem APIs, but their original results are still tracked.
- Table preparation (`benchmarks/results/target12-round18-m5-prepare.json`)
  remains **1.307–1.347×**, wide numeric preparation **1.134–1.163×**.
  M6 reads (`benchmarks/results/target12-round18-m6-execution.json`) are
  **0.600–1.107×**. SQL (`benchmarks/results/target12-round18-sql.json`) batches
  are **1.127× NORMAL / 1.157× FULL**, single commits **1.193× / 1.182×**.
  Ordered/shuffled CREATE INDEX (`benchmarks/results/target12-round18-m7-maintenance.json`)
  are **1.247× / 1.227×**; round-17 timings remain available for comparison.
- Exact two-integer suffix comparison, integer specialization of the index-tail
  shortcut, `Ascii.EqualsIgnoreCase` keyword matching, a separate semantic-name
  helper and explicit parser failure returns all passed their focused tests but
  did not reliably improve complete workloads. They were reverted. Their source
  copies, controls and reports remain in `artifacts/performance`.
- A fresh unchanged-engine phase diagnostic measures table tokenization at
  **154.7 ns**, tokenization/grammar/parameters at **379.5 ns**, semantic/program
  construction at **165.3 ns**, and prepare/dispose at **590.9 ns**. These isolated
  allocating phases are not additive or native ratios. The separate name helper
  leaves wide semantic time unchanged (**891.8 → 892.2 ns**), explaining its
  rejection despite small fluctuations in complete benchmarks.

Next targets remain token/grammar storage and traversal, native-style free-space
metadata and general index balancing, and the documented I/O identity-contract
cost. None of these measurements closes the overall common-workload gate or
introduces a common-path exception.

## Round-19 token ownership and UTF-8 length proof

Retained engine SHA-256:
`8a215740575a37a8b0dabafad99015e6fe3fe06269793e2a1086398808b772a6`.
Six current M5–M7/SQL reports, two earlier-engine controls and five archived
benchmark binaries identify this checkpoint. **1,298 tests pass**
(`target12-round19-retained.trx`); Release, parser generation and diff checks pass.
M1–M4 production algorithms are unchanged from round 18.

SQLite's tokens refer to retained SQL text. The port still owns token strings,
but now one private growable vector serves tokenization, parameter assignment
and semantic parsing. It removes the separate read-only list wrapper and the
list's version write on each append. Public views remain read-only; neither spare
capacity nor mutable spans escape. Preparation allocates **24 fewer bytes** per
statement. Four new cases cover empty/single/growing vectors, enumeration limits,
mutation rejection, unused tails and independence from later parses.

UTF-8 preparation no longer counts the decoded string again when
`inputByteCount <= SqlLengthLimit / 3`: even one U+FFFD replacement per input byte
cannot exceed that bound. The whole input byte limit remains checked first, and
inputs near a lowered limit retain the exact normalized-prefix count. Two new
cases exercise malformed sequences, replacement expansion, NUL tails and limits
on both sides of the bound. The statement still owns its complete normalized
SQL string, including an unused tail.

The current preparation report (`benchmarks/results/target12-round19-m5-prepare.json`)
and repeat (`benchmarks/results/target12-round19-repeat-m5-prepare.json`) measure:

| Workload | Round-18 managed median | Round-19 managed median | Round-19 slowdown |
| --- | ---: | ---: | ---: |
| Table-point prepare, 1,000 calls | 0.604–0.631 ms | **0.579–0.604 ms** | **1.256–1.295×** |
| Wide numeric prepare, 1,000 calls | 3.969–4.038 ms | **3.832–3.934 ms** | **1.073–1.155×** |
| UTF-8 input with long unused tail, 250 calls | vector-only control 0.469–0.474 ms | **0.364–0.366 ms** | **2.498–2.572×** |

Immediate token-storage control (`benchmarks/results/target12-round19-owned-token-vector-control-prepare.json`)
and UTF-8 control (`benchmarks/results/target12-round19-utf8-prepare-bound-control-prepare.json`)
retain their original engines and all samples. The length proof mainly benefits
long UTF-8 input; it does not establish a separate short-query speedup. The original
table-prepare gate is closer but remains open. Retaining the full decoded SQL
string still dominates the less-common long-tail case.

## Round-20 direct lexer-to-grammar feed

Retained engine SHA-256:
`2101056e09cb486b72732a261ac4b2ff650cb308d77b4997bb72f9aae71c6f52`.
Thirteen current serial reports cover M1–M7, SQL, sustained updates and repeats;
five archived benchmark binaries use this engine. **1,308 tests pass**
(`target12-round20-retained.trx`); Release, parser generation and diff checks pass.

SQLite's `tokenize.c:sqlite3RunParser` feeds `sqlite3Parser` as each token is
recognized. The managed execution path previously finished tokenizing before
walking the vector for parameter numbering and grammar validation. It now performs
those operations directly from a statically dispatched lexer observer. Public
lossless parsing retains its independent tree-building grammar engine. The owned
token vector remains available to the semantic parser; no buffer escapes mutably.

Context-sensitive WINDOW/OVER/FILTER tokens defer grammar input from the first
such token until the existing contextual classification finishes. Lexical and
parameter validation still finish before a remembered grammar failure is thrown,
preserving error priority. The state parser returns failure status instead of
throwing inside every token observation; the earlier isolated status experiment
was inconclusive, whereas this combined streamed-feed change has measured gains.
Ten new cases compare full/execution tokens, parameter metadata, tails and errors,
including contextual identifiers, sparse parameters, invalid later tokens and
pooled-stack growth/failure recovery.

The immediate streamed trial (`benchmarks/results/target12-round20-token-grammar-stream-prepare.json`)
and round-19 control (`benchmarks/results/target12-round20-token-grammar-stream-control-prepare.json`)
measure table preparation at **0.535–0.553 ms** versus **0.584–0.603 ms** per
1,000 calls. Wide preparation falls from **3.842–3.983 ms** to
**3.475–3.595 ms**. All samples, including a noisy first scalar trial, are retained.
The current preparation checkpoint (`benchmarks/results/target12-round20-m5-prepare.json`)
and repeat (`benchmarks/results/target12-round20-repeat-m5-prepare.json`) give:

| Workload | Managed median | Slowdown vs native |
| --- | ---: | ---: |
| Table-point prepare, 1,000 calls | **0.529–0.552 ms** | **1.122–1.189×** |
| Wide numeric prepare, 1,000 calls | **3.524–3.609 ms** | **1.023–1.045×** |
| Named-16 prepare, 1,000 calls | **3.613–3.685 ms** | **0.950–0.987×** |
| UTF-8 input with long unused tail, 250 calls | **0.351–0.363 ms** | **2.465–2.574×** |

The common preparation cases now approach the requested target. The long-tail
case still pays for owning and decoding the complete SQL text; it remains an
explicit less-common residual rather than evidence that short preparation is slow.

The remaining reports preserve the broader gates:

| Layer / workload | Current slowdown |
| --- | ---: |
| M1 ordinary numeric conversion | **0.695–1.092×** |
| M1 padded decimal / UTF-16-to-UTF-8 conversion | **1.120× / 1.343×** |
| M2 real reads/writes/length/lock transitions | **1.007–1.106×** |
| M2 already-held database lock / owner churn | **1.990× / 2.293×** |
| M3 checked caller-buffer reads | **1.052–1.097×** |
| M3 public hot page lease | **1.884×** |
| M3 300 / 3,000 growing NORMAL commits | **1.365× / 1.320×** |
| M3 batched NORMAL / FULL | **0.955× / 0.994×** |
| M4 owned random seek / scan / index-prefix seek | **1.564× / 1.827× / 1.600×** |
| M6 ordinary prepared execution | **0.630–1.148×** |
| M7 STRICT / trigger / FK inserts | **1.176–1.211× / 1.017–1.031× / 0.909–0.924×** |
| M7 original large moving-rowid / all-changed updates | **1.209–1.222× / 1.205–1.235×** |
| M7 sustained updates | **1.046–1.164×** |
| M7 CREATE INDEX ordered / shuffled | **1.142× / 1.146×** |
| SQL batch NORMAL / FULL | **1.058× / 1.073×** |
| SQL single commits NORMAL / FULL | **1.211× / 1.170×** |

For original large all-changed updates, managed medians are **7.790 ms** and
**9.441 ms**, against native **6.465 ms** and **7.642 ms**. The slower repeat is
retained, as is its unaffected-index result of **1.265×** (first run **1.173×**).
Sustained all-changed updates measure **51.557 / 46.501 ms = 1.109×**;
the longer fixture supplements the original one, without replacing its gate.
The FULL 3,000-commit native-default report has a large native timing excursion
(**308.877 ms** versus managed **119.224 ms**, ratio **0.386×**). This is not
claimed as an engine speedup; the conservative-PSOW control is **1.011×** and the
300-commit native-default case is **1.227×**. The preserved
repeat (`benchmarks/results/target12-round20-repeat-m3-pager.json`) measures
**1.203× / 1.206×** for 300 / 3,000 FULL commits, with native **101.157 ms** and
managed **121.966 ms** in the longer case. Conservative-PSOW repeats are
**1.083× / 1.048×**. Growing NORMAL repeats remain **1.377× / 1.319×**.
The overall common-workload gate remains open: low-level owned reads and growing
NORMAL commits still exceed target, and common write repeats are close to its edge.

## Round-21 valid UTF-16 prefixes with SQLite-compatible fallback

Retained engine SHA-256:
`2429e33a8746450066b2378c7bb52ac093ef495dbddf5adef602ae28221b0b31`.
**1,310 tests pass** (`target12-round21-retained.trx`); Release and diff checks pass.
Five archived benchmark binaries share this engine. Six serial reports retain
current/repeated values, a round-20 engine control with the expanded fixture,
SQL, execution and DML checks.

Comparison with `utf.c:sqlite3VdbeMemTranslate` confirms an important boundary:
SQLite combines any surrogate with the following unit, including invalid pairs.
The standard .NET converter cannot replace that behavior wholesale. Native-endian
UTF-16 now uses `Utf8.FromUtf16` with replacement disabled to convert the valid
prefix. On the first malformed unit, the original permissive decoder resumes at
exactly the unconsumed code unit. Odd final bytes remain ignored; opposite-endian
input retains the existing bounded conversion. Output ownership and maximum
capacity are unchanged. Encoding validation is inlined, preserving all checks.

The ARM64 inspection identified two validation calls and scalar mask/branch work
inside every ASCII block. Inlining alone gave only a small mixed-text reduction
(**6.314 → 6.154 ms**), and an alternative vector-mask trial was slower
(**6.454 ms**); the latter was reverted. Using the runtime's valid-prefix converter
produces the substantial gain. Two native differential cases cover every prefix
length 0–65, valid multibyte/supplementary characters, nine malformed endings,
both byte orders and odd final bytes, in addition to the existing all-code-unit
and malformed-input corpus.

The current values report (`benchmarks/results/target12-round21-m1-values.json`),
repeat (`benchmarks/results/target12-round21-repeat-m1-values.json`) and
previous-engine control (`benchmarks/results/target12-round21-control-m1-values.json`)
use 200,000 conversions per repetition:

| Input | Previous managed median | Current managed median | Current slowdown |
| --- | ---: | ---: | ---: |
| Mixed UTF-16LE | 6.328 ms | **4.378–4.430 ms** | **0.928–0.940×** |
| ASCII UTF-16LE | 4.977 ms | **3.081–3.215 ms** | **0.603–0.634×** |
| Dense Unicode UTF-16LE | 6.528 ms | **4.089–4.150 ms** | **1.128–1.136×** |
| Four-character UTF-16LE | 2.193 ms | **2.162–2.205 ms** | **1.902–1.912×** |
| Mixed UTF-16BE | 7.270 ms | **7.125–7.151 ms** | **1.495–1.505×** |
| UTF-8 → UTF-16LE | 5.169 ms | **4.887–4.944 ms** | **1.013–1.051×** |

The expanded controls disclose the remaining short-allocation and opposite-endian
costs instead of hiding them inside one mixed-text fixture. The short case costs
about **10.8–11.0 ns** managed versus **5.7–5.8 ns** native per conversion.
Those are narrower residual scenarios; the ordinary reverse-conversion gap is
resolved in the current fixture without changing malformed-data semantics.

Prepared execution (`benchmarks/results/target12-round21-m6-execution.json`)
measures **0.607–1.026×** for ordinary cases.
SQL (`benchmarks/results/target12-round21-sql.json`) batches measure
**1.108× NORMAL / 1.140× FULL**, and single commits **1.215× / 1.200×**.
DML (`benchmarks/results/target12-round21-m7-dml.json`) has STRICT **1.189×**,
triggers **1.065×**, FK inserts **0.934×**, large moving-rowid updates **1.205×**
and large all-changed updates **1.225×** (**7.897 / 6.445 ms**).
These checks do not establish a separate SQL speedup from the conversion change.
M2–M5 algorithms otherwise retain round-20 behavior; the overall gate stays open
for the previously listed owned-read, NORMAL-commit and edge-of-target DML cases.

## Round-22 resident-page proof reuse and index-hint lifetime

Retained engine SHA-256:
`b3608719ac10ce62460789f10c55ff89be7c4bfe40a95e4415f0b37c2d6f7a4a`.
**1,313 tests pass** (`target12-round22-retained.trx`); Release, generated-parser
and diff checks pass. Five archived benchmark binaries share this engine.
Thirteen serial checkpoint/repeat/control reports cover M4–M7 and SQL; seven
supporting reports retain the immediate component comparisons.

Two source-level differences were measured and reduced:

- `PageReference` borrowers first checked `IsCurrent`, then called `Span`, which
  checked the same identity again. The ARM64 cursor disassembly confirms both
  checks execute and the second uses a separate call. `TryGetSpan` now returns
  the bytes under one complete resident-image proof. Header and cursor readers
  use it; missing references still reload and validate through the existing path.
  No unchecked accessor or persistent public borrow was introduced. The first
  paired scan improves **0.410 ms → 0.390–0.393 ms** per 30,000 rows; seek improves
  **3.399 ms → 3.270–3.327 ms**. This is a modest reduction, not parity.
- `btree.c:sqlite3BtreeIndexMoveto` only attempts its final-page shortcut while
  the cursor remains on that page. Managed prefix searches retained a final-leaf
  hint indefinitely after moving to another leaf, adding a pointless comparison
  on later random searches. Such a search now retires its same-index hint. The
  index trial measures **0.362–0.367 ms** versus the immediate control's
  **0.377 ms** per 3,000 seeks. Native timing also varied: trial ratios are
  **1.428–1.503×**, while that control is **1.459×**. Both absolute times and
  ratios are retained; no large DML gain is attributed to this component alone.

Three added cases exercise failed borrows after expiration/replacement/recycling,
owned-copy independence, and repeated final-leaf departures followed by collated
prefix searches, appends and rollback in both sort directions with a one-page
cache. The broader suite retains interrupts, direct-page corruption, snapshots,
overflow, pins and spilled rollback coverage.

Cursor transition inlining and a split local/overflow decoder both regressed
owned scans in paired controls and were reverted. The latter passed 274 focused
tests but measured **0.409–0.427 ms** versus **0.389 ms**. Their sources, binaries
and reports remain under `artifacts/performance` (`cursor-transition-*` and
`cursor-local-read-*`); they are absent from the retained engine.

The retained DML checkpoint (`benchmarks/results/target12-round22-m7-dml.json`)
and repeat (`benchmarks/results/target12-round22-repeat-m7-dml.json`) now put the
original large all-changed fixture at **7.648–7.748 ms** versus native
**6.446–6.486 ms**, or **1.187–1.195×**. Large moving-rowid updates are
**1.175–1.191×**, STRICT inserts **1.142–1.178×**, triggers **1.003–1.030×**,
and FK inserts **0.910–0.975×**. Sustained updates measure **1.034–1.141×**;
the large all-changed longer fixture is **51.661 / 46.822 ms = 1.103×**.
These fixtures approach the requested target; the earlier slower reports remain.

| Other retained workload | Slowdown |
| --- | ---: |
| Table preparation | **1.045–1.215×** |
| Wide / named-16 preparation | **0.996–1.052× / 0.955–0.991×** |
| Ordinary prepared execution | **0.558–1.014×** |
| B-tree inserts NORMAL / FULL | **0.987–1.051× / 0.929–0.956×** |
| Owned random seek / scan | **1.471–1.540× / 1.767–1.845×** |
| Owned index-prefix seek | **1.442×** |
| SQL batches NORMAL / FULL | **1.051× / 1.110×** |
| SQL single commits NORMAL / FULL | **1.228× / 1.172×** |

CREATE INDEX remains variable. The first ordered/shuffled checkpoint is
**1.230× / 1.325×**; the first repeat (`benchmarks/results/target12-round22-repeat-m7-maintenance.json`)
is **1.192× / 1.170×**, and the second repeat (`benchmarks/results/target12-round22-repeat2-m7-maintenance.json`)
**1.106× / 1.220×**. Its ordered native/managed medians both rise from about
**0.090 / 0.107 ms** to **0.201 / 0.223 ms** in the last run. The
previous-engine control (`benchmarks/results/target12-round22-control-m7-maintenance.json`)
is **1.169× / 1.174×**. These results do not demonstrate a stable algorithmic
regression or a separate CREATE INDEX improvement from this round.

M1–M3 retain the round-21/20 evidence. The overall gate stays open: original owned
reads and raw growing NORMAL commits still exceed 1.2×, and CREATE INDEX/single
SQL commit repeats straddle the target. Full-array ownership, public lease
atomics, repeated ancestor-bound work on random seeks, and the public pager's
additional identity-check boundary remain distinct future targets. They must
not be hidden by replacing the original fixtures with internal borrowed APIs.

## Round-23 conversion result construction

Retained engine SHA-256:
`21395bec915cc8d0f8e5adeb46953a2709df2756395339140866033fd339d13d`.
**1,313 tests pass** with `DOTNET_TieredCompilation=0`
(`target12-round23-retained.trx`); Release and diff checks pass. Five archived
benchmark binaries share this engine. Six serial reports retain values, repeat,
previous-engine control, SQL, DML and the original owned B-tree fixture.

The ARM64 value-fixture disassembly showed a separate `SqlValue.Reencode` call
constructing and returning the complete 32-byte value, although this caller only
uses the converted bytes. Explicit inlining lets the JIT avoid unnecessary
intermediate result fields. Conversion, metadata propagation, validation and
owned-buffer semantics are unchanged; the round-21 valid-prefix converter remains.

Current (`benchmarks/results/target12-round23-m1-values.json`),
repeat (`benchmarks/results/target12-round23-repeat-m1-values.json`) and
control (`benchmarks/results/target12-round23-control-m1-values.json`),
200,000 conversions per repetition:

| Input | Prior-engine managed median | Current managed median | Current slowdown |
| --- | ---: | ---: | ---: |
| Mixed UTF-16LE | 4.393 ms | **4.312–4.513 ms** | **0.914–0.928×** |
| ASCII UTF-16LE | 3.087 ms | **2.916–2.933 ms** | **0.571–0.578×** |
| Dense Unicode UTF-16LE | 4.120 ms | **3.867–3.880 ms** | **1.045–1.052×** |
| Four-character UTF-16LE | 2.193 ms | **1.932–1.934 ms** | **1.595–1.644×** |
| Mixed UTF-16BE | 7.103 ms | **7.078–7.115 ms** | **1.502–1.523×** |
| UTF-8 → UTF-16LE | 4.892 ms | **4.807–4.891 ms** | **0.961–1.029×** |

ASCII, dense and short conversions show the clearest absolute reductions. Mixed
text overlaps the control's absolute time in the repeat; opposite-endian conversion
does not show a separate gain. Short conversions still cost about **9.7 ns/op**,
versus native **5.9–6.1 ns/op**, and remain an explicit narrow residual.

The SQL check measures prepared lookup **0.918×**, batches **0.985× NORMAL /
1.096× FULL**, and single commits **1.170× / 1.133×**. DML has STRICT **1.181×**,
large moving-rowid **1.178×**, and original large all-changed **1.208×**
(**7.808 / 6.463 ms**). The owned B-tree check remains above target at **1.425×**
for seeks and **1.668×** for scans. These are regression checks; the conversion
attribute does not establish an improvement in storage or integer SQL throughput.
The round-22 maintenance repeats and round-20 raw NORMAL gaps remain applicable.

## Round-24 parent bounds and bounded resident-page hints

Retained engine SHA-256:
`96834a6c2bc5cc222cce1355919aecaa6b6c299cb5d8304900a337c1db8fbd7b`.
**1,317 tests pass** (`target12-round24-retained.trx`); Release and diff checks pass.
Five archived benchmark binaries share this engine. Nineteen serial reports
refresh every M1–M7 suite, including all codec/record/comparison/checksum controls,
SQL, sustained updates and read/DML repeats. Ten supporting reports retain the
parent-bound and hint-capacity component comparisons.

Unlike native `sqlite3BtreeTableMoveto`, the managed seek also retains ancestor
key bounds so it can safely reuse a leaf for another rowid. It previously decoded
the two parent separators again after binary search. Interior comparisons now
retain those bounds as they narrow the interval; an exact interior hit reads its
predecessor explicitly. Bounds still inherit from earlier ancestors, and leaf
positions keep their root/image guards. The isolated random-seek trial falls from
**3.341 ms** to **3.182–3.224 ms** per 30,000 calls. Large update component results
are mixed; no separate DML gain is claimed for bound reuse.

Native cursors retain initialized `MemPage` references. The managed eight-entry
hint table avoided repeated lookup for tiny working sets, but ordinary multi-page
random reads displaced those hints even while their pages remained resident and
validated. Increasing the fixed table to **64 entries** reduces the repeated
lookup/proof path. The immediate 8-hint control is **3.161 ms**; 64-hint trials are
**2.856–2.868 ms**, or **1.228–1.256×** native. The table costs **1,344 additional
bytes** of inline reference metadata per B-tree instance (56 × 24-byte entries).
It remains bounded independently of database size; hits still validate page
identity, content version, database bounds and layout/record proofs.

Retired public cache entries now clear their memory view after the final pin,
before returning the buffer. This prevents retained hints from keeping returned
arrays alive. Active pins retain their original immutable bytes. UndoStore already
clears retired resident views. Four new cases cover zero/final-pin retirement,
exactly-once budget release, deep signed-rowid trees with gaps, random seeks,
neighbor inserts and rollback with one- and 128-page caches.

| Current workload | Managed median | Slowdown |
| --- | ---: | ---: |
| Owned random seek, 30,000 calls | **2.881–2.923 ms** | **1.200–1.274×** |
| Owned cursor scan, 30,000 rows | **0.385–0.395 ms** | **1.686–1.771×** |
| Owned index-prefix seek, 3,000 calls | **0.363 ms** | **1.412×** |
| Table prepare, 1,000 calls | **0.543–0.554 ms** | **1.172–1.217×** |
| Wide / named-16 prepare | **3.448–3.568 / 3.670–3.715 ms** | **1.020–1.059× / 0.969–0.992×** |
| Large all-changed updates, original | **7.642–8.024 ms** | **1.177–1.231×** |
| Large moving-rowid updates, original | **9.422–9.430 ms** | **1.149–1.162×** |
| Large all-changed updates, sustained | **50.213 ms** | **1.072×** |

Ordinary prepared execution (`benchmarks/results/target12-round24-m6-execution.json`)
is **0.587–1.003×**. STRICT inserts are **1.134–1.145×**, triggers
**1.002–1.080×**, and FK inserts **0.898–0.941×**. All sustained updates range
**1.007–1.158×**. The original unaffected-index fixture varies **1.156–1.240×**;
both it and the slower all-changed checkpoint remain in the report set.
CREATE INDEX ordered/shuffled is **1.186× / 1.253×**. SQL batches are
**1.094× NORMAL / 1.047× FULL**, and single commits **1.210× / 1.195×**.

The broader refresh explicitly retains residuals:

- Ordinary owned numeric/text/BLOB records are **0.514–0.890×**; 143-column owned
  encoding is **1.501×**, wide decoding **0.903×**. Public generic long/mixed
  varint decode is **1.395–1.642×**, packed-header decode **2.815×**, and exact-page-
  edge decode **2.087×**. The ordinary record/B-tree implementations specialize
  common small fields, so these helper ratios are not their total cost; they
  remain targets, not silently discarded fixtures. Mixed storage-class comparison
  is **1.263×**. Real WAL block checksums (24 bytes through full pages) are
  **0.734–1.108×**; standalone eight-byte checksums are **1.315–1.347×**.
- Numeric affinity is **0.737–1.119×** for the ordinary cases. Native-endian mixed,
  ASCII and dense UTF-16 conversion is **0.932× / 0.577× / 1.068×**. Short and
  opposite-endian conversion remain **1.662× / 1.501×**.
- Real VFS I/O, length and lock transitions are **1.002–1.102×**. Held database
  locks remain **2.007×** and database owner churn **2.360×**; generic byte-range
  owner churn is **56.272×** and is not used by the specialized database lock path.
- Checked caller-buffer pager reads are **0.967–1.056×**; the original hot public
  lease is **1.880×**. Batched NORMAL/FULL is **0.938× / 0.985×**. Growing NORMAL
  commits remain **1.337× / 1.309×** for 300 / 3,000 commits, with the previously
  measured extra public identity-check boundary preserved.
- The native-default 3,000-commit FULL run now has a managed excursion:
  **175.669 / 94.848 ms = 1.852×**. Its conservative-PSOW control is
  **120.182 / 116.045 ms = 1.036×**; 300 native-default FULL commits are **1.233×**.
  The repeat (`benchmarks/results/target12-round24-repeat-m3-pager.json`) has
  native-default FULL at **1.176× / 1.301×** (300 / 3,000 commits), with the long
  managed median back to **120.359 ms** versus native **92.486 ms**. Conservative
  FULL repeats are **1.083× / 1.024×**; growing NORMAL repeats **1.337× / 1.336×**.
  Preserve both sides' excursions and the durability controls.

The common SQL shapes approach the requested target, but the complete M1–M7
performance gate remains open for these lower-level residuals. Further targets
include generic bounded varint decoding, owned-record allocation/cursor cost,
index-search setup and small traversal guards, and public pager identity work.
Any change must preserve bounded reads, independent owned results, pin lifetimes,
rollback and moved-file error behavior.

Two further generic-varint experiments were rejected after this checkpoint:

- The pinned `util.c:sqlite3GetVarint` XOR continuation-bit cancellation replaced
  per-byte masks without removing any bounds checks. It passed 329 focused tests,
  but long decode was essentially unchanged (**3.137 / 3.125 ms** trial/control)
  and packed-header decode worsened (**1.956 / 1.892 ms**). Mixed decode improved
  in that pair, while exact-span decode regressed; DML showed no reliable gain.
- Inlining `ReadShort` preserved all malformed-span checks. Long decode again
  stayed flat (**3.122 / 3.127 ms**), mixed decode worsened (**2.987 / 2.719 ms**),
  and packed headers worsened (**1.956 / 1.889 ms**). The modest exact-span gain
  did not justify those regressions. Both experiments are reverted.

The paired representative reports are published as
`target12-round24-rejected-native-xor-varint-*` and
`target12-round24-rejected-short-varint-inline-*`; full source/binary/record/DML
controls remain under `artifacts/performance`. The native arithmetic spelling
alone was not the dominant measured cause. Future generic-codec work should
profile generated loop layout and bounded short-path dispatch; this result does
not justify removing input validation or declaring the residual resolved.

## Round-25 fixed-width page fields

Retained engine SHA-256:
`a2f0d5700231b5b092f16dcad0166e4cbf1a7d1e8b3729214cbb2623c1569516`.
**1,317 tests pass** (`target12-round25-retained.trx`); Release and diff checks pass.
Five archived benchmark binaries share this engine. Ten serial reports cover
M4–M7, SQL and read/DML repeats; seven supporting reports preserve the immediate
trial and previous-engine controls. M1–M3 retain the full round-24 refresh.

The B-tree U16/U32 and Put16/Put32 helpers now slice exactly two/four bytes before
calling `BinaryPrimitives`. The earlier open-ended slice checked the offset and
then checked the remaining width separately. ARM64 inspection confirms the new
read uses one complete-range comparison before the load. The full field remains
bounds checked; no unchecked memory access or allocation was added. This matches
the known field widths in native `get2byte`/`get4byte` without adopting their raw
pointer contract.

The immediate trials show modest gains in some scans/writes, with mixed absolute
read results. Owned scan medians are **0.384–0.386 ms**, versus that control's
**0.414 ms**, but earlier round-24 scans already reached **0.385 ms**. Indexed
lookup is essentially flat (**0.361 / 0.359 ms** trial/control). STRICT insert
is **0.286 / 0.300 ms**; large all-changed updates are **7.666 / 8.178 ms**, while
the latter control's native median is also slower. These are not evidence of a
large standalone engine speedup. The retained change removes the verified
redundant range check with simpler, fully bounded field access.

| Current workload | Slowdown |
| --- | ---: |
| Table-point preparation | **1.160–1.186×** |
| Ordinary prepared execution | **0.596–1.018×** |
| STRICT insertion | **1.126×** in both original DML runs |
| Original large moving-rowid updates | **1.120–1.142×** |
| Original large all-changed updates | **1.155–1.197×** |
| Sustained large all-changed updates | **1.073×** |
| SQL batches NORMAL / FULL | **1.083× / 1.071×** |
| SQL single commits NORMAL / FULL | **1.204× / 1.173×** |
| Owned random seek / scan | **1.289–1.297× / 1.729–1.752×** |
| Owned index-prefix seek | **1.415×** |

The original all-changed update medians are **7.521 / 6.509 ms** managed/native;
the repeat is **8.235 / 6.880 ms**. Both are retained. CREATE INDEX ordered/shuffled
is **1.145× / 1.059×**, but the shuffled engines both slowed to
**0.239 / 0.226 ms** compared with the earlier **0.151 / 0.121 ms**. The ratio
alone does not establish a new sorting improvement. The BLOB fixture has another
native timing excursion (**0.360 ms** versus managed **0.047 ms**, **0.132×**);
round 24 measured **0.091 / 0.053 ms**. Keep the native samples rather than claiming
a sudden BLOB algorithmic gain.

The complete gate remains open for the explicit generic-codec, owned-read and
raw pager residuals. Ordinary preparation, reads and the original indexed-update
fixtures now approach the requested target; their controls remain distinct from
those unresolved lower-level costs.

## Round-26 bounded varint prefixes and record serialization

Retained engine SHA-256:
`8f4afefb9e6f376ab3155f9c76726f7040b040f5b00a8e0832d42fdfaea1f669`.
**1,327 tests pass** with the benchmark's untiered JIT configuration
(`target12-round26-retained.trx`). Release has no warnings/errors; generated parser
verification and diff checks pass. Five archived harnesses share this exact engine.
The 24 current reports include 19 explicit M1–M7/SQL/repeat runs and five companion
reports automatically emitted by the original primitive suite. Fifteen component
and control reports, plus twenty rejected-trial/control reports, preserve the
investigation. Benchmarks ran serially with builds and tests idle.

Source comparisons and retained changes:

- `util.c:sqlite3GetVarint` and the native one-byte macros handle ordinary short
  values immediately. The bounded managed `Read` now handles a one-byte value
  before choosing the nine-byte or short-span path. Empty, truncated, noncanonical
  and ninth-byte cases retain their checks. The paired trials reduced packed-header
  decode **1.899–1.956 → 1.644–1.714 ms**, and exact-boundary decode
  **3.387–3.388 → 2.802–2.921 ms**, per two million operations. Long decode was
  essentially unchanged and mixed-width results overlapped; this is not a claim
  that all generic codecs now meet the target.
- ARM64 inspection of `RecordCodec.EncodeCore` showed calls to the checked numeric
  getters after type selection. Inlining `SqlValue.Integer`/`Real` preserves misuse
  errors while allowing direct field access in the caller. The isolated dense-wide
  encode control improved **79.889 → 69.754 ms**; small numeric encode improved
  **3.389 → 3.077 ms**.
- `vdbe.c:OP_MakeRecord` selects integer serial type and payload size together and
  writes the selected format directly. The port now does the same, with a retained
  field reference during sizing and complete destination-field range checks.
  Fixed-width output removed repeated width dispatch through `BinaryCodec.WriteSigned`:
  the isolated dense control improved **68.740 → 48.293 ms**. Combined type/size
  selection then improved **49.379 → 43.120 ms** in its immediate comparison.
  These successive controls are distinct binaries, not additive speedup percentages.
- The original wide fixture is 143 fields: 140 NULLs plus text, BLOB and integer.
  Earlier prose calling it 150 fields was inaccurate; the fixture itself is unchanged.
  Grouping NULLs in sizing and output removes repeated per-column work while retaining
  every zero serial byte. Small records use a specialization that eliminates the
  grouping branches. Encoding conversion is outlined from the hot sizing loop.
  Ten new format tests cover isolated/long/boundary NULL runs, reversed storage order,
  one/two-byte headers, exact body bytes and reused-buffer tails.

The expanded record harness adds 143-column dense-integer and alternating-NULL
controls. They exposed a previously unmeasured gap and caught a regression in the
initial grouping-only trial. All original fixtures and checksums remain unchanged.
The expanded-harness scalar control uses engine `04a8a254…` (the varint-prefix
intermediate, before record/getter changes). Native helper code is unchanged.

| Owned record operation | Scalar control | Retained checkpoint and repeat | Managed median, control → retained |
| --- | ---: | ---: | ---: |
| Small numeric encode | 0.890× | **0.595–0.600×** | 3.378 → 2.267–2.295 ms |
| Text/BLOB encode | 0.614× | **0.515–0.554×** | 2.538 → 2.268–2.392 ms |
| Original NULL-heavy wide encode | 1.578× | **0.812–0.815×** | 22.295 → 11.464–11.881 ms |
| New dense-wide encode | 4.195× | **2.289–2.379×** | 76.666 → 43.132–44.954 ms |
| New alternating-NULL wide encode | 2.942× | **2.398–2.537×** | 46.095 → 36.926–39.591 ms |

Each encode row is 100,000 independently owned records. Ordinary numeric/text/BLOB
decode is **0.484–0.873×**, original wide decode **0.906–0.927×**. New dense and
alternating wide decode remain **1.706–1.707× / 1.308–1.310×**. The wide controls
remain optimization targets; the faster NULL-heavy result does not cover them.

Sources: expanded scalar control (`benchmarks/results/target12-round26-record-null-specialization-control-records.json`),
retained records (`benchmarks/results/target12-round26-m1-records.json`),
repeat (`benchmarks/results/target12-round26-repeat-m1-records.json`),
getter component (`benchmarks/results/target12-round26-value-getter-inline-records.json`),
fixed writes (`benchmarks/results/target12-round26-record-fixed-writes-records.json`),
combined sizing (`benchmarks/results/target12-round26-record-integer-size-records.json`).

| Other current workload | Slowdown |
| --- | ---: |
| Ordinary numeric affinity | **0.715–1.076×** |
| Ordinary mixed/ASCII/dense native-endian text conversion | **0.898× / 0.572× / 1.066×** |
| Real VFS I/O, identity and lock transitions | **1.006–1.091×** |
| Checked caller-buffer hot/miss pager reads | **1.018× / 1.033×** |
| Raw growing NORMAL, 300 / 3,000 commits | **1.339× / 1.328×** |
| Raw FULL, native-default / conservative PSOW, 3,000 commits | **1.223× / 1.053×** |
| Table-point preparation | **1.145–1.184×** |
| Wide-16 / named-16 preparation | **0.992–1.033× / 0.945–1.001×** |
| Ordinary prepared execution | **0.615–0.996×** |
| STRICT insertion, original and repeat | **1.096× / 1.048×** |
| Large moving-rowid updates | **1.109–1.119×** |
| Large all-changed updates | **1.136–1.142×** |
| Sustained large all-changed updates | **1.045×** |
| SQL batches, NORMAL / FULL | **1.041× / 0.981×** |
| SQL single commits, NORMAL / FULL | **1.210× / 1.110×** |
| CREATE INDEX ordered / shuffled | **1.090× / 1.098×** |
| Owned table seek / scan | **1.258–1.267× / 1.722–1.744×** |
| Owned index-prefix seek | **1.418×** |

The maintenance native timings have returned from round 25's excursions. Its BLOB
fixture is **0.0477 / 0.0812 ms = 0.588×**, not the prior excursion's 0.132×.
Generic bounded long/mixed/packed/edge varint decode remains
**1.448× / 1.515× / 2.533× / 2.024×**. Short/opposite-endian UTF conversion remains
**1.715× / 1.516×**. Mixed value comparison is **1.255×**; actual WAL-sized checksum
blocks remain below 1.2×, while standalone eight-byte inputs are **1.346–1.350×**.
Held database locks and owner churn are **2.001× / 2.153×**; generic owner churn is
**57.300×** and is not the specialized database path. The public hot page lease is
**1.942×**. None of these costs is hidden by the current SQL ratios.

Rejected trials are preserved under `target12-round26-rejected-*`:

- Sharing header reads for encoding/usable size did not improve index latency.
- Unsigned short-varint length checks generated the same code; they were reverted.
- Array-backed resident views, with either repeated or hoisted range proofs, removed
  instructions but produced no repeatable table-read gain. Original storage, pin,
  retirement and validation representations remain intact.
- Separate cursor validity/result fields slowed scans (**0.416–0.419 ms** versus
  **0.386 ms** control). Cursor inlining/layout remains a measured hypothesis, not
  an assumed fix.
- Skipping record scratch initialization regressed timing. The wide fixture rents
  pooled scratch above 64 serial slots, so stack clearing was not its main cost.
- Counting the base serial-header bytes once, and checking adjacent NULLs before
  lookahead, did not yield consistent net gains. Both were reverted.

The complete 1.2× gate stays open. Common measured SQL shapes now approach the target;
future work must retain the original owned/lease fixtures, dense-wide controls,
moved-file checks and conservative FULL durability. Current per-layer gaps and
source-based targets are summarized in [performance status](performance-status.md).

## Round-27 records, conversion and ownership controls

The [complete round-27 report](performance-round27.md) records source comparisons,
all 179 scenarios, fresh R26 controls, repeats, rejected trials and future targets.
The retained engine is
`af4f7d865bcf4c1a4a1c8cf4301a72ed0f17b4fefc8b4a78a1a1601cf1093fea`;
**1,341 tests pass** with the untiered JIT, and generated parser verification passes.

Owned record decoding counts headers without staging serials and uses bounded
wide integer loads with exact-width end handling. Encoding reads proven numeric
bits, counts validated serial lengths inline and selects a one-byte-header writer.
Dense/alternating encoding improves **19% / 17%** in the matched repeat, reaching
**1.94–2.03× / 2.08–2.18×**. Decoding improves **43% / 37%**, reaching
**0.98–0.99× / 0.84–0.85×**. The original NULL-heavy fixture and new mixed-width,
all-NULL and constant controls remain in the matrix.

Opposite-endian conversion swaps initialized scratch before vectorized conversion,
preserving permissive malformed-input behavior. Mixed/ASCII/dense/long controls
improve **19% / 29% / 27% / 64%** in managed time. Long conversion reaches **0.98×**;
short conversion and dense opposite-endian input still exceed 1.2×. String-tail
preparation avoids a redundant whole-input byte count, improving **14–18%** to
**1.24–1.30×**. UTF-8 tails remain **2.31–2.48×** with complete eager SQL ownership.

No M4 production change was retained. Added native-owned cursor/index controls
explain part of the original contract difference, but do not replace the original
scan/prefix gates. The slower cursor/dispatch trials remain reverted. Lazy UTF-8
ownership regressed full-SQL access **32–41%**; an ASCII shortcut regressed late
Unicode **7–9%**. Both were rejected. Extra bounded-varint checks did not reproduce
the apparent exact-end regression; I/O and microbenchmark outliers remain published.

The evidence manifest (`benchmarks/results/target12-round27-manifest.json`)
distinguishes final reports, old-engine controls and intermediate trials. Public
ownership, buffer-tail preservation, page-image checks, rollback, moved-file
detection and FULL durability remain intact. The overall 1.2× gate stays open.

## M1 — values, numeric conversion and records

Compared `vdbemem.c`, `vdbe.c` arithmetic/Column/MakeRecord, `util.c`,
`utf.c` and `vdbeaux.c` record comparison with the managed implementations.

Implemented: compact 32-byte tagged cells; direct integer arithmetic with REAL
fallback on overflow; exact decimal fast paths with the existing high-precision
fallback; bounded SIMD ASCII prefixes for UTF conversion/numeric narrowing;
selected-column decoding; mapped stored-record encoding; reusable record buffers
owned by each execution frame. Buffers publish only their logical prefix and drop
capacities above 64 KiB on reset. Public owned encoding still returns independent
bytes. Index comparisons specialize the first integer field as
`vdbeRecordCompareInt` does, with bounded reads instead of native padding assumptions.

Round 3: numeric owned encode/decode **0.886× / 0.865×**; text/BLOB
**0.548× / 0.536×**; 143-field wide-header encode/decode **1.535× / 0.914×**.
Actual WAL header/frame/page checksum sizes are **0.729–1.113×**. Mixed value
comparison is **1.222×**. Integer UTF-8 affinity is **1.013–1.020×** across two runs;
decimal UTF-8 is **1.198–1.340×**. UTF-16LE→UTF-8 remains **1.383–1.385×**.
Declared-affinity classification varied **1.212–1.354×**. Both runs are retained
in `target12-round3-m1-values.json` and `target12-round3-repeat.json`.

Residuals: public long/mixed/exact-boundary varint decode **1.379–2.081×**;
packed-header varint decode **3.216×**. Ordinary record/B-tree paths already
handle single-byte headers directly, so that isolated number is not their
end-to-end record cost. No experimental varint rewrite was retained.
Wide headers, UTF-16 paths and short arbitrary checksum calls are separate
optimization candidates; decimal UTF-8 and declared affinity still need stable
repeated measurements. Earlier reverse-conversion runs reached 2.106× with the
same code; isolated/full repeats returned about 1.38×. The cause of that timing
variation has not been established.

## M2 — macOS VFS

Compared `os_unix.c` `unixLock`, `nShared`, file identity and I/O handling.
The database-specific shared-lock operation reuses an existing valid owner and
keeps the native pending/shared lock protocol for first acquisition. Generic byte
range locks retain their separate overlap and ownership semantics.

Round 3: pread **1.007×**, pwrite **1.017×**, length **1.076×**, file identity
**1.006×**, first database lock/unlock **1.068×**. Already-held database locks
are **2.012×** (about 1.8 ns/call), and covered-owner churn **2.223×** (about
20 ns/cycle). Generic range-lock controls remain **8.502× / 58.181×** and are
not substituted into the SQL hot path. Their residual registry/contract cost is
still reported. Cross-process conflict, partial unlock, disposal/deferred close
and replacement-file behavior remain tested. Other platforms are not qualified.

## M3 — pager, cache, undo and WAL

Compared `pager.c` `subjRequiresPage`, savepoint tracking, shared-lock entry,
`pagerWalFrames`, and WAL snapshot/publication paths. Changes capture only pages
changed after each savepoint, reuse bounded private buffers, retain an MRU undo
entry, patch only changed ranges, and use private version-checked page references.
Public pins retain immutable old bytes. The held-reader check is now small enough
to inline; snapshot acquisition and error cleanup remain a separate cold path.

Internal SQL statements no longer repeat pathname checks while staging bytes in
an already-held writer. Public writer entry and persistence boundaries retain
identity checks. Captured/spilled versions still take copy-on-write paths; user
savepoints, hard memory budgets and storage-failure recovery remain intact.

Round 3: cache misses **1.109×**, 16-page NORMAL batches **1.177×**; growing NORMAL
WAL commits **1.462–1.488×**. Conservative FULL controls are **1.111–1.127×**.
The native-default 300-commit FULL sample is an outlier (native 24.105 ms,
managed 11.311 ms); do not infer a 2× implementation advantage from it.
Public hot-page leases remain **2.597×**. Common NORMAL commit overhead remains
open, including identity checks and private/cache ownership duplication.

## M4 — B-trees

Compared `btree.c` initialized `MemPage`, table/index moveto shortcuts,
`insertCell`, `dropCell`, `freeSpace`, `allocateSpace`, `defragmentPage`,
`balance_quick`, `balance_deeper`, `balance_nonroot` and `saveAllCursors`.

Implemented resident validation proofs, span-based local edits, narrow page
patches, freeblock reuse/coalescing, bounded interior-key deletion and empty-leaf
repair, balanced growing-row splits, and rightmost append/root-copy paths.
The root-copy shortcut excludes page 1 and auto-vacuum; the general path handles
them. Range BLOB edits touch only intersecting local/overflow pages.

Two bounded table positions cover common child/parent or table/audit alternation.
Successful mutations to another root preserve their proofs. A rightmost index
leaf now permits a strictly-greater-key absence/append check, following
`sqlite3BtreeIndexMoveto`; equality still uses the leftmost-prefix search.
Direct pager writes, rollback, different tree instances, eviction/reload and
snapshot changes retain validation/invalidation boundaries. Deletion no longer
copies a whole page or the live cells between freeblock links.

Round 3: 3,000 raw table inserts NORMAL/FULL **1.304× / 1.238×**;
public owned rowid seek/scan **1.608× / 1.827×**, owned integer-index prefix
seek **2.243×**. These owned APIs still allocate results unlike the native
caller's reused buffer. SQL point reads use the internal borrowed path.

The 8,192-row / 16,384-update control fell from **28.734× / 181.302 ms** before
bounded index deletion to **2.472× / 15.475 ms**. Growing table replacements
previously packed one split leaf full, producing repeated splits and almost
empty siblings; balancing occupancy removed that structural cause. Moving-rowid
updates are now **2.425× / 19.614 ms**. Remaining targets include general index
balancing, repeated searches on non-tail paths, structural allocation and dirty/
cache duplication. A rare growing interior separator still has rebuild fallback.

## M5 — preparation

Compared `prepare.c` `sqlite3ReadSchema`/`schemaIsValid`, `tokenize.c`, Lemon,
`resolve.c` and parameter `VList` handling. Preparation reuses a loaded catalog;
execution verifies its cookie. Failed name resolution refreshes/retries only
when the schema changed. Failure-state checks, schema limits, external DDL,
held snapshots and the maximum cookie value remain covered.

The lexer now operates directly on managed text, retaining exact UTF-8 byte
positions and ill-formed-string replacement behavior. It avoids the previous
encode/decode round trip and tokenizing an unused tail. Keyword/single-character
text can share immutable strings. Execution uses the same Lemon transitions
without building the optional lossless syntax tree; stack states are initialized
before use, and deep inputs grow from the pool. AST parsing uses spans, token
kinds and concrete token access. Small parameter sets avoid a second hash table;
wide sets retain bounded lookup behavior. Projection aliases are looked up only
when source-column resolution fails. Shared immutable table symbols and the
single-main-schema path remove repeated metadata work.

Round 3: scalar prepare **2.144–2.238×**, table-point prepare **3.125–3.171×**,
16-column projection **2.419–2.447×**. These are still common-path failures of the
target. Long-tail UTF-8 preparation is **4.051–4.150×**, including decoding the
input at the public boundary. The 24-index prepare control is below 1×, but the
M8 optimizer is incomplete: this does not establish native planner parity.

A diagnostic (not a native ratio or CPU attribution) measured about 0.25 µs
lexing, 0.58 µs parsing including lexing, 0.19 µs AST construction and 1.02 µs
full scalar prepare before the final parser-stack change. Further work should
integrate semantic actions with the generated parser and reduce remaining
per-prepare allocations. It must retain syntax/depth/limit checks, authorization,
name resolution and error precedence; no SQL-text plan cache was introduced.

## M6 — prepared execution

Compared VDBE registers, `OP_Column`, cursor traversal and statement lifecycle.
Eligible scalar/table projections reuse compact register programs and stream
point/scan results. Decoding visits selected fields; pager changes restore the
cursor bookmark. Statement machines/scopes and bindings survive reset without
retaining prior row references. Active scopes own participating schemas; on
completion or abort they transfer that ownership to the explicit transaction
once, preserving DETACH and overlapping-reader behavior.

Round 3: scalar held/autocommit **1.097× / 1.160×**, point lookup **1.119×**,
ordered/unordered narrow scans **1.089× / 1.115×**, wide projection **0.591×**,
parameter metadata **0.332×**. The separate default SQL point control is 1.099×.
These measured common execution shapes meet the target. General expression/query
materialization remains a future optimization; this is not a claim about all M8
query shapes.

## M7 — writes, constraints, triggers and maintenance

Compared `insert.c`, `update.c` `ONEPASS_SINGLE`, `vdbeaux.c` `usesStmtJournal`,
`fkey.c` `fkLookupParent`/`fkScanChildren`, and trigger subprogram frames.

Supported writes bind target/column/index/constraint metadata once and reuse row,
assignment, index-key and encoding buffers. Eligible single writes finish SQL
constraints/encoding before mutation and omit statement undo; a later storage
failure aborts the transaction. General writes and triggers retain undo.
STRICT type classification is bound at schema load. Immediate nonself FK inserts
retain parent bindings in the statement; affected-row validation replaces full
child-table rescans. Deferred/parent-action cases retain broader validation.

Trigger command/set caches are guarded by catalog, TEMP schema, limits and FK
mode. Per-fire authorization remains. Reused row contexts belong to an individual
execution frame, so recursive OLD/NEW state is independent. Native comparisons
cover nested returns, settings changes, schema recreation and savepoint rollback.

This section records the initial audit; current write ratios are in the round-27
checkpoint above. Its original and sustained indexed updates approach **1.2×**. In particular, repeated index searches, generic structural edits, trigger
undo/frame setup and remaining FK cursor work still matter.

Maintenance round 3 / repeat: ADD nullable column **1.260–1.308×** (128 rows),
**1.132–1.144×** (1,000 rows); CREATE INDEX with two existing indexes
**3.740–4.019×**. The latter still sorts/materializes records and is a common
operation requiring improvement. BLOB range writes hold steady at **0.057 ms**;
native medians varied 0.090–0.320 ms, producing **0.179–0.631×**. Individual native
samples explain the unstable ratio; earlier paired runs were around 0.7–0.8×.
The removed whole-BLOB rewrite cost is established, but a 5.6× advantage is not.

## Verification and outstanding gates from the initial audit

The round-specific checkpoints above supersede the initial counts and ratios in
this historical section; they retain the unresolved targets and rejected trials.

Release build: zero warnings/errors. **1,085 tests pass** at the round-5 checkpoint, including native file
reopening/integrity, malformed records, overflow, all supported page-size controls,
pinned old bytes, cache eviction, savepoints and overlapping undo, process locks,
file replacement, I/O faults, schema reload/reprepare, Unicode/UTF byte offsets,
parameter aliases/limits, source-column precedence, constraint errors, FKs,
recursive triggers and transaction/schema ownership after failed statements.

Remaining work, in layer order:

1. Stabilize M1 affinity/conversion measurements; reduce wide-header and remaining
   decode costs without weakening bounds or numeric semantics.
2. Reduce M2 registry and M3 NORMAL commit/owned-lease overhead where contracts
   permit; keep identity, cross-process locks, pinning and bounded undo intact.
3. Reduce M4 general index search/balancing and mutation ownership costs. Extend
   representative controls beyond increasing keys before declaring parity.
4. Integrate M5 grammar and semantic construction; remove remaining metadata and
   AST allocation with authorizer/error/limit tests. UTF-8 long tails remain open.
5. Preserve M6 gains while expanding coverage; reduce M7 indexed writes, trigger
   undo/frames and remaining shuffled CREATE INDEX cost. Keep common cases open.

Possible exceptions must identify a less common scenario and its contract,
absolute cost and measured ratio. Wide headers, UTF-16 conversion and public
owned-storage microbenchmarks are candidates, not automatic waivers. No exception
has been claimed for common preparation, writes, FK checks or index creation.
