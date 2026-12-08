# M19.13 performance controls and public companions

The FTS5 column-boundary fix preserves the matched common-path performance gate: **no repeated >10% slowdown** in the 28 established macOS controls. All 84 recorded managed allocation/GC counters are unchanged. The new complete public workloads reveal additional costs, recorded separately below.

These are **28 controls, not a fresh 448-scenario sweep**. The original 448 identities and counts are unchanged; M19.14 owns complete-suite and three-platform qualification. Slowdown always means PumaDB elapsed time divided by SQLite elapsed time.

## Matched common-path measurements

Host: macOS 26.6.2 arm64, .NET SDK 10.0.401/runtime 10.0.12, pinned SQLite 3.54.0 enabled profile. The same frozen SQL harness and native libraries run both engines with tiered compilation disabled. Each family retains its existing 3/4 warmups and seven alternating native/managed pairs. Two fresh processes run per family, reversing family order in the second sweep. Correctness campaigns, trace qualification and discovery finished before these measurements.

Engine hashes: before `b48ccc269a9d6fa5502a8fd74deca401a44eb65e1622ef3534a3caabb0e59c26`; after `df5d6002ff85e35691f243724a47a0ffaa4e056527ad2cdc78cd7770827b965f`. The baseline is the immediate pre-fix engine retained by the Tcl workloads, not an older milestone artifact.

Before manifest (`benchmarks/results/m19-reconcile-before-manifest.json`) and after manifest (`benchmarks/results/m19-reconcile-after-manifest.json`) retain binary/source hashes, raw report hashes, times, allocations and dispersion. Counts use the median of the two process-level slowdown ratios. Thresholds are cumulative.

| Threshold | Before, of 28 | After, of 28 |
| --- | ---: | ---: |
| <1× | 1 | 1 |
| <1.2× | 11 | 11 |
| <1.6× | 16 | 16 |
| <2× | 22 | 22 |
| <5× | 28 | 28 |

Per-process after counts are **1/11/16/22/28** and **1/11/17/22/28**. Requiring both processes to clear each threshold gives **1/11/16/21/28**. Aggregate execution straddles 1.6×; top-100 execution and RTREE point lookup straddle 2×. These boundary movements are visible rather than counted as durable improvements.

| Scenario | Before, repeats 1 / 2 | After, repeats 1 / 2 | Median ratio change |
| --- | ---: | ---: | ---: |
| prepare finalize / NORMAL | 1.100× / 1.175× | 1.140× / 1.180× | +1.9% |
| prepared primary key lookup / NORMAL | 1.157× / 1.173× | 1.177× / 1.164× | +0.5% |
| batched insert / NORMAL | 1.243× / 1.331× | 1.265× / 1.253× | -2.2% |
| batched insert / FULL | 1.288× / 1.241× | 1.244× / 1.222× | -2.5% |
| single insert commits / NORMAL | 1.262× / 1.274× | 1.273× / 1.295× | +1.2% |
| single insert commits / FULL | 1.070× / 1.054× | 1.107× / 1.074× | +2.6% |
| indexed update same rowid / NORMAL | 1.151× / 1.201× | 1.151× / 1.171× | -1.3% |
| indexed update changed rowid / NORMAL | 1.239× / 1.270× | 1.228× / 1.241× | -1.6% |
| indexed update interior pages / NORMAL | 1.125× / 1.147× | 1.150× / 1.142× | +0.9% |
| indexed update moving rowids / NORMAL | 1.095× / 1.080× | 1.078× / 1.094× | -0.1% |
| indexed update all values changed / NORMAL | 1.156× / 1.184× | 1.158× / 1.175× | -0.2% |
| indexed update interior all values changed / NORMAL | 1.174× / 1.163× | 1.162× / 1.181× | +0.3% |
| update with unaffected index / NORMAL | 1.361× / 1.327× | 1.386× / 1.347× | +1.7% |
| query scan / prepare | 1.662× / 1.670× | 1.655× / 1.721× | +1.3% |
| query scan / execute | 0.769× / 0.805× | 0.768× / 0.745× | -3.8% |
| query aggregate / prepare | 2.610× / 2.754× | 2.829× / 2.777× | +4.5% |
| query aggregate / execute | 1.587× / 1.624× | 1.643× / 1.589× | +0.6% |
| query sort top100 / prepare | 2.154× / 2.113× | 2.151× / 2.069× | -1.1% |
| query sort top100 / execute | 1.914× / 1.930× | 1.892× / 2.016× | +1.7% |
| query join / prepare | 4.639× / 4.577× | 4.563× / 4.575× | -0.9% |
| query join / execute | 2.216× / 2.241× | 2.312× / 2.268× | +2.8% |
| fts4 / term / memory | 1.983× / 2.152× | 1.954× / 1.992× | -4.6% |
| fts4 / update-changing / memory | 1.023× / 1.072× | 1.046× / 1.085× | +1.7% |
| fts5 / term / memory | 2.517× / 2.553× | 2.510× / 2.421× | -2.7% |
| fts5 / update-changing / memory | 1.159× / 1.201× | 1.182× / 1.180× | +0.1% |
| rtree / range / memory | 1.817× / 1.826× | 1.869× / 1.767× | -0.2% |
| rtree / point / memory | 1.968× / 1.943× | 2.090× / 1.973× | +3.9% |
| rtree / update-changing / memory | 1.832× / 1.857× | 1.859× / 1.849× | +0.5% |

The two observations exceeding a 5% ratio-change watch threshold do not repeat:

- Aggregate preparation, first process: ratio +8.38%, managed time +1.49%, native time −6.36%; second process ratio +0.86%. Most of the first ratio change comes from the native denominator.
- RTREE point lookup, first process: ratio +6.17%, managed time +11.38%, native time +4.91%, with higher dispersion on both providers. The second process has managed time −0.05% and ratio +1.54%. The FTS5 auxiliary boundary is not on the RTREE path.

No common-path optimization is claimed from these small movements. Existing >2× median controls remain aggregate preparation, top-100 preparation, join preparation/execution and FTS5 term lookup; RTREE point lookup also has a >2× median in this measurement.

## Complete original public workloads

These correctness companions preserve full source populations and compare content, ordered results where required, duplicate rows, storage types, stage completion and integrity. Their timings use instrumented invocation paths and include cold/default-runtime effects; some ran alongside correctness campaigns. They are diagnostic ratios, not the established 448 identities, paired regression estimates or substitutes for the common-path gate.

### Tcl schedules

These receipts use the frozen pre-fix engine. They do not exercise the changed FTS5 auxiliary API. Native and managed schedule paths have different Tcl/IPC instrumentation; full-schedule elapsed time is reported without attributing the difference to engine speed. All original loops and populations are retained.

| Source | Stages | NORMAL, native / PumaDB seconds | NORMAL ratio | FULL, native / PumaDB seconds | FULL ratio |
| --- | ---: | ---: | ---: | ---: | ---: |
| `speed1` | 23 | 497.787 / 140.400 | 0.282× | 461.079 / 151.278 | 0.328× |
| `speed1p` | 23 | 47.043 / 136.102 | 2.893× | 50.342 / 111.385 | 2.213× |
| `speed2` | 30 | 1015.513 / 247.289 | 0.244× | 952.014 / 236.879 | 0.249× |
| `speed3` | 4 | 1.763 / 3.138 | 1.781× | 1.356 / 3.037 | 2.240× |
| `speed4` | 11 | 40.587 / 45.528 | 1.122× | 39.875 / 47.619 | 1.194× |
| `speed4p` | 14 | 28.188 / 73.159 | 2.595× | 30.828 / 66.020 | 2.142× |

### C/generated SQL companions

These final receipts use the fixed engine and the ordered-result oracle. Every captured expanded SQL call executes; replay does not preserve the original C prepared-statement reuse timing. The native C program and its original verification are retained as separate evidence. SQL PRNG fixtures are paired explicitly.

| Workload | Stages / SQL calls per policy | NORMAL, native / PumaDB ms | NORMAL ratio | FULL, native / PumaDB ms | FULL ratio |
| --- | ---: | ---: | ---: | ---: | ---: |
| speedtest1, default size-100 mix1 | 85 / 644,440 | 6119.453 / 23862.002 | 3.899× | 5709.704 / 22536.146 | 3.947× |
| wordcount, all 28 variants | 28 / 1,903,962 | 4361.858 / 9878.761 | 2.265× | 4190.539 / 9097.023 | 2.171× |
| Fossil startup + separate ALTER fixture | 3 / 142 | 8.618 / 240.893 | 27.952× | 15.150 / 249.330 | 16.458× |
| Full 100 MB JSON/JSONB generator | 3 / 7,329 | 1033.064 / 2550.087 | 2.468× | 1127.243 / 2543.810 | 2.257× |

[Companion qualification](../../tests/PumaDB.SqliteParityTests/UpstreamM19/companion-qualification.json) pins every original/capture/worker/native input and all observations. See the [coverage report](../testing/m19-permutations-reconciliation.md) for exact populations, adaptations and boundaries.

### Matched key-value and floating-point diagnostics

The full new 26-case workload was repeated quietly in four fresh untiered processes: before, after, after, before. The frozen test assembly is identical, and each engine is the same pre-fix/current binary used above. All **104 executions pass**. The diagnostic report (`artifacts/m19-reconcile/companion-watch/diagnostics.json`) retains all raw ticks and ratios; the run manifest (`artifacts/m19-reconcile/companion-watch/manifest.json`) pins engines, test assembly and execution order.

KV uses the original 1,000 × 10,000-byte data population, 1,000 operations, 1 MB pager cache, one transaction, reused statements/BLOB handles and the original random-key generator. Full stored data and integrity are checked after each case. Operation timing excludes setup, assertions, commit and write readback. The native provider always runs first, and the managed file is copied from the native seed; neither OS-cache equivalence nor steady-state warmup is claimed. Consequently these ratios expose diagnostic costs but need the controlled follow-up below for regression attribution.

| Scenario | Before, repeats 1 / 2 | After, repeats 1 / 2 |
| --- | ---: | ---: |
| FP full generator(Full) | 1.411× / 1.422× | 1.468× / 1.447× |
| FP full generator(Normal) | 1.540× / 2.744× | 1.560× / 1.549× |
| Full,asc,blob=False,write=False | 2.137× / 2.417× | 2.697× / 2.054× |
| Full,asc,blob=False,write=True | 1.706× / 2.051× | 1.930× / 1.827× |
| Full,asc,blob=True,write=False | 4.711× / 8.371× | 5.219× / 5.079× |
| Full,asc,blob=True,write=True | 1.435× / 1.284× | 1.411× / 1.444× |
| Full,desc,blob=False,write=False | 11.000× / 10.795× | 10.929× / 11.054× |
| Full,desc,blob=False,write=True | 3.557× / 3.459× | 3.556× / 3.520× |
| Full,desc,blob=True,write=False | 15.188× / 17.448× | 17.167× / 16.670× |
| Full,desc,blob=True,write=True | 1.327× / 3.674× | 3.347× / 3.287× |
| Full,random,blob=False,write=False | 13.387× / 16.396× | 16.254× / 15.456× |
| Full,random,blob=False,write=True | 6.065× / 6.489× | 6.470× / 6.666× |
| Full,random,blob=True,write=False | 21.165× / 11.704× | 17.029× / 21.419× |
| Full,random,blob=True,write=True | 5.938× / 6.336× | 7.359× / 8.093× |
| Normal,asc,blob=False,write=False | 7.769× / 7.597× | 7.798× / 7.675× |
| Normal,asc,blob=False,write=True | 5.634× / 5.459× | 5.189× / 5.508× |
| Normal,asc,blob=True,write=False | 7.237× / 6.749× | 6.901× / 7.117× |
| Normal,asc,blob=True,write=True | 1.504× / 1.689× | 1.619× / 1.549× |
| Normal,desc,blob=False,write=False | 10.931× / 9.576× | 10.346× / 10.985× |
| Normal,desc,blob=False,write=True | 3.461× / 3.398× | 3.627× / 3.560× |
| Normal,desc,blob=True,write=False | 17.562× / 20.227× | 17.705× / 16.779× |
| Normal,desc,blob=True,write=True | 2.833× / 3.456× | 3.344× / 3.634× |
| Normal,random,blob=False,write=False | 20.643× / 16.066× | 15.524× / 11.902× |
| Normal,random,blob=False,write=True | 6.023× / 6.997× | 7.482× / 6.401× |
| Normal,random,blob=True,write=False | 26.624× / 24.202× | 18.330× / 17.396× |
| Normal,random,blob=True,write=True | 4.995× / 7.692× | 7.752× / 5.258× |

### Investigation of random BLOB writes

The complete 26-case process history flagged FULL random BLOB writes in both repeats: slowdown changed from **5.938/6.336× to 7.359/8.093×**, with managed operation time +13.5%/+27.3%. That observation is retained; the absence of a common-path flag does not dismiss it.

A separate six-case BLOB-write run used before/after/after/before fresh processes and the same full data/operation populations. All **24 executions pass**. Focused results (`artifacts/m19-reconcile/companion-watch/focused-diagnostics.json`) and manifest (`artifacts/m19-reconcile/companion-watch/focused-manifest.json`) retain the selection, hashes and raw timings. The first selection attempt ran 24 cases because the VSTest filter overrode NUnit `Where`; its count assertion rejected that receipt. The final run uses only NUnit selection and verifies exactly six cases per process.

| BLOB write scenario | Before, repeats 1 / 2 | After, repeats 1 / 2 |
| --- | ---: | ---: | ---: |
| Full,asc | 1.350× / 0.868× | 1.358× / 1.387× |
| Full,desc | 3.128× / 3.094× | 3.103× / 3.184× |
| Full,random | 6.015× / 5.332× | 5.652× / 5.706× |
| Normal,asc | 3.553× / 3.623× | 3.685× / 3.531× |
| Normal,desc | 3.243× / 3.105× | 3.216× / 3.079× |
| Normal,random | 5.751× / 6.699× | 6.739× / 5.894× |

The FULL random-write median ratio is **5.674× before / 5.679× after**; managed operation time improves by **8.55% / 1.42%** in the two pairs. The earlier loss does not reproduce in this isolated history. No >10% ratio or managed-time loss repeats across the six controls. NORMAL random writes vary in opposite directions (+12.9%/−13.5% managed time); FULL ascending writes have a one-process native-denominator outlier, with managed time changing −0.5%/+4.1%.

This supports a process/cache/I/O-history-sensitive diagnostic, not a confirmed regression caused by the FTS5 bounds check. It does not establish the exact cause of the original timing movement. The BLOB paths are unchanged and do not invoke that auxiliary API. A dedicated warmed/cache-controlled benchmark is needed before attributing these large absolute gaps or promising an improvement.

## Remaining optimization targets

1. **Small-cache large-value access.** The complete KV controls show persistent costs in descending/random SQL reads and BLOB reads/writes, even on the pre-fix engine. Source inspection finds that [`BlobHandle.Reopen`](../../src/PumaDB/Api/Database.Maintenance.cs) creates a new payload locator; [`TablePayload.Locate`](../../src/PumaDB/Storage/BtreePayload.cs) allocates a visited-page set, searches from the root, decodes nodes and validates a complete overflow map. SQLite [`blobSeekToRow`](../../vendor/sqlite/source/src/vdbeblob.c) reuses a prepared VM and its B-tree cursor. Reusable cursor/payload state and range-aware overflow work are candidates. Their contributions have not been profiled here; cycle detection, pre-write validation, rollback and handle-expiration contracts must survive any change.
2. **Cold schema and SQL preparation.** The complete Fossil/ALTER companion has a 16.46–27.95× diagnostic gap, while the established join/aggregate preparation controls remain >2×. Separate first-use JIT, schema parsing, dependency rebuilding and storage access before selecting an optimization. The C companion is small in absolute time (about 241–249 ms PumaDB); its cold ratio is not steady-state execution throughput.
3. **Full expanded SQL schedules and tail ownership.** The size-100 mix1 replay is about 3.9× and wordcount about 2.2×. The replay prepares each expanded SQL call; preserve separate native-C prepared reuse measurements in future work. [`Database.Execute`](../../src/PumaDB/Api/Database.cs) repeatedly prepares the remaining UTF-8 batch tail. Investigate owned-tail conversion and schema/compiler work with SQLite's incremental preparation path as the comparison. This pass removes redundant whole-tail tokenization only in the Tcl test worker by reusing the parsed first token; production SQL/tail contracts remain intact.
4. **JSON and floating-point conversion.** Full JSON/JSONB generation and mutation is 2.26–2.47× in the correctness companion. The complete 641,600-input floating-point cycles remain about 1.4–1.6× in quiet paired controls. Profile parsing/conversion, indexing and ownership independently; keep every original input and exact value check.
5. **Timing controls before optimization.** Give the KV/primitive companions explicit cold versus warm histories, reversed provider order, equivalent OS-cache preparation, repeated batches and allocation/I/O counters. Keep them separate from the original 448 census until a deliberate benchmark contract is adopted. Preserve the current faster scan path, point reads and indexed writes as regression controls.

All applicable new correctness tests pass, and the established common-path gate passes. Large pre-existing public-workload costs remain visible here. M19.14 retains fresh full-suite execution and final synchronous 448-scenario confirmation on macOS, Windows and Linux; this report does not claim those runs.
