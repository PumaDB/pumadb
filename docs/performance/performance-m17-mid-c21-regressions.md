# M17.3–M17.5 regression and cold-path review

[Implementation](performance-m17-execution.md) · [Complete measured overview](performance-m17-mid-c21-overview.md).

Positive change means slower. Flags require >10% in both paired observations. They are investigation triggers, not statistical confidence claims. Original rows, native denominators, samples, allocation and available GC fields remain in the linked summaries. No blanket no-regression claim is made.

| Population | Cases | Flagged cases (time, ratio or preparation) |
| --- | ---: | ---: |
| m17-mid-c21-layers (`benchmarks/results/m17-mid-c21-layers-summary.json`) | 70 | 0 |
| m17-mid-c21-layers-default (`benchmarks/results/m17-mid-c21-layers-default-summary.json`) | 70 | 4 |
| m17-mid-c21-spill (`benchmarks/results/m17-mid-c21-spill-summary.json`) | 15 | 0 |
| m17-mid-c21-tiny (`benchmarks/results/m17-mid-c21-tiny-summary.json`) | 21 | 0 |
| m17-mid-c21-overflow (`benchmarks/results/m17-mid-c21-overflow-summary.json`) | 6 | 0 |
| m17-mid-c21-rtree-scale (`benchmarks/results/m17-mid-c21-rtree-scale-summary.json`) | 6 | 0 |
| m17-mid-c21-rtree-zero (`benchmarks/results/m17-mid-c21-rtree-zero-summary.json`) | 6 | 0 |
| m17-mid-c21-rtree-tiny (`benchmarks/results/m17-mid-c21-rtree-tiny-summary.json`) | 6 | 0 |
| m17-mid-c21-reads (`benchmarks/results/m17-mid-c21-reads-summary.json`) | 74 | 0 |
| m17-mid-c21-default (`benchmarks/results/m17-mid-c21-default-summary.json`) | 74 | 5 |
| m17-mid-c21-wal (`benchmarks/results/m17-mid-c21-wal-summary.json`) | 12 | 0 |
| m17-mid-c21-qualification (`benchmarks/results/m17-mid-c21-qualification-summary.json`) | 448 | 5 |
| m17-mid-c21-retained (`benchmarks/results/m17-mid-c21-retained-summary.json`) | 120 | 1 |
| m17-mid-c21-default-retained (`benchmarks/results/m17-mid-c21-default-retained-summary.json`) | 68 | 3 |
| m17-mid-c21-startup8 (`benchmarks/results/m17-mid-c21-startup8-summary.json`) | 8 | 0 |
| m17-mid-c21-UTF-8 (`benchmarks/results/m17-mid-c21-UTF-8-summary.json`) | 6 | 0 |
| m17-mid-c21-UTF-16le (`benchmarks/results/m17-mid-c21-UTF-16le-summary.json`) | 6 | 0 |
| m17-mid-c21-UTF-16be (`benchmarks/results/m17-mid-c21-UTF-16be-summary.json`) | 6 | 0 |
| m17-mid-c21-front (`benchmarks/results/m17-mid-c21-front-summary.json`) | 22 | 0 |
| m17-mid-c21-front-default (`benchmarks/results/m17-mid-c21-front-default-summary.json`) | 22 | 1 |
| m17-mid-c21-writes (`benchmarks/results/m17-mid-c21-writes-summary.json`) | 44 | 0 |
| m17-mid-c21-fts4 (`benchmarks/results/m17-mid-c21-fts4-summary.json`) | 4 | 0 |
| m17-mid-c21-anchor (`benchmarks/results/m17-mid-c21-anchor-summary.json`) | 448 | 2 |
| m17-mid-c21-default-families (`benchmarks/results/m17-mid-c21-default-families-summary.json`) | 228 | 6 |
| m17-mid-c21-lifecycle-untiered (`benchmarks/results/m17-mid-c21-lifecycle-untiered-summary.json`) | 126 | 1 |
| m17-mid-c21-lifecycle-default (`benchmarks/results/m17-mid-c21-lifecycle-default-summary.json`) | 126 | 4 |
| m17-mid-c21-layers-anchor-default (`benchmarks/results/m17-mid-c21-layers-anchor-default-summary.json`) | 70 | 0 |
| m17-mid-c21-reads-anchor-default (`benchmarks/results/m17-mid-c21-reads-anchor-default-summary.json`) | 74 | 8 |
| m17-mid-c21-lookup-repeat (`benchmarks/results/m17-mid-c21-lookup-repeat-summary.json`) | 49 | 0 |
| m17-mid-c21-fts-images (`benchmarks/results/m17-mid-c21-fts-images-summary.json`) | 52 | 0 |
| m17-mid-c21-fts-images-default (`benchmarks/results/m17-mid-c21-fts-images-default-summary.json`) | 52 | 2 |

## Dispositions

- **assigned-M17.3 — numerical-gate-passed.** 8 of 8 assigned original controls pass both complete candidate histories. Default, cold and regression obligations remain separate.
- **assigned-M17.4 — open.** 9 of 12 assigned original controls pass both complete candidate histories. Default, cold and regression obligations remain separate.
- **assigned-M17.5 — open.** 3 of 12 assigned original controls pass both complete candidate histories. Default, cold and regression obligations remain separate.
- **fts-control-follow-ups — original-flags-retained.** The full 49-case immediate-C12 lookup repeat has no repeated flags. The 52-case shared-image untiered follow-up also has none; default retains two ratio-only flags (FTS4 token lookup and native-written reverse). Native-written seek and warm AND managed increases do not repeat on the shared images. These follow-ups do not replace the original descending lookup, cold-limit, crisis-merge or default observations.
- **default-general-reads — open.** The full 74-case comparison against immediate C12 repeats mixed DISTINCT/block costs. It also retains BETWEEN, materialization and preparation flags. Lower untiered timings do not resolve these default-runtime regressions.
- **default-rtree — not-repeated-in-immediate-anchor-follow-up.** The fixed-reference default 70-case population records broad RTREE at 2.770/2.930x. The unchanged candidate measures 1.113/1.112x in the complete immediate-C12 follow-up, whose 70 cases have no repeated flags. This demonstrates substantial history dependence but does not establish the CPU cause or erase the original observation.
- **default-json-functions — open.** The final 228-case default family retains JSON text extraction (+83.7/+131.8%), JSONB extraction (+19.4/+51.6%), operators and binary edits, plus RTREE point and an aggregate-covering ratio flag. The default lifecycle also retains binary extraction/edits and percentile preparation flags. Shared generated-code/tier differences remain attribution targets, not proven causes. Prepared builtin dispatch pilots were rejected rather than used to cover these flags.
- **default-runtime-history — open.** Default and first-use results are separate histories, retained in full. Generated-code diagnostics show differing tier/profile histories but do not establish a causal explanation or waive time regressions. Rejected dispatch pilots are absent from the production engine.
- **unrelated-controls — investigation-required.** Every repeated >10% time, ratio or prepare flag is retained below. A ratio-only flag is distinguished from managed elapsed time; unchanged code is not proof of noise. Shared-image FTS follow-ups cannot replace original rows.
- **source-ownership — no-repeated-managed-flag-in-supplement.** Twelve complete ownership/consumption scenarios per runtime retain first-use, changing, alternating, oversized and batch inputs, allocations and GC. Cache capacity is 64 KiB per connection; public full SQL is eagerly decoded on misses. Native SQL retention has a narrower contract, so supplemental ratios do not replace the original eight gates.
- **cold-execution — recorded-tradeoff.** Cold observations are first complete executions in existing family order after preparation and plan extraction. Two process observations are not a steady-state confidence interval. All >10% increases in both observations remain listed; throughput gains do not erase them.

## Retained repeated flags

| Population / scenario | Managed time change % | Slowdown-ratio change % | Preparation change % |
| --- | ---: | ---: | ---: |
| m17-mid-c21-layers-default / rtree-selective / 10000 / 256 / 16777216 | 66.1 / 69.9 | 63.3 / 69.2 | -22.0 / -15.9 |
| m17-mid-c21-layers-default / rtree-empty / 10000 / 256 / 16777216 | 15.5 / 18.8 | 15.5 / 13.3 | -10.0 / -8.9 |
| m17-mid-c21-layers-default / rtree-broad / 10000 / 256 / 16777216 | 121.7 / 139.2 | 116.5 / 140.1 | 47.5 / 11.1 |
| m17-mid-c21-layers-default / rtree-limit / 10000 / 256 / 16777216 | 83.3 / 26.5 | 91.2 / 35.3 | 45.3 / 10.5 |
| m17-mid-c21-default / mixed-distinct / 1000 / 0 / 16777216 | 37.2 / 39.7 | 27.7 / 43.0 | -6.0 / -3.9 |
| m17-mid-c21-default / mixed-block / 1000 / 0 / 16777216 | 21.5 / 20.6 | 21.5 / 21.9 | -9.3 / -2.0 |
| m17-mid-c21-default / block-sort / 10000 / 0 / 16777216 | 8.8 / 11.2 | 13.7 / 12.3 | -9.2 / -7.9 |
| m17-mid-c21-default / block-offset / 10000 / 0 / 16777216 | 8.1 / 10.2 | 16.0 / 13.2 | -8.5 / -3.5 |
| m17-mid-c21-default / min / 10000 / 0 / 16777216 | 8.8 / 10.3 | 11.3 / 12.8 | -11.0 / -11.7 |
| m17-mid-c21-qualification / m1-codecs-representative / exact_span_page_edge_decode | 15.6 / 23.6 | 13.8 / 18.2 | — / — |
| m17-mid-c21-qualification / m1-codecs-records / record_wide_constants_encode_owned | -0.4 / 11.7 | 14.0 / 17.5 | — / — |
| m17-mid-c21-qualification / api / client_data | 11.0 / 3.6 | 16.3 / 13.1 | — / — |
| m17-mid-c21-qualification / extensions / fts4 / wal-update-commits / WAL/FULL / one commit per operation | -2.1 / 9.4 | 34.4 / 27.2 | — / — |
| m17-mid-c21-qualification / fts-merge / crisis-inserts / WAL/NORMAL | 19.5 / 14.1 | 8.5 / 5.2 | — / — |
| m17-mid-c21-retained / extensions / and_cold_limit | 5.1 / -49.3 | 11.2 / 20.5 | — / — |
| m17-mid-c21-default-retained / extensions / phrase_cold_limit | -45.6 / -20.2 | 32.8 / 33.3 | — / — |
| m17-mid-c21-default-retained / extensions / and_warm_history | 14.8 / 14.7 | -17.6 / -1.7 | — / — |
| m17-mid-c21-default-retained / extensions / written_native_seek | 18.8 / 108.7 | 9.2 / -9.8 | — / — |
| m17-mid-c21-front-default / json-each-constant / 1000 / 0 / 16777216 | 9.8 / 12.4 | 11.4 / 10.4 | -25.3 / -26.2 |
| m17-mid-c21-anchor / m1-codecs-values / declared_affinity_numeric | 1.9 / 11.2 | 14.1 / 10.9 | — / — |
| m17-mid-c21-anchor / fts-lookup / common-limit-desc | 13.8 / 12.9 | 7.1 / 9.5 | — / — |
| m17-mid-c21-default-families / builtins / json_text_extract / execute | 83.7 / 131.8 | 81.2 / 131.7 | — / — |
| m17-mid-c21-default-families / builtins / jsonb_extract / execute | 19.4 / 51.6 | 15.1 / 48.4 | — / — |
| m17-mid-c21-default-families / builtins / json_operators / execute | 11.0 / 11.4 | 12.8 / 12.3 | — / — |
| m17-mid-c21-default-families / builtins / jsonb_mutate / execute | 13.1 / 12.2 | 16.0 / 16.4 | — / — |
| m17-mid-c21-default-families / extensions / rtree / point / memory / one batch transaction | 26.2 / 33.5 | 28.1 / 25.5 | — / — |
| m17-mid-c21-default-families / parity-functions / aggregate_covering_control / execute | 24.9 / 7.4 | 21.9 / 10.3 | — / — |
| m17-mid-c21-lifecycle-untiered / parity-functions / math_numeric / prepare | 17.7 / 12.3 | 6.5 / 16.0 | — / — |
| m17-mid-c21-lifecycle-default / builtins / jsonb_extract / execute | 66.1 / 24.7 | 67.8 / 30.9 | — / — |
| m17-mid-c21-lifecycle-default / builtins / jsonb_mutate / execute | 13.3 / 11.8 | 15.0 / 11.4 | — / — |
| m17-mid-c21-lifecycle-default / parity-functions / percentiles_grouped / prepare | 67.2 / 14.4 | 65.0 / 9.9 | — / — |
| m17-mid-c21-lifecycle-default / parity-functions / median_sliding_32 / prepare | 64.0 / 11.0 | 71.7 / 9.2 | — / — |
| m17-mid-c21-reads-anchor-default / mixed-distinct / 1000 / 0 / 16777216 | 16.1 / 66.2 | 15.7 / 55.8 | 11.5 / 2.4 |
| m17-mid-c21-reads-anchor-default / mixed-block / 1000 / 0 / 16777216 | 20.6 / 22.5 | 19.4 / 24.6 | 13.8 / 0.5 |
| m17-mid-c21-reads-anchor-default / materialized / 1000 / 0 / 16777216 | 10.0 / 15.4 | 8.8 / 15.8 | -1.2 / -0.4 |
| m17-mid-c21-reads-anchor-default / range / 10000 / 0 / 16777216 | -4.0 / 4.7 | 6.2 / 3.1 | 24.5 / 21.1 |
| m17-mid-c21-reads-anchor-default / between / 10000 / 0 / 16777216 | 16.0 / 22.4 | 4.5 / 18.6 | 25.8 / 15.6 |
| m17-mid-c21-reads-anchor-default / block-sort / 10000 / 0 / 16777216 | 13.8 / 1.2 | 14.6 / 11.5 | 13.5 / 1.3 |
| m17-mid-c21-reads-anchor-default / topk-control / 10000 / 0 / 16777216 | -13.0 / -19.6 | -14.0 / -15.4 | 26.2 / 29.3 |
| m17-mid-c21-reads-anchor-default / mixed-block / 10000 / 0 / 16777216 | 11.3 / 12.3 | 14.8 / 9.7 | -11.6 / 4.9 |
| m17-mid-c21-fts-images-default / extensions / fts4_lookup_token19990 | 6.3 / 10.6 | 10.4 / 27.4 | — / — |
| m17-mid-c21-fts-images-default / extensions / written_native_reverse | 4.5 / 8.8 | 15.7 / 12.4 | — / — |

## Ownership and first complete execution

The two twelve-case source populations retain 0 repeated managed-time flags. The two 63-workload first-execution populations retain 20 paired increases over 10%; these are first-use observations, not repeated throughput estimates.

| Runtime / scenario | First complete execution change % |
| --- | ---: |
| untiered / queries / join | 96.5 / 97.4 |
| untiered / queries / left_join | 145.5 / 141.4 |
| untiered / queries / covering_range | 45.2 / 25.7 |
| untiered / queries / or_in | 30.6 / 41.0 |
| untiered / queries / union_all | 15.4 / 16.2 |
| untiered / builtins / jsonb_construct | 119.3 / 40.4 |
| untiered / builtins / json_patch | 42.0 / 19.2 |
| untiered / builtins / json_each | 12.2 / 17.2 |
| default / queries / aggregate | 11.6 / 11.5 |
| default / queries / join | 39.0 / 29.6 |
| default / queries / left_join | 25.8 / 15.2 |
| default / queries / or_in | 41.2 / 46.7 |
| default / queries / union_all | 23.0 / 22.5 |
| default / builtins / format_real | 10.1 / 13.8 |
| default / builtins / jsonb_extract | 39.6 / 15.2 |
| default / builtins / json_construct | 10.3 / 48.4 |
| default / builtins / jsonb_construct | 91.4 / 103.5 |
| default / builtins / jsonb_mutate | 25.6 / 30.0 |
| default / parity-functions / median_unsorted | 13.5 / 11.3 |
| default / parity-functions / median_table_scan | 17.1 / 24.3 |

## Rejected pilots

- **m17-mid-c12** (`803d8f5a`): Rejected batch/window ownership: full-suite FTS update regressions and GC effects; batch-only ablation restores the controls. Archived source hashes match the frozen pilot engine provenance.
- **m17-mid-c14** (`69adf826`): Rejected second join executor: insufficient complete-query improvement to justify the extra path. Archived source hashes match the frozen pilot engine provenance.
- **m17-mid-c17** (`c1bdbdb9`): Rejected shared prepared builtin dispatch: substantial default-family regressions despite untiered gains. Archived source hashes match the frozen pilot engine provenance.
- **m17-mid-c18** (`a0a09f1f`): Rejected isolated builtin dispatch: default concat, date and JSON-edit regressions remain. Archived source hashes match the frozen pilot engine provenance.

Machine-readable evidence (`benchmarks/results/m17-mid-c21-regression-dispositions.json`) includes all flag fields, source ownership flags, absolute cold observations and verified rejected source snapshots.
