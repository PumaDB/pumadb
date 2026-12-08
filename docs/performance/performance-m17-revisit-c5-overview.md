# M17 revisit measured overview

Slowdown is managed median / pinned native SQLite median. Paired values retain the reversed run order; positive managed change means slower. Counts are cumulative and require both unrounded ratios strictly below each threshold. Cohorts overlap in workload coverage and must not be summed into one denominator.

[Implementation and remaining gates](performance-m17-revisit.md)

| Cohort | Cases | Before <1 / <1.2 / <1.6 / <2 / <5× | Current <1 / <1.2 / <1.6 / <2 / <5× | Repeated >10% time / ratio / prepare flags |
| --- | ---: | ---: | ---: | ---: |
| layers (`docs/performance/performance-m17-revisit-c5-layers.md`) | 70 | 9 / 13 / 32 / 43 / 70 | 8 / 13 / 31 / 44 / 70 | 0 / 0 / 0 |
| layers-default (`docs/performance/performance-m17-revisit-c5-layers-default.md`) | 70 | 8 / 12 / 27 / 38 / 68 | 6 / 12 / 25 / 38 / 68 | 1 / 1 / 0 |
| spill (`docs/performance/performance-m17-revisit-c5-spill.md`) | 15 | 1 / 3 / 5 / 7 / 12 | 1 / 3 / 5 / 7 / 12 | 0 / 0 / 1 |
| tiny (`docs/performance/performance-m17-revisit-c5-tiny.md`) | 21 | 1 / 1 / 6 / 8 / 8 | 1 / 1 / 5 / 8 / 8 | 0 / 0 / 0 |
| overflow (`docs/performance/performance-m17-revisit-c5-overflow.md`) | 6 | 0 / 1 / 2 / 2 / 3 | 0 / 1 / 2 / 2 / 3 | 0 / 0 / 0 |
| rtree-scale (`docs/performance/performance-m17-revisit-c5-rtree-scale.md`) | 6 | 0 / 2 / 3 / 6 / 6 | 0 / 2 / 3 / 5 / 6 | 0 / 0 / 0 |
| rtree-zero (`docs/performance/performance-m17-revisit-c5-rtree-zero.md`) | 6 | 1 / 1 / 4 / 5 / 5 | 1 / 2 / 4 / 5 / 5 | 0 / 0 / 0 |
| rtree-tiny (`docs/performance/performance-m17-revisit-c5-rtree-tiny.md`) | 6 | 1 / 1 / 3 / 4 / 5 | 1 / 1 / 4 / 5 / 5 | 0 / 0 / 0 |
| reads (`docs/performance/performance-m17-revisit-c5-reads.md`) | 74 | 14 / 14 / 20 / 25 / 68 | 14 / 14 / 20 / 24 / 68 | 0 / 0 / 0 |
| default (`docs/performance/performance-m17-revisit-c5-default.md`) | 74 | 14 / 14 / 15 / 17 / 32 | 13 / 13 / 15 / 17 / 32 | 0 / 0 / 0 |
| wal (`docs/performance/performance-m17-revisit-c5-wal.md`) | 12 | 0 / 0 / 10 / 12 / 12 | 0 / 0 / 11 / 12 / 12 | 0 / 0 / 0 |
| qualification (`docs/performance/performance-m17-revisit-c5-qualification-scenarios.md`) | 448 | 78 / 174 / 258 / 344 / 439 | 78 / 177 / 257 / 345 / 439 | 1 / 2 / 0 |
| retained (`docs/performance/performance-m17-revisit-c5-retained.md`) | 120 | 15 / 34 / 58 / 74 / 107 | 16 / 35 / 55 / 75 / 107 | 4 / 5 / 0 |
| default-retained (`docs/performance/performance-m17-revisit-c5-default-retained.md`) | 68 | 9 / 20 / 34 / 39 / 58 | 8 / 16 / 28 / 36 / 58 | 5 / 5 / 0 |
| startup8 (`docs/performance/performance-m17-revisit-c5-startup8.md`) | 8 | 0 / 0 / 0 / 2 / 6 | 0 / 0 / 1 / 2 / 6 | 1 / 0 / 0 |
| UTF-8 (`docs/performance/performance-m17-revisit-c5-UTF-8.md`) | 6 | 0 / 1 / 3 / 4 / 6 | 0 / 1 / 3 / 4 / 6 | 0 / 0 / 0 |
| UTF-16le (`docs/performance/performance-m17-revisit-c5-UTF-16le.md`) | 6 | 0 / 1 / 2 / 3 / 5 | 0 / 1 / 2 / 3 / 5 | 0 / 0 / 0 |
| UTF-16be (`docs/performance/performance-m17-revisit-c5-UTF-16be.md`) | 6 | 0 / 1 / 2 / 3 / 5 | 0 / 1 / 2 / 3 / 5 | 0 / 0 / 0 |
| front (`docs/performance/performance-m17-revisit-c5-front.md`) | 22 | 0 / 0 / 4 / 8 / 20 | 0 / 0 / 4 / 8 / 20 | 0 / 0 / 0 |
| front-default (`docs/performance/performance-m17-revisit-c5-front-default.md`) | 22 | 0 / 0 / 1 / 9 / 16 | 0 / 0 / 3 / 9 / 16 | 0 / 0 / 0 |
| writes (`docs/performance/performance-m17-revisit-c5-writes.md`) | 44 | 0 / 4 / 39 / 42 / 43 | 0 / 9 / 41 / 44 / 44 | 0 / 0 / 0 |
| fts4 (`docs/performance/performance-m17-revisit-c5-fts4.md`) | 4 | 0 / 2 / 2 / 2 / 4 | 0 / 2 / 2 / 2 / 4 | 0 / 0 / 0 |

## Original 448 families

| Family | Cases | Current <1 / <1.2 / <1.6 / <2 / <5× | Below / crossing / above 1.2× | Native slowdown range × |
| --- | ---: | ---: | ---: | ---: |
| m1-codecs | 1 | 1 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 0.498–0.507 |
| m1-codecs-representative | 12 | 6 / 6 / 10 / 11 / 12 | 6 / 0 / 6 | 0.477–2.792 |
| m1-codecs-records | 16 | 13 / 16 / 16 / 16 / 16 | 16 / 0 / 0 | 0.453–1.188 |
| m1-codecs-values | 27 | 12 / 25 / 27 / 27 / 27 | 25 / 1 / 1 | 0.439–1.333 |
| m1-codecs-comparisons | 1 | 0 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 0.981–1.014 |
| m1-codecs-checksums | 12 | 3 / 10 / 12 / 12 / 12 | 10 / 0 / 2 | 0.733–1.353 |
| m2-vfs | 10 | 0 / 6 / 6 / 7 / 9 | 6 / 0 / 4 | 0.997–55.729 |
| m3-pager-basic | 5 | 0 / 0 / 3 / 5 / 5 | 0 / 2 / 3 | 1.023–1.854 |
| m3-savepoints | 1 | 1 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 0.232–0.239 |
| m3-pager | 13 | 2 / 8 / 10 / 13 / 13 | 8 / 2 / 3 | 0.670–1.913 |
| m4-btree | 6 | 3 / 4 / 5 / 6 / 6 | 4 / 0 / 2 | 0.566–1.631 |
| m4-indexes | 1 | 0 / 0 / 1 / 1 / 1 | 0 / 0 / 1 | 1.381–1.428 |
| m4-indexes-owned | 1 | 0 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 1.120–1.167 |
| m5-prepare | 44 | 4 / 26 / 42 / 44 / 44 | 26 / 0 / 18 | 0.548–1.661 |
| m6-execution | 7 | 2 / 7 / 7 / 7 / 7 | 7 / 0 / 0 | 0.359–1.111 |
| m7-dml | 10 | 2 / 8 / 10 / 10 / 10 | 8 / 2 / 0 | 0.920–1.238 |
| m7-dml-long | 7 | 0 / 6 / 7 / 7 / 7 | 6 / 1 / 0 | 1.006–1.210 |
| m7-maintenance | 5 | 2 / 5 / 5 / 5 / 5 | 5 / 0 / 0 | 0.321–1.078 |
| sql | 6 | 0 / 3 / 6 / 6 / 6 | 3 / 1 / 2 | 1.046–1.497 |
| queries | 38 | 3 / 4 / 9 / 22 / 38 | 4 / 1 / 33 | 0.491–4.161 |
| builtins | 60 | 0 / 3 / 15 / 44 / 58 | 3 / 0 / 57 | 1.000–5.254 |
| api | 14 | 2 / 4 / 10 / 14 / 14 | 4 / 0 / 10 | 0.301–1.967 |
| extensions | 39 | 4 / 10 / 14 / 26 / 37 | 10 / 0 / 29 | 0.670–7.036 |
| fts-maintenance | 12 | 0 / 0 / 0 / 3 / 11 | 0 / 0 / 12 | 1.542–6.854 |
| fts-lookup | 49 | 14 / 14 / 15 / 24 / 49 | 14 / 0 / 35 | 0.149–3.602 |
| fts-merge | 11 | 0 / 0 / 4 / 6 / 9 | 0 / 1 / 10 | 1.082–5.596 |
| parity-functions | 28 | 4 / 7 / 11 / 13 / 27 | 7 / 0 / 21 | 0.670–5.292 |
| parity-maintenance | 12 | 0 / 1 / 8 / 12 / 12 | 1 / 1 / 10 | 1.084–1.995 |

Ranges include labelled ownership and subsystem diagnostics; they are not workload-weighted overall speedups.

## New execution scenarios at 10k rows

| Scenario | Before × | Current × | Managed elapsed change % | Before → current B/op |
| --- | ---: | ---: | ---: | ---: |
| short-control | 1.499 / 1.412 | 1.499 / 1.499 | 0.0 / 0.0 | 0 / 0 → 0 / 0 |
| point-control | 1.714 / 1.646 | 1.700 / 1.694 | 36.0 / 0.0 | 0 / 0 → 0 / 0 |
| between-control | 3.618 / 3.725 | 3.826 / 3.987 | 12.2 / 3.8 | 3128 / 3128 → 3128 / 3128 |
| ordered-distinct | 2.563 / 2.828 | 2.743 / 2.755 | 1.6 / 0.0 | 3384 / 3384 → 3384 / 3384 |
| union-pushdown | 5.747 / 6.177 | 6.104 / 6.017 | 1.8 / -1.1 | 7072 / 7072 → 7072 / 7072 |
| json-changing | 1.760 / 1.798 | 1.735 / 1.749 | -0.6 / -1.1 | 3264016 / 3264016 → 3264016 / 3264016 |
| json-constant | 1.407 / 1.394 | 1.380 / 1.329 | 1.3 / -0.2 | 136 / 136 → 136 / 136 |
| json-each-changing | 2.097 / 2.131 | 2.096 / 2.072 | 0.7 / 0.2 | 8548376 / 8548376 → 8548376 / 8548376 |
| json-tree-changing | 2.027 / 2.013 | 2.012 / 2.012 | -0.7 / 0.1 | 11988376 / 11988376 → 11988376 / 11988376 |
| json-each-constant | 2.451 / 2.515 | 2.532 / 2.590 | 2.5 / 0.3 | 13523264 / 13523264 → 13523264 / 13523264 |
| json-multiple-consumers | 2.565 / 2.625 | 2.546 / 2.660 | -0.3 / 2.7 | 25907392 / 25907392 → 25907392 / 25907392 |

## Preparation and latency contracts

These 10k untiered observations separate fresh prepare/finalize, first returned row and complete consumption. Cold measurements are one observation per fresh process/history, not a statistically qualified startup median. The complete raw reports retain all seven timing and allocation samples, default-runtime counterparts and early-reset checks.

| Scenario | Current prepare slowdown × | Managed first row ms | Managed complete query ms | Cold before → current ms |
| --- | ---: | ---: | ---: | ---: |
| short-control | 1.116 / 1.143 | 0.0000 / 0.0000 | 0.0001 / 0.0001 | 0.0016 / 0.0017 → 0.0017 / 0.0017 |
| point-control | 1.563 / 1.595 | 0.0002 / 0.0001 | 0.0003 / 0.0002 | 0.0121 / 0.0115 → 0.0126 / 0.0115 |
| between-control | 1.725 / 1.706 | 0.0006 / 0.0006 | 0.0011 / 0.0011 | 0.0150 / 0.0147 → 0.0157 / 0.0151 |
| ordered-distinct | 1.847 / 1.867 | 0.0006 / 0.0006 | 0.0013 / 0.0013 | 0.0211 / 0.0214 → 0.0212 / 0.0216 |
| union-pushdown | 2.757 / 2.774 | 0.0009 / 0.0009 | 0.0017 / 0.0017 | 0.0094 / 0.0092 → 0.0087 / 0.0090 |
| json-changing | 1.894 / 1.979 | 0.0010 / 0.0010 | 5.7987 / 5.7391 | 5.8027 / 5.7733 → 5.9470 / 5.7001 |
| json-constant | 1.746 / 1.737 | 0.0005 / 0.0006 | 0.7347 / 0.7318 | 0.8355 / 0.8590 → 0.8560 / 0.8497 |
| json-each-changing | 4.758 / 5.092 | 0.0018 / 0.0022 | 8.4114 / 8.3793 | 8.4182 / 8.5007 → 8.5450 / 8.3414 |
| json-tree-changing | 4.870 / 5.169 | 0.0031 / 0.0022 | 9.3656 / 9.4745 | 11.0595 / 9.5300 → 9.4976 / 9.4853 |
| json-each-constant | 5.763 / 6.101 | 0.0018 / 0.0016 | 4.7181 / 4.7265 | 4.8528 / 4.8756 → 4.9321 / 4.8976 |
| json-multiple-consumers | 4.727 / 4.514 | 0.0031 / 0.0030 | 14.5319 / 14.9601 | 14.5453 / 14.7353 → 14.3544 / 14.8135 |

## New writes under both durability and API contracts

Every row includes 64 individual commits per sample, two warmups and seven alternating samples. Checkpoint TRUNCATE is outside timing. Deletes continue to remove actual rows throughout the run. Endpoints are checked against SQLite. These cases are separate from the 448; NORMAL and FULL are never pooled.

| Scenario / durability / API | Before × | Current × | Managed elapsed change % | Before → current B/commit |
| --- | ---: | ---: | ---: | ---: |
| plain / Normal / ordinary | 1.664 / 1.657 | 1.638 / 1.627 | -2.0 / -2.1 | 5029 / 5029 → 5029 / 5029 |
| indexed-unchanged / Normal / ordinary | 1.655 / 1.695 | 1.525 / 1.602 | -0.6 / -6.2 | 5157 / 5157 → 5157 / 5157 |
| indexed-changing / Normal / ordinary | 1.439 / 1.430 | 1.415 / 1.456 | 2.3 / 1.2 | 5607 / 5607 → 5607 / 5607 |
| plain-delete / Normal / ordinary | 1.524 / 1.520 | 1.564 / 1.548 | 0.4 / 0.3 | 10474 / 10474 → 10474 / 10474 |
| indexed-delete / Normal / ordinary | 1.420 / 1.538 | 1.429 / 1.482 | 5.1 / -6.0 | 11068 / 11068 → 11068 / 11068 |
| generated-expression-partial / Normal / ordinary | 1.463 / 1.490 | 1.481 / 1.490 | 1.4 / -0.3 | 9791 / 9791 → 9791 / 9791 |
| partial-membership / Normal / ordinary | 1.490 / 1.480 | 1.482 / 1.489 | 0.6 / -0.8 | 9587 / 9587 → 9587 / 9587 |
| trigger-audit / Normal / ordinary | 1.393 / 1.422 | 1.357 / 1.346 | -0.1 / -1.9 | 4423 / 4423 → 4423 / 4423 |
| fk-cascade / Normal / ordinary | 1.203 / 1.210 | 1.203 / 1.257 | -2.0 / 3.0 | 21417 / 21417 → 21417 / 21417 |
| fk-empty / Normal / ordinary | 1.052 / 1.044 | 1.030 / 1.061 | 1.2 / -0.3 | 6092 / 6092 → 6092 / 6092 |
| fk-composite-parent / Normal / ordinary | 1.620 / 1.519 | 1.561 / 1.653 | 1.3 / -13.6 | 4938 / 4938 → 4938 / 4938 |
| plain / Normal / prepared | 1.387 / 1.467 | 1.276 / 1.441 | -0.1 / -0.0 | 61 / 61 → 61 / 61 |
| indexed-unchanged / Normal / prepared | 1.472 / 1.438 | 1.430 / 1.436 | -1.3 / -1.4 | 61 / 61 → 61 / 61 |
| indexed-changing / Normal / prepared | 1.241 / 1.262 | 1.253 / 1.264 | -2.2 / 2.4 | 63 / 63 → 63 / 63 |
| plain-delete / Normal / prepared | 1.320 / 1.365 | 1.380 / 1.374 | 8.4 / 3.7 | 4706 / 4706 → 4706 / 4706 |
| indexed-delete / Normal / prepared | 1.232 / 1.267 | 1.264 / 1.269 | 0.7 / 2.6 | 5007 / 5007 → 5007 / 5007 |
| generated-expression-partial / Normal / prepared | 1.321 / 1.310 | 1.330 / 1.332 | 0.6 / 0.2 | 663 / 663 → 663 / 663 |
| partial-membership / Normal / prepared | 1.338 / 1.338 | 1.316 / 1.333 | -0.1 / 0.3 | 683 / 683 → 683 / 683 |
| trigger-audit / Normal / prepared | 1.358 / 1.373 | 1.348 / 1.355 | 0.5 / -2.4 | 887 / 887 → 887 / 887 |
| fk-cascade / Normal / prepared | 1.349 / 1.364 | 1.375 / 1.443 | 1.6 / 5.3 | 17161 / 17161 → 17161 / 17161 |
| fk-empty / Normal / prepared | 1.228 / 1.231 | 1.232 / 1.209 | 0.6 / 0.1 | 2020 / 2020 → 2020 / 2020 |
| fk-composite-parent / Normal / prepared | 1.374 / 1.263 | 1.401 / 1.402 | 1.2 / 0.6 | 306 / 306 → 306 / 306 |
| plain / Full / ordinary | 1.303 / 1.256 | 1.221 / 1.248 | -2.6 / 2.1 | 5029 / 5029 → 5029 / 5029 |
| indexed-unchanged / Full / ordinary | 1.240 / 1.266 | 1.222 / 1.240 | 2.3 / -0.1 | 5157 / 5157 → 5157 / 5157 |
| indexed-changing / Full / ordinary | 1.382 / 1.260 | 1.438 / 1.198 | 4.9 / -0.2 | 5607 / 5607 → 5607 / 5607 |
| plain-delete / Full / ordinary | 1.192 / 1.177 | 1.203 / 1.176 | 0.3 / 3.0 | 10464 / 10464 → 10464 / 10464 |
| indexed-delete / Full / ordinary | 1.094 / 1.246 | 1.328 / 1.231 | -0.5 / 1.7 | 11068 / 11068 → 11068 / 11068 |
| generated-expression-partial / Full / ordinary | 1.364 / 1.248 | 1.357 / 1.236 | 0.5 / 0.9 | 9791 / 9791 → 9791 / 9791 |
| partial-membership / Full / ordinary | 1.438 / 1.288 | 1.262 / 1.241 | -9.1 / 1.7 | 9587 / 9587 → 9587 / 9587 |
| trigger-audit / Full / ordinary | 1.325 / 1.194 | 1.225 / 1.206 | -10.3 / 1.5 | 4423 / 4423 → 4423 / 4423 |
| fk-cascade / Full / ordinary | 4.150 / 1.359 | 1.327 / 1.333 | -65.9 / 1.6 | 21417 / 21417 → 21417 / 21417 |
| fk-empty / Full / ordinary | 1.248 / 1.133 | 1.093 / 1.156 | -9.5 / 7.2 | 6092 / 6092 → 6092 / 6092 |
| fk-composite-parent / Full / ordinary | 1.296 / 1.218 | 1.200 / 1.254 | 9.3 / 5.1 | 4938 / 4938 → 4938 / 4938 |
| plain / Full / prepared | 1.108 / 1.190 | 1.179 / 1.191 | -0.4 / 6.8 | 61 / 61 → 61 / 61 |
| indexed-unchanged / Full / prepared | 1.201 / 1.166 | 1.227 / 1.221 | 4.2 / 8.1 | 61 / 61 → 61 / 61 |
| indexed-changing / Full / prepared | 1.247 / 1.167 | 1.137 / 1.143 | -7.2 / 3.9 | 63 / 63 → 63 / 63 |
| plain-delete / Full / prepared | 1.161 / 1.171 | 1.113 / 1.231 | 7.1 / 9.3 | 4706 / 4706 → 4706 / 4706 |
| indexed-delete / Full / prepared | 1.279 / 1.191 | 1.123 / 1.172 | -8.8 / 0.6 | 5007 / 5007 → 5007 / 5084 |
| generated-expression-partial / Full / prepared | 1.312 / 1.187 | 1.178 / 1.175 | -8.1 / 4.0 | 663 / 663 → 663 / 663 |
| partial-membership / Full / prepared | 1.269 / 1.174 | 1.143 / 1.162 | -6.5 / 5.8 | 683 / 683 → 683 / 683 |
| trigger-audit / Full / prepared | 1.290 / 1.226 | 1.149 / 1.191 | -4.4 / -11.4 | 887 / 887 → 887 / 887 |
| fk-cascade / Full / prepared | 1.323 / 1.359 | 1.357 / 1.273 | 7.4 / 129.6 | 17161 / 17161 → 17161 / 17161 |
| fk-empty / Full / prepared | 6.438 / 1.152 | 1.192 / 1.045 | -80.5 / 26.8 | 2020 / 2020 → 2020 / 2020 |
| fk-composite-parent / Full / prepared | 1.120 / 1.218 | 1.186 / 1.201 | 6.4 / 4.5 | 306 / 306 → 306 / 306 |

## FTS4 step and completion contracts

Complete16 includes repeated bounded requests, the no-progress probe and final optimize. The step trace and final geometry are retained for every sample. Encoded input estimates bound selection to at most sixteen siblings; an oversized term/segment can exceed a requested page budget.

| Scenario | Before × | Current × | Managed change % | Before → current B/op | Current native / managed command count | Native / managed final segment bytes |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| fts4_request1 / NORMAL | 1.050 / 1.062 | 1.106 / 1.123 | 7.4 / -59.8 | 960648 / 960648 → 960648 / 960648 | 1 / 1 / 1 / 1 | 138,555 / 140,112 / 138,555 / 140,112 |
| fts4_request16 / NORMAL | 1.184 / 1.111 | 1.182 / 1.168 | -5.6 / -2.3 | 3415128 / 3415128 → 3415128 / 3415128 | 1 / 1 / 1 / 1 | 128,205 / 138,361 / 128,205 / 138,361 |
| fts4_complete16 / NORMAL | 3.172 / 3.081 | 3.253 / 3.240 | 5.4 / -0.8 | 13058720 / 13058720 → 13058720 / 13058720 | 4 / 7 / 4 / 7 | 122,991 / 124,790 / 122,991 / 124,790 |
| fts4_optimize / NORMAL | 2.953 / 3.081 | 3.023 / 2.909 | -4.3 / -3.2 | 9527784 / 9527784 → 9527784 / 9527784 | 1 / 1 / 1 / 1 | 118,824 / 118,938 / 118,824 / 118,938 |

## Dispersion and FTS collection history

The following are min–max ranges of the seven current samples in each process, not confidence intervals. Each pair keeps its own range. GC pause is the median timed pause in each process when the harness records it; “—” means not collected. New WAL and FTS4 fixtures record allocation but do not infer GC pauses from elapsed time. The original full matrix retains its separate native/managed transaction-tail diagnostics.

| Cohort / scenario | Native sample range ms, pairs 1 / 2 | Managed sample range ms, pairs 1 / 2 | Median timed GC pause ms, pairs 1 / 2 |
| --- | ---: | ---: | ---: |
| front / short-control / 10000 / 0 / 16777216 | 0.0001–0.0001 / 0.0001–0.0001 | 0.0001–0.0001 / 0.0001–0.0001 | — / — |
| front / point-control / 10000 / 0 / 16777216 | 0.0002–0.0002 / 0.0001–0.0002 | 0.0003–0.0003 / 0.0002–0.0003 | — / — |
| front / between-control / 10000 / 0 / 16777216 | 0.0003–0.0004 / 0.0003–0.0003 | 0.0011–0.0013 / 0.0011–0.0011 | — / — |
| front / ordered-distinct / 10000 / 0 / 16777216 | 0.0005–0.0005 / 0.0005–0.0005 | 0.0013–0.0014 / 0.0013–0.0013 | — / — |
| front / union-pushdown / 10000 / 0 / 16777216 | 0.0003–0.0003 / 0.0003–0.0003 | 0.0017–0.0018 / 0.0017–0.0018 | — / — |
| front / json-changing / 10000 / 0 / 16777216 | 3.2633–3.3641 / 3.2344–3.3230 | 5.7535–5.8826 / 5.7201–5.7738 | — / — |
| front / json-constant / 10000 / 0 / 16777216 | 0.5290–0.5505 / 0.5396–0.5587 | 0.7324–0.7463 / 0.7229–0.7368 | — / — |
| front / json-each-changing / 10000 / 0 / 16777216 | 3.9930–4.0720 / 4.0003–4.0834 | 8.3100–8.4611 / 8.3382–8.4049 | — / — |
| front / json-tree-changing / 10000 / 0 / 16777216 | 4.6066–4.6928 / 4.6224–4.7993 | 9.2945–9.4417 / 9.4470–10.6161 | — / — |
| front / json-each-constant / 10000 / 0 / 16777216 | 1.8253–1.9258 / 1.7628–1.8845 | 4.6885–4.7654 / 4.6769–4.8022 | — / — |
| front / json-multiple-consumers / 10000 / 0 / 16777216 | 5.5792–5.8781 / 5.5313–5.7314 | 14.4015–14.7298 / 14.8740–15.0849 | — / — |
| writes / plain / Normal / ordinary | 0.0066–0.0078 / 0.0066–0.0072 | 0.0108–0.0125 / 0.0108–0.0117 | — / — |
| writes / indexed-unchanged / Normal / ordinary | 0.0067–0.0095 / 0.0066–0.0073 | 0.0108–0.0146 / 0.0109–0.0120 | — / — |
| writes / indexed-changing / Normal / ordinary | 0.0103–0.0123 / 0.0102–0.0111 | 0.0148–0.0191 / 0.0149–0.0160 | — / — |
| writes / plain-delete / Normal / ordinary | 0.0092–0.0107 / 0.0092–0.0105 | 0.0142–0.0188 / 0.0143–0.0192 | — / — |
| writes / indexed-delete / Normal / ordinary | 0.0133–0.0146 / 0.0131–0.0138 | 0.0188–0.0966 / 0.0188–0.0953 | — / — |
| writes / generated-expression-partial / Normal / ordinary | 0.0111–0.0119 / 0.0109–0.0115 | 0.0165–0.0173 / 0.0164–0.0172 | — / — |
| writes / partial-membership / Normal / ordinary | 0.0109–0.0124 / 0.0108–0.0118 | 0.0163–0.0194 / 0.0163–0.0196 | — / — |
| writes / trigger-audit / Normal / ordinary | 0.0109–0.0118 / 0.0107–0.0117 | 0.0149–0.0164 / 0.0149–0.0153 | — / — |
| writes / fk-cascade / Normal / ordinary | 0.0244–0.0253 / 0.0243–0.0254 | 0.0294–0.0331 / 0.0298–0.0329 | — / — |
| writes / fk-empty / Normal / ordinary | 0.0152–0.0175 / 0.0151–0.0167 | 0.0158–0.0209 / 0.0157–0.0219 | — / — |
| writes / fk-composite-parent / Normal / ordinary | 0.0066–0.0088 / 0.0065–0.0073 | 0.0112–0.0167 / 0.0111–0.0153 | — / — |
| writes / plain / Normal / prepared | 0.0057–0.0410 / 0.0057–0.0061 | 0.0080–0.0096 / 0.0081–0.0088 | — / — |
| writes / indexed-unchanged / Normal / prepared | 0.0058–0.0065 / 0.0057–0.0061 | 0.0081–0.0088 / 0.0082–0.0087 | — / — |
| writes / indexed-changing / Normal / prepared | 0.0093–0.0102 / 0.0093–0.0426 | 0.0118–0.0132 / 0.0116–0.0144 | — / — |
| writes / plain-delete / Normal / prepared | 0.0076–0.0085 / 0.0075–0.0081 | 0.0101–0.0131 / 0.0105–0.0138 | — / — |
| writes / indexed-delete / Normal / prepared | 0.0112–0.0119 / 0.0110–0.0122 | 0.0142–0.0154 / 0.0140–0.0152 | — / — |
| writes / generated-expression-partial / Normal / prepared | 0.0093–0.0102 / 0.0093–0.0097 | 0.0122–0.0134 / 0.0122–0.0130 | — / — |
| writes / partial-membership / Normal / prepared | 0.0093–0.0100 / 0.0092–0.0097 | 0.0120–0.0128 / 0.0121–0.0129 | — / — |
| writes / trigger-audit / Normal / prepared | 0.0091–0.0098 / 0.0092–0.0099 | 0.0124–0.0132 / 0.0124–0.0137 | — / — |
| writes / fk-cascade / Normal / prepared | 0.0198–0.0213 / 0.0197–0.0250 | 0.0270–0.0382 / 0.0269–0.0425 | — / — |
| writes / fk-empty / Normal / prepared | 0.0109–0.0114 / 0.0108–0.0122 | 0.0132–0.0140 / 0.0130–0.0142 | — / — |
| writes / fk-composite-parent / Normal / prepared | 0.0058–0.0064 / 0.0057–0.0067 | 0.0083–0.0090 / 0.0082–0.0091 | — / — |
| writes / plain / Full / ordinary | 0.0319–0.0345 / 0.0316–0.0342 | 0.0387–0.0421 / 0.0394–0.0413 | — / — |
| writes / indexed-unchanged / Full / ordinary | 0.0322–0.0344 / 0.0319–0.0335 | 0.0399–0.0416 / 0.0393–0.0410 | — / — |
| writes / indexed-changing / Full / ordinary | 0.0364–0.0390 / 0.0369–0.0395 | 0.0501–0.1553 / 0.0442–0.0465 | — / — |
| writes / plain-delete / Full / ordinary | 0.0366–0.0396 / 0.0368–0.0408 | 0.0427–0.0545 / 0.0425–0.0506 | — / — |
| writes / indexed-delete / Full / ordinary | 0.0405–0.0427 / 0.0412–0.0438 | 0.0558–0.0601 / 0.0488–0.0548 | — / — |
| writes / generated-expression-partial / Full / ordinary | 0.0371–0.0446 / 0.0376–0.0394 | 0.0505–0.0608 / 0.0466–0.1122 | — / — |
| writes / partial-membership / Full / ordinary | 0.0373–0.0391 / 0.0369–0.0398 | 0.0474–0.0502 / 0.0469–0.0508 | — / — |
| writes / trigger-audit / Full / ordinary | 0.0370–0.0381 / 0.0369–0.0396 | 0.0456–0.0467 / 0.0450–0.0486 | — / — |
| writes / fk-cascade / Full / ordinary | 0.0557–0.0615 / 0.0543–0.0696 | 0.0688–0.0834 / 0.0685–0.0823 | — / — |
| writes / fk-empty / Full / ordinary | 0.0424–0.0452 / 0.0425–0.0449 | 0.0467–0.0596 / 0.0477–0.0607 | — / — |
| writes / fk-composite-parent / Full / ordinary | 0.0344–0.1400 / 0.0323–0.0337 | 0.0422–0.0823 / 0.0412–0.0424 | — / — |
| writes / plain / Full / prepared | 0.0313–0.0331 / 0.0324–6.5614 | 0.0363–0.0389 / 0.0372–0.0601 | — / — |
| writes / indexed-unchanged / Full / prepared | 0.0306–0.0319 / 0.0309–0.0338 | 0.0372–0.0384 / 0.0367–0.0391 | — / — |
| writes / indexed-changing / Full / prepared | 0.0358–0.0372 / 0.0366–0.0381 | 0.0411–0.0438 / 0.0419–0.0441 | — / — |
| writes / plain-delete / Full / prepared | 0.0363–0.0383 / 0.0348–0.0458 | 0.0412–0.0509 / 0.0407–11.1548 | — / — |
| writes / indexed-delete / Full / prepared | 0.0391–0.0416 / 0.0384–0.0418 | 0.0447–0.0476 / 0.0438–0.0479 | — / — |
| writes / generated-expression-partial / Full / prepared | 0.0360–0.0377 / 0.0356–0.0370 | 0.0426–0.0446 / 0.0423–0.0439 | — / — |
| writes / partial-membership / Full / prepared | 0.0358–0.0372 / 0.0360–0.0395 | 0.0416–0.0451 / 0.0423–0.0680 | — / — |
| writes / trigger-audit / Full / prepared | 0.0360–0.0506 / 0.0351–0.0374 | 0.0429–10.9589 / 0.0419–0.0440 | — / — |
| writes / fk-cascade / Full / prepared | 0.0495–0.0904 / 0.1168–0.1297 | 0.0613–0.1270 / 0.1473–0.1610 | — / — |
| writes / fk-empty / Full / prepared | 0.0372–0.0394 / 0.0485–0.0696 | 0.0443–0.0460 / 0.0522–0.0713 | — / — |
| writes / fk-composite-parent / Full / prepared | 0.0320–19.7576 / 0.0317–0.0332 | 0.0365–0.0435 / 0.0379–0.0400 | — / — |
| fts4 / fts4 / fts4_request1 / NORMAL | 0.6952–0.8550 / 0.7133–0.8473 | 0.7848–0.9796 / 0.7476–0.9296 | — / — |
| fts4 / fts4 / fts4_request16 / NORMAL | 1.1041–1.1855 / 1.1365–1.2110 | 1.3082–2.1605 / 1.2862–2.1295 | — / — |
| fts4 / fts4 / fts4_complete16 / NORMAL | 1.4363–1.5081 / 1.4205–1.6611 | 4.2096–4.9899 / 4.1610–4.8526 | — / — |
| fts4 / fts4 / fts4_optimize / NORMAL | 1.2369–1.3381 / 1.2802–1.3883 | 3.6847–4.4118 / 3.5952–4.3009 | — / — |
| retained / extensions / phrase_cold_limit | 0.6360–0.7300 / 0.3700–0.4580 | 0.3296–0.7292 / 0.2281–0.4798 | 0.0000 / 0.0000 |
| retained / extensions / phrase_cold_complete | 1.8840–1.9730 / 1.7370–2.0920 | 3.4834–3.6637 / 3.4145–3.7631 | 0.0000 / 0.0000 |
| retained / extensions / phrase_warm_history | 0.5910–0.6670 / 0.5060–0.5260 | 0.4926–0.6355 / 0.4500–0.5044 | 0.0000 / 0.0000 |
| default-retained / extensions / phrase_cold_limit | 0.1460–0.2010 / 0.3650–0.4450 | 0.2619–0.3497 / 0.3522–0.6160 | 0.0000 / 0.0000 |
| default-retained / extensions / phrase_cold_complete | 1.7120–2.0600 / 1.7900–2.2650 | 14.1247–15.7766 / 14.1915–19.6073 | 0.0000 / 0.0000 |
| default-retained / extensions / phrase_warm_history | 0.4820–0.6140 / 0.5090–0.5890 | 1.1070–1.1857 / 1.1158–1.3170 | 0.0000 / 0.0000 |

## Retained movements requiring disposition

Every >5% increase in both pairs is retained below, including preparation. A >10% flag means investigation is required; a targeted follow-up does not replace these original cohort rows. See the completion report for source attribution, follow-ups and unresolved limits.

| Cohort | Scenario | Current × | Managed time change % | Native-ratio change % | Prepare change % | >10% flag |
| --- | --- | ---: | ---: | ---: | ---: | --- |
| layers | group-mixed / 1000 / 256 / 16777216 | 2.426 / 2.371 | 0.2 / 0.4 | 1.8 / -0.4 | 20.4 / 5.4 | 5–10% |
| layers | rtree-limit / 10000 / 256 / 16777216 | 1.324 / 1.261 | 7.1 / -3.5 | 12.9 / 5.1 | -1.5 / -3.8 | 5–10% |
| layers-default | numeric-point / 1000 / 256 / 16777216 | 2.571 / 2.234 | 18.0 / 2.4 | 13.0 / 2.8 | 19.1 / 7.4 | 5–10% |
| layers-default | window-control / 1000 / 256 / 16777216 | 1.086 / 1.100 | 21.0 / 17.5 | 22.1 / 17.0 | 6.3 / -1.2 | yes |
| layers-default | sort-full / 10000 / 256 / 16777216 | 1.422 / 1.424 | 9.0 / 9.1 | 10.3 / 10.0 | 0.1 / 3.6 | 5–10% |
| spill | group-desc / 1000 / 256 / 65536 | 1.531 / 1.556 | -0.2 / -1.3 | 1.3 / -1.6 | 14.6 / 11.4 | yes |
| reads | count / 10000 / 0 / 16777216 | 1.931 / 2.008 | 2.9 / 22.4 | 6.5 / 9.9 | -2.5 / 2.1 | 5–10% |
| qualification | m1-codecs-representative / original_6_7_byte_decode | 1.399 / 1.401 | 3.5 / 15.0 | 5.8 / 14.1 | — / — | 5–10% |
| qualification | m1-codecs-representative / exact_span_page_edge_encode | 0.715 / 0.728 | 7.4 / 6.1 | 10.3 / 4.9 | — / — | 5–10% |
| qualification | m1-codecs-records / record_wide_constants_encode_owned | 0.897 / 0.956 | 0.2 / -0.1 | 6.7 / 7.0 | — / — | 5–10% |
| qualification | m3-pager / growing_wal_3000_commits / FULL / native-default | 1.414 / 0.670 | 13.3 / 81.5 | 21.4 / -57.0 | — / — | yes |
| qualification | m6-execution / sparse_parameter_name_and_index | 0.366 / 0.359 | 16.6 / -0.1 | 10.3 / 14.6 | — / — | yes |
| qualification | fts-lookup / common-limit-column | 2.274 / 2.092 | 17.5 / 9.1 | 17.5 / 9.1 | — / — | 5–10% |
| qualification | fts-lookup / common-limit-deleted | 2.454 / 2.514 | 6.9 / 5.9 | 2.4 / -9.3 | — / — | 5–10% |
| qualification | fts-merge / step-column / WAL/NORMAL | 1.320 / 1.341 | 24.8 / -40.6 | 36.9 / 16.5 | — / — | yes |
| retained | maintenance / rebuild_same / NORMAL | 1.526 / 1.683 | 1.4 / 2.8 | 5.5 / 5.6 | — / — | 5–10% |
| retained | extensions / phrase_cold_limit | 0.969 / 1.111 | 238.9 / 115.5 | -10.4 / -4.4 | — / — | yes |
| retained | extensions / prefix_cold_limit | 0.733 / 0.649 | 17.3 / 55.9 | 6.3 / -9.5 | — / — | yes |
| retained | extensions / written_native_seek | 1.362 / 1.343 | -64.9 / 5.2 | 29.7 / 8.4 | — / — | 5–10% |
| retained | extensions / written_native_reverse | 1.281 / 1.479 | -36.6 / 0.5 | 29.2 / 13.4 | — / — | yes |
| retained | extensions / written_managed_no_index_seek | 1.108 / 1.117 | 50.3 / 39.8 | 12.0 / 15.8 | — / — | yes |
| retained | extensions / written_managed_no_index_reverse | 1.192 / 1.157 | 54.8 / -28.7 | 9.0 / 76.5 | — / — | 5–10% |
| retained | extensions / fts5_large_update | 4.728 / 4.563 | -1.9 / -1.3 | 15.8 / 7.8 | — / — | 5–10% |
| retained | extensions / fts5_large_update_explicit_bounds | 4.628 / 4.574 | -2.3 / -5.6 | 9.5 / 13.2 | — / — | 5–10% |
| retained | extensions / fts5_large_delete | 4.123 / 4.244 | -1.9 / -3.6 | 9.1 / 5.8 | — / — | 5–10% |
| retained | extensions / fts4_external_large_insert | 3.936 / 4.459 | 25.8 / 52.2 | 9.1 / 21.9 | — / — | yes |
| retained | coverage / checkpoint_sql_NORMAL | 7.689 / 7.677 | 10.0 / 8.0 | 12.8 / 31.4 | — / — | yes |
| retained | coverage / checkpoint_sql_FULL | 7.690 / 7.532 | 8.9 / 10.2 | 11.9 / 28.0 | — / — | yes |
| retained | coverage / blob_write_64k_FULL | 1.679 / 1.440 | 11.1 / 5.6 | 12.4 / 1.3 | — / — | 5–10% |
| retained | merge / request16 | 1.642 / 1.572 | 13.2 / -6.7 | 11.0 / 114.9 | — / — | yes |
| default-retained | extensions / or_cold_limit | 1.111 / 1.123 | 15.2 / 9.3 | 1.3 / 5.5 | — / — | 5–10% |
| default-retained | extensions / or_warm_history | 0.892 / 0.824 | 12.3 / -0.5 | 20.3 / 7.5 | — / — | 5–10% |
| default-retained | extensions / not_cold_limit | 1.000 / 1.084 | 40.3 / 9.0 | 16.2 / 11.6 | — / — | yes |
| default-retained | extensions / not_warm_history | 0.858 / 0.882 | 30.5 / 30.1 | 18.2 / 25.8 | — / — | yes |
| default-retained | extensions / prefix_cold_limit | 0.674 / 0.806 | 14.7 / 29.1 | 10.6 / 28.1 | — / — | yes |
| default-retained | extensions / prefix_warm_history | 0.201 / 0.215 | 6.4 / 13.6 | 3.5 / 17.4 | — / — | 5–10% |
| default-retained | extensions / phrase_reverse_bound | 0.980 / 1.490 | 8.8 / 26.1 | -5.0 / 50.4 | — / — | 5–10% |
| default-retained | extensions / written_native_reverse | 1.243 / 1.345 | -9.5 / 12.8 | 11.3 / 28.0 | — / — | yes |
| default-retained | extensions / written_managed_seek | 1.343 / 1.039 | 30.6 / 40.3 | 31.8 / -2.9 | — / — | yes |
| default-retained | extensions / written_managed_reverse | 1.113 / 1.044 | 12.1 / 29.5 | 17.1 / 2.2 | — / — | yes |
| default-retained | extensions / written_managed_no_index_reverse | 1.201 / 1.201 | 56.8 / 38.1 | 20.0 / 4.4 | — / — | yes |
| default-retained | extensions / fts4_large_delete | 4.782 / 4.982 | 1.4 / 19.2 | 13.2 / 22.5 | — / — | yes |
| default-retained | extensions / fts5_large_update | 3.987 / 4.045 | -3.6 / -4.4 | 10.1 / 6.6 | — / — | 5–10% |
| default-retained | extensions / fts5_large_update_explicit_bounds | 3.666 / 3.829 | -7.3 / -3.2 | 5.8 / 6.2 | — / — | 5–10% |
| default-retained | extensions / fts5_large_delete | 3.526 / 3.681 | -2.9 / -3.6 | 6.4 / 6.1 | — / — | 5–10% |
| default-retained | extensions / contentless_large_delete | 1.247 / 1.350 | -10.5 / 4.1 | 26.1 / 9.9 | — / — | 5–10% |
| default-retained | extensions / fts4_contentless_large_insert | 3.438 / 3.472 | 3.0 / 4.9 | 5.3 / 6.0 | — / — | 5–10% |
| default-retained | extensions / legacy_contentless_large_insert | 2.989 / 3.093 | -3.0 / -3.4 | 6.7 / 5.4 | — / — | 5–10% |
| default-retained | coverage / checkpoint_sql_NORMAL | 6.727 / 8.425 | 12.5 / 1.9 | 10.9 / 5.6 | — / — | 5–10% |
| startup8 | extensions / phrase_cold_limit | 1.259 / 1.645 | 37.2 / 15.0 | -26.0 / 2.8 | — / — | yes |
| startup8 | coverage / eight_readers_one_writer_NORMAL | 4.741 / 3.692 | -0.5 / 29.5 | 20.7 / 9.2 | — / — | 5–10% |
| front | between-control / 10000 / 0 / 16777216 | 3.826 / 3.987 | 12.2 / 3.8 | 5.8 / 7.0 | -2.2 / 1.3 | 5–10% |
| writes | fk-composite-parent / Full / ordinary | 1.200 / 1.254 | 9.3 / 5.1 | -7.4 / 2.9 | — / — | 5–10% |
| writes | plain-delete / Full / prepared | 1.113 / 1.231 | 7.1 / 9.3 | -4.1 / 5.2 | — / — | 5–10% |
| writes | fk-cascade / Full / prepared | 1.357 / 1.273 | 7.4 / 129.6 | 2.5 / -6.3 | — / — | 5–10% |
| fts4 | fts4 / fts4_request1 / NORMAL | 1.106 / 1.123 | 7.4 / -59.8 | 5.3 / 5.8 | — / — | 5–10% |
