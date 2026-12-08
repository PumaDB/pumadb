# M17.3–M17.5 measured overview

Slowdown is managed median / pinned native SQLite median. Paired values retain the reversed run order; positive managed change means slower. Counts are cumulative and require both unrounded ratios strictly below each threshold. Cohorts overlap in workload coverage and must not be summed into one denominator.

[Implementation and remaining gates](performance-m17-execution.md)

| Cohort | Cases | Before <1 / <1.2 / <1.6 / <2 / <5× | Current <1 / <1.2 / <1.6 / <2 / <5× | Repeated >10% time / ratio / prepare flags |
| --- | ---: | ---: | ---: | ---: |
| layers (`docs/performance/performance-m17-mid-c21-layers.md`) | 70 | 7 / 11 / 26 / 39 / 70 | 9 / 12 / 31 / 41 / 70 | 0 / 0 / 0 |
| layers-default (`docs/performance/performance-m17-mid-c21-layers-default.md`) | 70 | 6 / 13 / 26 / 39 / 68 | 5 / 12 / 26 / 37 / 68 | 4 / 4 / 2 |
| spill (`docs/performance/performance-m17-mid-c21-spill.md`) | 15 | 1 / 3 / 3 / 6 / 12 | 1 / 3 / 5 / 7 / 12 | 0 / 0 / 0 |
| tiny (`docs/performance/performance-m17-mid-c21-tiny.md`) | 21 | 0 / 1 / 2 / 6 / 8 | 1 / 1 / 3 / 6 / 8 | 0 / 0 / 0 |
| overflow (`docs/performance/performance-m17-mid-c21-overflow.md`) | 6 | 0 / 1 / 2 / 2 / 2 | 0 / 1 / 2 / 2 / 2 | 0 / 0 / 0 |
| rtree-scale (`docs/performance/performance-m17-mid-c21-rtree-scale.md`) | 6 | 0 / 1 / 2 / 4 / 6 | 0 / 1 / 2 / 4 / 6 | 0 / 0 / 0 |
| rtree-zero (`docs/performance/performance-m17-mid-c21-rtree-zero.md`) | 6 | 0 / 1 / 2 / 4 / 5 | 1 / 1 / 3 / 4 / 5 | 0 / 0 / 0 |
| rtree-tiny (`docs/performance/performance-m17-mid-c21-rtree-tiny.md`) | 6 | 0 / 1 / 2 / 4 / 5 | 1 / 1 / 3 / 4 / 5 | 0 / 0 / 0 |
| reads (`docs/performance/performance-m17-mid-c21-reads.md`) | 74 | 11 / 14 / 17 / 22 / 66 | 13 / 14 / 21 / 25 / 67 | 0 / 0 / 0 |
| default (`docs/performance/performance-m17-mid-c21-default.md`) | 74 | 14 / 14 / 14 / 17 / 33 | 14 / 14 / 15 / 18 / 33 | 2 / 5 / 0 |
| wal (`docs/performance/performance-m17-mid-c21-wal.md`) | 12 | 0 / 0 / 11 / 12 / 12 | 0 / 0 / 11 / 12 / 12 | 0 / 0 / 0 |
| qualification (`docs/performance/performance-m17-mid-c21-qualification-scenarios.md`) | 448 | 77 / 159 / 231 / 284 / 438 | 71 / 167 / 252 / 328 / 439 | 2 / 4 / 0 |
| retained (`docs/performance/performance-m17-mid-c21-retained.md`) | 120 | 14 / 24 / 46 / 65 / 105 | 17 / 24 / 45 / 68 / 105 | 0 / 1 / 0 |
| default-retained (`docs/performance/performance-m17-mid-c21-default-retained.md`) | 68 | 8 / 15 / 27 / 39 / 56 | 8 / 16 / 26 / 38 / 57 | 2 / 1 / 0 |
| startup8 (`docs/performance/performance-m17-mid-c21-startup8.md`) | 8 | 0 / 0 / 0 / 1 / 6 | 0 / 0 / 0 / 1 / 6 | 0 / 0 / 0 |
| UTF-8 (`docs/performance/performance-m17-mid-c21-UTF-8.md`) | 6 | 0 / 1 / 3 / 3 / 6 | 0 / 1 / 3 / 4 / 6 | 0 / 0 / 0 |
| UTF-16le (`docs/performance/performance-m17-mid-c21-UTF-16le.md`) | 6 | 0 / 1 / 2 / 2 / 5 | 0 / 1 / 2 / 3 / 5 | 0 / 0 / 0 |
| UTF-16be (`docs/performance/performance-m17-mid-c21-UTF-16be.md`) | 6 | 0 / 1 / 2 / 2 / 5 | 0 / 1 / 2 / 3 / 5 | 0 / 0 / 0 |
| front (`docs/performance/performance-m17-mid-c21-front.md`) | 22 | 0 / 0 / 3 / 8 / 19 | 0 / 0 / 3 / 8 / 20 | 0 / 0 / 0 |
| front-default (`docs/performance/performance-m17-mid-c21-front-default.md`) | 22 | 0 / 0 / 5 / 10 / 16 | 0 / 0 / 3 / 10 / 16 | 0 / 1 / 0 |
| writes (`docs/performance/performance-m17-mid-c21-writes.md`) | 44 | 0 / 7 / 40 / 44 / 44 | 0 / 6 / 41 / 44 / 44 | 0 / 0 / 0 |
| fts4 (`docs/performance/performance-m17-mid-c21-fts4.md`) | 4 | 0 / 0 / 0 / 0 / 2 | 0 / 0 / 1 / 1 / 2 | 0 / 0 / 0 |

## Original 448 families

| Family | Cases | Current <1 / <1.2 / <1.6 / <2 / <5× | Below / crossing / above 1.2× | Native slowdown range × |
| --- | ---: | ---: | ---: | ---: |
| m1-codecs | 1 | 1 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 0.504–0.513 |
| m1-codecs-representative | 12 | 6 / 6 / 10 / 10 / 12 | 6 / 0 / 6 | 0.499–2.776 |
| m1-codecs-records | 16 | 11 / 15 / 16 / 16 / 16 | 15 / 1 / 0 | 0.468–1.201 |
| m1-codecs-values | 27 | 13 / 25 / 27 / 27 / 27 | 25 / 0 / 2 | 0.396–1.347 |
| m1-codecs-comparisons | 1 | 0 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 1.018–1.050 |
| m1-codecs-checksums | 12 | 3 / 10 / 12 / 12 / 12 | 10 / 0 / 2 | 0.730–1.346 |
| m2-vfs | 10 | 0 / 6 / 6 / 7 / 9 | 6 / 0 / 4 | 1.007–58.198 |
| m3-pager-basic | 5 | 0 / 0 / 3 / 5 / 5 | 0 / 0 / 5 | 1.221–1.838 |
| m3-savepoints | 1 | 1 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 0.231–0.239 |
| m3-pager | 13 | 0 / 8 / 10 / 13 / 13 | 8 / 1 / 4 | 0.971–1.886 |
| m4-btree | 6 | 2 / 4 / 6 / 6 / 6 | 4 / 0 / 2 | 0.578–1.597 |
| m4-indexes | 1 | 0 / 0 / 1 / 1 / 1 | 0 / 0 / 1 | 1.377–1.391 |
| m4-indexes-owned | 1 | 0 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 1.118–1.143 |
| m5-prepare | 44 | 4 / 23 / 41 / 44 / 44 | 23 / 2 / 19 | 0.549–1.667 |
| m6-execution | 7 | 2 / 7 / 7 / 7 / 7 | 7 / 0 / 0 | 0.346–1.102 |
| m7-dml | 10 | 2 / 8 / 10 / 10 / 10 | 8 / 1 / 1 | 0.924–1.254 |
| m7-dml-long | 7 | 0 / 7 / 7 / 7 / 7 | 7 / 0 / 0 | 1.011–1.194 |
| m7-maintenance | 5 | 3 / 5 / 5 / 5 / 5 | 5 / 0 / 0 | 0.325–1.183 |
| sql | 6 | 0 / 3 / 6 / 6 / 6 | 3 / 2 / 1 | 1.067–1.476 |
| queries | 38 | 3 / 5 / 9 / 22 / 38 | 5 / 1 / 32 | 0.492–4.116 |
| builtins | 60 | 0 / 3 / 15 / 43 / 58 | 3 / 0 / 57 | 1.000–5.320 |
| api | 14 | 2 / 4 / 7 / 11 / 14 | 4 / 0 / 10 | 0.315–3.052 |
| extensions | 39 | 1 / 4 / 12 / 17 / 36 | 4 / 0 / 35 | 0.819–8.995 |
| fts-maintenance | 12 | 0 / 0 / 0 / 2 / 11 | 0 / 0 / 12 | 1.538–7.306 |
| fts-lookup | 49 | 13 / 13 / 15 / 23 / 49 | 13 / 0 / 36 | 0.167–4.204 |
| fts-merge | 11 | 0 / 0 / 3 / 6 / 9 | 0 / 0 / 11 | 1.257–5.248 |
| parity-functions | 28 | 4 / 7 / 12 / 14 / 28 | 7 / 0 / 21 | 0.672–4.868 |
| parity-maintenance | 12 | 0 / 0 / 8 / 10 / 12 | 0 / 3 / 9 | 0.651–2.655 |

Ranges include labelled ownership and subsystem diagnostics; they are not workload-weighted overall speedups.

## New execution scenarios at 10k rows

| Scenario | Before × | Current × | Managed elapsed change % | Before → current B/op |
| --- | ---: | ---: | ---: | ---: |
| short-control | 1.499 / 1.502 | 1.502 / 1.412 | 0.0 / 0.0 | 0 / 0 → 0 / 0 |
| point-control | 1.818 / 1.764 | 1.745 / 1.695 | -4.0 / -4.0 | 0 / 0 → 0 / 0 |
| between-control | 4.070 / 4.357 | 3.975 / 4.114 | -9.4 / -8.5 | 3424 / 3424 → 3128 / 3128 |
| ordered-distinct | 2.734 / 2.854 | 2.779 / 2.897 | 0.8 / 1.5 | 3408 / 3408 → 3384 / 3384 |
| union-pushdown | 8.469 / 8.661 | 5.527 / 5.913 | -27.1 / -31.7 | 9136 / 9136 → 7072 / 7072 |
| json-changing | 1.857 / 1.876 | 1.757 / 1.756 | -5.9 / -4.1 | 3264016 / 3264016 → 3264016 / 3264016 |
| json-constant | 1.418 / 1.398 | 1.488 / 1.735 | -1.6 / 23.8 | 136 / 136 → 136 / 136 |
| json-each-changing | 2.386 / 2.381 | 2.121 / 2.132 | -10.4 / -11.1 | 8548384 / 8548384 → 8548376 / 8548376 |
| json-tree-changing | 2.147 / 2.112 | 2.037 / 2.034 | -4.9 / -4.2 | 11988384 / 11988384 → 11988376 / 11988376 |
| json-each-constant | 2.901 / 2.869 | 2.594 / 2.585 | -11.1 / -11.4 | 13843416 / 13843416 → 13523264 / 13523264 |
| json-multiple-consumers | 3.002 / 2.965 | 2.625 / 2.609 | -12.4 / -12.0 | 28947400 / 28947400 → 25907392 / 25907392 |

## Preparation and latency contracts

These 10k untiered observations separate fresh prepare/finalize, first returned row and complete consumption. Cold measurements are one observation per fresh process/history, not a statistically qualified startup median. The complete raw reports retain all seven timing and allocation samples, default-runtime counterparts and early-reset checks.

| Scenario | Current prepare slowdown × | Managed first row ms | Managed complete query ms | Cold before → current ms |
| --- | ---: | ---: | ---: | ---: |
| short-control | 1.114 / 1.140 | 0.0000 / 0.0000 | 0.0001 / 0.0001 | 0.0021 / 0.0019 → 0.0020 / 0.0020 |
| point-control | 1.591 / 1.587 | 0.0001 / 0.0001 | 0.0002 / 0.0002 | 0.0140 / 0.0130 → 0.0116 / 0.0120 |
| between-control | 1.686 / 1.751 | 0.0006 / 0.0006 | 0.0011 / 0.0011 | 0.0165 / 0.0158 → 0.0146 / 0.0153 |
| ordered-distinct | 1.789 / 1.880 | 0.0006 / 0.0006 | 0.0013 / 0.0013 | 0.0196 / 0.0204 → 0.0210 / 0.0217 |
| union-pushdown | 2.818 / 2.784 | 0.0009 / 0.0009 | 0.0018 / 0.0017 | 0.0123 / 0.0112 → 0.0090 / 0.0087 |
| json-changing | 1.913 / 1.987 | 0.0012 / 0.0016 | 5.7695 / 5.8155 | 6.2225 / 6.1741 → 5.7429 / 5.9062 |
| json-constant | 1.768 / 1.768 | 0.0006 / 0.0006 | 0.7302 / 0.8975 | 0.8662 / 0.8458 → 0.8468 / 0.9632 |
| json-each-changing | 4.882 / 4.929 | 0.0023 / 0.0024 | 8.5164 / 8.4502 | 9.4952 / 9.4916 → 8.6780 / 8.5731 |
| json-tree-changing | 4.910 / 4.952 | 0.0031 / 0.0028 | 9.5543 / 9.6016 | 10.2582 / 10.1021 → 9.7032 / 9.7446 |
| json-each-constant | 5.931 / 5.812 | 0.0019 / 0.0019 | 4.7496 / 4.7717 | 5.3426 / 5.3996 → 4.9571 / 4.9175 |
| json-multiple-consumers | 4.252 / 4.400 | 0.0054 / 0.0034 | 14.7512 / 14.6843 | 17.0390 / 16.5514 → 14.8699 / 14.9414 |

## New writes under both durability and API contracts

Every row includes 64 individual commits per sample, two warmups and seven alternating samples. Checkpoint TRUNCATE is outside timing. Deletes continue to remove actual rows throughout the run. Endpoints are checked against SQLite. These cases are separate from the 448; NORMAL and FULL are never pooled.

| Scenario / durability / API | Before × | Current × | Managed elapsed change % | Before → current B/commit |
| --- | ---: | ---: | ---: | ---: |
| plain / Normal / ordinary | 1.644 / 1.681 | 1.616 / 1.661 | 0.1 / 14.6 | 5013 / 5013 → 5029 / 5029 |
| indexed-unchanged / Normal / ordinary | 1.611 / 1.623 | 1.584 / 1.619 | -2.0 / -1.6 | 5141 / 5141 → 5157 / 5157 |
| indexed-changing / Normal / ordinary | 1.412 / 1.398 | 1.392 / 1.371 | -2.2 / -0.3 | 5591 / 5591 → 5607 / 5607 |
| plain-delete / Normal / ordinary | 1.554 / 1.603 | 1.534 / 1.534 | -5.1 / -5.6 | 11171 / 11171 → 10474 / 10474 |
| indexed-delete / Normal / ordinary | 1.526 / 1.435 | 1.468 / 1.486 | -4.9 / 5.1 | 11684 / 11684 → 11068 / 11068 |
| generated-expression-partial / Normal / ordinary | 1.452 / 1.495 | 1.464 / 1.469 | 0.0 / -1.2 | 9775 / 9775 → 9791 / 9791 |
| partial-membership / Normal / ordinary | 1.521 / 1.488 | 1.567 / 1.495 | 2.7 / -1.2 | 9571 / 9571 → 9587 / 9587 |
| trigger-audit / Normal / ordinary | 1.411 / 1.363 | 1.361 / 1.401 | -12.9 / 1.4 | 4407 / 4407 → 4423 / 4423 |
| fk-cascade / Normal / ordinary | 1.185 / 1.199 | 1.204 / 1.231 | -1.6 / 1.3 | 21321 / 21321 → 21417 / 21417 |
| fk-empty / Normal / ordinary | 1.054 / 1.055 | 1.096 / 1.058 | 7.8 / -2.1 | 6060 / 6060 → 6092 / 6092 |
| fk-composite-parent / Normal / ordinary | 1.716 / 1.717 | 1.672 / 1.869 | 4.0 / 19.3 | 4922 / 4922 → 4938 / 4938 |
| plain / Normal / prepared | 1.352 / 1.405 | 1.436 / 1.419 | -16.5 / -2.1 | 61 / 61 → 61 / 61 |
| indexed-unchanged / Normal / prepared | 1.405 / 1.428 | 1.415 / 1.394 | 0.6 / -0.2 | 61 / 61 → 61 / 61 |
| indexed-changing / Normal / prepared | 1.239 / 1.266 | 1.279 / 1.230 | -4.3 / -0.7 | 63 / 63 → 63 / 63 |
| plain-delete / Normal / prepared | 1.339 / 1.280 | 1.352 / 1.373 | -4.4 / 1.6 | 4730 / 4730 → 4706 / 4706 |
| indexed-delete / Normal / prepared | 1.251 / 1.251 | 1.247 / 1.294 | -1.0 / 5.2 | 5031 / 5031 → 5007 / 5007 |
| generated-expression-partial / Normal / prepared | 1.277 / 1.296 | 1.304 / 1.324 | -3.0 / 0.3 | 663 / 663 → 663 / 663 |
| partial-membership / Normal / prepared | 1.285 / 1.298 | 1.315 / 1.135 | -7.0 / 12.6 | 683 / 683 → 683 / 683 |
| trigger-audit / Normal / prepared | 1.317 / 1.330 | 1.322 / 1.303 | -2.9 / -13.4 | 887 / 887 → 887 / 887 |
| fk-cascade / Normal / prepared | 1.316 / 1.322 | 1.329 / 1.363 | -2.0 / 2.4 | 17081 / 17081 → 17161 / 17161 |
| fk-empty / Normal / prepared | 1.216 / 1.217 | 1.210 / 1.257 | 0.3 / 2.5 | 2004 / 2004 → 2020 / 2020 |
| fk-composite-parent / Normal / prepared | 1.389 / 1.421 | 1.379 / 1.413 | -5.4 / -0.8 | 306 / 306 → 306 / 306 |
| plain / Full / ordinary | 1.210 / 1.286 | 1.240 / 1.279 | 9.0 / 2.8 | 5013 / 5013 → 5029 / 5029 |
| indexed-unchanged / Full / ordinary | 1.228 / 1.279 | 1.256 / 1.185 | -0.0 / 1.1 | 5141 / 5141 → 5157 / 5157 |
| indexed-changing / Full / ordinary | 1.234 / 1.285 | 1.221 / 1.273 | 2.4 / -3.0 | 5591 / 5591 → 5607 / 5607 |
| plain-delete / Full / ordinary | 1.192 / 1.238 | 1.185 / 1.193 | -1.6 / -5.2 | 11116 / 11116 → 10464 / 10464 |
| indexed-delete / Full / ordinary | 1.210 / 1.335 | 1.224 / 1.276 | -1.6 / -12.4 | 11597 / 11597 → 10981 / 11068 |
| generated-expression-partial / Full / ordinary | 1.234 / 1.264 | 1.252 / 1.283 | -3.4 / -1.3 | 9775 / 9775 → 9791 / 9791 |
| partial-membership / Full / ordinary | 1.179 / 1.307 | 1.193 / 1.385 | 1.0 / -0.8 | 9571 / 9571 → 9587 / 9587 |
| trigger-audit / Full / ordinary | 1.191 / 1.224 | 1.192 / 1.264 | -3.3 / 2.6 | 4407 / 4407 → 4423 / 4423 |
| fk-cascade / Full / ordinary | 1.311 / 1.270 | 1.339 / 1.301 | -1.6 / 4.9 | 21321 / 21321 → 21417 / 21417 |
| fk-empty / Full / ordinary | 1.119 / 1.124 | 1.140 / 1.213 | -2.9 / 3.0 | 6060 / 6060 → 6092 / 6092 |
| fk-composite-parent / Full / ordinary | 1.356 / 1.315 | 1.268 / 1.280 | -4.4 / -0.1 | 4922 / 4922 → 4938 / 4938 |
| plain / Full / prepared | 1.166 / 1.255 | 1.194 / 1.252 | -1.8 / 1.4 | 61 / 61 → 61 / 61 |
| indexed-unchanged / Full / prepared | 1.236 / 1.230 | 1.209 / 1.212 | -3.7 / -0.4 | 61 / 61 → 61 / 61 |
| indexed-changing / Full / prepared | 1.155 / 1.180 | 1.183 / 1.236 | -2.3 / -6.6 | 63 / 63 → 63 / 63 |
| plain-delete / Full / prepared | 1.132 / 1.162 | 1.120 / 1.122 | -4.9 / -0.7 | 4730 / 4730 → 4706 / 4706 |
| indexed-delete / Full / prepared | 1.143 / 1.212 | 1.148 / 1.152 | -2.2 / -6.3 | 5108 / 5031 → 5007 / 5084 |
| generated-expression-partial / Full / prepared | 1.225 / 1.208 | 1.208 / 1.208 | -2.9 / -6.0 | 663 / 663 → 663 / 663 |
| partial-membership / Full / prepared | 1.193 / 1.167 | 1.163 / 1.182 | -2.5 / -4.1 | 683 / 683 → 683 / 683 |
| trigger-audit / Full / prepared | 1.132 / 1.217 | 1.155 / 1.162 | 1.1 / -5.2 | 887 / 887 → 887 / 887 |
| fk-cascade / Full / prepared | 1.267 / 1.294 | 1.298 / 1.238 | -2.8 / 0.6 | 17081 / 17081 → 17161 / 17161 |
| fk-empty / Full / prepared | 1.142 / 1.149 | 1.212 / 1.190 | 8.1 / -1.4 | 2004 / 2004 → 2020 / 2020 |
| fk-composite-parent / Full / prepared | 1.178 / 1.236 | 1.222 / 1.186 | 5.0 / -8.2 | 306 / 306 → 306 / 306 |

## FTS4 step and completion contracts

Complete16 includes repeated bounded requests, the no-progress probe and final optimize. The step trace and final geometry are retained for every sample. Encoded input estimates bound selection to at most sixteen siblings; an oversized term/segment can exceed a requested page budget.

| Scenario | Before × | Current × | Managed change % | Before → current B/op | Current native / managed command count | Native / managed final segment bytes |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| fts4_request1 / NORMAL | 1.527 / 3.425 | 1.561 / 1.557 | -0.2 / -57.9 | 2198272 / 2198272 → 2193096 / 2193096 | 1 / 1 / 1 / 1 | 138,555 / 140,112 / 138,555 / 140,112 |
| fts4_request16 / NORMAL | 3.471 / 3.586 | 3.446 / 3.516 | -2.5 / -3.0 | 7956248 / 7956248 → 7950784 / 7950784 | 1 / 1 / 1 / 1 | 128,205 / 138,361 / 128,205 / 138,361 |
| fts4_complete16 / NORMAL | 12.791 / 12.665 | 11.203 / 11.641 | -6.8 / -6.0 | 33695928 / 33695912 → 33685968 / 33685968 | 4 / 7 / 4 / 7 | 122,991 / 124,790 / 122,991 / 124,790 |
| fts4_optimize / NORMAL | 10.494 / 10.655 | 9.347 / 11.443 | -8.8 / 12.0 | 15081336 / 15081336 → 15077824 / 15077824 | 1 / 1 / 1 / 1 | 118,824 / 118,938 / 118,824 / 118,938 |

## Dispersion and FTS collection history

The following are min–max ranges of the seven current samples in each process, not confidence intervals. Each pair keeps its own range. GC pause is the median timed pause in each process when the harness records it; “—” means not collected. New WAL and FTS4 fixtures record allocation but do not infer GC pauses from elapsed time. The original full matrix retains its separate native/managed transaction-tail diagnostics.

| Cohort / scenario | Native sample range ms, pairs 1 / 2 | Managed sample range ms, pairs 1 / 2 | Median timed GC pause ms, pairs 1 / 2 |
| --- | ---: | ---: | ---: |
| front / short-control / 10000 / 0 / 16777216 | 0.0001–0.0001 / 0.0001–0.0001 | 0.0001–0.0001 / 0.0001–0.0001 | — / — |
| front / point-control / 10000 / 0 / 16777216 | 0.0001–0.0001 / 0.0001–0.0001 | 0.0002–0.0002 / 0.0002–0.0002 | — / — |
| front / between-control / 10000 / 0 / 16777216 | 0.0003–0.0003 / 0.0003–0.0007 | 0.0010–0.0011 / 0.0010–0.0011 | — / — |
| front / ordered-distinct / 10000 / 0 / 16777216 | 0.0005–0.0005 / 0.0005–0.0005 | 0.0013–0.0014 / 0.0013–0.0014 | — / — |
| front / union-pushdown / 10000 / 0 / 16777216 | 0.0003–0.0004 / 0.0003–0.0003 | 0.0017–0.0024 / 0.0017–0.0017 | — / — |
| front / json-changing / 10000 / 0 / 16777216 | 3.2201–3.3531 / 3.2306–3.3252 | 5.7590–5.8371 / 5.7910–5.8219 | — / — |
| front / json-constant / 10000 / 0 / 16777216 | 0.4870–0.5129 / 0.5137–0.5474 | 0.7195–0.7496 / 0.8866–0.9083 | — / — |
| front / json-each-changing / 10000 / 0 / 16777216 | 3.9479–4.0739 / 3.9289–4.0230 | 8.5135–8.6581 / 8.4106–8.5435 | — / — |
| front / json-tree-changing / 10000 / 0 / 16777216 | 4.6196–4.7244 / 4.6639–4.7634 | 9.4959–9.6494 / 9.5594–9.6403 | — / — |
| front / json-each-constant / 10000 / 0 / 16777216 | 1.8118–1.8941 / 1.7885–1.8695 | 4.7396–4.7853 / 4.7211–4.7944 | — / — |
| front / json-multiple-consumers / 10000 / 0 / 16777216 | 5.5090–5.7112 / 5.5392–5.6982 | 14.6826–14.9118 / 14.5685–14.7143 | — / — |
| writes / plain / Normal / ordinary | 0.0068–0.0072 / 0.0074–0.0085 | 0.0110–0.0124 / 0.0128–0.0151 | — / — |
| writes / indexed-unchanged / Normal / ordinary | 0.0068–0.0074 / 0.0067–0.0075 | 0.0109–0.0126 / 0.0111–0.0135 | — / — |
| writes / indexed-changing / Normal / ordinary | 0.0105–0.0125 / 0.0107–0.0119 | 0.0146–0.0166 / 0.0146–0.0168 | — / — |
| writes / plain-delete / Normal / ordinary | 0.0093–0.0099 / 0.0094–0.0120 | 0.0141–0.0198 / 0.0142–0.0222 | — / — |
| writes / indexed-delete / Normal / ordinary | 0.0133–0.0141 / 0.0136–0.0161 | 0.0185–0.0960 / 0.0189–0.0975 | — / — |
| writes / generated-expression-partial / Normal / ordinary | 0.0113–0.0130 / 0.0112–0.0123 | 0.0166–0.0176 / 0.0165–0.0178 | — / — |
| writes / partial-membership / Normal / ordinary | 0.0110–0.0119 / 0.0110–0.0119 | 0.0165–0.0192 / 0.0163–0.0187 | — / — |
| writes / trigger-audit / Normal / ordinary | 0.0110–0.0124 / 0.0109–0.0118 | 0.0150–0.0163 / 0.0151–0.0175 | — / — |
| writes / fk-cascade / Normal / ordinary | 0.0246–0.0250 / 0.0245–0.0259 | 0.0290–0.0332 / 0.0300–0.0340 | — / — |
| writes / fk-empty / Normal / ordinary | 0.0153–0.0186 / 0.0151–0.0166 | 0.0165–0.0242 / 0.0158–0.0199 | — / — |
| writes / fk-composite-parent / Normal / ordinary | 0.0068–0.0080 / 0.0065–0.0817 | 0.0115–0.0169 / 0.0116–0.0356 | — / — |
| writes / plain / Normal / prepared | 0.0058–0.0065 / 0.0056–0.0063 | 0.0081–0.0087 / 0.0079–0.0089 | — / — |
| writes / indexed-unchanged / Normal / prepared | 0.0058–0.0066 / 0.0058–0.0063 | 0.0082–0.0091 / 0.0081–0.0088 | — / — |
| writes / indexed-changing / Normal / prepared | 0.0095–0.0742 / 0.0094–0.0108 | 0.0120–0.0281 / 0.0117–0.0127 | — / — |
| writes / plain-delete / Normal / prepared | 0.0075–0.0081 / 0.0076–0.0100 | 0.0101–0.0138 / 0.0102–0.0184 | — / — |
| writes / indexed-delete / Normal / prepared | 0.0115–0.0120 / 0.0112–0.0128 | 0.0143–0.0155 / 0.0141–0.0191 | — / — |
| writes / generated-expression-partial / Normal / prepared | 0.0094–0.0105 / 0.0094–0.0106 | 0.0125–0.0140 / 0.0124–0.0134 | — / — |
| writes / partial-membership / Normal / prepared | 0.0095–0.0100 / 0.0101–0.0125 | 0.0124–0.0135 / 0.0135–0.0152 | — / — |
| writes / trigger-audit / Normal / prepared | 0.0094–0.0104 / 0.0095–0.0104 | 0.0125–0.0138 / 0.0126–0.0144 | — / — |
| writes / fk-cascade / Normal / prepared | 0.0196–0.0229 / 0.0201–0.0210 | 0.0268–0.0378 / 0.0268–0.0399 | — / — |
| writes / fk-empty / Normal / prepared | 0.0109–0.0117 / 0.0106–0.0129 | 0.0134–0.0143 / 0.0133–0.0143 | — / — |
| writes / fk-composite-parent / Normal / prepared | 0.0059–0.0067 / 0.0059–0.0066 | 0.0083–0.0092 / 0.0083–0.0099 | — / — |
| writes / plain / Full / ordinary | 0.0330–0.0343 / 0.0311–0.0328 | 0.0404–0.0421 / 0.0404–0.0438 | — / — |
| writes / indexed-unchanged / Full / ordinary | 0.0325–0.0347 / 0.0321–0.1362 | 0.0402–0.0419 / 0.0388–0.0552 | — / — |
| writes / indexed-changing / Full / ordinary | 0.0377–0.0400 / 0.0358–0.0388 | 0.0460–0.0502 / 0.0457–0.0500 | — / — |
| writes / plain-delete / Full / ordinary | 0.0368–0.0395 / 0.0371–0.0407 | 0.0443–0.0537 / 0.0443–0.0477 | — / — |
| writes / indexed-delete / Full / ordinary | 0.0415–0.0451 / 0.0413–0.0448 | 0.0513–0.0543 / 0.0531–0.0574 | — / — |
| writes / generated-expression-partial / Full / ordinary | 0.0373–0.0404 / 0.0375–0.0398 | 0.0462–0.0491 / 0.0467–0.0517 | — / — |
| writes / partial-membership / Full / ordinary | 0.0388–0.0436 / 0.0367–0.0399 | 0.0470–0.0518 / 0.0473–0.0559 | — / — |
| writes / trigger-audit / Full / ordinary | 0.0390–0.0483 / 0.0376–0.1068 | 0.0459–0.0517 / 0.0484–0.1082 | — / — |
| writes / fk-cascade / Full / ordinary | 0.0535–0.0577 / 0.0531–0.0654 | 0.0744–0.0788 / 0.0728–0.0810 | — / — |
| writes / fk-empty / Full / ordinary | 0.0432–0.0446 / 0.0417–0.0451 | 0.0483–0.0589 / 0.0505–0.0640 | — / — |
| writes / fk-composite-parent / Full / ordinary | 0.0332–0.0348 / 0.0332–0.0355 | 0.0410–0.0433 / 0.0414–0.0454 | — / — |
| writes / plain / Full / prepared | 0.0312–0.0403 / 0.0299–0.0380 | 0.0368–0.0854 / 0.0386–0.0406 | — / — |
| writes / indexed-unchanged / Full / prepared | 0.0310–0.0328 / 0.0296–0.0320 | 0.0377–0.0408 / 0.0373–0.0399 | — / — |
| writes / indexed-changing / Full / prepared | 0.0367–0.0386 / 0.0336–0.0384 | 0.0432–0.0447 / 0.0394–0.0441 | — / — |
| writes / plain-delete / Full / prepared | 0.0352–0.0381 / 0.0350–0.0392 | 0.0398–0.0529 / 0.0401–0.0562 | — / — |
| writes / indexed-delete / Full / prepared | 0.0406–0.0435 / 0.0392–0.0434 | 0.0465–0.0501 / 0.0434–0.0492 | — / — |
| writes / generated-expression-partial / Full / prepared | 0.0361–0.0379 / 0.0352–0.0726 | 0.0429–0.0453 / 0.0413–0.0685 | — / — |
| writes / partial-membership / Full / prepared | 0.0370–0.0386 / 0.0333–0.0359 | 0.0429–0.0456 / 0.0403–0.0440 | — / — |
| writes / trigger-audit / Full / prepared | 0.0370–0.0432 / 0.0348–6.3708 | 0.0425–0.0499 / 0.0413–0.2759 | — / — |
| writes / fk-cascade / Full / prepared | 0.0484–0.0505 / 0.0478–0.0583 | 0.0640–0.0680 / 0.0631–0.0694 | — / — |
| writes / fk-empty / Full / prepared | 0.0389–0.0418 / 0.0370–0.0391 | 0.0466–0.0503 / 0.0430–0.0456 | — / — |
| writes / fk-composite-parent / Full / prepared | 0.0322–0.0365 / 0.0293–0.0311 | 0.0385–0.0418 / 0.0338–0.0374 | — / — |
| fts4 / fts4 / fts4_request1 / NORMAL | 0.7721–0.8830 / 0.7306–1.2410 | 1.1157–2.0074 / 1.1057–2.0593 | — / — |
| fts4 / fts4 / fts4_request16 / NORMAL | 1.1604–1.3700 / 1.2905–1.3990 | 3.9370–5.1253 / 3.8602–5.1940 | — / — |
| fts4 / fts4 / fts4_complete16 / NORMAL | 1.5109–1.8370 / 1.5848–1.8216 | 16.1778–22.7643 / 16.3636–22.2315 | — / — |
| fts4 / fts4 / fts4_optimize / NORMAL | 1.3928–1.5229 / 1.3536–1.5852 | 12.8535–17.8410 / 11.8787–18.8931 | — / — |
| retained / extensions / phrase_cold_limit | 0.1830–0.2580 / 0.1570–0.2440 | 0.1960–0.2800 / 0.2210–0.2827 | 0.0000 / 0.0000 |
| retained / extensions / phrase_cold_complete | 1.6970–1.8420 / 1.7480–1.8820 | 3.7345–3.9710 / 3.7509–4.0460 | 0.0000 / 0.0000 |
| retained / extensions / phrase_warm_history | 0.4660–0.5010 / 0.4590–0.5320 | 0.4334–0.5254 / 0.4353–0.4941 | 0.0000 / 0.0000 |
| default-retained / extensions / phrase_cold_limit | 0.1920–0.2100 / 0.1850–0.2070 | 0.2940–0.3984 / 0.2995–0.4052 | 0.0000 / 0.0000 |
| default-retained / extensions / phrase_cold_complete | 1.8730–2.0590 / 1.7390–1.9000 | 16.3029–19.9150 / 18.0310–19.5715 | 0.0000 / 0.0000 |
| default-retained / extensions / phrase_warm_history | 0.4550–0.5120 / 0.4700–0.5040 | 1.1217–1.3245 / 1.1043–1.2560 | 0.0000 / 0.0000 |

## Retained movements requiring disposition

Every >5% increase in both pairs is retained below, including preparation. A >10% flag means investigation is required; a targeted follow-up does not replace these original cohort rows. See the completion report for source attribution, follow-ups and unresolved limits.

| Cohort | Scenario | Current × | Managed time change % | Native-ratio change % | Prepare change % | >10% flag |
| --- | --- | ---: | ---: | ---: | ---: | --- |
| layers-default | window-control / 10000 / 256 / 16777216 | 1.111 / 1.102 | 13.5 / 8.5 | 11.9 / 8.7 | -9.7 / -8.6 | 5–10% |
| layers-default | rtree-selective / 10000 / 256 / 16777216 | 2.482 / 2.540 | 66.1 / 69.9 | 63.3 / 69.2 | -22.0 / -15.9 | yes |
| layers-default | rtree-empty / 10000 / 256 / 16777216 | 2.156 / 2.111 | 15.5 / 18.8 | 15.5 / 13.3 | -10.0 / -8.9 | yes |
| layers-default | rtree-broad / 10000 / 256 / 16777216 | 2.770 / 2.930 | 121.7 / 139.2 | 116.5 / 140.1 | 47.5 / 11.1 | yes |
| layers-default | rtree-limit / 10000 / 256 / 16777216 | 1.771 / 1.207 | 83.3 / 26.5 | 91.2 / 35.3 | 45.3 / 10.5 | yes |
| rtree-scale | rtree-empty / 100000 / 0 / 16777216 | 2.327 / 2.473 | 3.2 / 6.2 | 6.4 / 6.2 | -14.5 / -13.9 | 5–10% |
| rtree-zero | rtree-empty / 10000 / 0 / 16777216 | 2.377 / 2.378 | 4.0 / 4.9 | 5.9 / 8.8 | -15.5 / -16.7 | 5–10% |
| default | indexed-join / 1000 / 0 / 16777216 | 7.861 / 7.925 | 5.5 / 6.8 | 4.3 / 7.2 | -25.9 / -20.9 | 5–10% |
| default | mixed-distinct / 1000 / 0 / 16777216 | 6.679 / 7.208 | 37.2 / 39.7 | 27.7 / 43.0 | -6.0 / -3.9 | yes |
| default | mixed-block / 1000 / 0 / 16777216 | 3.764 / 3.804 | 21.5 / 20.6 | 21.5 / 21.9 | -9.3 / -2.0 | yes |
| default | materialized / 1000 / 0 / 16777216 | 3.888 / 3.895 | 6.7 / 9.9 | 6.7 / 11.5 | -7.9 / -6.6 | 5–10% |
| default | between / 10000 / 0 / 16777216 | 8.545 / 8.736 | 12.4 / 6.4 | 3.9 / 9.7 | 5.1 / 5.8 | 5–10% |
| default | derived / 10000 / 0 / 16777216 | 9.086 / 9.947 | 9.9 / 3.0 | -4.1 / 3.0 | 6.8 / 8.2 | 5–10% |
| default | membership / 10000 / 0 / 16777216 | 4.178 / 4.591 | 20.2 / 8.4 | -4.3 / 7.6 | -8.5 / -5.8 | 5–10% |
| default | block-sort / 10000 / 0 / 16777216 | 2.789 / 2.648 | 8.8 / 11.2 | 13.7 / 12.3 | -9.2 / -7.9 | yes |
| default | block-offset / 10000 / 0 / 16777216 | 2.417 / 2.340 | 8.1 / 10.2 | 16.0 / 13.2 | -8.5 / -3.5 | yes |
| default | partial-not-null / 10000 / 0 / 16777216 | 10.204 / 9.953 | 2.4 / 5.6 | 5.1 / 10.8 | -10.1 / -7.7 | 5–10% |
| default | min / 10000 / 0 / 16777216 | 8.783 / 8.533 | 8.8 / 10.3 | 11.3 / 12.8 | -11.0 / -11.7 | yes |
| default | prefix-max / 10000 / 0 / 16777216 | 8.565 / 8.320 | 2.6 / 2.0 | 7.3 / 13.3 | -10.5 / -11.7 | 5–10% |
| qualification | m1-codecs / varint_encode_decode | 0.513 / 0.504 | -0.7 / -1.6 | 12.7 / 7.8 | — / — | 5–10% |
| qualification | m1-codecs-representative / mixed_1_9_byte_encode_decode | 0.594 / 0.614 | 3.2 / 4.0 | 5.4 / 5.5 | — / — | 5–10% |
| qualification | m1-codecs-representative / exact_span_page_edge_decode | 1.954 / 2.224 | 15.6 / 23.6 | 13.8 / 18.2 | — / — | yes |
| qualification | m1-codecs-representative / exact_span_page_edge_encode_decode | 0.565 / 0.580 | 2.2 / 2.1 | 5.9 / 7.4 | — / — | 5–10% |
| qualification | m1-codecs-records / record_wide_constants_encode_owned | 0.946 / 0.947 | -0.4 / 11.7 | 14.0 / 17.5 | — / — | yes |
| qualification | sql / batched_insert / FULL | 1.213 / 1.150 | 8.4 / 6.2 | 10.1 / 8.8 | — / — | 5–10% |
| qualification | queries / window_rank / execute | 1.622 / 1.629 | 7.2 / 8.1 | 4.2 / 5.0 | — / — | 5–10% |
| qualification | api / client_data | 1.515 / 1.407 | 11.0 / 3.6 | 16.3 / 13.1 | — / — | yes |
| qualification | extensions / fts4 / wal-update-commits / WAL/FULL / one commit per operation | 1.832 / 1.773 | -2.1 / 9.4 | 34.4 / 27.2 | — / — | yes |
| qualification | extensions / fts5 / wal-update-commits / WAL/FULL / one commit per operation | 1.592 / 1.433 | 9.0 / 11.7 | 90.5 / 1.1 | — / — | 5–10% |
| qualification | fts-merge / crisis-inserts / WAL/NORMAL | 5.134 / 5.095 | 19.5 / 14.1 | 8.5 / 5.2 | — / — | yes |
| qualification | parity-maintenance / generated_transfer_no_index | 1.234 / 1.263 | -7.6 / 3.7 | 8.6 / 10.3 | — / — | 5–10% |
| retained | extensions / and_cold_limit | 1.253 / 1.172 | 5.1 / -49.3 | 11.2 / 20.5 | — / — | yes |
| retained | extensions / fts5_large_update | 5.517 / 5.529 | -1.0 / 17.0 | 7.3 / 6.2 | — / — | 5–10% |
| retained | extensions / contentless_large_insert | 3.907 / 4.413 | 5.4 / 8.6 | -6.4 / 1.7 | — / — | 5–10% |
| retained | extensions / skewed5_changing | 1.643 / 1.594 | -9.1 / -6.3 | 5.0 / 7.0 | — / — | 5–10% |
| retained | merge / request1 | 1.389 / 1.618 | 5.4 / 9.2 | -8.5 / 37.8 | — / — | 5–10% |
| default-retained | extensions / phrase_cold_limit | 1.732 / 1.945 | -45.6 / -20.2 | 32.8 / 33.3 | — / — | yes |
| default-retained | extensions / and_warm_history | 0.712 / 0.866 | 14.8 / 14.7 | -17.6 / -1.7 | — / — | yes |
| default-retained | extensions / or_cold_limit | 1.182 / 1.044 | 8.7 / 27.9 | 1.8 / -0.1 | — / — | 5–10% |
| default-retained | extensions / written_native_seek | 1.237 / 1.079 | 18.8 / 108.7 | 9.2 / -9.8 | — / — | yes |
| default-retained | extensions / fts4_large_update_explicit_bounds | 4.757 / 3.990 | 6.8 / 12.5 | 38.9 / -3.4 | — / — | 5–10% |
| default-retained | coverage / blob_write_64k_FULL | 1.935 / 1.625 | -6.9 / 8.9 | 7.5 / 8.1 | — / — | 5–10% |
| startup8 | extensions / phrase_cold_limit | 1.430 / 1.778 | 30.6 / 6.3 | -25.9 / 6.3 | — / — | 5–10% |
| front-default | json-each-changing / 1000 / 0 / 16777216 | 1.717 / 1.682 | 7.3 / 3.5 | 8.0 / 5.9 | -46.5 / -45.0 | 5–10% |
| front-default | json-each-constant / 1000 / 0 / 16777216 | 2.743 / 2.736 | 9.8 / 12.4 | 11.4 / 10.4 | -25.3 / -26.2 | yes |
| front-default | json-changing / 10000 / 0 / 16777216 | 1.672 / 1.657 | 8.8 / 7.9 | 7.4 / 7.1 | -20.9 / -20.8 | 5–10% |
