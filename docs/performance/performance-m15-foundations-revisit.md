# M15.0–M15.4: measured revisit

Local macOS / Apple M4 Max, .NET 10.0.12 Release, 2026-10-18. The native reference
remains the pinned SQLite 3.54.0 build. Production execution is managed; native
SQLite is the differential/performance reference.

This pass retains bounded-varint improvements, direct planner expression and
predicate comparison, and deferred trigger execution frames. It rejects changes
that regress other controls or offer no material benefit. Public ownership,
full-SQL/tail behavior, malformed-input checks and WAL durability are preserved.

The starting source is `a46b845` (`M15.9-12`), rebuilt as `88f19a22`. The final
ordinary Release engine is `4897aa56` (C11). Every candidate has an immutable
archive under `artifacts/performance/m15-revisit-*`; shortened hashes here are
expanded in the manifests. The harnesses are byte-identical within each pair,
native helpers are unchanged, and all CPU-heavy work runs serially.

Slowdown means managed median / native SQLite median. Original fixture sizes,
two independently launched pairs, reversed engine order, checksums, plans,
allocations and raw samples remain available in the
[complete scenario inventory](performance-m15-revisit-completion-scenarios.md).
Longer batches, instrumentation and native-owned controls retain separate labels.

## Current qualification

The final C11 qualification contains **448 scenarios and 112 hashed raw reports**.
Counts are cumulative and require **both unrounded paired ratios** to be strictly
below the threshold; they include labelled diagnostic and ownership controls and
have no workload-frequency weighting.

| Threshold | Paired starting engine | Final C11 engine |
| --- | ---: | ---: |
| <1.2× | 155 / 448 | **151 / 448** |
| <1.6× | 214 / 448 | **215 / 448** |
| <2.0× | 272 / 448 | **278 / 448** |

At 1.2×, another ten cases cross the threshold between runs and 287 exceed it in
both. A case below 1.2× also counts below 1.6× and 2.0×. Both M15 reporting tools
now include these counts in Markdown, JSON and console summaries for future runs.
Counts use the entire final matrix; targeted follow-ups do not replace individual
results with more favorable samples.

The below-1.2 count drops despite the verified gains. Seven previously qualifying
cases move above/cross the boundary, and three newly qualify. The losses include
near-threshold unchanged text/DML paths and variable generated transfer; the new
qualifiers include the restored trigger path. The large planner improvements
mostly remain above 2×, so threshold counts alone conceal their effect. The
[raw before/after inventory](performance-m15-revisit-completion-scenarios.md)
retains both absolute timing and ratios rather than treating counts as a score.

| Scenario | Starting slowdown × | Final slowdown × | Managed-time change |
| --- | ---: | ---: | ---: |
| Packed record-header varint encode | 1.58 / 1.50 | 1.36 / 1.28 | −13.0% / −10.9% |
| Packed record-header varint decode | 2.72 / 2.65 | 2.64 / 2.65 | −5.6% / −1.7% |
| Exact-span varint decode | 1.79 / 2.23 | 1.72 / 1.93 | −4.1% / −12.7% |
| Dense 143-column owned record encode | 1.10 / 1.19 | 1.199 / 0.978 | +0.6% / −12.6% |
| Alternating-NULL 143-column encode | 1.01 / 1.00 | 1.07 / 1.11 | +1.0% / +10.4% |
| Dense opposite-endian UTF-16 conversion | 1.35 / 1.19 | 1.35 / 1.32 | +0.5% / +1.0% |
| Hot owned page lease | 1.82 / 1.91 | 1.89 / 1.93 | +13.3% / −0.1% |
| NORMAL 300 commits | 1.67 / 1.67 | 1.69 / 1.70 | +1.0% / +18.9% |
| NORMAL 3,000 commits | 1.65 / 1.64 | 1.64 / 1.62 | −0.9% / −1.3% |
| Table seek, native caller storage | 1.37 / 1.45 | 1.35 / 1.28 | +4.3% / −0.7% |
| Table scan, native caller storage | 1.58 / 1.74 | 1.50 / 1.67 | −7.4% / −3.5% |
| Table scan, native-owned control | 0.55 / 0.60 | 0.55 / 0.62 | −4.1% / +8.6% |
| Index-prefix seek, native caller storage | 1.41 / 1.36 | 1.40 / 1.40 | −14.5% / +2.4% |
| Index-prefix seek, native-owned control | 1.15 / 1.12 | 1.13 / 1.12 | −1.2% / −0.5% |
| Full owned UTF-8 SQL/long tail, autocommit | 2.62 / 2.69 | 2.65 / 2.69 | −0.4% / +20.8% |
| Join prepare | 9.45 / 8.87 | 7.76 / 7.57 | **−17.5% / −17.8%** |
| Covering-range prepare | 3.28 / 3.45 | 2.28 / 2.46 | **−31.4% / −30.4%** |
| Expression-index prepare | 3.44 / 3.37 | 2.26 / 2.41 | **−24.1% / −31.4%** |
| Partial-index prepare | 3.69 / 3.61 | 2.90 / 2.92 | **−19.4% / −21.1%** |
| OR/IN prepare | 3.47 / 3.51 | 2.46 / 2.40 | **−30.3% / −31.4%** |
| JSON each prepare | 10.40 / 10.20 | 9.62 / 10.01 | −6.4% / −2.3% |
| JSON tree prepare | 9.22 / 9.11 | 8.62 / 8.93 | −4.1% / −4.1% |
| Trigger/audit insert | 1.66 / 1.76 | **1.08 / 1.07** | **−38.4% / −48.3%** |

The independently isolated trigger checkpoint measured a steadier **36–38%** gain;
the full matrix's second baseline was slower. Use the paired raw values rather
than combining the best measurements. No storage rewrite was retained, so storage
movement in this table is control behavior, not a claimed improvement.

## Implementation checkpoints

| Candidate | Change and comparison | Decision |
| --- | --- | --- |
| C1 `318e1970` | Compact full-width varint decode; original mixed immediate encode/decode regressed 15–20%, exact-span immediate pairs 11–14%. | Reject decoder. |
| C2 `f54ea3a8` | Scalar `ulong` temporaries remove redundant ARM64 zero extensions; explicit bounded three-byte writes avoid length classification. Packed-header encoding improves 10–11%; exact-span decoding improves about 4%. | Retain. |
| C3 `60a00acd` | Fixed stack scratch for opposite-endian text, 27 original value cases. Only 1–2% movement. | Reject extra stack use. |
| C4 `db882da7` | Cold varint throw helpers change inlined caller code shape; mixed/exact immediate pairs regress 12–29%. | Reject. |
| C5 `2a030885` | An additional resident array reference avoids part of public lease span access. Hot-read improvement is only about 2%; public lease allocation is unchanged. | Reject additional retained state. |
| C6 `f1cbfaae` | Public cursor local-row rewrite and forced advancement inlining. Caller-buffer scan rises from 0.346–0.348 ms to 0.369–0.370 ms. | Reject 6–7% scan deterioration. |
| C7 `6a1a6c37` | Replace lexical-scope weak tables with consolidated scope state. Join preparation does not improve and allocation rises 16 B/prepare. | Reject; retain useful lifetime tests. |
| C8 `041b98b5` | Compare ordinary expression trees directly; walk partial-index predicates without recursive iterator/array/string construction. Join preparation improves 9–10%, allocation 22,034 → 18,472 B. | Retain. |
| C9 `c879bb59` | Direct AND-term traversal in ordinary/virtual constraints; direct first-OR search preserves term order. Join allocation 18,472 → 16,744 B, timing improves about 2% in both pairs. | Retain allocation reduction and simpler traversal. |
| C10 `cfe3a37b` | Avoid unused virtual access objects and nullable-array/LINQ dependency traversal. Join improves another 5–6%, allocation 16,744 → 16,152 B. | Retain after schema-heavy follow-up. |
| C11 `4897aa56` | Acquire row-dependent trigger insert frames when the trigger fires, after preflight compilation. Audit inserts improve 36–38%, 856 → 50 B/row, 1.73–1.78× → 1.07–1.13×. | Retain; full correctness suites pass. |

Each candidate has a corresponding `benchmarks/results/m15-revisit-cN-manifest.json`
and summary. C10's first 142-case run flagged the held-read, owned-UTF-8,
24-index preparation control. A fresh 44-case original-count comparison had no
flags; the flagged case improved 2.6–3.3% in managed time. Its earlier samples
remain in `m15-revisit-c10` and `m15-revisit-c10-followup`.

## M15.0: historical attribution

Four historical engines were authenticated against their recorded binary hashes,
then imported with the same current harnesses/native helpers. Each adjacent
comparison contains all ten original DML controls, ordinary FTS5 deletes and
contentless delete commits, in two reversed pairs. Imports explicitly say when
the historical source snapshot is unavailable; current source hashes are never
attached to an older binary.

| Checkpoint | Trigger audit × | Ordinary FTS5 delete × | Contentless delete commits × |
| --- | ---: | ---: | ---: |
| M11 optimization 5, `69653785` | 0.99 / 1.05 | 7.85 / 7.44 | 2.78 / 2.74 |
| Parity-port baseline, `7ff3eb01` | 1.69 / 1.77 | 10.05 / 10.40 | 4.86 / 7.23 |
| Added parity features, `02263ddf` | 1.81 / 1.71 | 9.92 / 10.26 | 5.72 / 7.51 |
| Pre-M15, `f2d5591f` | 1.70 / 1.67 | 10.32 / 10.13 | 4.96 / 5.57 |
| C10 | 1.78 / 1.73 | 6.79 / 7.00 | 2.47 / 2.41 |
| C11, trigger-isolation run | 1.13 / 1.07 | 6.82 / 6.76 | 2.44 / 2.44 |

Rows summarize adjacent comparisons, not a single simultaneous six-engine run.
Raw evidence is in the four `m15-revisit-history-*-manifest.json` files and C11's
paired checkpoint (`benchmarks/results/m15-revisit-c11-summary.json`).
The first interval reproduces trigger managed-time growth of 72–76%, ordinary
FTS5 delete growth of 31–33%, and much more variable contentless delete growth.
Subsequent parity-feature additions do not reproduce the original trigger/delete
increase. This narrows the inherited change to the original parity-port interval.

The trigger cause is verified in code and by the isolated fix. The parity port
added `PrepareDmlTriggers` before mutation, correctly ensuring that invalid trigger
bodies fail before any trigger side effect. `TriggerInputRegisters.TryCreate`
needs the firing row's table layout; preflight has no `OLD`/`NEW` rows. Caching the
failed frame attempt permanently routed subsequent fires through generic DML,
adding roughly 807 B per audit row. The original preflight remains. Compilation
now marks row-dependent frames as deferred; the first actual fire creates them
with its own pseudo-row layout. Unsupported shapes retain generic execution.
Recursive calls still own separate frames, and reuse clears values after firing.
This follows the separation between retained subprograms in
[trigger.c](../../vendor/sqlite/source/src/trigger.c) and execution frames in
[vdbe.c](../../vendor/sqlite/source/src/vdbe.c).

The earlier M15 extension work already recovers the FTS cases: the matched
pre-M15 → C10 comparison reduces ordinary delete time 33% and contentless delete
commit time 66–67%. The parity-port diff also added native mapping memory-pressure
accounting; that is a plausible contributor to the volatile contentless GC
behavior, **not an isolated causal measurement**. Removing that accounting would
weaken native-memory management. Precise historical FTS/GC attribution remains
open even though current timings recover the earlier loss.

## M15.1: primitives

[SqliteVarint](../../src/PumaDB/Core/SqliteVarint.cs) retains the unrolled bounded
design of the existing port, compared with `sqlite3GetVarint` and `putVarint64` in
[util.c](../../vendor/sqlite/source/src/util.c). The three-byte write checks the
entire destination first; scalar reads still handle truncated, noncanonical and
ninth-byte cases. No trusted-input decoder substitutes for the public contract.
Native differential tests and all 69 original primitive scenarios cover the change.

The baseline and current ARM64 disassemblies are retained under
`artifacts/performance/m15-revisit-varint-*.asm`. Wider temporaries remove
redundant zero extensions; the rejected compaction/throw-helper experiments show
why fewer source operations or smaller helper methods do not guarantee a faster
inlined caller. Trusted-fixture diagnostics still leave packed decode well above
target, so caller span construction alone does not explain that gap.

Dense and alternating wide records, NULL-heavy records, short text, comparisons
and both checksum invocation contracts remain controls. The fixed-stack text
trial did not justify retention. Remaining targets are generic mixed/exact-span
decode, packed serial-type decoding and dense opposite-endian conversion.

## M15.2–M15.3: storage and cursors

The review compares [PageCache](../../src/PumaDB/Storage/PageCache.cs),
[PagePager](../../src/PumaDB/Storage/PagePager.cs) and B-tree cursors with
`sqlite3PcacheFetchFinish`, `sqlite3PagerGet`, `walFrames` and
`sqlite3BtreeNext`/move-to routines in the pinned source.

Public page leases retain a distinct 24-byte owner and atomic pin/release. A lease
may outlive cache eviction and be released from another thread; pooling it or
removing the atomics would change that contract. Internal bounded borrowing and
caller-range copying already avoid this owner. The additional array-reference
trial does not materially improve the public path. Growing-WAL commits still
pay writer locking, private undo publication and two pathname identity checks.
Those checks, FULL syncs and conservative PSOW padding remain intact.

Public table cursors own returned payloads; the native caller-buffer and native
malloc/free controls answer different questions. The attempted local-row/inlining
rewrite worsened scans and was reverted. Index-prefix search still pays comparator
setup, header interpretation, ancestor traversal and resident-version validation.
Removing validation is not justified by a fast resident-page fixture: tiny caches,
overflow, writes between steps and snapshot changes remain supported.

No cache, pager, VFS or B-tree production change from these rejected trials is
retained. Further work should target internal metadata/reference reuse and seek
setup with those lifetime and mutation tests intact.

The forwarding VFS diagnostic matches all eight before/after counter sets and
WAL sizes exactly. The 300-commit NORMAL case retains 600 pathname identity checks,
901 shared-memory lock/unlock calls, 300 gathered WAL writes and one initialization
WAL sync. The read phase allocates 24 B/lease; commit allocates about 57 B per
transaction in this diagnostic. These are managed forwarding counts, not measured
native syscalls. The original 300/3,000-commit timings, checkpoint-inclusive cases
and native-default/conservative FULL controls remain the acceptance measurements.

## M15.4: preparation

The retained planner changes follow direct AST comparison in `sqlite3ExprCompare`
and direct term splitting in `sqlite3WhereSplit`, rather than constructing textual
signatures and recursive iterator objects for each index candidate. Existing
source-locality and collation guards remain. Argument counts and literal
boundaries are compared structurally, also fixing an ambiguity where a comma
inside a literal could collide with a different function-argument list.

The preparation allocation trace falls from approximately **3.526 GB to 2.585 GB**
across the same expanded join workload. Sample-attributed recursive AND iterators
fall **347.4 MB → 28.8 MB**, strings **269.0 MB → 49.2 MB**. Ordinary uninstrumented
join allocation is **22,034 → 16,152 B/prepare**, a 26.7% reduction. The recorded
sampler allocation quanta are estimates, not exact sizes for each sampled type.

The before/after sampled-thread traces contain 1,420/1,147 preparation samples,
but roughly 81% of exclusive samples land in the GC poll worker. macOS safepoint
bias and inlining prevent interpreting that as an exclusive CPU distribution.
Inclusive/exclusive counts and allocation stacks are preserved; the first,
allocation-only trace correctly reports zero CPU samples. See the
[diagnostic tool](../../tools/PumaDB.PreparationProfile/README.md).

Build-only phase markers now separate name resolution from loop planning.
They confirm that the join still has 47 source-expression visits, four access
candidates and five metadata-row arrays per prepare. The changes reduce temporary
representations, not those counts. Next address source/dependency binding and
layout-safe planning metadata reuse; access-path objects are now a larger share
of remaining allocation. A broad weak-table scope rewrite showed no timing gain
and was rejected.

| Instrumented join phase | Before µs / B per prepare | After µs / B per prepare |
| --- | ---: | ---: |
| Name resolution | 9.563 / 1,353.5 | 9.498 / 1,353.5 |
| Loop planning | 20.134 / 16,392.8 | 17.377 / 10,506.2 |
| Query binding | 3.368 / 1,168.1 | 3.241 / 1,168.1 |

Counters and phase timers themselves add considerable work; these values must not
be added to or substituted for ordinary Release timings. The separately archived
longer controls (`docs/performance/performance-m15-revisit-long-scenarios.md`) have no repeated
>10% regression flags: join preparation is 7.21 / 7.46×, JSON each 10.27 / 9.80×,
JSON tree 8.66 / 8.32× and core text 3.39 / 3.38×. Direct eight-byte checksums are
approximately 1.00× in either byte order, alongside the original delegate controls
at 1.34–1.35×.

The full owned UTF-8 SQL/tail path still decodes the complete input. SQLite's
consumed-statement pointer contract does not make discarding the managed SQL tail
valid. No ownership shortcut is retained. Long batches supplement every original
string/UTF-8, held-read/autocommit, quoted-semicolon and full-SQL control.

## Correctness and acceptance discipline

The final ordinary build has zero warnings/errors. **3,566 engine tests and
13,611 imported parity tests pass, with 188 existing skips.** Nine new cases cover
expression-index argument/literal distinctions, lexical scope across automatic
reprepare, correct nested trigger pseudo-row layouts and validation before any
trigger callback side effect. Existing native varint, corruption, cache-pressure,
savepoint, schema-invalidation and reentrant callback regressions also pass.

The investigation rule remains >10% deterioration in either managed time or
slowdown in both independent pairs. Both metrics matter: a faster native sample
can worsen the ratio while managed time is unchanged. An isolated follow-up does
not erase the first result, change fixture sizes or relax the <1.2× target.
CPU, GC, I/O and single-cold-operation variability must be reported separately.

The C10 full matrix flagged cold descending FTS LIMIT and nonempty generated
transfer. The full-family follow-up did not repeat the FTS time regression
(−12.1% / +1.7%). Transfer time changed +7.9% / −15.3%, while native time fell
11.7% / 29.6%, so its ratio flag persisted. Several backup ratio flags also arose
without a repeated >10% managed-time increase. Those reports retain GC collection
and pause samples, and remain separate from final-engine qualification.

The final C11 full matrix flags `rare-cold` (+21.5% / +11.6% managed time) and
`generated_transfer_resident` (+14.2% / +48.8%). The 61-case full-family follow-up
does not repeat either in both pairs: rare cold +12.3% / −24.1%, resident transfer
+29.8% / −3.5%. Resident transfer's first follow-up native time also grows 52.9%;
its ratio improves 15.1% / 8.8%. This is not evidence of a 30–49% engine regression.
The follow-up instead flags `common-limit-deleted` (+56.3% / +12.3%), whose final
matrix time had improved 8.9% / 9.4%.

The final nine-case original-fixture confirmation includes rare/cold/deleted/
descending FTS, a fast cached control, and four generated-transfer controls.
**It has no repeated >10% time or ratio flags.** Deleted cold LIMIT changes
+8.7% / −8.5%, rare cold +7.1% / −6.6%, resident transfer +2.9% / −7.3%, nonempty
transfer +5.5% / +2.2%. Transfer allocation decreases 296 B/operation; cold FTS
allocation decreases 936 B/query. No rows, GC policy, ownership, timing region or
fixture sizes were changed to obtain those confirmations. Cold-operation timing
is still noisy, and a small transfer cost below the 10% investigation threshold
is not ruled out. These follow-ups investigate the flags; they do not overwrite
the final 448-case inventory or establish universal absence of regressions.

The earlier M15.9–M15.12 default-runtime RTREE startup regression is still an open
qualification item. This revisit does not replace it with untiered or longer-warmup
results. No whole-engine or all-platform <1.2× claim is made.


## Runner noise budgets and next work

The same-machine baseline's between-run spread is `100 × (max / min − 1)`.
These are observations across scenarios, not confidence intervals or added
allowances on the 1.2× goal:

| Cohort | Cases | Managed-time spread, median / p90 | Slowdown spread, median / p90 |
| --- | ---: | ---: | ---: |
| Primitives | 69 | 1.0% / 5.8% | 1.7% / 18.7% |
| VFS, pager and B-tree | 37 | 1.7% / 6.2% | 1.6% / 8.8% |
| Preparation | 107 | 1.7% / 6.4% | 2.4% / 7.9% |
| Single cold FTS operations | 32 | 5.0% / 16.4% | 4.5% / 11.9% |
| Backup/transfer/maintenance | 12 | 4.8% / 14.9% | 4.7% / 10.3% |

Use **7% as a provisional timing-resolution budget** for steady managed batches
on this runner: a smaller timing-only change needs additional original-condition
pairs or independent causal evidence. This budget is based on the observed
managed-time p90 spread; it is not a claim that native denominators are equally
stable. Substantial changes should still target >10% improvement. The unchanged
regression trigger is >10% deterioration in time **or ratio** in both pairs.
Cold, GC-sensitive and I/O-heavy cohorts retain that trigger, but require a fresh
original-family comparison and raw sample/GC/latency review before attribution.
If another comparison remains inconsistent, report uncertainty and keep the gate
open. Do not discard slow samples, replace cold measurements with warm loops,
weaken FULL, or qualify a case by rounding 1.20 down. Track allocation and retained
memory separately. Recalibrate these budgets on another runner or runtime.

The next order of work combines shared-path relevance with measured excess time;
there is no measured production-frequency distribution to justify a weighted
whole-engine score. Excess below is final managed minus native time, normalized
by the harness's declared operation count. Different operation units must not be
summed.

| Priority | Target and current slowdown | Excess time per operation | Next source comparison / constraint |
| --- | --- | ---: | --- |
| 1 | Join and JSON preparation, 7.57–10.01× | Join 9.04–9.20 µs/prepare; JSON 9.95–11.59 µs/prepare | `resolve.c` / `where.c`: bind source/dependency information once; preserve lexical scopes, candidate source order and statement-owned metadata. Five candidate metadata arrays and 47 source visits remain verified targets. |
| 1 | General query execution, join 2.84–2.88× | 110–111 µs/query in this fixture | `vdbe.c` / `wherecode.c`: execution-owned operands/rows and iteration. This is outside the M15.0–4 implementation slice but a larger end-to-end cost than tiny primitive ratios. |
| 1 | FTS5 / RTREE inserts, 9.67–9.71× / 6.72–6.88× | 4.44–4.53 / 6.98–7.16 µs/row | Extension write kernels, shadow dispatch and physical representation; retain M15.9–11 coverage. Historical FTS/GC attribution remains separate. |
| 2 | NORMAL 300-commit path, 1.69–1.70× | 3.67–4.46 µs/commit | `walFrames`, pager commit phases and private undo publication; preserve observed locks, identities, WAL bytes and durability. |
| 2 | Owned UTF-8 SQL/long tail, 2.65–2.86× | About 0.94–1.11 µs/prepare for the non-property-read autocommit control | `prepare.c` / `tokenize.c`: input conversion and owned storage; retain complete SQL/tail/Unicode behavior. |
| 2 | Index-prefix search, 1.40× | 34 ns/seek | `sqlite3VdbeRecordCompareWithSkip` and B-tree move-to: comparator/header setup, ancestor/reference reuse with mutation and snapshot guards. |
| 3 | Hot public page lease, 1.89–1.93×; caller-storage table scan, 1.50–1.67× | About 4 ns/lease; 4–5 ns/scanned row | Minimize lookup/copy setup; preserve cross-thread atomic release and ownership controls. Avoid a new owner representation without a measured gain. |
| 3 | Packed-header decode, 2.64–2.65×; exact-span decode, 1.72–1.93× | Sub-nanosecond excess per normalized harness operation | ARM64 caller disassembly and `sqlite3GetVarint`; keep the original distributions, immediate encode/decode controls and public bounds contract. Small normalized timings require cautious interpretation. |

M15.1–4 numerical acceptance remains open. The measured fixes close the inherited
trigger issue, improve primitive encoding and remove planner allocation; they do
not qualify every common scenario below 1.2×. M12 portability, M13 release and M14
async development remain separate from this local macOS pass.

## Reproduction and evidence

The evidence index (`benchmarks/results/m15-revisit-evidence.json`) authenticates
the final source/binaries, all candidate/history/full/follow-up reports, diagnostic
artifacts and test results. Its source list refers to the ordinary C11 build;
instrumented diagnostic engines and older binary-only imports are explicitly
separate. Large trace/disassembly/test files stay under local `artifacts/`; their
hashes and derived reports are recorded in the index.

```sh
python3 tools/run-m15-foundations.py \
  --baseline artifacts/performance/m15-revisit-baseline \
  --current artifacts/performance/m15-revisit-c11 \
  --prefix NEW-UNUSED-PREFIX
python3 tools/report-m15-foundations.py --prefix NEW-UNUSED-PREFIX \
  --title 'M15.0–M15.4 revisit: complete scenario inventory' \
  --overview performance-m15-foundations-revisit.md
```

Use a fresh prefix; the runners refuse to replace evidence. Run benchmarks,
builds, tests and profiler sessions serially. Final original-count evidence is
`m15-revisit-completion`; `m15-revisit-final` is the earlier C10 checkpoint and
must not be mistaken for C11. Follow-ups are `m15-revisit-completion-followup`
and `m15-revisit-completion-confirmation`. Longer/direct-call controls are
`m15-revisit-long`, phase diagnostics `m15-revisit-phases-before/after`, and
forwarding VFS counters `m15-revisit-pager-diagnostic`. The profile README records
exact capture/analyzer commands and the safepoint limitation.
