# M15.1–M15.4 implementation and performance

This pass implements and tests changes across records/text, storage ownership,
B-tree access and preparation on local macOS. **The strict <1.2× closure gates
remain open where a common scenario still exceeds the target.** Completed work
and residual tasks are recorded separately in [the roadmap](../archive/todo-m0-m17-2026-10-21.md#m151--m1-records-varints-text-and-value-comparisons).

Measurements use macOS 26.6.2 arm64, Apple M4 Max, .NET SDK 10.0.401 / runtime
10.0.12, Release, `DOTNET_TieredCompilation=0`, and the pinned SQLite 3.54.0 build.
Slowdown is managed median elapsed time divided by native median elapsed time.
Timing jobs run serially, without concurrent builds, tests or profiling.

## Evidence and qualification

The unmodified engine at commit `4126fe7` is frozen in
`artifacts/performance/m15-foundation-baseline`, SHA-256
`f2d5591f25d1d48f092c87af87e024f2ac7e4a05e7bfbb7f728414cd827a8f14`.
The retained candidate is `artifacts/performance/m15-foundation-c18`, SHA-256
`9778b00cfdfda3ead0561e269dbc3694a2d6c3f880da11c6fb4d68e9588d3945`.
Both use byte-identical original benchmark executables and unchanged native
libraries. Native enabled-library SHA-256 is
`c972993c7bd98b9c0c7aa8020bd4e3c93766945dbdee59a406e793b31569bdba`.
Each immutable archive includes source, native and binary hashes.

The complete inventory (`docs/performance/performance-m15-foundation-qualified-scenarios.md`) covers
**448 scenarios, two reversed before/after pairs and 112 hashed raw reports**.
**147 are below 1.2× in both runs, 291 remain above, and ten cross the threshold.**
The paired baseline has 141 below, 297 above and ten crossing. Counts include
labelled ownership diagnostics and separate preparation phases; they are not
production frequency weights. The summary (`benchmarks/results/m15-foundation-qualified-summary.json`)
and manifest (`benchmarks/results/m15-foundation-qualified-manifest.json`)
retain native/managed times, operation counts, allocations, GC, plans, checksums,
latency/checkpoint data and provenance. All supplied result/metadata/plan checks pass.

Final validation: **3,471 engine tests pass; 13,611 parity tests pass, 188 unchanged
skips; zero failures; Release build has zero warnings/errors.** The tested assembly
matches the measured C18 hash. This adds 25 engine test cases relative to the M15
baseline. No public ownership or durability contract was relaxed.

The evidence index (`benchmarks/results/m15-foundation-evidence.json`) seals
the retained source/binary hashes, qualification and diagnostic manifests, test
results, build logs and current documentation. The archive named
`m15-foundation-final` is the superseded C16 experiment; **C18 is the retained
implementation**.

| Representative scenario | Before slowdown | Retained slowdown | Managed time change, pair 1 / 2 |
| --- | ---: | ---: | ---: |
| Dense 143-column encode | 2.07–2.16× | 1.11–1.18× | −45.2% / −45.1% |
| Alternating NULL encode | 2.10–2.20× | 1.01–1.04× | −53.3% / −52.2% |
| Mixed-width numeric encode | 1.85–1.86× | 0.99–1.07× | −47.2% / −41.5% |
| Short UTF-16 LE / BE conversion | 1.47–1.61× / 1.56–1.61× | 0.95–1.04× / 0.97–1.01× | −35–41% / −35–37% across variants |
| Database shared-owner churn | 2.30–2.36× | 1.55–1.72× | −20.8% / −28.7% |
| Hot owned page reads | 2.00–2.03× | 1.92–2.06× | +4.2% / −4.1%; no reliable gain |
| NORMAL 300 / 3,000 commits | 1.70–1.73× / 1.64–1.65× | 1.67–1.70× / 1.63–1.65× | approximately unchanged |
| Table scan, native caller storage | 1.58–1.68× | 1.54–1.58× | −7.2% / +2.6%; variable |
| Table scan, native owned control | 0.66× | 0.56–0.58× | −12.7% / −4.0% |
| General index-prefix seek | 1.38–1.47× | 1.40–1.42× | +2.3% / +0.5%; no reliable gain |
| Join prepare | 10.89–11.45× | 8.81–9.49× | −19.7% / −20.1% |
| JSON each / tree prepare | 13.41–14.04× / 12.07–12.29× | 10.56–10.61× / 9.20–9.25× | about −25% in both pairs |
| Scalar-text prepare | 3.95–4.09× | 3.31–3.39× | −17.2% / −6.3% |
| Full owned UTF-8 SQL/tail, held read | 2.69–2.72× | 2.68× | see original and longer controls below |

Ranges are observed paired medians, not confidence intervals. Intermediate C16
results below explain decisions; C18 and the full inventory are the current evidence.

### Regression investigation

The noise rule investigates >10% deterioration in **either managed elapsed time or
slowdown ratio in both independent pairs**. Original warmups, counts and native
work remain. No forced GC or enlarged fixture replaces a qualification result.
The final full sweep flags five cases; follow-ups preserve the flags and give these
additional original-count results:

| Flagged scenario | Full sweep managed change | Follow-up managed change | Follow-up slowdown |
| --- | ---: | ---: | ---: |
| UTF-8 → UTF-16 LE | +21.7% / +10.7% | +2.3% / −0.4% | 1.02× / 0.98× |
| FTS5 optimize | +2.1% / +0.5%; ratio flag | +5.1% / −4.9% | 2.58× / 2.99× |
| FTS5 detail=none merge step | −8.1% / +2.5%; ratio flag | +26.5% / −5.1% | 1.93× / 1.67× |
| Resident generated transfer | +37.0% / +26.8% | +6.5% / +2.1% | 1.56× / 1.52× |
| Small-page generated transfer | +3.5% / +5.9%; ratio flag | −2.7% / +7.0% | 1.63× / 1.65× |

No final flag reproduces >10% deterioration in both follow-up pairs, in either
metric. This is evidence against a repeatable regression in the covered fixtures,
not a claim of zero variability. The resident-transfer follow-up reruns the entire
original maintenance family with an identical rebuilt harness on both engines,
adding GC telemetry. It observes Gen0 pauses of 0.09–0.15 ms in some samples.
The earlier high medians had no pause telemetry, so their cause is **not established**.
Allocation remains 1,998,400 B before versus 1,998,416 B after per resident transfer.

Value/merge follow-ups (`benchmarks/results/m15-foundation-final-followup-summary.json`),
maintenance/GC follow-ups (`benchmarks/results/m15-foundation-gc-followup-summary.json`)
and their adjacent manifests retain all samples and harness hashes. Earlier C16/C17
flags and their follow-ups also remain. The repeatable trigger regression was
bisected and fixed, as described under M15.2; it was not dismissed as noise.

### Longer and direct-call diagnostics

Forty longer preparation/execution controls (`benchmarks/results/m15-foundation-long-summary.json`)
use 16× prepare batches for the selected point/wide/tail cases and 32× preparation
batches for join/JSON/scalar functions, preserving independent execution counts.
They confirm join preparation at **9.08–9.11×** (19–20% faster), JSON each at
**10.37–10.73×** (22–24% faster), JSON tree at **9.03–9.27×** (24–25% faster),
and scalar-text prepare at **3.34–3.38×** (17–18% faster). Named 64-column prepare
remains **0.61–0.62×**. Join allocation falls **27,570 → 22,034 B/prepare**;
JSON each **27,173 → 21,081**, JSON tree **25,267 → 19,569** and scalar text
**9,456 → 7,584** in the original-count controls.

Full owned UTF-8 SQL/tail is **2.59–2.71×** in the original controls and
**2.13–2.28×** for held reads in longer batches; quoted-tail held-read preparation
is **3.43–3.46×** originally versus **2.71–2.93×** in longer batches. Their
managed before/after change is small. The lower long-batch ratio does not close
the original controls. Complete SQL ownership still allocates about 21.6 KB/prepare.

All twelve direct-call checksum diagnostics (`benchmarks/results/m15-foundation-direct-summary.json`)
are below 1.2×. Eight-byte headers measure **1.00–1.01×**, while the original
per-operation delegate controls remain **1.34–1.35×**. The diagnostic calls the
actual production private method through a generated, direct-call batch loop;
setup/JIT is excluded, and both archived engines use the same new harness.

## M15.1: records, varints, text and comparisons

[OP_MakeRecord](../../vendor/sqlite/source/src/vdbe.c) stores serial types in
`Mem.uTemp` and permits seven bytes of private numeric-store overrun. The new
[record encoder](../../src/PumaDB/Core/RecordCodec.cs) uses 32-bit serial scratch,
separates sizing from allocation/cleanup, and avoids repeated classification.
For bounded numeric records of 8–256 columns, one classification/write pass uses
pool-owned staging with seven spare bytes; only the logical record is copied to
the exact owned output. Text/BLOB records fall back to full conversion and
validation. Long NULL prefixes retain their run path. Public/reused output suffixes
are never used as overrun storage. The staging buffer is returned on every exit.

Early single-run trials made the tradeoff visible: dense wide encoding moved from
2.162× to 1.819× after simplifying sizing, then to 1.197× with numeric staging.
The complete C16 paired checkpoint measured dense **1.121–1.194×**, alternating
NULL **1.017–1.076×**, mixed numeric **0.967–0.989×**, constants **0.769–0.836×**,
and the NULL-heavy control **0.724–0.725×**. These correspond to approximately
43–59% lower managed time for dense/alternating/mixed/constant encoding; allocation
ownership is unchanged. All original short, mixed, NULL and decode controls remain.

[sqlite3GetVarint](../../vendor/sqlite/source/src/util.c) uses XOR to cancel
continuation flags. Several managed variants were measured, with JIT disassembly
saved under `artifacts/performance/m15-varint-*`. A compact long-read fallback and
a wholesale XOR rewrite hurt other distributions and were rejected. The retained
[bounded decoder](../../src/PumaDB/Core/SqliteVarint.cs) keeps the original full
nine-byte path, uses XOR on short bounded reads, and makes the throwing short
wrapper inlineable. Exact-span edges improve modestly; mixed widths and packed
headers still need work. The original general-input distributions and malformed,
truncated, noncanonical and random differential tests remain authoritative.

[SqliteText](../../src/PumaDB/Values/SqliteText.cs) separates small UTF-16-to-UTF-8
conversion from runtime/long-input setup. A bounded four-code-unit load narrows
an ASCII prefix; the scalar remainder follows [utf.c](../../vendor/sqlite/source/src/utf.c),
including permissive surrogate pairing and ignored odd tails. Speculative bytes
stay within private capacity and never enter the logical output. C16 paired short
LE/BE controls measure **0.992–1.012× / 0.956–1.003×**, about 31–37% lower managed
time. Dense and long opposite-endian controls remain separate.

[SqlValue](../../src/PumaDB/Values/SqlValue.cs) handles common same-class numeric
comparisons directly and passes text/BLOB values by readonly reference, avoiding
copies of 32-byte cells. This follows the dispatch in
[sqlite3MemCompare](../../vendor/sqlite/source/src/vdbeaux.c). An inlineable two-word
[WAL checksum](../../src/PumaDB/Storage/WalFormat.cs) follows
[walChecksumBytes](../../vendor/sqlite/source/src/wal.c), preserving endian and
seed arithmetic. All twelve original per-operation delegate controls remain;
separate generated direct-call diagnostics expose production inlining without
substituting for those controls or changing native work.

Added tests cover numeric serial widths at payload ends, reused-buffer suffixes,
126/127/128 and pool-size boundaries, late text fallback, lowered limits, ASCII
prefixes of every short length, embedded NUL, invalid surrogate tails and both
byte orders. Existing native comparison, collation and checksum tests also run.

## M15.2: locks, cache, WAL and pager

[MacOsVfs](../../src/PumaDB/Platform/MacOsVfs.cs) now combines redundant conflict and
coverage scans when another owner already holds the complete database shared
range. Exact shared-owner release retains the process lock and deferred descriptors
when another full owner survives. This follows the `nShared` paths in
[unixLock/unixUnlock](../../vendor/sqlite/source/src/os_unix.c). Partial ranges,
pending-byte conflicts, alias/inode identity and last-owner cleanup retain their
full paths. C16 paired database-owner churn improves from about 2.2–2.3× to about
1.7×. Generic range-lock churn is still a distinct, much slower contract diagnostic.

[WalIndex](../../src/PumaDB/Storage/WalIndex.cs) probes hash slots using ordinary
loads while holding the exclusive writer lock, like `walIndexAppend`. The selected
slot retains release publication, and header barriers are unchanged. Added tests
cover long same-page collision chains, old snapshots, cleanup and hash-block rollover.

[PagePager](../../src/PumaDB/Storage/PagePager.cs) patches the change counter and
page count through existing undo-aware writable-page machinery, avoiding a page-one
scratch copy when possible. Captured savepoint versions and spill-budget fallback
remain intact. FULL padding, writes, locks and synchronization were not removed.

The public hot-lease experiment is **rejected**. Replacing `ResidentPage.Memory`
with an array segment looked promising in an early isolated read benchmark, but
full qualification exposed a repeatable trigger-write regression. Immutable
checkpoint bisection identified **PageCache.cs as the sole changed production
file** between the last good and first bad checkpoints: trigger managed time rose
about 15%. Restoring the original bounded `Memory<byte>` representation reduced
the change to **+1.1% / −0.7%** in two original-condition follow-ups. The public
lease remains independently owned; its allocation and atomic lifetime costs are
still targets. This rollback is preserved in the evidence rather than hidden by
reporting only the original read improvement.

Source comparison also identifies an existing contract difference: public
`BeginWrite` and commit each validate pathname identity. Native
`databaseIsUnmoved` in [pager.c](../../vendor/sqlite/source/src/pager.c) is used in
rollback-journal creation/cleanup rather than every WAL writer entry and commit.
Required managed moved-file checks remain. NORMAL 300/3,000 short commits still
exceed target; source-level redundancy removal has not closed that gap.

All basic pager, checkpoint-inclusive, 300/3,000-commit, FULL native-default and
conservative-PSOW controls remain. Commit p50/p95/p99 and checkpoint timings are
separate diagnostics in the raw reports, not inferred from batch throughput.
A separate forwarding VFS counter records managed write/sync/lock calls and phase
allocations; it does not claim to count native or kernel syscalls.

The pager diagnostic manifest (`benchmarks/results/m15-foundation-pager-phases-manifest.json`)
and paired count reports show **identical foreground and checkpoint VFS counts in
all eight cases** before/after. NORMAL 300/3,000 commits perform 300/3,000 gathered
frame writes and one initial WAL sync, producing 1,236,032 / 12,360,032 WAL bytes.
Conservative FULL performs 600/6,000 gathered writes and 301/3,001 WAL syncs,
producing 2,472,032 / 24,720,032 bytes. Public pathname-identity checks are exactly
600/6,000. The sixteen-page batch retains 1,024 frame writes in NORMAL and 1,088
with FULL padding. These counts confirm that synchronization/padding work was
preserved. Native-default and conservative-PSOW ratios remain separate.

| Commit diagnostic | Native p50 / p95 / p99, µs | Managed p50 / p95 / p99, µs | Checkpoint slowdown |
| --- | ---: | ---: | ---: |
| NORMAL, after 300 commits | 5 / 6 / 6–8 | 8.8–9.3 / 9.3–11.1 / 9.4–13.2 | 1.00–1.03× |
| NORMAL, after 3,000 commits | 6–7 / 7–8 / 8 | 10.0–10.1 / 11.0–11.2 / 11.4–12.5 | 1.25× |
| FULL native-default, after 300 | 31–32 / 35–36 / 39–46 | 39.3–41.5 / 43.2–59.5 / 48.4–66.2 | 0.92–1.11× |
| FULL conservative PSOW, after 3,000 | 36–38 / 41–44 / 44–47 | 41.1–43.9 / 44.2–46.9 / 46.4–51.4 | 0.95–1.02× |

Each latency distribution is 128 separately clocked transactions after the named
WAL growth. The full JSON retains all remaining FULL/PSOW combinations and every
sample. FULL file timing varies substantially; an isolated long-FULL pair changed
managed elapsed time by +120%, while the reversed pair changed −4%. Neither batch
nor checkpoint timing alone establishes an I/O algorithm improvement.

For 3,000 NORMAL commits, the separate phase probe allocates approximately
**0.275 B begin-write + 24 B owned read lease + 0.064 B write + 56.099 B commit**
per transaction. Instrumented phase times are about **3.3 µs begin-write / 6.7 µs
commit**, with read/write bookkeeping together around 0.2 µs. These are diagnostic
values, not exact CPU attribution or replacement benchmark medians.

## M15.3: cursor and record access

[sqlite3BtreeNext/move-to](../../vendor/sqlite/source/src/btree.c) keeps ordinary
cursor movement compact and retains format metadata. Managed
[table cell varints](../../src/PumaDB/Storage/BtreeTablePosition.cs) now keep the
one/two/three-byte cases adjacent to the hot loop and leave larger values on the
bounded general path. [Read cursors](../../src/PumaDB/Storage/BtreeReadCursor.cs)
inline local owned records and move refresh/overflow handling out of that hot
method. Seek validation reuses the page count it just checked; corruption checks
are not omitted.

[BtreeDatabase](../../src/PumaDB/Storage/BtreeDatabase.cs) retains page-one format
metadata under its resident-version proof. State/interrupt and read-transaction
checks precede cache hits. Direct header writes, eviction, rollback and external
snapshots invalidate the resident proof. An earlier candidate also invalidated on
every unrelated page write; that redundant guard was removed. Added tests exercise
external WAL commits, savepoint restore and header reloads even when the overall
pager image number is unchanged.

C16 paired table scans improve from **1.72–1.73× to 1.52–1.60×** against native
caller storage, while the native malloc/copy/free control measures **0.52–0.56×**.
General index-prefix search still measures about **1.4×** against caller storage;
its owned-native counterpart remains approximately **1.13–1.17×**. These different
allocation models remain visible. A fast owned-native control does not close the
original general seek/scan gates.

Duplicate prefixes, descending/custom-collation keys, NULL/numeric/text ordering,
WITHOUT ROWID, overflow, tiny caches, cursor mutation and schema/snapshot changes
remain covered. Query, FTS and RTREE consumers are included in full qualification.

## M15.4: preparation and SQL ownership

Source comparisons cover [prepare.c](../../vendor/sqlite/source/src/prepare.c),
[tokenize.c](../../vendor/sqlite/source/src/tokenize.c),
[resolve.c](../../vendor/sqlite/source/src/resolve.c),
[select.c](../../vendor/sqlite/source/src/select.c),
[where.c](../../vendor/sqlite/source/src/where.c) and
[vtab.c](../../vendor/sqlite/source/src/vtab.c).

Retained changes remove repeated intermediate work:

- Equality propagation allocates constants/metadata only when a usable equality
  exists. The loop-order solver keeps the best eight candidates with stable
  insertion and constructs source arrays directly, following native bounded path
  selection rather than sorting all candidates.
- WHERE and ON terms are partitioned once to their earliest usable join loop;
  outer-join postfilters and predicate order retain their existing semantics.
- Index record-column maps are reused with schema/layout identity checks.
  Virtual-table argument terms live directly in their statement plan; weak-table
  lookup, identity hashing and two sorts of `argvIndex` disappear. Dense argument
  validation and callback order remain.
- Semantic child traversal avoids temporary arrays and LINQ enumerator boxing,
  while retaining its distinct child set. Scalar preparation templates retain
  immutable function specifications and allocate mutable frames only for execution.
  Collation metadata is constructed only for built-ins that consume it, matching
  `SQLITE_FUNC_NEEDCOLL` in [expr.c](../../vendor/sqlite/source/src/expr.c).

These changes reduce join and JSON preparation by roughly 17–25% at intermediate
checkpoints. The scalar-text preparation fixture drops from 9,456 to 7,584 allocated
bytes per operation. Plans remain statement-owned. No caller-visible statement
cache, global parameter plan reuse or skipped semantic validation was introduced.

[PreparationDiagnostics](../../src/PumaDB/Core/PreparationDiagnostics.cs) is opt-in
at build time. Conditional calls and arguments disappear from ordinary builds;
the extra `finally` exists only with `PUMADB_PREPARATION_DIAGNOSTICS`. Diagnostics
count schema requests, access candidates, tree/semantic/binding visits, metadata
arrays and virtual `BestIndex` calls, and separate input, grammar, AST, resolve,
binding and statement-ownership phases. Reentrant prepares use separate frames.
Instrumentation changes time/allocation and includes warmups; phase values are
not acceptance timings.

The final phase manifest (`benchmarks/results/m15-foundation-phases-final-manifest.json`)
identifies the separately compiled instrumented assembly and all five reports.
For one preparation, the final counters are:

| Fixture | Access candidates | Metadata row arrays | Source / semantic / bound expression visits | Query-tree visits | Virtual BestIndex calls |
| --- | ---: | ---: | ---: | ---: | ---: |
| Join | 4 | 5 | 47 / 8 / 3 | 1 | 0 |
| JSON each | 2 | 3 | 35 / 15 / 5 | 1 | 1 |
| JSON tree | 2 | 3 | 23 / 11 / 5 | 1 | 1 |
| Scalar text | 0 | 0 | 11 / 11 / 0 | 0 | 0 |

Each has one schema-refresh request; that count does not imply one disk read.
Resolve/optimization still allocates roughly 17.7 KB for join, 16.0 KB for JSON
each and 13.7 KB for JSON tree in this instrumented build. Scalar-text binding
allocation falls from about 3,680 B at the earlier instrumented checkpoint to
1,808 B. Remaining source/dependency walks and metadata construction are concrete
future targets; execution frames must remain isolated.

Sampled preparation traces are preserved with summaries in
JSON preparation (`benchmarks/results/m15-foundation-profile-json-before.json`)
and join preparation (`benchmarks/results/m15-foundation-profile-join-before.json`).
The macOS sampled-thread-time traces concentrate at GC poll/hash-helper safepoints
(roughly 99% / 94% of exclusive samples), so their inclusive percentages are **not
an unbiased CPU cost breakdown**. Source comparisons, phase counts, allocations,
JIT code and unprofiled paired measurements provide the corroborating evidence.

Full SQL/tail ownership remains a gap. Native retains the consumed SQL prefix and
a pointer into caller-owned input; PumaDB must retain the complete SQL string,
including a tail, after caller mutation/disposal. Eager UTF-8 decoding therefore
performs additional real work. Earlier lazy-tail experiments in
[round 27](performance-round27.md) made full-SQL access 32–41% slower and increased
allocation, so they were not restored. Current controls retain full SQL access,
quoted semicolons, Unicode, comments, byte offsets and both string/owned UTF-8
inputs. No new ownership shortcut is claimed in this pass.

Preparation regression tests interleave independent statements, replace indexes
and functions, force automatic reprepare, exercise reentrant virtual/scalar
callbacks, reject malformed virtual argument maps, and check native collation
results. Existing parser, name-resolution, limits, configuration, attachment,
authorizer and API parity suites remain in the validation set.

## Remaining closure work

Common bounded varints, dense opposite-endian conversion, public lease/lock costs,
NORMAL short commits, general caller-buffer seek/scan comparisons, join/JSON
preparation and full owned SQL tails still need improvement. No common case has
been reclassified as an uncommon exception. In particular, reducing a 9–10×
preparation ratio below 1.2× requires substantially more than the allocation
cleanups retained here. The roadmap keeps those acceptance conditions unchecked.

The next preparation work should unify statement-local semantic/source binding
and metadata construction, then measure remaining resolver and loop-planner work;
it must preserve reentrant callbacks and automatic invalidation. Storage work
should separate required ownership/identity costs from redundant lookup/staging,
and keep borrowed versus owned APIs explicit. More aggressive JIT specialization
must retain general bounded and corruption paths and every currently fast control.

## Reproducing the measurements

The recorded manifests contain exact commands, environment and file hashes for
each run. On this local macOS setup, rerun the immutable engines with a fresh
output prefix; existing evidence is intentionally never overwritten:

```sh
python3 tools/run-m15-foundations.py \
  --current artifacts/performance/m15-foundation-c18 \
  --prefix m15-foundation-repeat
python3 tools/report-m15-foundations.py --prefix m15-foundation-repeat
```

The runner verifies both engine archives, byte-identical original harnesses and
native library hashes, executes serially, then reverses both family and engine
order for the second pair. The reporter verifies result/metadata/plan checks and
preserves all five regression flags from the original qualification. Follow-up
results supplement those flags rather than rewriting them.

Run `tools/run-m15-foundation-diagnostics.py` with a new prefix for the separate
long-batch and direct-call controls. Its optional rebuilt SQL harness is used only
for paired GC telemetry; the original qualification harness stays frozen. The
pager phase probe uses `tools/run-m15-pager-diagnostics.py`. Instrumented preparation
results remain separate from qualification; restore an ordinary Release build
before timing or testing production behavior.
