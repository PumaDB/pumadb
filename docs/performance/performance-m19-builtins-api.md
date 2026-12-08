# M19.5–M19.6: built-ins and API performance

M19.5–M19.6 implementation, full-suite execution and performance qualification
are complete on local macOS. The separate M18 numerical gate remains open.
This report accompanies the
[implementation and source evidence](../testing/m19-builtins-api-implementation.md).
Measurements use local macOS arm64, Release .NET 10 and pinned SQLite 3.54.0.
The frozen starting engine is C147; the final candidate is C162,
`b02fab88cbda07ff1e0e05265f7ce8845b93e46b1f72ee79b37dd3471669031c`.

## Measurement contracts

Slowdown is managed median time divided by native median time. Two reversed
before/after process pairs retain each harness's original inputs, warmups,
seven-sample timing, ownership, WAL policy and result checks. Source, engine,
native helper and harness hashes are recorded. The only permitted helper drift
is the Tcl test observer, which none of the timed benchmark executables loads.
No test or build runs alongside acceptance timings.

The established **448** identities use the untiered runtime. The common-workload
watchlist uses the default runtime in separate processes; its short workloads
can include different tier-promotion states. Supplemental observations never
replace a full-inventory result. Counts are cumulative and require **both
unrounded ratios** to be strictly below each threshold. No frequency weighting
or geometric average substitutes for an individual slow scenario.

## Complete 448-scenario inventory

| Fresh matched macOS population / 448 | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: |
| C147 baseline | 74 | 162 | 262 | 335 | 440 |
| C162 current | **75** | **155** | **260** | **331** | **441** |

The M18 targets remain open: current shortfalls are **86** below 1.2× and **101**
below 1.6× against the required 241 / 361. There are eleven lost and four gained
<1.2× identities versus the matched baseline; none is replaced by a favorable
repeat. See the [scenario groups and movement ledger](performance-m19-builtins-c162-review.md),
all 448 timings (`docs/performance/performance-m19-builtins-c162-full01-scenarios.md`),
CSV (`benchmarks/results/m19-builtins-c162-times.csv`) and
machine review (`benchmarks/results/m19-builtins-c162-review.json`).
The full manifest retains 112 hashed raw reports. Historical data supplies only
the unchanged identity/group mapping, not the before/after timing values.

## Ordinary reads and writes

These values are from the original untiered 448 population. Each cell retains
both pairs; positive managed changes mean slower. Short and long indexed-write
fixtures remain separate in the full inventory.

| Scenario | Current slowdown × | Managed change % | Current B/op |
| --- | ---: | ---: | ---: |
| Prepared point lookup | 1.104 / 1.098 | −0.9 / −0.9 | 0.2 / 0.2 |
| Batched INSERT, NORMAL | 1.208 / 1.254 | +8.9 / +3.2 | 27.2 / 27.2 |
| Batched INSERT, FULL | 1.226 / 1.313 | +2.7 / +11.9 | 27.2 / 27.2 |
| Per-operation INSERT commit, NORMAL | 1.265 / 1.248 | +0.9 / −3.7 | 85.8 / 85.8 |
| Per-operation INSERT commit, FULL | 1.068 / 1.218 | +0.2 / +5.6 | 85.8 / 85.8 |
| Long indexed update, same rowid | 1.129 / 1.141 | +0.9 / −1.9 | 0 / 0 |
| Long indexed update, changed rowid | 1.212 / 1.228 | +0.1 / +1.0 | 0 / 0 |
| Long indexed update, interior pages | 1.088 / 1.115 | −1.4 / +0.3 | 97.4 / 97.4 |
| Long indexed update, moving rowids | 1.047 / 1.059 | −0.1 / +0.5 | 225.3 / 225.3 |
| Long indexed update, all values changed | 1.147 / 1.136 | −0.4 / −0.6 | 0 / 0 |

The 35 ordinary SQL/DML identities have no repeated >10% time or ratio alert;
all remain below 1.6×, and 21 are below 1.2×. Of 74 baseline identities below 1×,
69 stay below 1× and six others enter that band. The five lost cases are UTF-16LE
conversion, the short big-endian WAL checksum, core text, core numeric and
binding/column APIs. Their managed changes are −4.9/−0.6%, +0.02/+0.30%,
+1.7/+4.8%, −0.9/−0.3% and +6.8/+7.1%. Lost passes stay counted even when native
timing contributes more than managed cost to the changed ratio.

## Correctness work and costs

The new source schedules cover built-ins, malformed encodings, formatting,
numeric generators, API ownership, callbacks, limits and virtual-table planning.
Fixes follow the corresponding SQLite `func.c`, `utf.c`, `printf.c`, `expr.c`,
`select.c`, `where.c`, `trigger.c`, `vdbe*.c`, `vtab.c`, `btree.c` and WAL code.
Their complete source/assertion accounting is linked from the implementation
report; optional ABI and fault-injection boundaries are explicit.

- Valid SQL retains its original bytes without rescanning a long UTF-8 tail.
  Display decoding remains lazy only for malformed input. The earlier C148
  rescanning regression was removed before qualification.
- Length/type-only projections avoid loading unused overflow BLOB payloads.
  Stored NaNs still read their real eight-byte payload. Physical-byte observers,
  full-read positive controls and original native results distinguish saved I/O
  from missing work.
- Trigger planning callbacks belong to the actual outer prepared program;
  ordinary trigger caches retain their existing shared path. LIMIT/OFFSET
  consumption follows SQLite's preceding-constraint rules.
- RETURNING subqueries that read the mutation target observe each mutation;
  unrelated uncorrelated subqueries retain once-per-command evaluation.
- Owned BLOB expiration releases read/write leases while preserving raw range,
  read-only and result-code ordering. Snapshot cleanup preserves live readers.
- Actual sorted compound arms are prepared before execution. INTERSECT pays
  more preparation work and less execution/allocation work; both phases remain
  visible rather than deferring observable planner callbacks for a timing win.

## Default-runtime regression investigation

The C161 common checks repeat a roughly 10% table-scan and 17–28% R-tree-update
increase. Generated-code probes identify a concrete change: the rare BUSY retry
back edge made `Statement.Step()` compile as instrumented Tier0, with a
3,452-byte body and 432-byte stack frame, versus the earlier uninstrumented
1,872-byte body and 224-byte frame. This added profiling work to ordinary rows.

C162 retains the 16-retry bound using exception-path recursion under the same
connection lock. The hot body has no back edge; its initial generated code is
uninstrumented Tier0, 2,688 bytes with a 368-byte frame. All 4,433 core tests pass,
including callback-committed peer writes, schema reprepare, no duplicate mutation
evaluation and established read-snapshot controls. This diagnosis applies to
these inspected methods; it is not an assumed explanation for every noisy case.

The clean 28 common controls (`docs/performance/performance-m19-builtins-c162-common02-scenarios.md`)
show point-read managed changes of +0.2/+1.7%, scans +5.4/+2.9%, and changing
R-tree updates −9.4/−1.4%. All seven long indexed-update cases remain below 1.2×
SQLite, with changes between −8.4% and +2.3%. The first FTS5 update alert does
not repeat: the dedicated repeat (`docs/performance/performance-m19-builtins-c162-fts-repeat01-scenarios.md`)
instead flags term reads. Exact C162 FTS5 term timing changes from 3.382/3.529×
in the common run to 14.400/14.113× in the repeat; C147 itself changes from
14.510× to 3.405× between its first two common processes.

The identical C162 control (`docs/performance/performance-m19-builtins-c162-fts-identical01-scenarios.md`)
has matching engine/harness hashes and no repeated alert, with term reads in
the slower state. It does not cancel the paired flags or establish a particular
cause for those FTS transitions. Default-runtime FTS remains a watchlist;
there is no blanket regression-free claim for every runtime history.

## Full-sweep alert follow-ups

The 132-scenario repeat (`docs/performance/performance-m19-builtins-c162-flag-repeat01-scenarios.md`)
retains complete codec, API and FTS-lookup families. All seven primary flags
remain in the [review ledger](performance-m19-builtins-c162-review.md):

| Primary alert | Full-sweep current × | Follow-up / assessment |
| --- | ---: | --- |
| Alternating-NULL wide record encoding | 1.335 / 1.290 | Repeat 1.152/1.094×, managed −17.9/+4.3%; no repeated flag. Encoder and 312 B/op unchanged. |
| INTERSECT preparation | 2.578 / 2.555 | Retained preparation cost; execution improves, as detailed below. |
| Traced scan | 1.254 / 1.276 | Repeat 1.268/1.252×; managed +10.8/+6.0%, ratio +13.9/+14.3%. Retain as an optimization target. |
| Cold phrase | 2.367 / 2.382 | Repeat 2.111/2.059×, managed +17.7/−3.1%; no repeated flag. |
| Cold rank | 2.191 / 2.185 | Repeat 1.862/1.864×, managed −1.8/−2.4%. |
| Common term with OFFSET | 3.037 / 2.868 | Repeat 2.930/3.126×, managed +6.1/+7.0%; still a slow path. |
| Common rowid over segments | 1.782 / 1.676 | Repeat 1.781/1.532×, managed +14.4/−15.3%; no repeated flag. |

The repeat adds two alerts: exact-span varint encoding is 0.666/0.658×, with
managed +0.1/+12.9% and ratio +17.1/+14.3%; cold rare-term lookup is 3.020/3.053×,
with managed +41.5/+21.8%. These remain watchlist targets. No new algorithmic
cause has been established; they are not reported as resolved.

INTERSECT preparation allocates **11,064 versus 7,752 B/op** and takes
**39.0/41.0%** longer. Execution improves **9.8/11.1%**, to **0.479/0.478×** SQLite,
and allocates **23,040 versus 47,136 B/op**. The derived sum of separately measured
prepare plus one execution falls from **16.406/16.477 µs** to **16.157/16.108 µs**
(1.5/2.2%). This is not a direct end-to-end clock. Reduce binder allocations
while retaining preparation of the actual, observably owned merge plans.

## Supplemental original-size controls

The final pattern/spill receipt (`docs/performance/performance-m19-builtins-c162-safety01-scenarios.md`)
retains the original LIKE/GLOB inputs, fast-pattern controls and full 75,000-row
sort under the 1-MiB managed memory budget. Native creates the identical seeded
WAL image for both engines; complete typed hashes and row counts are checked.
Preparation and execution remain separate. The first attempt used a DELETE-mode
seed and failed before timing; it has no qualification credit.

The complete sort remains approximately 11× SQLite and allocates approximately
228 MB per execution. It needs a second merge pass at the existing budget;
SQLite's sorter has its own PMA minimum. Neither input size nor memory limits
were relaxed. This is a retained optimization target, not a new regression
resolved by weakening the original status/row checks.

Its only repeated alert is fast GLOB preparation by ratio (+10.0/+12.1%);
managed changes are +5.9/+0.5%. Original pathological LIKE/GLOB inputs, fast
execution and the full spill have no repeated >10% managed-time increase.

## Remaining optimization priorities

1. Reduce compound/JSON virtual-table preparation allocations without changing
   xBestIndex order or invalidation. JSON each/tree/filtered-key preparation
   remains 5.27–5.91× in the full inventory.
2. Reduce traced-row context/dispatch while preserving trigger/nested SQL and
   exact text ownership. Traced scans remain about 1.25–1.28× and 49.28 B/op.
3. Investigate cold FTS and default-runtime transitions with separate first-use,
   tier and GC evidence. Do not replace cold ownership measurements with warm ones.
4. Reduce FTS5 mutation/maintenance representation work: INSERT remains
   7.06/6.98×, DELETE 5.90/6.03×, and maintenance update-batch 6.89/6.74×.
   Preserve rollback, commit/flush and final-state verification.
5. Reduce full external-sort allocation and merge passes at the existing budget,
   retaining all 75,000 rows and actual spill counters.

The seventh full-inventory scenario above 5× is generic shared-owner churn,
56.61/56.39×. It remains a labelled ownership-contract diagnostic; this work
does not replace its contract with a cheaper native-pointer lifetime.

## Evidence and remaining work

The chronological implementation report preserves every intermediate checkpoint,
failure and corrected fixture. In particular, receipt 494 overlapped a Python
control run, and C162 common receipt 643 overlapped a five-second large-ledger
diff. Both retain raw results but receive no acceptance timing credit.

Complete parity execution passes **413,993 tests / 1,043 skips / zero failures**;
all 398,317 recorded source/manual owners reconcile. The implementation record
and population comparison (`artifacts/m19-builtins-api/population-683.json`)
explain the two resolved backup placeholders, two new ABI-only exclusions,
three corrected byte-batch test names and updated private-graph work description.
Windows and Linux were not rerun for these local changes; M19.14 retains
platform qualification. The M18 numerical goals remain open independently of
completing the M19.5/M19.6 test-porting scope.
