# M17.9–M17.11 regression and history observations

[Implementation and reviewed findings](performance-m17-late.md). All original observations remain below. A ratio-only flag is separate from increased managed time. Flags use unrounded values; displayed values are rounded. Unchanged source or a successful follow-up alone does not establish a CPU cause.

| Cohort | Scenarios | Repeated >10% flags | Follow-up |
| --- | ---: | ---: | --- |
| m17-late-c23-layers | 70 | 0 | False |
| m17-late-c23-layers-default | 70 | 0 | False |
| m17-late-c23-spill | 15 | 0 | False |
| m17-late-c23-tiny | 21 | 0 | False |
| m17-late-c23-overflow | 6 | 0 | False |
| m17-late-c23-rtree-scale | 6 | 0 | False |
| m17-late-c23-rtree-zero | 6 | 0 | False |
| m17-late-c23-rtree-tiny | 6 | 0 | False |
| m17-late-c23-reads | 74 | 0 | False |
| m17-late-c23-default | 74 | 0 | False |
| m17-late-c23-wal | 12 | 0 | False |
| m17-late-c23-qualification | 448 | 3 | False |
| m17-late-c23-retained | 120 | 1 | False |
| m17-late-c23-default-retained | 68 | 3 | False |
| m17-late-c23-startup8 | 8 | 0 | False |
| m17-late-c23-UTF-8 | 6 | 0 | False |
| m17-late-c23-UTF-16le | 6 | 0 | False |
| m17-late-c23-UTF-16be | 6 | 0 | False |
| m17-late-c23-front | 22 | 0 | False |
| m17-late-c23-front-default | 22 | 0 | False |
| m17-late-c23-writes | 44 | 0 | False |
| m17-late-c23-fts4 | 4 | 1 | False |
| m17-late-c23-fixed | 448 | 1 | False |
| m17-late-c23-default-families | 91 | 1 | False |
| m17-late-c23-maintenance | 30 | 0 | False |
| m17-late-c23-maintenance-clean | 30 | 0 | False |
| m17-late-c23-suffix-ablation | 103 | 1 | True |
| m17-late-c23-regression-followup | 142 | 2 | True |
| m17-late-c23-default-followup | 53 | 1 | True |
| m17-late-c23-default-retained-followup | 68 | 1 | True |
| m17-late-c23-fts4-followup | 4 | 0 | True |

| Cohort / scenario | Managed change % | Ratio change % | Prepare change % | Current slowdown × |
| --- | ---: | ---: | ---: | ---: |
| m17-late-c23-qualification / m1-codecs-values / declared_affinity_varchar | 1.3 / 3.1 | 23.8 / 12.3 | — | 0.917 / 0.748 |
| m17-late-c23-qualification / m1-codecs-values / declared_affinity_blob | 10.0 / 9.2 | 10.0 / 33.8 | — | 0.917 / 0.842 |
| m17-late-c23-qualification / fts-maintenance / detail-none / memory | 37.7 / 37.2 | 37.6 / 35.9 | — | 3.026 / 2.976 |
| m17-late-c23-retained / coverage / eight_readers_one_writer_NORMAL | 10.5 / 2.6 | 47.8 / 58.2 | — | 2.328 / 2.477 |
| m17-late-c23-default-retained / extensions / or_warm_history | 29.3 / 12.5 | 7.6 / 8.7 | — | 0.842 / 0.860 |
| m17-late-c23-default-retained / extensions / written_native_reverse | 15.0 / 36.8 | -22.1 / -1.4 | — | 1.166 / 1.243 |
| m17-late-c23-default-retained / extensions / written_managed_no_index_reverse | 72.9 / 11.9 | 7.4 / 22.7 | — | 1.163 / 1.215 |
| m17-late-c23-fts4 / fts4 / fts4_request1 / NORMAL | 172.4 / 24.9 | -1.9 / -1.8 | — | 1.029 / 1.126 |
| m17-late-c23-fixed / m1-codecs-values / decimal_exponent_utf8 | 10.4 / 10.2 | 10.6 / 4.1 | — | 1.350 / 1.172 |
| m17-late-c23-default-families / extensions / fts4 / phrase / memory / one batch transaction | 60.2 / 12.9 | 56.1 / 10.4 | — | 5.334 / 3.876 |
| m17-late-c23-suffix-ablation / parity-maintenance / generated_transfer_nonempty | 17.3 / 20.2 | 15.2 / 10.8 | — | 1.308 / 1.273 |
| m17-late-c23-regression-followup / m1-codecs-records / record_wide_numeric_encode_owned | 16.7 / 16.0 | 15.7 / 16.4 | — | 1.191 / 1.203 |
| m17-late-c23-regression-followup / fts-lookup / prefix-cold | 26.3 / 5.3 | 16.5 / 10.1 | — | 3.365 / 3.518 |
| m17-late-c23-default-followup / api / bind_and_columns | 18.3 / 7.3 | 18.1 / 19.4 | — | 3.090 / 3.344 |
| m17-late-c23-default-retained-followup / coverage / large_sort_budget16777216 | 10.7 / 48.4 | 13.1 / 10.1 | — | 0.958 / 1.016 |

## Cold observations

These are first executions in each complete process history, not steady-state confidence intervals. Both observations increased more than 10%; they remain separate from median acceptance.

| Cohort / scenario | Managed change % |
| --- | ---: |
| m17-late-c23-layers / sort-hidden / 1000 / 256 / 16777216 | 107.7 / 136.1 |
| m17-late-c23-layers / sort-full / 1000 / 256 / 16777216 | 47.2 / 70.2 |
| m17-late-c23-layers / record-set-limit / 1000 / 256 / 16777216 | 31.9 / 12.2 |
| m17-late-c23-layers / group-mixed / 10000 / 256 / 16777216 | 18.2 / 17.6 |
| m17-late-c23-layers / sort-wide / 10000 / 256 / 16777216 | 15.2 / 17.6 |
| m17-late-c23-layers-default / sort-hidden / 1000 / 256 / 16777216 | 44.3 / 42.4 |
| m17-late-c23-layers-default / rtree-empty / 10000 / 256 / 16777216 | 33.3 / 66.7 |
| m17-late-c23-spill / sort-hidden / 1000 / 256 / 65536 | 92.7 / 107.2 |
| m17-late-c23-rtree-tiny / rtree-empty / 10000 / 0 / 4096 | 19.6 / 22.0 |
| m17-late-c23-reads / between / 10000 / 0 / 16777216 | 66.7 / 11.8 |
