# M21.0–M21.1: fresh baseline and experiment gates

Completed locally on macOS on 2026-11-02. **No engine optimization or default
memory-policy change is included.** This establishes the evidence and admission
rules for M21.2 onward. The [448-case ledger](performance-m21-foundation-ledger.md)
and [12 experiment contracts](performance-m21-experiments.md) replace historical
estimates with current measurements, ownership limits and explicit stop criteria.

## Original 448 scenarios

Slowdown is managed median time / native SQLite median time. Both independent,
unrounded ratios must be strictly below a threshold. Counts are cumulative,
unweighted and retain the complete original population.

| macOS sweep | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: |
| Retained M20 | 72 | 163 | 261 | 331 | 440 |
| **Fresh M21** | **74** | **152** | **255** | **328** | **441** |
| Gained / lost passes | 5 / 3 | 3 / 14 | 3 / 9 | 5 / 8 | 1 / 0 |

The disjoint bands are 74 below 1×, 78 at 1–<1.2×, 103 at 1.2–<1.6×,
73 at 1.6–<2×, 113 at 2–<5× and seven at ≥5×. The goals remain **241 below
1.2× and 361 below 1.6×**, needing **89 and 106 net additional passes**.
Even moving all 73 cases at 1.6–<2× below 1.6× would leave 33 necessary gains
among cases currently ≥2×, assuming no losses. A hypothetical uniform 20% cut
would yield 240/328 passes at 1.2×/1.6×; 30% would yield 281/370. Those are
arithmetic sensitivities, not predicted improvements.

All 448 cases completed twice, in 46 family processes producing 56 raw reports.
Complete scenarios and absolute timings (`docs/performance/performance-m21-baseline-macos-scenarios.md`),
summary (`benchmarks/results/m21-baseline-macos-summary.json`),
manifest (`benchmarks/results/m21-baseline-macos-manifest.json`) and
ledger JSON (`benchmarks/results/m21-foundation-ledger.json`) retain every
ratio, time, allocation, contract caveat, workload identity and threshold loss.
No companion, runtime variant or larger-budget row contributes to these counts.

## Frozen inputs and historical reconciliation

The initial checkout was clean at `84fd3b0997c075264b443a1db39d2c835fcb53ce`.
The engine SHA-256 is
`06b81f475e3112e4a29c8b3e1b322af45836094bec2d4a7fbe6ca653d5365ea0`,
**identical to the M20 engine**. Six frozen benchmark executables, native
libraries/helper sources, SQLite build metadata and 438 source/configuration
inputs are preserved. The provider control binaries are separately frozen.
See the source manifest (`benchmarks/results/m21-start-source-manifest.json`)
and archive provenance (`artifacts/performance/m21-start/provenance.json`).

Host: macOS 26.6.2 arm64, SDK 10.0.401, runtime 10.0.12. The original population
uses `DOTNET_TieredCompilation=0`; default-runtime observations remain separate.
The sandbox denied the hardware `sysctl` probe; provenance records that limitation
instead of inventing a CPU identifier. Native SQLite is pinned 3.54.0, source ID
`2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`.
Its complete compile options and hashes, including enabled FTS4/5, RTREE, math
and percentile functions, remain in provenance. Existing fixture page/cache,
WAL, durability, warmup, consumption and native-reference policies are unchanged.

Historical count changes therefore cannot be credited to new code. The ledger
retains **39 repeated >5% flags**, including **15 >10%** and **two >30%**, based
on managed time or ratio. A new 202-case matched calibration (`benchmarks/results/m21-historical-calibration-review.json`)
ran the affected codec, VFS, pager, SQL, query, FTS lookup and maintenance families
in AB/BA order using identical M20/M21 engine and harness bytes. **None of the
15 historical >10% flags reproduced as a repeated >5% flag in that calibration.**
Six different >5% flags occurred, one exceeding 10% in ratio (`common-desc-column`),
demonstrating remaining measurement/history sensitivity. All observations stay
visible; the calibration does not replace favorable or unfavorable primary rows.

| Matched common controls | Cases | Repeated >5% flags | Disposition |
| --- | ---: | ---: | --- |
| Engine, original untiered runtime | 28 | 0 | No flagged change |
| Engine, default runtime | 28 | 2 | Scan/join ratio flags; managed time stayed within −2.89% to +1.82% |
| Synchronous provider, default runtime | 13 | 0 | No flagged change |
| Synchronous provider, untiered | 13 | 1 | `open-memory` +12.48/+15.60% time with identical bytes; follow-up +2.63/+0.35% |
| Provider untiered follow-up | 13 | 1 different flag | FULL 50-write transaction ratio +5.43/+8.78%; managed +6.03/−1.46%, not a repeated time loss |

The default engine scan/join ratios moved because native denominators moved,
without corresponding managed slowdowns. The provider open flag did not repeat;
the precise runtime/history cause is not established. These are baseline
calibrations, **not a waiver for later causal regressions**. Raw controls:
engine untiered (`benchmarks/results/m21-common-untiered-review.json`),
engine default (`benchmarks/results/m21-common-default-review.json`),
provider untiered (`benchmarks/results/m21-provider-common-untiered-manifest.json`),
provider default (`benchmarks/results/m21-provider-common-default-manifest.json`),
provider follow-up (`benchmarks/results/m21-provider-common-untiered-followup-manifest.json`).

## What the profiles support

Eight separate processes use the engine's existing conditional work/preparation
counters; three additional allocation/thread traces use the original engine.
Uninstrumented baseline timing remains authoritative. Work totals include
setup/warmups, phase clocks are instrumented, allocation ticks are sampled, and
macOS thread samples have safepoint bias. Inclusive totals overlap and are not
exclusive CPU percentages. The probe receipt (`benchmarks/results/m21-foundation-probes-jobs.json`)
and trace receipt (`benchmarks/results/m21-foundation-profiles-jobs.json`)
record commands, settings and inputs.

| Candidate order | Current evidence | Consequence |
| --- | --- | --- |
| 1. Preparation facts and metadata | 107 cases; 65 miss 1.6×. Across 2500 warm join prepares: loop planning 11.50 ms, name resolution 4.06 ms, AST construction 1.25 ms. `json_each`: 10.34 / 7.98 / 1.65 ms. Sampled allocation attributes about 46.97 MiB to `PlanAccess`, 25.82 MiB to tokenization and 18.71 MiB to `QueryMetadata`. | Start with repeated pure planning/binding work. Existing metadata/source-prefix reuse is already present. A full semantic-parser rewrite is a later feasibility question. |
| 2. Cold FTS iteration and admission | Common-large-cold 3.511/3.512×; indexed prefix 3.175/3.298×. Cold probes: 613,230 leaf advances, 599,990 key comparisons, 600,000 position bytes validated/admitted, zero content reads. Trace leaf samples include `Cursor.Next` and `Eof`; rowid/offset arrays dominate sampled allocations. | Compare cursor and completion/admission work with native FTS5. Encoded position caching already exists; more capacity cannot remove a genuine first miss. Protect fast warm/reverse paths. |
| 3. Execution layout and JSON reuse | Join execution 2.359/2.333×, scan 0.760/0.791×. Query process: 333,899 owned rows, 4,337,753 decoded fields, 850,197 sort comparisons. Built-ins: 41.89 MB JSON parsed, 160.33 MB copied, 663,471 cache hits; parity JSON has no hits. | Reuse private execution facts/scratch within existing owners; distinguish changing inputs from hot JSON. Preserve the already-faster scan and callback ownership. |
| 4. RTREE node work | Range 1.763/1.697×; seven of ten cases miss 1.6×. Probe: 339,880 cache hits, zero evictions, 156,744 B peak charge, 4,836,420 coordinate reads, 93,930 shadow writes. | A modest local improvement has useful threshold opportunity. Defer cache widening for these fixtures; measure acquisition/publication instead. |
| 5. FTS pending representation | Memory insert 6.930/6.985×. Write trace includes about 12.09 MiB of sampled sorted-tree node allocations, 11.69 MiB strings and 6.30 MiB position arrays. Long update-batch remains 7.177/7.164×. | High potential, greater implementation risk. Compare a coherent append representation with native FTS5 hash entries; do not retain graph-plus-adapter state. |
| 6. Merge, storage and callback targets | Completion companions remain around 1.9–2.2×; storage historical movement is noisy. 67/69 primitive controls already pass 1.6×, and 35/35 ordinary SQL/DML controls do. | Require concrete attribution and consumer wins; protect common operations before chasing subsystem ratios or small primitive gains. |

These rankings combine shared impact, absolute work, threshold opportunity and
state/complexity risk. Each [experiment record](performance-m21-experiments.md)
names current C#/pinned SQLite locations and previous optimizations or failed
pilots, so completed work is not proposed again. No measured gain is claimed
for a candidate that has not been implemented.

## First use, first row and deferred work

The isolated lifecycle harness adds clocks around the existing first prepares
without changing fixture work or warmups. It records 63 workloads in two AB/BA
pairs under each runtime policy: first prepare, first complete execution/reset,
then repeated throughput. These are first uses of that SQL in original family
order, **not a fresh process for every SQL**. `json_each` also has separate
single-workload clean-process controls. Source overrides and binary hashes are
retained in lifecycle provenance (`artifacts/performance/m21-first-prepare-harness/provenance.json`).

| Default runtime, current-role observations | First prepare managed / native ms, run 1 | Run 2 | Prepare ratios 1 / 2 |
| --- | ---: | ---: | ---: |
| Scan | 31.0572 / 0.0827 | 26.2350 / 0.1152 | 375.54× / 227.73× |
| Join | 8.2394 / 0.0106 | 8.1010 / 0.0110 | 777.30× / 736.45× |
| `json_each` | 11.3083 / 0.0151 | 11.5305 / 0.0151 | 748.89× / 763.61× |
| `json_tree`, after earlier JSON work | 0.1092 / 0.0184 | 0.1115 / 0.0124 | 5.93× / 8.99× |

These very large first-use ratios have tiny native denominators and include
managed lazy setup/JIT. Untiered first scan preparation is about 82 ms, join
25.5 ms and `json_each` 34 ms. They expose a real startup cost but do not describe
steady throughput. The clean-process JSON observations retain unfavorable
results too. Exact first-prepare/first-complete costs and allocations are in
untiered lifecycle (`benchmarks/results/m21-lifecycle-untiered-cold-summary.json`),
default lifecycle (`benchmarks/results/m21-lifecycle-default-cold-summary.json`),
isolated untiered JSON (`benchmarks/results/m21-isolated-json-untiered-manifest.json`)
and isolated default JSON (`benchmarks/results/m21-isolated-json-default-manifest.json`).

Existing query diagnostics add 32 first-row/full-consumption companions twice.
The 1 KiB forced-spill sort/top-K cases remain approximately 91×/296× against
SQLite's independently configured working set; 16 MiB companions are about
1.94–1.97×/2.60–2.64×. These deliberately different memory contracts are outside
the 448. Their result is not a reason to silently enlarge an original budget.
First-row run 1 (`benchmarks/results/m21-query-first-row-1.json`) and
run 2 (`benchmarks/results/m21-query-first-row-2.json`) preserve native
allocator high-water, managed allocation, sampled retained heap and full output.

| Other separate companion | Ratios, run 1 / 2 | Why retain it |
| --- | ---: | --- |
| Fixed 64-operation WAL/NORMAL update, prepared | 1.415 / 1.401× | Identical WAL starting history; checkpoint outside the operation batch is explicit |
| Same WAL/FULL, prepared | 1.278 / 1.226× | Durability control without an adaptive operation count |
| Merge request 1 | 1.376 / 1.486× | A short request can appear much better than completion |
| Merge to completion, request 16 | 1.924 / 1.921× | Actual step/byte/leaf counts and final checksum remain visible |
| Completion without intervening geometry probes | 1.972 / 1.953× | Measures probe-history sensitivity |
| Resume a native-written merge | 2.156 / 2.140× | Continuation/interoperability control |
| Longer FTS update-batch, memory | 7.177 / 7.164× | Includes roughly 7 ms GC pause in each observation; no forced-GC timing cleanup |
| Longer FTS WAL update-batch, NORMAL | 5.808 / 5.836× | Complete mutation history and post-operation state |

All two-run inputs are under `m21-fixed-wal-*`, `m21-completion-*`,
`m21-wal-lifecycle-*` and `m21-long-gc-*`, linked by the
companion receipt (`benchmarks/results/m21-foundation-companions-jobs.json`).
The longer GC series keeps original cases, uses four times the operation count
within the existing fixture, and records GC, WAL sizes, file/chunk capacities
and active heap-index rentals. It is not pooled into the original population.

## Memory, lifetime and capacity observations

The new mode of the existing `PumaDB.FtsOwnership` diagnostic runs in a fresh
process for each backend/configuration. It uses the frozen engine and native
SQLite allocator/status API. All **26 histories** passed row-count/checksum,
nested rollback, constraint/malformed-JSON failure, integrity and close-release
checks. Four statements per connection are active together; FTS borrowers stay
active across cache churn. On reset, active borrower and JSON entry counts return
to zero. On disposal, measured owner charges and native SQLite allocations return
to zero. Nine additional memory/NORMAL/FULL FTS4/5/contentless histories passed
flush-under-savepoint rollback and data/integrity checks; pending/undo/savepoint
counts return to zero on commit.

The reference memory profile explicitly selects **483 cache pages, 2 MiB query
and 1 MiB undo**, matching the page count on native SQLite. The public pager
default remains **128 pages**. These diagnostic configurations neither describe
one universal library default nor replace the varied explicit budgets in the
original 448 scenarios.

| Reference memory profile, connections | Managed process allocation MiB | Sampled managed heap peak MiB | Managed RSS peak MiB | Native SQLite allocator high-water MiB | Native-process RSS peak MiB |
| --- | ---: | ---: | ---: | ---: | ---: |
| 1 | 28.92 | 8.55 | 79.92 | 1.72 | 53.84 |
| 8 | 198.78 | 55.99 | 112.06 | 13.00 | 72.05 |
| 64 | 1557.15 | 451.24 | 317.52 | 103.24 | 180.34 |

At 64 connections the pressure profile allocates 4308.03 MiB over its complete
history, versus 1557.15 MiB at reference budgets, although sampled peak heap falls
to 334.87 MiB. Lower retention can therefore increase allocation/spill churn.
The 1/8/64 native in-memory pager companions retain similar sizes under tiny
cache targets: dirty/live in-memory databases cannot be interpreted as an
enforced disk-cache memory cap.

One reference-profile managed connection has 741,376 B pager charge, a 7,196 B
completed common FTS cache entry, about 79,604 B FTS cache charge after churn,
30,360 B RTREE cache and four JSON entries with 4,372 B input/parsed payload.
Nested updates retain 634,880 B private undo plus 96 FTS undo entries. Active
borrowers are reported separately from admission charges. Larger 8192-row
capacity fixtures exercise exact pager targets of 1,978,368 / 3,956,736 /
7,913,472 B. The 2/4/8 MiB sorter and 1/2/4 MiB undo ladders also run; neither
automatically eliminates spill in this wide fixture. See the
memory manifest (`benchmarks/results/m21-memory-manifest.json`) and
[budget contracts](performance-m21-experiments.md#measured-ownership-baseline-and-budget-matrix).

Measurement limits matter here. Forced GC occurs **only in untimed ownership
snapshots**; its collection/pause counts are not normal application GC behavior.
The 25 ms heap/RSS sampler is a lower bound and can miss short peaks. Managed
heap includes harness/results/runtime and returned pools; allocator capacity,
resident memory and logical cache charge are different quantities. Post-disposal
retained process heap is 4.53/17.87/72.69 MiB for 1/8/64 managed connections.
That residual is recorded, not asserted to be either an engine leak or entirely
reusable pool storage. Free global pool inventory is not attributed by these
probes; future retention proposals must measure it when relevant. The long-GC
series separately measures live private-file/WAL chunk capacities and active
pool rentals, including 458,752 B of chunks for a 436,752 B WAL in an update
sample. Managed VFS native mappings are zero in this particular memory matrix;
native SQLite current/high-water bytes are measured independently, not inferred
from managed allocation counters. No memory figure alone qualifies a speedup.

## Completion, verification and next boundary

The qualification receipt (`benchmarks/results/m21-foundation-qualification.json`)
verifies input/report hashes, 448 identities/counts, controls, all memory
histories and companion completion. The old planning inventory still validates
against its 168 historical raw inputs. M21.0's four tasks and M21.1's five tasks
are complete; implementation and platform qualification remain in M21.2 onward.

Two tooling attempts are preserved explicitly: the first nine-history launch
used an incorrect output-directory path and ran no tests; the corrected launch
passed. The first trace launch could not bind a diagnostic IPC socket inside the
sandbox; the permitted local profiling run completed all three traces. Neither
attempt is discarded or mistaken for an engine test failure. All builds and
timed jobs ran serially. Minimum recorded free space was **24.93%**, above the
20% guard; no remote host was used. The production engine/provider and original benchmark
sources remain unchanged, so broad platform/unit reruns were not needed for
this diagnostic/documentation slice.

Reproduction/verification commands:

```sh
python3 tools/report-m21-planning.py --check
python3 tools/report-m21-foundation.py --check --verify-current
python3 tools/verify-m21-foundation.py --check
```

`--verify-current` confirms this unchanged checkout; omit it when verifying the
archived foundation after later engine implementation. Existing launch commands,
runtime settings, source overrides and saved launcher versions are in the job
receipts. Use fresh result prefixes/directories for another measurement series;
never overwrite the baseline or replace it with a favorable follow-up.
