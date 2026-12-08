# M15.5–M15.8: measured revisit

Local macOS / Apple M4 Max, .NET 10.0.12 Release, 2026-10-18. Native SQLite
remains the pinned 3.54.0 reference; production execution remains managed.
The starting source is `0050f3d` (`M15.0-4 round 2`). Candidate binaries and
their source/build provenance are frozen under `artifacts/performance/m15-query-revisit-*`.

Slowdown means managed median / native SQLite median. Two separately launched
pairs reverse engine order; every pair uses identical harnesses and unchanged
native helpers. CPU-heavy builds, tests and measurements run serially. The
original 448 scenarios retain their fixture sizes, operations, phases, ownership
contracts and native plans. Supplemental diagnostics never replace those cases.

## Complete qualification

**448 original scenarios, 112 hashed raw reports**, from the fresh paired starting engine to C7.
Counts are cumulative and require both unrounded ratios to be strictly below the threshold.
Every case counts equally, including labelled diagnostic and ownership contracts.

| Threshold | Paired starting engine | Current C7 |
| --- | ---: | ---: |
| <1.2× | 147 / 448 | **156 / 448** |
| <1.6× | 216 / 448 | **214 / 448** |
| <2× | 278 / 448 | **276 / 448** |

At 1.2×, 285 cases exceed the threshold in both pairs and seven cross it.
The starting counts are from this paired run, not the previous historical report.
Follow-ups retain separate labels and never replace rows to improve these counts.
The higher below-1.2 count coexists with two fewer cases below 1.6 and 2.0;
threshold crossings and variable native/storage timing must not be mistaken for
uniform engine improvement.

Every original scenario, timing, allocation and ratio (`docs/performance/performance-m15-query-revisit-completion-scenarios.md`).

| Original family | Cases | <1.2× | <1.6× | <2× |
| --- | ---: | ---: | ---: | ---: |
| m1-codecs (all) | 69 | 59 | 67 | 68 |
| m2-vfs | 10 | 6 | 6 | 7 |
| m3-pager-basic | 5 | 1 | 3 | 5 |
| m3-savepoints | 1 | 1 | 1 | 1 |
| m3-pager | 13 | 9 | 10 | 13 |
| m4-btree | 6 | 4 | 5 | 6 |
| m4-indexes | 1 | 0 | 1 | 1 |
| m4-indexes-owned | 1 | 1 | 1 | 1 |
| m5-prepare | 44 | 12 | 30 | 36 |
| m6-execution | 7 | 7 | 7 | 7 |
| m7-dml | 10 | 10 | 10 | 10 |
| m7-dml-long | 7 | 6 | 7 | 7 |
| m7-maintenance | 5 | 5 | 5 | 5 |
| sql | 6 | 4 | 6 | 6 |
| queries | 38 | 3 | 6 | 12 |
| builtins | 60 | 4 | 9 | 21 |
| api | 14 | 4 | 6 | 11 |
| extensions | 39 | 1 | 2 | 13 |
| fts-maintenance | 12 | 0 | 0 | 2 |
| fts-lookup | 49 | 13 | 13 | 19 |
| fts-merge | 11 | 0 | 2 | 5 |
| parity-functions | 28 | 6 | 9 | 12 |
| parity-maintenance | 12 | 0 | 8 | 8 |

## Original M15.5–M15.8 scenarios

Both numbers are independent pair 1 / pair 2. Managed-time change compares each
current process with its paired starting process; negative means faster.
Preparation is explicitly labelled and never combined with execution.

| Family / scenario | Starting slowdown × | Current slowdown × | Managed time change % |
| --- | ---: | ---: | ---: |
| queries / aggregate / execute | 2.168 / 2.165 | 2.172 / 2.228 | +0.7 / -0.6 |
| queries / sort_top100 / execute | 2.773 / 2.819 | 2.728 / 2.778 | -1.4 / -2.7 |
| queries / join / prepare | 7.241 / 7.394 | 7.750 / 7.392 | +1.7 / -4.3 |
| queries / join / execute | 2.824 / 2.973 | 2.868 / 2.869 | +0.9 / -2.8 |
| queries / left_join / execute | 4.439 / 4.502 | 4.601 / 4.378 | -1.2 / -1.6 |
| queries / full_join / execute | 1.598 / 1.610 | 1.655 / 1.611 | +0.5 / -0.5 |
| queries / covering_range / execute | 2.403 / 2.308 | 2.453 / 2.428 | +5.4 / +5.2 |
| queries / correlated_subquery / execute | 2.361 / 2.367 | 2.323 / 2.267 | -0.6 / +0.9 |
| queries / derived_table / execute | 2.945 / 2.813 | 2.761 / 2.804 | -3.0 / -4.8 |
| queries / cte_materialized / execute | 2.304 / 2.203 | 2.215 / 2.168 | -0.8 / -1.3 |
| queries / recursive_cte / execute | 1.541 / 1.610 | 1.526 / 1.608 | -1.1 / -1.9 |
| queries / window_rank / execute | 1.515 / 1.528 | 1.743 / 1.560 | +12.3 / +2.7 |
| queries / window_frame / execute | 1.191 / 1.153 | 1.393 / 1.191 | +16.2 / +1.5 |
| builtins / core_text / execute | 1.010 / 1.038 | 1.080 / 1.012 | -0.6 / -1.6 |
| builtins / core_numeric / execute | 0.997 / 1.143 | 0.985 / 0.983 | -1.1 / -10.0 |
| builtins / unicode / execute | 1.424 / 1.468 | 1.398 / 1.504 | -0.7 / -2.8 |
| builtins / format_real / execute | 2.277 / 2.300 | 2.243 / 2.239 | -0.9 / -1.2 |
| builtins / date_parse / execute | 1.614 / 1.597 | 1.622 / 1.544 | +0.6 / -1.8 |
| builtins / json_text_extract / execute | 1.823 / 1.794 | 1.810 / 1.777 | +1.1 / +2.3 |
| builtins / jsonb_extract / execute | 1.476 / 1.495 | 1.515 / 1.526 | -0.7 / -1.3 |
| builtins / jsonb_construct / execute | 2.649 / 2.523 | 2.573 / 2.580 | -1.2 / -0.1 |
| builtins / json_patch / execute | 2.808 / 2.793 | 2.845 / 2.804 | +1.1 / -1.5 |
| builtins / json_window / execute | 2.241 / 2.320 | 2.239 / 2.274 | +0.8 / +0.2 |
| builtins / json_each / prepare | 9.870 / 9.767 | 9.641 / 9.742 | +0.6 / +0.8 |
| builtins / json_each / execute | 2.979 / 2.965 | 2.967 / 2.897 | -0.0 / -1.1 |
| builtins / json_tree / prepare | 8.679 / 8.555 | 8.888 / 8.677 | +0.8 / -0.2 |
| builtins / json_tree / execute | 1.917 / 1.980 | 1.906 / 1.935 | +0.5 / +2.2 |
| builtins / jsonb_each / execute | 2.743 / 2.743 | 2.743 / 2.794 | +0.0 / -1.0 |
| api / scalar_callback | 1.601 / 1.685 | 1.596 / 1.660 | -3.6 / +0.9 |
| api / aggregate_callback | 2.764 / 2.815 | 2.486 / 2.567 | -8.9 / -8.6 |
| api / window_callback | 1.791 / 1.774 | 1.736 / 1.685 | -3.0 / -5.5 |
| api / custom_collation_sort | 2.333 / 2.419 | 2.353 / 2.419 | +0.6 / -2.0 |
| api / bind_and_columns | 0.966 / 0.989 | 0.888 / 0.949 | +6.6 / -2.1 |
| api / column_metadata | 0.285 / 0.309 | 0.299 / 0.287 | -5.7 / +0.9 |
| api / trace_scan | 1.162 / 1.112 | 1.147 / 1.142 | -7.5 / +3.5 |
| api / progress_scan | 1.002 / 1.081 | 1.123 / 1.063 | +3.1 / +0.7 |
| api / client_data | 1.460 / 1.442 | 1.483 / 1.546 | -5.7 / +3.2 |
| api / format_helper | 1.494 / 1.652 | 1.543 / 1.500 | +4.0 / -8.5 |
| api / custom_collation_distinct | 2.997 / 3.039 | 3.051 / 2.972 | +2.1 / -3.9 |
| api / scalar_callback_scan | 1.731 / 1.635 | 1.702 / 1.685 | -0.9 / -1.5 |
| api / multiple_window_callbacks | 1.655 / 1.656 | 1.622 / 1.710 | -1.2 / +0.4 |
| api / custom_collation_partitions | 1.523 / 1.522 | 1.678 / 1.538 | +7.1 / +2.8 |
| parity-functions / math_numeric / execute | 1.144 / 1.138 | 1.153 / 1.168 | +0.0 / +0.2 |
| parity-functions / math_transcendental / execute | 1.355 / 1.348 | 1.346 / 1.392 | +1.6 / -0.4 |
| parity-functions / median_unsorted / execute | 1.235 / 1.235 | 1.205 / 1.208 | -1.9 / -1.4 |
| parity-functions / median_table_scan / execute | 1.482 / 1.441 | 1.388 / 1.354 | -7.5 / -5.9 |
| parity-functions / median_covering_filtered / execute | 2.837 / 2.838 | 2.739 / 2.764 | -2.5 / -2.6 |
| parity-functions / median_distinct / execute | 1.082 / 1.081 | 1.068 / 1.072 | -1.6 / -0.2 |
| parity-functions / median_expression / execute | 2.352 / 2.351 | 2.166 / 2.190 | -7.4 / -8.7 |
| parity-functions / median_index_range / execute | 2.384 / 2.250 | 2.358 / 2.299 | -1.5 / +1.6 |
| parity-functions / aggregate_covering_control / execute | 1.677 / 1.652 | 1.688 / 1.700 | +0.8 / +0.8 |
| parity-functions / percentiles_unsorted / execute | 0.842 / 0.805 | 0.730 / 0.726 | -12.8 / -10.9 |
| parity-functions / percentiles_grouped / execute | 0.949 / 0.979 | 0.914 / 0.911 | -7.9 / -6.2 |
| parity-functions / median_sliding_32 / execute | 0.644 / 0.649 | 0.679 / 0.668 | +3.1 / +3.0 |
| parity-functions / percentiles_sliding_128 / execute | 0.730 / 0.735 | 0.762 / 0.773 | +2.4 / +5.2 |
| parity-functions / json_filtered_key / execute | 3.217 / 3.098 | 3.195 / 3.044 | +1.0 / -0.8 |
| parity-maintenance / backup_same_4096 | 1.031 / 1.414 | 1.398 / 1.237 | -17.9 / -5.2 |
| parity-maintenance / backup_1024_to_4096 | 2.514 / 2.626 | 2.839 / 2.588 | +7.5 / +8.4 |
| parity-maintenance / backup_4096_to_512 | 1.949 / 2.132 | 2.456 / 2.372 | +4.7 / -2.1 |
| parity-maintenance / vacuum_into_4096 | 2.060 / 2.200 | 2.341 / 2.197 | +0.6 / -4.0 |
| parity-maintenance / vacuum_into_1024 | 2.554 / 2.616 | 2.646 / 2.656 | -4.0 / +4.1 |
| parity-maintenance / generated_stored_transfer | 1.263 / 1.472 | 1.377 / 1.188 | +4.7 / +7.7 |
| parity-maintenance / generated_transfer_resident | 1.343 / 1.433 | 1.388 / 1.331 | -2.0 / -7.7 |
| parity-maintenance / generated_transfer_narrow | 1.390 / 1.214 | 1.328 / 1.250 | -9.5 / +6.9 |
| parity-maintenance / generated_transfer_no_index | 1.153 / 1.280 | 1.402 / 1.349 | +13.3 / +14.0 |
| parity-maintenance / generated_transfer_overflow | 1.241 / 1.234 | 1.231 / 1.310 | -1.3 / +12.0 |
| parity-maintenance / generated_transfer_nonempty | 1.259 / 1.339 | 1.305 / 1.532 | -2.0 / +13.6 |
| parity-maintenance / generated_transfer_small_pages | 1.664 / 1.454 | 1.453 / 1.465 | -0.7 / -3.5 |

Cross-page-size backup in the original family is an asymmetric endpoint control;
use the separate matched-output diagnostics for a geometry-equivalent comparison.

## Changes and SQLite comparison

### M15.5: sort spills and percentile inputs

[`RecordSorter`](../../src/PumaDB/Storage/RecordSorter.cs) previously created a
temporary file for every synchronous run, then queried its length twice for
each record read. SQLite's `PmaReader.iEof`, `vdbePmaReaderSeek` and
`vdbeSorterListToPMA` in [`vdbesort.c`](../../vendor/sqlite/source/src/vdbesort.c)
retain sealed run extents and append runs to a private spool.

The synchronous managed writer now shares a spool and records each run's start
and end. Readers validate against that immutable end, removing per-record
file-size calls. A merge pass deletes shared input files only after every extent
has been consumed. Parallel writers retain separate files but also use sealed
ends. The existing row budget, worker budget, stable sequence tiebreaker and
subtype envelope remain. No new read/write buffer consumes unaccounted memory.

The isolated C2 comparison reduces forced-spill managed time by **24–73%**.
The 1 KiB sort falls from **293–308× to 90–92×**, and top-N from **1,015–1,108×
to 288–308×**. These extreme ratios are explicitly asymmetric diagnostics:
only PumaDB is forced to use the 1 KiB query budget; native SQLite uses its
default policy. Normal 16 MiB controls remain approximately level. Sampled
retained heap increase for the tiny-budget sort falls from about 256 KB to 9 KB;
this is a forced-GC sample, not an exact peak measurement. Per-record I/O,
serialization, key/value arrays and comparison remain future spill targets.

[`PercentileAccumulator`](../../src/PumaDB/Vm/PercentileAccumulator.cs) follows
`percentStep` in [`percentile.c`](../../vendor/sqlite/source/ext/misc/percentile.c):
accept NULL/numeric cells, reject infinity and nonnumeric cells, append values,
and maintain sorted-window state separately. The common input path now reads
an already-proven integer or real directly. Array growth, sorted insertion and
error construction sit outside the inline append path. Lazy fraction validation,
array growth policy, final rank selection and inverse semantics remain.

The isolated C3 comparison improves the multi-percentile case **10–14%** and
grouped percentiles about **7%**. Ordinary/table median gains are smaller and
variable; the numerical closure task remains open. The attempted C1 single-byte
selected-record header branch produced no repeatable aggregate gain and flagged
unrelated primitive regressions, so it was reverted. Complete malformed-record
validation remains; faster selected-column access is not permission to ignore
trailing corrupt fields.

### M15.6: generated transfer

The review follows `xferOptimization`, `OP_RowCell` and `sqlite3BtreeTransferRow`
in [`insert.c`](../../vendor/sqlite/source/src/insert.c),
[`vdbe.c`](../../vendor/sqlite/source/src/vdbe.c) and
[`btree.c`](../../vendor/sqlite/source/src/btree.c). Existing guarded local-cell
append, bounded overflow scratch and encoded index comparison already remove
ordinary expression/record reconstruction from eligible transfers.

C5 tested the ordinary cursor's single-byte cell-header shortcuts in the
transfer cursor. All 248 focused tests passed, but the seven transfer variants
showed mixed timing changes and no repeatable gain. The experiment was reverted.
The source/destination scratch copy remains necessary with a shared one-page
cache. Page-version checks, complete index-record width validation, strict append
ordering, overflow reconstruction and statement rollback remain in place.

Remaining targets are source/destination cursor setup, validation already proven
for a resident page version, index append/split costs, and private pager spill
writes. They need isolated evidence and corruption/eviction tests before removing
work. All seven original variants remain distinct, including resident, narrow,
no-index, overflow, nonempty-target and 512-byte-page controls.

### M15.7: JSON allocation and exact filtering

[`JsonBinary.Values`](../../src/PumaDB/Json/JsonBinary.Values.cs) used to copy
the completed unescape builder into a second exact-sized array. Native
`jsonReturnFromBlob` in [`json.c`](../../vendor/sqlite/source/src/json.c) hands
its private unescape buffer to the result. The managed path now transfers its
immutable private owner when unused capacity is at most 128 bytes. More slack
still triggers compaction, bounding additional retained capacity for long,
heavily escaped values. Public results continue to own their bytes.

[`JsonTableModule`](../../src/PumaDB/Json/JsonTableModule.cs) now compares short
full-key equality constraints using bounded UTF-8 stack storage. It reencodes
the constraint once, compares exact bytes and retains the owned-column fallback
for long paths. It does not decode arbitrary constraint bytes to a string, which
would incorrectly equate different invalid UTF-8 sequences. Numeric/blob/NULL
constraints retain their SQL type semantics. Traversal and malformed-descendant
behavior remain unchanged.

The isolated C4 run improves full-key filtering **10–12%**, **1.96–1.97× →
1.77–1.81×**, reducing allocation **167,672 → 135,640 B/query**. Escaped-value
traversal improves **5–7%**, **2.20–2.28× → 2.02–2.11×**, with allocation
**409,208 → 329,208 B/query**. Plain sparse/broad controls are retained. Added
escaped-label, escaped-value and large escaped-value diagnostics use identical
native/managed inputs and result hashes.

Native JSONB constructors also parse their generated text; that alone is not
evidence of redundant managed work. Broad virtual-table iteration, path string
construction and shared preparation remain larger residuals. Subtree result
copies still preserve ownership and avoid pinning an entire large document.

### M15.8: callbacks and maintenance

The callback review compares prepared arguments with `OP_AggStep1` in
[`vdbe.c`](../../vendor/sqlite/source/src/vdbe.c). Native contexts point to the
current execution's argument registers. The retained callback change binds
plain aggregate arguments directly to a fused scan's private logical value
array; computed, joined and outer references keep bound evaluation. Context
entry/exit, errors, finalization, DISTINCT/sorter ownership and reentrant cursor
restoration remain necessary contracts.

The isolated C6 run improves aggregate callbacks **8–22%**, **2.75–2.80× →
2.47–2.49×**. The second baseline is slower in absolute time, so the range is
reported without attributing all of that variability to the change. The 80-case
query/API/function comparison has no repeated >10% regression flag. Other
callback and custom-collation controls remain part of final qualification.
The cached column map adds **48 B per aggregate-query operation**, from
3,706.8 to 3,754.8 B in that fixture, with no additional per-input-row allocation.
The sorter likewise adds 16 B of object state in ordinary single-sort controls;
the much larger allocation reduction applies when runs spill.

Maintenance review compares [`BtreeVacuum`](../../src/PumaDB/Storage/BtreeVacuum.cs)
and [`BtreeBulkTransfer`](../../src/PumaDB/Storage/BtreeBulkTransfer.cs) with
[`vacuum.c`](../../vendor/sqlite/source/src/vacuum.c) and
[`backup.c`](../../vendor/sqlite/source/src/backup.c). Fresh rowid-table rebuilds
already stream with a leaf buffer and bounded child descriptors. Index and
WITHOUT ROWID rebuilds still materialize records; this is the next substantial
memory target. A streaming replacement must promote interior index records
without duplicating leaf entries, balance the final pages, retain overflow and
pointer-map ownership checks, and preserve custom/descending order.

The original cross-page-size backup fixtures remain labelled: native backup
adopts source geometry while PumaDB honors the requested destination geometry.
Equivalent-endpoint controls separately compare requested output geometry,
NORMAL/FULL/fullfsync, first Step, completion, allocation, VFS calls/bytes and WAL
publication. These policy differences cannot be hidden by merging timing rows.

## Regression review

The original qualification flags a case when either managed time or the slowdown
ratio rises more than 10% in both pairs. Five cases triggered that rule. A new
92-case comparison retained all 69 primitive, 11 FTS merge and 12 maintenance
fixtures, including their original sample counts, native reference and order.
None of the original five flags repeated in both follow-up pairs.

| Original flag | Full-run managed change % | Full-run ratio change % | Follow-up managed change % | Follow-up ratio change % |
| --- | ---: | ---: | ---: | ---: |
| declared_affinity_integer | +12.7 / +11.7 | +42.1 / -12.7 | -0.0 / -0.0 | +11.8 / -1.0 |
| step-1 / WAL/NORMAL | +16.1 / +26.0 | +7.3 / +59.4 | +14.8 / -7.8 | -20.0 / +15.6 |
| step-16 / WAL/NORMAL | -12.6 / -41.6 | +25.6 / +32.9 | -36.7 / -16.1 | +53.8 / -9.2 |
| backup_4096_to_512 | +4.7 / -2.1 | +26.0 / +11.3 | -0.4 / -4.9 | -26.3 / +0.1 |
| generated_transfer_no_index | +13.3 / +14.0 | +21.6 / +5.4 | -5.8 / -20.8 | -3.8 / -5.2 |

The follow-up added a ratio-only FTS `step-none` flag: managed changes were
+7.5% / −40.2%, while native timing improved more. A separate 11-case merge
confirmation has no repeated >10% flags; `step-none` ratio changes are
+4.9% / +5.1%. Its first pair still has +125.7% managed and +115.2% native time
variation, while its second pair has −0.9% managed change. This is evidence of
substantial reference/process/I/O timing variability, not an isolated causal
explanation or a universal absence-of-regressions claim.

Window-rank and complex-frame controls rose 12.3% / 16.2% in the first full-run
pair but only 2.7% / 1.5% in the reversed pair. Their initial results remain in
the full inventory; no selected follow-up replaces the threshold counts.

92-case follow-up (`docs/performance/performance-m15-query-revisit-followup-scenarios.md`) and
11-case merge confirmation (`benchmarks/results/m15-query-revisit-merge-confirmation-summary.json`)
retain all timings. The final **44 supplemental controls have no repeated
>10% flags**. No repeatable measured regression remains attributed to the retained
changes under this local protocol. Smaller changes and one-pair variation remain
visible in the complete tables.

## Supplemental current state

[The 32 query and 12 maintenance controls](performance-m15-query-revisit-supplemental.md)
record first-result/Step latency, allocation, sampled retained heap, hashes and
maintenance I/O. The original 29 query diagnostics remain, with three new
escaped-text controls. The diagnostic harness is identical for both engines.

| Scenario | Current slowdown vs SQLite × | Current evidence |
| --- | ---: | --- |
| Sliding 32/128-row windows, 2k/20k rows, narrow/1 KiB payload | 0.628–0.769 | Eight controls; allocation unchanged. |
| 1 KiB forced sort / top-N | 85.44–90.08 / 323.28–336.33 | Managed time down about 70–71%; native keeps its default memory policy. |
| 16 MiB sort / top-N | 2.04–2.07 / 3.10–3.33 | No repeated >10% flag; per-query sorter state adds 16 B. |
| Sparse / broad JSON traversal | 1.75–1.94 / 1.69–1.79 | Existing controls retained; no allocation increase. |
| Full-key JSON filter | 1.75–1.81 | 9–14% faster; allocation 167,672 → 135,640 B/query. |
| Escaped JSON values | 2.03–2.04 | Allocation 409,208 → 329,208 B/query. |
| Large escaped values | 2.32–2.34 | Compacted owners; allocation and sampled retention unchanged. |
| Same-size backup NORMAL / FULL / fullfsync | 1.33–1.38 / 1.35–1.57 / 1.07–1.13 | Separate durability modes; allocation unchanged. |
| Equivalent 1024→4096 rebuild NORMAL / FULL / fullfsync | 1.24–1.39 / 1.70–1.71 / 1.64–1.67 | Requested output size and content verified. |
| Equivalent 4096→512 rebuild NORMAL / FULL / fullfsync | 2.78–2.89 / 2.71–2.74 / 1.40–1.44 | Small-page reconstruction remains expensive. |
| Equivalent same-size rebuild NORMAL / FULL / fullfsync | 2.13–2.46 / 1.92–1.93 / 1.70–1.81 | Native/managed output publication policies remain different. |

For example, equivalent 1024→4096 NORMAL rebuilds write 1,208,844 native versus
3,611,592 managed VFS bytes, including 1,215,432 managed WAL bytes; sync counts
are 2 versus 4. Same-size NORMAL backup writes equal WAL bytes but about twice
as many managed total VFS bytes. These counters locate publication/checkpoint
work beyond row reconstruction; they do not justify dropping requested WAL or
durability guarantees. Detailed NORMAL/FULL/fullfsync counters remain separate.

Two preliminary supplemental attempts stopped on harness validation assertions:
the expected query count still said 29 after adding three controls, and workload
name alone was not unique across maintenance durability modes. The runner now
expects 32 query cases and identifies maintenance cases by workload, mode and
fullfsync. The incomplete `diagnostics` and `controls` manifests remain archived;
only the completed `supplemental` manifest qualifies these results.

## Evidence and remaining gates

The final C7 ordinary Release engine is `ed91d13f`, compared with starting engine
`0071d8bd`. The full hashes are retained in each manifest. The solution builds
with zero warnings/errors. **3,575 engine tests and 13,611 parity tests pass**,
with **188 unchanged parity skips** and no new exclusions.
The hashed evidence index (`benchmarks/results/m15-query-revisit-evidence.json`)
verifies all eight engine archives, all eleven solution engine binaries, thirteen
completed manifests, two explicitly incomplete diagnostic attempts, raw reports,
test results, native helpers and the unchanged final production source snapshot.

| Checkpoint | Engine SHA-256 prefix | Evidence and decision |
| --- | --- | --- |
| C1 | `b2a06051` | 109 original primitive/function/maintenance cases; no repeatable header-decoding benefit; reject. |
| C2 | `16905780` | 66 original query/function cases plus 12 spill/normal-budget controls; retain shared spool/extents. |
| C3 | `83235c92` | 66 original query/function cases; retain simpler percentile append. |
| C4 | `6823508d` | 88 original built-in/function cases plus five JSON controls; retain allocation/filter changes. |
| C5 | `7a01d653` | 29 original DML/maintenance cases; no repeatable transfer-header benefit; reject. |
| C6 | `44b6b561` | 80 original query/API/function cases; retain fixed-frame callback arguments. |
| C7 | `ed91d13f` | Bound JSON owner slack and add large escaped-value control; final correctness and complete qualification. |

Focused engine suites pass at each retained checkpoint: C2 615, C3 240, C4 402,
and C6 1,478. New tests cover multi-pass shared run boundaries under synchronous
and parallel spilling; stable results and subtype retention; full-key equality
for NUL, invalid bytes, UTF-16 bindings, nontext values and long paths; escaped
output ownership and bounded owner slack; and callback arguments across nested
statements, reset, changed data, REAL affinity and computed-argument fallback.
The complete suites also retain existing corruption, I/O fault, interrupt,
callback mutation, native-readable transfer and maintenance tests.

Reproduce the final comparison after an ordinary Release solution build:

```sh
python3 tools/run-m15-foundations.py \
  --baseline artifacts/performance/m15-query-revisit-baseline \
  --current artifacts/performance/m15-query-revisit-c7 --prefix NEW_PREFIX
python3 tools/report-m15-foundations.py --prefix NEW_PREFIX \
  --overview performance-m15-query-revisit.md
python3 tools/run-m15-query-diagnostics.py \
  --baseline artifacts/performance/m15-query-revisit-baseline \
  --current artifacts/performance/m15-query-revisit-c7 \
  --prefix NEW_DIAGNOSTIC_PREFIX --only query maintenance
python3 tools/report-m15-query-diagnostics.py --prefix NEW_DIAGNOSTIC_PREFIX
```

Use fresh prefixes to preserve existing evidence. Original controls disable
tiered compilation consistently; they do not qualify default-runtime startup.
The supplemental runner copies one current diagnostic harness for both frozen
engines. Its three new escaped-text fixtures are additional coverage.

The initial 152-case sweep and every accepted or rejected checkpoint retain raw
reports, SHA-256 manifests and paired summaries in `benchmarks/results/` with
the `m15-query-revisit-` prefix. The initial sweep is reconnaissance; the final
448-case inventory is the qualification source. Threshold counts require both
unrounded ratios to be below each threshold and are cumulative, without workload
frequency weighting.

Numerical M15.5–M15.8 gates remain open wherever the common cases exceed 1.2×.
General joins/materialized boundaries, full record decoding, per-record spill
serialization, transfer append/split paths, broad JSON traversal, callback
dispatch and index/WITHOUT ROWID rebuild memory remain measured or source-backed
future targets. This pass does not qualify other platforms or close the earlier
default-runtime two-warmup RTREE startup regression from M15.9–M15.12.
