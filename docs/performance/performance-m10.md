# M10 API implementation and performance

Updated 2026-10-16 on local macOS arm64 / Apple M4 Max / .NET 10.0.12 Release,
untiered JIT, pinned SQLite 3.54.0. **All 3,117 tests pass, zero failures/skips;
the Release build has zero warnings/errors.** The native archives, CRCs and every
extracted upstream file were verified. Production execution remains managed, with
native calls for OS/VFS services only.

M10's eight implementation tasks are complete with the explicit managed adaptations
in [the coverage report](../milestones/milestones-m10.md). The overall 1.2× performance objective
remains open. API completion does not imply native performance parity, and common
aggregate, collation and formatting costs remain optimization work.

The [complete scenario tables](performance-m10-scenarios.md) cover 10 new API checks,
all 30 M9 built-in and 19 M8 query scenarios in both preparation/execution phases,
and all 179 M1–M7 controls. The evidence manifest (`benchmarks/results/m10-evidence-manifest.json`)
hashes the retained reports, production sources, tested DLL, native helper and test
results. Machine-readable comparisons (`benchmarks/results/m10-summary.json`)
retain the existing-layer changes. Earlier checkpoints and flagged runs are preserved.

## Measurement method

Slowdown is **managed median elapsed time / native SQLite median elapsed time**;
less than 1× means the managed fixture completed faster. Changes compare managed
elapsed times directly, rather than dividing slowdown ratios from different runs.
Primary/repeat SQL runs reverse engine order. Each process uses three warmups and
seven alternating native/managed samples. Setup, open/close, validation and plan
reporting are excluded. Native batches run in C, without per-operation interop.

The final engine is
`59b1fa64188a12c0a4c3f91440d8a1087af90cc58f6d76388918d76deded101f`.
The pre-M10 engine, from commit `6cff034`, is
`cb587c4238f6d67c3ce27eebd3411ecd5e11e93fd1bda73ecdcca8d6c6d15edc`.
Both use identical archived harness DLLs for the existing controls. The new API
harness requires the new API and therefore compares with native SQLite and earlier
M10 checkpoints, not the pre-M10 engine. All timing jobs run serially, without
concurrent builds or tests. Binary hashes, rather than workspace revision labels,
identify the engines actually measured.

API fixtures use private in-memory tables with 1,000 rows, matching scalar/aggregate/
window functions and collations, and result checksums. Trace event counts must match;
progress callbacks must fire in both engines but count different VM instructions.
Allocation is managed thread allocation; native malloc usage is not measured.
An operation means one full scan/query for aggregate/window/collation/trace/progress,
and one API iteration for the remaining cases. Metadata getters reuse owned CLR
strings; native SQLite returns borrowed pointers. The formatting case uses a common
SQL/C printf subset. Installing a progress handler invalidates managed prepared
programs, so that case includes its first automatic reprepare. Separate controls
retain file-backed WAL/NORMAL and WAL/FULL semantics.

## API results and implementation checkpoints

| Scenario | First implementation | Final, two runs | Final managed bytes / operation | Managed time change from first implementation, primary |
| --- | ---: | ---: | ---: | ---: |
| Scalar callback | 6.47× | 1.63–1.70× | 0.2 | −80.1% |
| Aggregate callback over 1,000 rows | 7.86× | 5.69–5.70× | 36,660.9 | −28.2% |
| Window callback over 1,000 rows | 2.02× | 2.09× | 1,214,101.2 | +2.0% |
| Custom-collation top-16 sort | 2.98× | 2.93–2.98× | 189,076.5 | +0.5% |
| Bind and column access | 0.91× | 0.84–0.96× | 64.1 | −7.5% |
| Column metadata | 0.30× | 0.30× | 0.0 | +1.6% |
| Statement/row/profile trace scan | 1.45× | 1.12–1.13× | 250.9 | −22.5% |
| Progress scan | 1.10× | 1.07–1.09× | 350.7 | +1.5% |
| Client-data set/get | 1.92× | 1.79–1.97× | 0.0 | −10.2% |
| Format helper | 2.22× | 2.05–2.12× | 680.0 | −9.5% |

The first implementation is checkpoint 2 (`benchmarks/results/m10-checkpoint2-api.json`).
The final primary (`benchmarks/results/m10-complete-api-primary.json`) and
repeat (`benchmarks/results/m10-complete-api-repeat.json`) retain samples and checksums.
Scalar allocation fell from 1,592.1 bytes/operation; tracing fell from 120,490.6
bytes/scan; client-data access fell from 56 bytes/iteration. The aggregate improvement
is dispatch/operand work, not elimination of all retained input/result storage.

## SQLite comparison and changes driven by measurements

| Area | SQLite design and managed cause | Implemented change and verification |
| --- | --- | --- |
| Scalar calls | `vdbe.c:OP_Function`, `vdbeapi.c` use prepared registers and a reusable function context. Initial managed application functions forced the general query pipeline and allocated callback state per evaluation. | Compile registered scalars into projection operations; reuse argument/context storage, clearing auxdata and retained results at execution boundaries. Native-equivalent output, re-registration/reprepare, nested SQL, abort, auxdata and UTF-16 result tests pass. |
| Aggregate calls | `OP_AggStep/OP_AggFinal` bind operand registers and one state per group. The first managed path repeatedly evaluated generic expression arguments. | Bind argument expressions once and reuse scratch operands. Copy only rows retained by aggregate ORDER BY; an initial aliasing defect was caught and fixed. DISTINCT/FILTER/ORDER BY and window inverse/value/finalizer tests cover retained state and errors. |
| Trace and ordinary API paths | SQLite branches only when hooks are installed. Unconditional managed post-op work, captured row callbacks and generic bound-value construction added work to ordinary execution. | Guard hook work, dispatch trace directly without per-row closures, and use direct bound integer/real construction. Retain exception translation and exact trace ordering. |
| Collation instruction layout | SQLite stores collation objects in prepared operations. Widening managed collation IDs grew every projection instruction from 16 to 20 bytes, including numeric operations with no custom collation. | Restore 16-byte operations with local 16-bit collation slots and a lazy program-local custom-ID table. Built-in comparison avoids the custom registry. Cloning/reprepare and indexed/custom-collation tests preserve identities. |
| Client data and commit dispatch | `main.c` stores client data/destructors and invokes hooks at commit boundaries. Managed captured lambdas allocated even without destructors or autovacuum hooks. | Allocate cleanup work only when needed; isolate autovacuum callback dispatch in a cold helper. Client-data ownership/replacement and NORMAL/FULL commit-veto/post-publication WAL tests pass. |
| Value and callback ownership | SQLite distinguishes borrowed values, owned results and pointer associations. Expanding every managed value to carry optional objects would tax every row. | Keep the 32-byte value cell; encode opaque typed associations in the existing memory field. Borrow arguments only within callback scope; copy retained outputs and reencode text to the connection encoding. From-bind/no-change/subtype/object lifetime tests pass. |

The instruction-size issue was isolated with longer numeric runs. Before repair,
`core_numeric` took **8.4% / 10.3%** more managed time than pre-M10. Restoring 16-byte
operations reduced this to **4.0% / 2.4%**, with native slowdowns **1.09× / 1.08×**
in the longer runs. Final ordinary controls show **+2.9% / +4.4%**, **1.02–1.06×**.
The retained `m10-diagnostic-*-core-numeric-*` and `m10-compact-*-core-numeric-*`
reports distinguish this measured regression from timing noise.

## Existing-layer impact

Every original fixture remains, including dense/alternating/NULL-heavy records,
bounded decoders, owned versus caller-buffer pager/B-tree reads, full SQL/tail
ownership, NORMAL/FULL durability, and short versus sustained DML.

| Area | Final native slowdown | Change from pre-M10 / assessment |
| --- | --- | --- |
| M1 dense / alternating 143-column encode | 2.04× / 2.27× | +0.4% / +1.6%; wide encoding remains open. Decode 1.00× / 0.84×. |
| M1 short UTF-16LE/BE → UTF-8 | 1.50× / 1.52× | −5.8% / −1.3%; native layout/conversion gap remains. |
| M2 file I/O, paths, lock transitions | 1.01–1.10× | Changes within 2.0%; database owner churn remains 2.27×, generic owner churn 59.37×. |
| M3 hot owned / caller-buffer reads | 2.01× / 1.02× | +9.9% / −2.6%; distinct ownership contracts. Cyclic reads 1.09–1.12×. |
| M3 growing NORMAL WAL, 300 / 3,000 commits | 1.75× / 1.66× | −2.9% / −1.0%; native timing changes also affect ratios. |
| M3 growing FULL WAL, 300 / 3,000 commits | 1.23× / 1.25× | −4.2% / +1.3%; conservative PSOW controls 1.12× / 1.04×. |
| M4 original owned seek / scan / index prefix | 1.29× / 1.67× / 1.40× | +0.8% / +3.0% / −3.6%; native-owned diagnostics remain separate (1.00× / 0.63× / 1.15×). |
| M5 point-query / 16-column / 64-name prepare | 1.61–1.64× / 1.37–1.40× / 0.62–0.63× | Main fixtures remain stable; full preparation matrix includes string/UTF-8 and held/autocommit. |
| M5 original long UTF-8 tails | Up to 2.69×; full-SQL 2.72×; quoted 3.44–3.53× | Ownership preserved. These costs remain above target. |
| M6 expression, lookup and narrow scans | 1.05–1.14× | −2.3% to +4.4%; wide projection 0.62×, sparse parameter metadata 0.36×. |
| M7 sustained DML | 1.01–1.19× | −0.6% to +6.3%; ordinary short DML 0.93–1.22×. |
| M8 execution | 0.52–5.55× | Aggregates, joins, sorting and query pipeline remain structural targets. Individual short-run flags are examined below. |
| M9 execution | 0.97–3.19× | No final scenario increases above 10%; largest +7.5%. All preparation changes also below +10%. |

### Outliers and repeat evidence

The final M8 partial-index query rose 18.5% in the primary pair but fell 0.8% in the
repeat. The join rose 1.7% / 12.5%. Their short batches are retained, with additional
matched pairs and reversed engine order in the
final follow-up manifest (`benchmarks/results/m10-complete-followup-manifest.json`).

| Flagged control | Follow-up managed changes, first / second | Follow-up native slowdowns |
| --- | ---: | ---: |
| M8 join execution | +2.3% / +3.9% | 2.87–2.91× |
| M8 partial-index execution | −5.5% / −2.6% | 2.55–2.57× |
| M1 mixed 1–9-byte decoder | −0.3% / −9.7% | 1.47–1.50× |
| M1 packed record header encode/decode | −9.3% / −6.2% | 1.54–1.61× |
| M1 exact-span page-edge decoder | +5.0% / +1.7% | 1.96–2.02× |
| M1 declared BLOB affinity | +0.0% / −9.1% | 0.83–0.91× |
| M5 unaliased string/autocommit prepare, 32× batch | +0.9% / −0.3% | 1.07–1.09× |
| M7 shuffled-index creation | −17.3% / −5.2% | 1.00–1.01× |

The other three unaliased preparation variants changed −0.9% to +1.0%. None of the
additional query phases rose above 10%. Value microbenchmarks had new isolated
flags: declared NUMERIC affinity +12.3% in the first follow-up and UTF-16 integer
affinity +14.6% in the second; neither repeats in the other pair or the original
final comparison. They remain visible in the reports. There is no established
repeatable engine-specific increase above 10% in these controls; modest consistent
increases, such as numeric execution and joins, are not described as zero cost.

Earlier M10 checkpoints also exposed apparent increases that did not persist:

- A five-row `jsonb_tree` fixture measures only about 12–15 microseconds per short
  batch. Its initial 18–23% flags became **+0.2% / +0.8%** in 16,000-execution
  diagnostics, at **2.14–2.22×** native. Original controls were not replaced.
- Preparation diagnostics increased batch size 32-fold for aliased expressions,
  late Unicode and quoted tails; maximum changes were **+3.6% / +5.1%**, after
  short-run flags of 14–33%.
- An earlier 3,000-commit FULL pager run rose 38.5%. Matched repeats changed
  **+0.0% / −0.9%** in managed time, at **1.26× / 0.97×** native. This does not
  make FULL I/O latency deterministic.
- Final shuffled-index creation rose **95.3%** while native rose **105.6%**;
  its native ratio improved from 1.09× to **1.04×**. Another CREATE INDEX control
  fell 54.4%. These short storage operations require repeated paired observations.

No universal zero-regression claim follows from these measurements. Small steady
increases, short-batch variation and device latency remain visible in the raw data.

## Next optimization targets

| Priority | Target and observed cost | Next experiment / contract to preserve |
| --- | --- | --- |
| 1 | General application aggregates, 5.69–5.70× | Compare per-row iterator/row ownership and callback boundary against `OP_AggStep`; extend bound streaming aggregate execution without changing DISTINCT/order/filter/finalizer behavior. |
| 1 | Custom collation sort, 2.93–2.98× | Bind comparison delegates directly into sort/index plans and avoid repeated registry lookup. Arbitrary collations currently use a constant hash partition for correctness; test an ordered comparison structure to avoid quadratic grouping/uniqueness work. Preserve connection-local replacement and lazy collation semantics. |
| 1 | Window callbacks, 2.09× and 1.21 MB/query | Reduce retained row/frame copies and reuse partition operands; preserve inverse/value order, peer groups, EXCLUDE and finalization on abort. |
| 2 | Scalar callback, 1.63–1.70× | Remove repeated callback-context dictionary lookup where prepared register identity is stable; retain reprepare, nested calls, auxdata invalidation and scoped access. |
| 2 | Client-data set/get, 1.79–1.97×; format, 2.05–2.12× | Profile connection-lock/dictionary costs separately from allocation-free storage. For format, remove intermediate builder/string buffers while preserving bounded output, sticky errors, encoding and exact float formatting. |
| 2 | M8/M9 queries and preparation | Continue aggregate/join/virtual-table operand binding, JSON cursor/path work and compact prepared plans. JSON/advanced-query gaps remain common workloads, not exceptions. |
| 3 | Existing M1–M7 gaps | Wide record encoding, generic bounded decoding, short endian conversion, owned cursor lifetime, long UTF-8 tail decoding and growing NORMAL WAL retain their original controls and targets. |

## Reproduction

Build and validate before timing; do not overlap tests/builds with measurements.
`tools/native/build.py` builds and fingerprints `api-benchmark.c` using the unmodified
amalgamation with `-O3 -DNDEBUG` and the retained FTS4/FTS5/RTREE definitions.

```sh
python3 tools/generate-inventories.py
python3 tools/native/build.py --validate-only
dotnet build -c Release --no-restore --disable-build-servers -m:1
dotnet test tests/PumaDB.Tests/PumaDB.Tests.csproj -c Release --no-build --no-restore --logger 'trx;LogFileName=m10-complete.trx'
DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.SqlBench -c Release --no-build --no-restore -- --api benchmarks/results/m10-api-local.json
```

The local ignored archives retain the binaries used for the recorded comparisons.
`m10-baseline` holds pre-M10 engine/harnesses; `m10-complete-controls` holds the same
harnesses with the final engine; `m10-complete` holds the final API harness. Compare
archived hashes before reuse. Rebuilding all harnesses and using identical copies
for both engines is necessary when reproducing on a fresh checkout.

```sh
python3 tools/run-m9-comparison.py --baseline artifacts/performance/m10-baseline --current artifacts/performance/m10-complete-controls --prefix m10-complete
python3 tools/run-m8-controls.py --baseline artifacts/performance/m10-baseline --current artifacts/performance/m10-complete-controls --prefix m10-complete-controls
python3 tools/run-m10-diagnostics.py --final
python3 tools/report-m10.py
```

`run-m10-diagnostics.py` without `--final` reproduces the earlier diagnostic archive
comparisons. Longer built-in runs use optional `PUMADB_BUILTINS_ONLY` and
`PUMADB_BUILTINS_SCALE`; defaults preserve the original fixtures. Preparation uses
the existing `PUMADB_PREPARE_ONLY` / `PUMADB_PREPARE_SCALE` controls. These warm,
local measurements do not qualify other platforms, cold caches or concurrency.
