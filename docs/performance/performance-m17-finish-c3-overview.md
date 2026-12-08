# M17.12–M17.14 measured overview

Slowdown is managed median / pinned native SQLite median. Paired values retain the reversed run order; positive managed change means slower. Counts are cumulative and require both unrounded ratios strictly below each threshold. Cohorts overlap in workload coverage and must not be summed into one denominator.

[Implementation and remaining gates](performance-m17-qualification.md)

| Cohort | Cases | Before <1 / <1.2 / <1.6 / <2 / <5× | Current <1 / <1.2 / <1.6 / <2 / <5× | Repeated >10% time / ratio / prepare flags |
| --- | ---: | ---: | ---: | ---: |
| layers (`docs/performance/performance-m17-finish-c3-layers.md`) | 70 | 8 / 11 / 33 / 45 / 70 | 9 / 11 / 33 / 45 / 70 | 0 / 0 / 0 |
| layers-default (`docs/performance/performance-m17-finish-c3-layers-default.md`) | 70 | 6 / 13 / 27 / 38 / 68 | 7 / 12 / 26 / 39 / 68 | 0 / 0 / 0 |
| spill (`docs/performance/performance-m17-finish-c3-spill.md`) | 15 | 1 / 3 / 5 / 7 / 12 | 1 / 2 / 3 / 5 / 12 | 0 / 0 / 0 |
| tiny (`docs/performance/performance-m17-finish-c3-tiny.md`) | 21 | 1 / 1 / 5 / 8 / 8 | 1 / 1 / 5 / 8 / 8 | 0 / 0 / 1 |
| overflow (`docs/performance/performance-m17-finish-c3-overflow.md`) | 6 | 0 / 1 / 2 / 2 / 2 | 0 / 1 / 2 / 2 / 2 | 0 / 0 / 0 |
| rtree-scale (`docs/performance/performance-m17-finish-c3-rtree-scale.md`) | 6 | 0 / 2 / 3 / 6 / 6 | 0 / 2 / 3 / 6 / 6 | 0 / 0 / 0 |
| rtree-zero (`docs/performance/performance-m17-finish-c3-rtree-zero.md`) | 6 | 1 / 1 / 4 / 5 / 5 | 1 / 1 / 3 / 4 / 5 | 0 / 0 / 0 |
| rtree-tiny (`docs/performance/performance-m17-finish-c3-rtree-tiny.md`) | 6 | 1 / 1 / 4 / 5 / 5 | 1 / 2 / 4 / 5 / 5 | 0 / 0 / 0 |
| reads (`docs/performance/performance-m17-finish-c3-reads.md`) | 74 | 14 / 14 / 20 / 24 / 68 | 13 / 14 / 20 / 24 / 69 | 0 / 0 / 1 |
| default (`docs/performance/performance-m17-finish-c3-default.md`) | 74 | 13 / 14 / 15 / 17 / 32 | 13 / 13 / 15 / 17 / 33 | 0 / 0 / 0 |
| wal (`docs/performance/performance-m17-finish-c3-wal.md`) | 12 | 0 / 1 / 11 / 12 / 12 | 0 / 0 / 10 / 12 / 12 | 0 / 0 / 0 |
| qualification (`docs/performance/performance-m17-finish-c3-qualification-scenarios.md`) | 448 | 77 / 176 / 254 / 343 / 439 | 81 / 174 / 256 / 338 / 440 | 7 / 6 / 0 |
| retained (`docs/performance/performance-m17-finish-c3-retained.md`) | 120 | 16 / 30 / 54 / 76 / 107 | 17 / 31 / 58 / 75 / 107 | 3 / 1 / 0 |
| default-retained (`docs/performance/performance-m17-finish-c3-default-retained.md`) | 68 | 8 / 22 / 32 / 40 / 58 | 8 / 18 / 33 / 40 / 58 | 2 / 5 / 0 |
| startup8 (`docs/performance/performance-m17-finish-c3-startup8.md`) | 8 | 0 / 0 / 0 / 4 / 6 | 0 / 0 / 1 / 4 / 6 | 0 / 0 / 0 |
| UTF-8 (`docs/performance/performance-m17-finish-c3-UTF-8.md`) | 6 | 0 / 1 / 3 / 4 / 6 | 0 / 1 / 3 / 4 / 6 | 0 / 0 / 0 |
| UTF-16le (`docs/performance/performance-m17-finish-c3-UTF-16le.md`) | 6 | 0 / 1 / 2 / 3 / 5 | 0 / 1 / 2 / 3 / 5 | 0 / 0 / 0 |
| UTF-16be (`docs/performance/performance-m17-finish-c3-UTF-16be.md`) | 6 | 0 / 1 / 2 / 3 / 5 | 0 / 1 / 2 / 3 / 5 | 0 / 0 / 0 |
| front (`docs/performance/performance-m17-finish-c3-front.md`) | 22 | 0 / 0 / 3 / 8 / 19 | 0 / 0 / 3 / 9 / 20 | 0 / 0 / 0 |
| front-default (`docs/performance/performance-m17-finish-c3-front-default.md`) | 22 | 0 / 0 / 3 / 9 / 16 | 0 / 0 / 4 / 9 / 16 | 0 / 0 / 1 |
| writes (`docs/performance/performance-m17-finish-c3-writes.md`) | 44 | 0 / 6 / 40 / 44 / 44 | 0 / 5 / 38 / 41 / 44 | 0 / 0 / 0 |
| fts4 (`docs/performance/performance-m17-finish-c3-fts4.md`) | 4 | 0 / 2 / 2 / 2 / 4 | 0 / 2 / 2 / 2 / 4 | 0 / 0 / 0 |

## Original 448 families

| Family | Cases | Current <1 / <1.2 / <1.6 / <2 / <5× | Below / crossing / above 1.2× | Native slowdown range × |
| --- | ---: | ---: | ---: | ---: |
| m1-codecs | 1 | 1 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 0.447–0.486 |
| m1-codecs-representative | 12 | 6 / 6 / 10 / 11 / 12 | 6 / 0 / 6 | 0.460–2.520 |
| m1-codecs-records | 16 | 13 / 15 / 16 / 16 / 16 | 15 / 0 / 1 | 0.458–1.300 |
| m1-codecs-values | 27 | 12 / 23 / 27 / 27 / 27 | 23 / 1 / 3 | 0.409–1.273 |
| m1-codecs-comparisons | 1 | 0 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 1.054–1.084 |
| m1-codecs-checksums | 12 | 4 / 10 / 12 / 12 / 12 | 10 / 0 / 2 | 0.731–1.356 |
| m2-vfs | 10 | 1 / 6 / 6 / 7 / 9 | 6 / 0 / 4 | 0.996–57.469 |
| m3-pager-basic | 5 | 0 / 0 / 3 / 5 / 5 | 0 / 1 / 4 | 1.109–1.871 |
| m3-savepoints | 1 | 1 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 0.229–0.230 |
| m3-pager | 13 | 3 / 8 / 9 / 13 / 13 | 8 / 1 / 4 | 0.968–1.866 |
| m4-btree | 6 | 3 / 4 / 5 / 6 / 6 | 4 / 0 / 2 | 0.548–1.638 |
| m4-indexes | 1 | 0 / 0 / 1 / 1 / 1 | 0 / 0 / 1 | 1.386–1.426 |
| m4-indexes-owned | 1 | 0 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 1.140–1.155 |
| m5-prepare | 44 | 4 / 21 / 41 / 44 / 44 | 21 / 5 / 18 | 0.557–1.637 |
| m6-execution | 7 | 2 / 7 / 7 / 7 / 7 | 7 / 0 / 0 | 0.313–1.129 |
| m7-dml | 10 | 2 / 9 / 10 / 10 / 10 | 9 / 0 / 1 | 0.933–1.253 |
| m7-dml-long | 7 | 0 / 7 / 7 / 7 / 7 | 7 / 0 / 0 | 0.998–1.183 |
| m7-maintenance | 5 | 3 / 5 / 5 / 5 / 5 | 5 / 0 / 0 | 0.087–1.079 |
| sql | 6 | 0 / 5 / 6 / 6 / 6 | 5 / 0 / 1 | 1.022–1.468 |
| queries | 38 | 3 / 4 / 9 / 21 / 38 | 4 / 1 / 33 | 0.492–4.191 |
| builtins | 60 | 0 / 3 / 16 / 42 / 58 | 3 / 1 / 56 | 0.927–5.081 |
| api | 14 | 2 / 4 / 10 / 14 / 14 | 4 / 0 / 10 | 0.291–1.911 |
| extensions | 39 | 3 / 10 / 15 / 26 / 37 | 10 / 1 / 28 | 0.654–6.948 |
| fts-maintenance | 12 | 0 / 0 / 0 / 3 / 11 | 0 / 0 / 12 | 1.603–6.840 |
| fts-lookup | 49 | 14 / 14 / 16 / 22 / 49 | 14 / 0 / 35 | 0.148–3.906 |
| fts-merge | 11 | 0 / 0 / 1 / 6 / 9 | 0 / 0 / 11 | 1.215–5.383 |
| parity-functions | 28 | 4 / 7 / 12 / 13 / 28 | 7 / 0 / 21 | 0.680–4.914 |
| parity-maintenance | 12 | 0 / 2 / 8 / 10 / 12 | 2 / 1 / 9 | 1.036–2.135 |

Ranges include labelled ownership and subsystem diagnostics; they are not workload-weighted overall speedups.

## New execution scenarios at 10k rows

| Scenario | Before × | Current × | Managed elapsed change % | Before → current B/op |
| --- | ---: | ---: | ---: | ---: |
| short-control | 1.499 / 1.600 | 1.499 / 1.412 | 0.0 / 0.0 | 0 / 0 → 0 / 0 |
| point-control | 1.695 / 1.673 | 1.695 / 1.715 | 0.0 / 8.7 | 0 / 0 → 0 / 0 |
| between-control | 4.000 / 4.132 | 3.891 / 3.675 | 1.9 / -6.7 | 3128 / 3128 → 3128 / 3128 |
| ordered-distinct | 2.901 / 2.945 | 2.768 / 2.605 | -3.8 / -5.9 | 3384 / 3384 → 3384 / 3384 |
| union-pushdown | 6.268 / 6.017 | 6.017 / 5.576 | -1.1 / -4.6 | 7072 / 7072 → 7072 / 7072 |
| json-changing | 1.798 / 1.712 | 1.745 / 1.752 | -0.4 / 0.3 | 3264016 / 3264016 → 3264016 / 3264016 |
| json-constant | 1.364 / 1.408 | 1.396 / 1.376 | 2.2 / 2.7 | 136 / 136 → 136 / 136 |
| json-each-changing | 2.104 / 2.116 | 2.122 / 2.091 | -1.1 / -1.7 | 8548376 / 8548376 → 8548376 / 8548376 |
| json-tree-changing | 2.038 / 2.001 | 1.978 / 1.960 | -1.9 / -0.5 | 11988376 / 11988376 → 11988376 / 11988376 |
| json-each-constant | 2.590 / 2.546 | 2.548 / 2.491 | -0.6 / -3.5 | 13523264 / 13523264 → 13523264 / 13523264 |
| json-multiple-consumers | 2.496 / 2.522 | 2.513 / 2.549 | -1.3 / -0.7 | 25907392 / 25907392 → 25907392 / 25907392 |

## Preparation and latency contracts

These 10k untiered observations separate fresh prepare/finalize, first returned row and complete consumption. Cold measurements are one observation per fresh process/history, not a statistically qualified startup median. The complete raw reports retain all seven timing and allocation samples, default-runtime counterparts and early-reset checks.

| Scenario | Current prepare slowdown × | Managed first row ms | Managed complete query ms | Cold before → current ms |
| --- | ---: | ---: | ---: | ---: |
| short-control | 1.147 / 1.111 | 0.0000 / 0.0000 | 0.0001 / 0.0001 | 0.0020 / 0.0020 → 0.0020 / 0.0018 |
| point-control | 1.611 / 1.536 | 0.0001 / 0.0001 | 0.0002 / 0.0003 | 0.0112 / 0.0114 → 0.0118 / 0.0117 |
| between-control | 1.709 / 1.693 | 0.0006 / 0.0006 | 0.0011 / 0.0010 | 0.0140 / 0.0147 → 0.0147 / 0.0150 |
| ordered-distinct | 1.879 / 1.851 | 0.0006 / 0.0006 | 0.0013 / 0.0013 | 0.0213 / 0.0211 → 0.0239 / 0.0211 |
| union-pushdown | 2.862 / 2.774 | 0.0009 / 0.0008 | 0.0017 / 0.0016 | 0.0092 / 0.0090 → 0.0095 / 0.0090 |
| json-changing | 1.889 / 1.798 | 0.0010 / 0.0012 | 5.7913 / 5.7963 | 5.7971 / 5.8215 → 5.8170 / 5.8644 |
| json-constant | 1.757 / 1.661 | 0.0006 / 0.0006 | 0.7443 / 0.7425 | 0.8607 / 0.8272 → 0.8478 / 0.8540 |
| json-each-changing | 4.908 / 4.550 | 0.0022 / 0.0022 | 8.3469 / 8.3438 | 8.5180 / 8.6417 → 8.3772 / 8.4577 |
| json-tree-changing | 4.898 / 4.686 | 0.0026 / 0.0030 | 9.4287 / 9.4393 | 9.5440 / 9.7597 → 9.3949 / 9.6307 |
| json-each-constant | 5.736 / 5.508 | 0.0017 / 0.0017 | 4.7422 / 4.6163 | 4.9620 / 5.0208 → 4.8802 / 4.8168 |
| json-multiple-consumers | 4.400 / 4.106 | 0.0029 / 0.0027 | 14.1809 / 14.2519 | 14.5376 / 14.6845 → 14.4889 / 14.6215 |

## New writes under both durability and API contracts

Every row includes 64 individual commits per sample, two warmups and seven alternating samples. Checkpoint TRUNCATE is outside timing. Deletes continue to remove actual rows throughout the run. Endpoints are checked against SQLite. These cases are separate from the 448; NORMAL and FULL are never pooled.

| Scenario / durability / API | Before × | Current × | Managed elapsed change % | Before → current B/commit |
| --- | ---: | ---: | ---: | ---: |
| plain / Normal / ordinary | 1.679 / 1.705 | 1.565 / 1.647 | -4.0 / -0.7 | 5029 / 5029 → 5029 / 5029 |
| indexed-unchanged / Normal / ordinary | 1.568 / 1.645 | 1.621 / 1.580 | -2.6 / -2.2 | 5157 / 5157 → 5157 / 5157 |
| indexed-changing / Normal / ordinary | 1.441 / 1.448 | 1.406 / 1.396 | -1.2 / -0.8 | 5607 / 5607 → 5607 / 5607 |
| plain-delete / Normal / ordinary | 1.511 / 1.557 | 1.545 / 1.488 | -0.1 / 0.8 | 10474 / 10474 → 10474 / 10474 |
| indexed-delete / Normal / ordinary | 1.755 / 1.565 | 1.376 / 1.386 | -21.8 / -9.9 | 11068 / 11068 → 11068 / 11068 |
| generated-expression-partial / Normal / ordinary | 1.459 / 1.474 | 1.486 / 1.449 | -0.8 / -1.1 | 9791 / 9791 → 9791 / 9791 |
| partial-membership / Normal / ordinary | 1.535 / 1.497 | 1.479 / 1.436 | -2.4 / 1.2 | 9587 / 9587 → 9587 / 9587 |
| trigger-audit / Normal / ordinary | 1.390 / 1.453 | 1.393 / 1.425 | -13.9 / -11.2 | 4423 / 4423 → 4423 / 4423 |
| fk-cascade / Normal / ordinary | 1.199 / 1.218 | 1.201 / 1.217 | -2.2 / 2.7 | 21417 / 21417 → 21417 / 21417 |
| fk-empty / Normal / ordinary | 1.051 / 1.065 | 0.988 / 1.062 | 9.4 / 1.8 | 6092 / 6092 → 6092 / 6092 |
| fk-composite-parent / Normal / ordinary | 1.748 / 1.703 | 1.620 / 1.692 | -0.9 / -1.1 | 4938 / 4938 → 4938 / 4938 |
| plain / Normal / prepared | 1.391 / 1.382 | 1.508 / 1.414 | 8.2 / -0.4 | 61 / 61 → 61 / 61 |
| indexed-unchanged / Normal / prepared | 1.504 / 1.437 | 1.461 / 1.443 | -2.9 / 7.2 | 61 / 61 → 61 / 61 |
| indexed-changing / Normal / prepared | 1.213 / 1.276 | 1.217 / 1.255 | -0.6 / 3.7 | 63 / 63 → 63 / 63 |
| plain-delete / Normal / prepared | 1.360 / 1.361 | 1.322 / 1.379 | -3.3 / 1.3 | 4706 / 4706 → 4706 / 4706 |
| indexed-delete / Normal / prepared | 1.277 / 1.276 | 1.292 / 1.254 | 0.3 / 5.1 | 5007 / 5007 → 5007 / 5007 |
| generated-expression-partial / Normal / prepared | 1.351 / 1.294 | 1.324 / 1.326 | -2.0 / 1.9 | 663 / 663 → 663 / 663 |
| partial-membership / Normal / prepared | 1.335 / 1.339 | 1.333 / 1.332 | 2.6 / 0.6 | 683 / 683 → 683 / 683 |
| trigger-audit / Normal / prepared | 1.310 / 1.288 | 1.349 / 1.334 | -0.3 / -13.3 | 887 / 887 → 887 / 887 |
| fk-cascade / Normal / prepared | 1.337 / 1.362 | 1.350 / 1.343 | -0.1 / -2.1 | 17161 / 17161 → 17161 / 17161 |
| fk-empty / Normal / prepared | 1.235 / 1.219 | 1.210 / 1.195 | 0.7 / 1.0 | 2020 / 2020 → 2020 / 2020 |
| fk-composite-parent / Normal / prepared | 1.452 / 1.438 | 1.432 / 1.446 | -3.2 / -0.3 | 306 / 306 → 306 / 306 |
| plain / Full / ordinary | 1.186 / 1.263 | 1.219 / 1.194 | -1.2 / -4.3 | 5029 / 5029 → 5029 / 5029 |
| indexed-unchanged / Full / ordinary | 1.217 / 1.190 | 1.255 / 1.204 | 1.4 / 2.5 | 5157 / 5157 → 5157 / 5157 |
| indexed-changing / Full / ordinary | 1.234 / 1.472 | 1.230 / 4.523 | -2.4 / 230.4 | 5607 / 5607 → 5607 / 5607 |
| plain-delete / Full / ordinary | 1.197 / 1.216 | 1.187 / 1.152 | 1.9 / -4.4 | 10464 / 10464 → 10464 / 10464 |
| indexed-delete / Full / ordinary | 1.167 / 1.346 | 1.215 / 2.867 | -0.2 / 114.0 | 11068 / 10981 → 11068 / 11068 |
| generated-expression-partial / Full / ordinary | 1.253 / 1.441 | 1.270 / 3.407 | -1.0 / 163.6 | 9791 / 9791 → 9791 / 9791 |
| partial-membership / Full / ordinary | 1.257 / 1.464 | 1.220 / 1.451 | 0.1 / 17.9 | 9587 / 9587 → 9587 / 9587 |
| trigger-audit / Full / ordinary | 1.253 / 1.367 | 1.177 / 1.323 | 12.3 / -0.6 | 4423 / 4423 → 4423 / 4423 |
| fk-cascade / Full / ordinary | 1.366 / 1.258 | 1.289 / 1.226 | -0.6 / -2.4 | 21417 / 21417 → 21417 / 21417 |
| fk-empty / Full / ordinary | 1.138 / 1.181 | 1.070 / 1.231 | 7.4 / -2.2 | 6092 / 6092 → 6092 / 6092 |
| fk-composite-parent / Full / ordinary | 1.185 / 1.285 | 1.248 / 1.216 | -4.8 / -2.4 | 4938 / 4938 → 4938 / 4938 |
| plain / Full / prepared | 1.120 / 1.178 | 1.193 / 1.148 | -7.7 / 5.3 | 61 / 61 → 61 / 61 |
| indexed-unchanged / Full / prepared | 1.167 / 1.187 | 1.187 / 1.195 | -19.7 / 3.4 | 61 / 61 → 61 / 61 |
| indexed-changing / Full / prepared | 1.214 / 1.227 | 1.008 / 1.262 | 2561.5 / 9.4 | 63 / 63 → 63 / 63 |
| plain-delete / Full / prepared | 1.102 / 1.148 | 1.123 / 1.172 | -2.7 / 2.8 | 4706 / 4706 → 4706 / 4706 |
| indexed-delete / Full / prepared | 1.207 / 1.327 | 1.162 / 1.269 | 1.2 / -2.2 | 5007 / 5007 → 5007 / 5007 |
| generated-expression-partial / Full / prepared | 1.191 / 1.205 | 1.203 / 1.305 | 6.6 / 1.7 | 663 / 663 → 663 / 663 |
| partial-membership / Full / prepared | 1.213 / 1.239 | 1.214 / 1.211 | -1.5 / 1.7 | 683 / 683 → 683 / 683 |
| trigger-audit / Full / prepared | 1.207 / 1.216 | 0.926 / 1.269 | 139.3 / 9.3 | 887 / 887 → 887 / 887 |
| fk-cascade / Full / prepared | 1.509 / 1.238 | 1.354 / 1.308 | -6.9 / -0.0 | 17161 / 17161 → 17161 / 17161 |
| fk-empty / Full / prepared | 1.227 / 1.346 | 1.191 / 1.224 | -4.1 / -7.1 | 2020 / 2020 → 2020 / 2020 |
| fk-composite-parent / Full / prepared | 1.171 / 1.175 | 1.226 / 1.244 | 2.9 / 4.6 | 306 / 306 → 306 / 306 |

## FTS4 step and completion contracts

Complete16 includes repeated bounded requests, the no-progress probe and final optimize. The step trace and final geometry are retained for every sample. Encoded input estimates bound selection to at most sixteen siblings; an oversized term/segment can exceed a requested page budget.

| Scenario | Before × | Current × | Managed change % | Before → current B/op | Current native / managed command count | Native / managed final segment bytes |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| fts4_request1 / NORMAL | 1.072 / 1.103 | 1.065 / 1.098 | 0.5 / 2.0 | 960648 / 960648 → 960648 / 960648 | 1 / 1 / 1 / 1 | 138,555 / 140,112 / 138,555 / 140,112 |
| fts4_request16 / NORMAL | 1.137 / 1.185 | 1.121 / 1.138 | -3.8 / -0.8 | 3415128 / 3415128 → 3415128 / 3415128 | 1 / 1 / 1 / 1 | 128,205 / 138,361 / 128,205 / 138,361 |
| fts4_complete16 / NORMAL | 3.178 / 2.988 | 3.167 / 3.204 | 1.8 / 4.6 | 13058720 / 13058720 → 13058720 / 13058720 | 4 / 7 / 4 / 7 | 122,991 / 124,790 / 122,991 / 124,790 |
| fts4_optimize / NORMAL | 3.059 / 2.899 | 2.971 / 3.002 | -0.5 / 2.7 | 9527784 / 9527784 → 9527784 / 9527784 | 1 / 1 / 1 / 1 | 118,824 / 118,938 / 118,824 / 118,938 |

## Dispersion and FTS collection history

The following are min–max ranges of the seven current samples in each process, not confidence intervals. Each pair keeps its own range. GC pause is the median timed pause in each process when the harness records it; “—” means not collected. New WAL and FTS4 fixtures record allocation but do not infer GC pauses from elapsed time. The original full matrix retains its separate native/managed transaction-tail diagnostics.

| Cohort / scenario | Native sample range ms, pairs 1 / 2 | Managed sample range ms, pairs 1 / 2 | Median timed GC pause ms, pairs 1 / 2 |
| --- | ---: | ---: | ---: |
| front / short-control / 10000 / 0 / 16777216 | 0.0001–0.0001 / 0.0001–0.0001 | 0.0001–0.0001 / 0.0001–0.0001 | — / — |
| front / point-control / 10000 / 0 / 16777216 | 0.0001–0.0001 / 0.0001–0.0002 | 0.0002–0.0002 / 0.0003–0.0003 | — / — |
| front / between-control / 10000 / 0 / 16777216 | 0.0003–0.0003 / 0.0003–0.0003 | 0.0010–0.0011 / 0.0010–0.0010 | — / — |
| front / ordered-distinct / 10000 / 0 / 16777216 | 0.0005–0.0005 / 0.0005–0.0005 | 0.0012–0.0013 / 0.0012–0.0013 | — / — |
| front / union-pushdown / 10000 / 0 / 16777216 | 0.0003–0.0003 / 0.0003–0.0003 | 0.0017–0.0018 / 0.0016–0.0017 | — / — |
| front / json-changing / 10000 / 0 / 16777216 | 3.2431–3.3624 / 3.1664–3.3590 | 5.7560–5.8385 / 5.7150–5.8599 | — / — |
| front / json-constant / 10000 / 0 / 16777216 | 0.5258–0.5414 / 0.5243–0.5466 | 0.7364–0.7509 / 0.7336–0.7567 | — / — |
| front / json-each-changing / 10000 / 0 / 16777216 | 3.9143–4.0797 / 3.9506–4.0343 | 8.3135–8.3774 / 8.3251–8.3716 | — / — |
| front / json-tree-changing / 10000 / 0 / 16777216 | 4.6696–4.9361 / 4.6182–4.8664 | 9.3118–9.5040 / 9.2780–9.4794 | — / — |
| front / json-each-constant / 10000 / 0 / 16777216 | 1.7906–1.8996 / 1.7866–1.8787 | 4.7155–4.7560 / 4.5859–4.8171 | — / — |
| front / json-multiple-consumers / 10000 / 0 / 16777216 | 5.5549–5.7203 / 5.5437–5.6543 | 14.1076–14.2320 / 14.1615–14.3239 | — / — |
| writes / plain / Normal / ordinary | 0.0069–0.0078 / 0.0067–0.0072 | 0.0110–0.0119 / 0.0110–0.0117 | — / — |
| writes / indexed-unchanged / Normal / ordinary | 0.0068–0.0074 / 0.0068–0.0075 | 0.0109–0.0118 / 0.0110–0.0121 | — / — |
| writes / indexed-changing / Normal / ordinary | 0.0105–0.0117 / 0.0105–0.0115 | 0.0146–0.0161 / 0.0146–0.0156 | — / — |
| writes / plain-delete / Normal / ordinary | 0.0093–0.0103 / 0.0095–0.0103 | 0.0142–0.0187 / 0.0143–0.0197 | — / — |
| writes / indexed-delete / Normal / ordinary | 0.0132–0.0144 / 0.0133–0.0140 | 0.0186–0.0948 / 0.0187–0.0950 | — / — |
| writes / generated-expression-partial / Normal / ordinary | 0.0111–0.0129 / 0.0111–0.0119 | 0.0164–0.0189 / 0.0163–0.0204 | — / — |
| writes / partial-membership / Normal / ordinary | 0.0111–0.0122 / 0.0111–0.0117 | 0.0163–0.0186 / 0.0163–0.0201 | — / — |
| writes / trigger-audit / Normal / ordinary | 0.0108–0.0114 / 0.0108–0.0113 | 0.0149–0.0158 / 0.0150–0.0165 | — / — |
| writes / fk-cascade / Normal / ordinary | 0.0244–0.0260 / 0.0247–0.0536 | 0.0293–0.0338 / 0.0297–0.0353 | — / — |
| writes / fk-empty / Normal / ordinary | 0.0162–0.0193 / 0.0154–0.0160 | 0.0172–0.0226 / 0.0162–0.0202 | — / — |
| writes / fk-composite-parent / Normal / ordinary | 0.0069–0.0081 / 0.0066–0.0076 | 0.0112–0.0154 / 0.0112–0.0158 | — / — |
| writes / plain / Normal / prepared | 0.0058–0.0335 / 0.0058–0.0062 | 0.0086–0.0105 / 0.0082–0.0090 | — / — |
| writes / indexed-unchanged / Normal / prepared | 0.0057–0.0061 / 0.0059–0.0066 | 0.0082–0.0088 / 0.0083–0.0092 | — / — |
| writes / indexed-changing / Normal / prepared | 0.0093–0.0100 / 0.0095–0.0101 | 0.0117–0.0125 / 0.0117–0.0126 | — / — |
| writes / plain-delete / Normal / prepared | 0.0075–0.0084 / 0.0077–0.0088 | 0.0101–0.0125 / 0.0102–0.0126 | — / — |
| writes / indexed-delete / Normal / prepared | 0.0113–0.0127 / 0.0114–0.0133 | 0.0144–0.0155 / 0.0145–0.0168 | — / — |
| writes / generated-expression-partial / Normal / prepared | 0.0095–0.0106 / 0.0095–0.0102 | 0.0123–0.0134 / 0.0122–0.0133 | — / — |
| writes / partial-membership / Normal / prepared | 0.0094–0.0103 / 0.0095–0.0102 | 0.0122–0.0171 / 0.0124–0.0137 | — / — |
| writes / trigger-audit / Normal / prepared | 0.0091–0.0102 / 0.0094–0.0107 | 0.0126–0.0133 / 0.0125–0.0151 | — / — |
| writes / fk-cascade / Normal / prepared | 0.0195–0.0211 / 0.0200–0.0212 | 0.0265–0.0373 / 0.0264–0.0378 | — / — |
| writes / fk-empty / Normal / prepared | 0.0110–0.0119 / 0.0108–0.0119 | 0.0132–0.0147 / 0.0132–0.0141 | — / — |
| writes / fk-composite-parent / Normal / prepared | 0.0058–0.0067 / 0.0059–0.0063 | 0.0082–0.0090 / 0.0084–0.0093 | — / — |
| writes / plain / Full / ordinary | 0.0319–0.0353 / 0.0337–0.0365 | 0.0395–0.0429 / 0.0398–0.0436 | — / — |
| writes / indexed-unchanged / Full / ordinary | 0.0319–0.0336 / 0.0330–0.0374 | 0.0394–0.0428 / 0.0401–0.0437 | — / — |
| writes / indexed-changing / Full / ordinary | 0.0361–0.0380 / 0.0371–0.0391 | 0.0436–0.0460 / 0.1092–0.2278 | — / — |
| writes / plain-delete / Full / ordinary | 0.0363–0.0398 / 0.0384–0.0407 | 0.0439–0.0524 / 0.0442–0.0518 | — / — |
| writes / indexed-delete / Full / ordinary | 0.0406–0.0424 / 0.0411–0.0476 | 0.0483–0.0538 / 0.0755–0.1962 | — / — |
| writes / generated-expression-partial / Full / ordinary | 0.0374–0.0416 / 0.0385–0.0420 | 0.0462–0.0631 / 0.0486–0.3641 | — / — |
| writes / partial-membership / Full / ordinary | 0.0407–0.0424 / 0.0381–0.0499 | 0.0502–0.0546 / 0.0608–0.0956 | — / — |
| writes / trigger-audit / Full / ordinary | 0.0433–0.0456 / 0.0385–0.0399 | 0.0519–0.0539 / 0.0499–0.0532 | — / — |
| writes / fk-cascade / Full / ordinary | 0.0580–0.0613 / 0.0553–0.0998 | 0.0697–0.0868 / 0.0690–0.1487 | — / — |
| writes / fk-empty / Full / ordinary | 0.0479–0.0512 / 0.0416–0.0441 | 0.0523–0.0636 / 0.0511–0.0618 | — / — |
| writes / fk-composite-parent / Full / ordinary | 0.0329–1.7906 / 0.0322–0.0348 | 0.0411–0.1004 / 0.0395–0.0421 | — / — |
| writes / plain / Full / prepared | 0.0321–0.0349 / 0.0324–0.0344 | 0.0369–0.0402 / 0.0373–0.0406 | — / — |
| writes / indexed-unchanged / Full / prepared | 0.0324–0.0349 / 0.0310–0.0322 | 0.0386–0.6925 / 0.0372–0.0383 | — / — |
| writes / indexed-changing / Full / prepared | 0.9296–1.1921 / 0.0374–0.0390 | 0.9145–1.1083 / 0.0455–0.0492 | — / — |
| writes / plain-delete / Full / prepared | 0.0342–0.0370 / 0.0342–0.0369 | 0.0387–0.0497 / 0.0404–0.0488 | — / — |
| writes / indexed-delete / Full / prepared | 0.0400–0.0437 / 0.0387–0.0409 | 0.0462–0.0505 / 0.0494–0.0551 | — / — |
| writes / generated-expression-partial / Full / prepared | 0.0363–8.3415 / 0.0362–0.0426 | 0.0434–0.0482 / 0.0439–0.3968 | — / — |
| writes / partial-membership / Full / prepared | 0.0357–0.0373 / 0.0364–0.0372 | 0.0425–0.0469 / 0.0435–0.0480 | — / — |
| writes / trigger-audit / Full / prepared | 0.0363–2.7284 / 0.0367–0.0407 | 0.0445–0.1992 / 0.0457–0.0504 | — / — |
| writes / fk-cascade / Full / prepared | 0.0505–0.0789 / 0.0496–0.0522 | 0.0635–0.1204 / 0.0632–0.0762 | — / — |
| writes / fk-empty / Full / prepared | 0.0364–0.0386 / 0.0371–0.0393 | 0.0444–2.2782 / 0.0452–0.0482 | — / — |
| writes / fk-composite-parent / Full / prepared | 0.0306–0.0325 / 0.0300–0.0331 | 0.0381–0.0396 / 0.0374–0.0392 | — / — |
| fts4 / fts4 / fts4_request1 / NORMAL | 0.7408–0.8842 / 0.7148–0.9422 | 0.7662–0.9357 / 0.7573–0.9482 | — / — |
| fts4 / fts4 / fts4_request16 / NORMAL | 1.2172–1.3379 / 1.1836–1.2606 | 1.3257–2.3895 / 1.3545–2.1937 | — / — |
| fts4 / fts4 / fts4_complete16 / NORMAL | 1.4477–1.5945 / 1.4587–1.5154 | 4.1813–4.8814 / 4.2304–4.9176 | — / — |
| fts4 / fts4 / fts4_optimize / NORMAL | 1.2560–2.7906 / 1.2462–1.3970 | 3.7517–4.4475 / 3.6827–4.5364 | — / — |
| retained / extensions / phrase_cold_limit | 0.1480–0.1920 / 0.1490–0.1990 | 0.1870–0.2657 / 0.1850–0.2847 | 0.0000 / 0.0000 |
| retained / extensions / phrase_cold_complete | 1.7290–3.4850 / 1.7530–1.8780 | 3.4923–3.6400 / 3.5353–3.6550 | 0.0000 / 0.0000 |
| retained / extensions / phrase_warm_history | 0.4480–0.6100 / 0.4520–0.4840 | 0.4307–0.7152 / 0.4094–0.4565 | 0.0000 / 0.0000 |
| default-retained / extensions / phrase_cold_limit | 0.6210–0.7010 / 0.3680–0.4220 | 0.5094–0.8020 / 0.3157–0.5799 | 0.0000 / 0.0000 |
| default-retained / extensions / phrase_cold_complete | 2.0820–2.3150 / 1.7890–2.0040 | 15.0541–17.5592 / 14.6041–18.1244 | 0.0000 / 0.0000 |
| default-retained / extensions / phrase_warm_history | 0.5770–0.6720 / 0.4890–0.5800 | 1.2476–1.3617 / 1.0892–1.1881 | 0.0000 / 0.0000 |

## Retained movements requiring disposition

Every >5% increase in both pairs is retained below, including preparation. A >10% flag means investigation is required; a targeted follow-up does not replace these original cohort rows. See the completion report for source attribution, follow-ups and unresolved limits.

| Cohort | Scenario | Current × | Managed time change % | Native-ratio change % | Prepare change % | >10% flag |
| --- | --- | ---: | ---: | ---: | ---: | --- |
| layers-default | numeric-long / 1000 / 256 / 16777216 | 1.343 / 1.372 | 3.7 / 4.3 | 6.2 / 5.3 | -45.1 / -0.9 | 5–10% |
| layers-default | numeric-long / 10000 / 256 / 16777216 | 1.582 / 1.587 | 2.0 / 5.2 | 6.5 / 5.6 | 1.0 / 0.2 | 5–10% |
| tiny | group-high / 1000 / 256 / 1024 | 63.184 / 62.927 | 0.9 / 0.9 | 0.8 / 0.9 | 10.7 / 16.5 | yes |
| rtree-scale | rtree-limit / 100000 / 0 / 16777216 | 1.091 / 1.087 | 7.1 / 7.4 | -2.6 / 7.4 | -0.5 / 1.6 | 5–10% |
| rtree-zero | rtree-empty / 10000 / 0 / 16777216 | 2.192 / 1.933 | 6.7 / 2.4 | 11.9 / 5.2 | -2.2 / 1.7 | 5–10% |
| reads | left-join / 10000 / 0 / 16777216 | 0.825 / 0.845 | 0.8 / 2.5 | 1.7 / 3.0 | 22.9 / 11.4 | yes |
| reads | early-offset-join / 10000 / 0 / 16777216 | 0.008 / 0.008 | 12.2 / 6.4 | 9.1 / 4.8 | 3.5 / 2.2 | 5–10% |
| default | max / 1000 / 0 / 16777216 | 18.485 / 17.251 | 12.6 / 2.3 | 9.6 / 8.1 | 44.0 / -2.2 | 5–10% |
| qualification | m1-codecs-records / record_wide_alternating_nulls_encode_owned | 1.211 / 1.300 | 15.7 / 15.2 | 35.1 / 16.7 | — / — | yes |
| qualification | m1-codecs-values / decimal_exponent_utf8 | 1.239 / 1.146 | 5.8 / -3.8 | 5.8 / 12.0 | — / — | 5–10% |
| qualification | m1-codecs-comparisons / mixed_storage_class_compare | 1.084 / 1.054 | -1.0 / 3.3 | 7.4 / 9.5 | — / — | 5–10% |
| qualification | m6-execution / prepared_wide_projection_scan_unordered | 0.603 / 0.610 | 6.6 / 6.7 | -0.5 / 4.1 | — / — | 5–10% |
| qualification | m7-maintenance / create_index_shuffled_keys / NORMAL | 1.004 / 1.079 | 70.4 / 100.2 | -4.1 / 2.0 | — / — | yes |
| qualification | api / scalar_callback_scan | 1.622 / 1.628 | -0.5 / 0.6 | 7.5 / 6.4 | — / — | 5–10% |
| qualification | extensions / fts5 / wal-update-commits / WAL/FULL / one commit per operation | 1.466 / 1.503 | 6.4 / 5.6 | -1.7 / 3.6 | — / — | 5–10% |
| qualification | fts-maintenance / wal-update-commits / WAL/FULL | 1.700 / 1.747 | 5.2 / 8.0 | 4.3 / -0.6 | — / — | 5–10% |
| qualification | fts-lookup / absent-cold | 2.681 / 3.241 | 10.0 / 29.0 | 10.0 / 21.4 | — / — | yes |
| qualification | fts-lookup / rank-cold | 1.947 / 2.090 | 24.2 / 12.8 | 16.2 / 18.3 | — / — | yes |
| qualification | fts-lookup / common-limit-column | 2.458 / 2.137 | 19.2 / 26.0 | 29.1 / 7.3 | — / — | yes |
| qualification | fts-lookup / common-desc-multilevel | 2.550 / 2.793 | 8.5 / 22.5 | -1.7 / 14.3 | — / — | 5–10% |
| qualification | fts-merge / step-1 / WAL/NORMAL | 1.492 / 1.737 | 16.9 / 20.7 | 59.8 / 32.2 | — / — | yes |
| qualification | fts-merge / step-column / WAL/NORMAL | 1.605 / 1.957 | 6.9 / 34.4 | 24.4 / 74.0 | — / — | yes |
| qualification | fts-merge / step-tombstones / WAL/NORMAL | 1.918 / 1.903 | -28.7 / -1.2 | 32.5 / 16.4 | — / — | yes |
| qualification | fts-merge / default-inserts-full / WAL/FULL | 3.504 / 3.454 | 0.9 / -1.8 | 8.2 / 6.4 | — / — | 5–10% |
| qualification | parity-functions / percentiles_sliding_128 / execute | 0.813 / 0.791 | 8.1 / 5.5 | 8.1 / 7.8 | — / — | 5–10% |
| qualification | parity-maintenance / backup_1024_to_4096 | 2.135 / 2.134 | 7.9 / 17.4 | 56.5 / 8.0 | — / — | 5–10% |
| qualification | parity-maintenance / vacuum_into_1024 | 1.965 / 1.847 | 16.2 / 7.1 | 7.4 / -2.9 | — / — | 5–10% |
| qualification | parity-maintenance / generated_transfer_no_index | 1.252 / 1.339 | 11.5 / 14.7 | 14.7 / 6.8 | — / — | yes |
| retained | extensions / or_warm_history | 0.989 / 0.863 | 5.4 / 15.3 | 9.5 / 5.2 | — / — | 5–10% |
| retained | extensions / not_warm_history | 0.897 / 0.962 | -19.1 / 3.6 | 5.6 / 16.7 | — / — | 5–10% |
| retained | extensions / prefix_cold_complete | 1.876 / 1.941 | 3.7 / 15.3 | 12.9 / 12.4 | — / — | yes |
| retained | extensions / written_native_reverse | 1.232 / 1.127 | 67.7 / 110.0 | -3.3 / -10.9 | — / — | yes |
| retained | extensions / written_managed_no_index_seek | 1.094 / 1.067 | 159.3 / 67.6 | 4.2 / 9.2 | — / — | yes |
| retained | extensions / written_managed_no_index_reverse | 1.092 / 1.167 | 163.8 / 78.3 | 6.2 / 7.5 | — / — | yes |
| default-retained | extensions / phrase_cold_limit | 1.179 / 1.227 | 34.7 / 50.6 | -15.8 / -28.7 | — / — | yes |
| default-retained | extensions / phrase_cold_complete | 7.710 / 9.180 | 9.5 / 9.4 | -8.1 / 39.4 | — / — | 5–10% |
| default-retained | extensions / or_warm_history | 0.776 / 0.723 | -10.9 / 2.8 | 22.9 / 10.1 | — / — | yes |
| default-retained | extensions / not_cold_limit | 1.124 / 0.825 | -17.5 / 15.9 | 74.1 / 14.6 | — / — | yes |
| default-retained | extensions / not_warm_history | 0.791 / 0.741 | -13.4 / 10.3 | 29.2 / 8.1 | — / — | 5–10% |
| default-retained | extensions / written_native_reverse | 1.234 / 1.193 | -18.6 / -31.8 | 13.2 / 25.6 | — / — | yes |
| default-retained | extensions / contentless_large_delete | 1.657 / 1.357 | 39.0 / 0.4 | 40.6 / 10.6 | — / — | yes |
| default-retained | extensions / fts4_external_large_insert | 3.431 / 3.663 | 24.0 / 20.3 | 22.1 / 29.2 | — / — | yes |
| default-retained | extensions / skewed5_changing | 1.098 / 1.093 | 6.2 / 9.8 | -4.8 / -3.1 | — / — | 5–10% |
| front | short-control / 1000 / 0 / 16777216 | 1.986 / 1.429 | 44.0 / 6.0 | 34.1 / -2.3 | -1.6 / 0.0 | 5–10% |
| front-default | json-each-changing / 10000 / 0 / 16777216 | 1.663 / 1.656 | -0.9 / -0.1 | -3.0 / -1.0 | 11.4 / 11.9 | yes |
| writes | indexed-changing / Full / prepared | 1.008 / 1.262 | 2561.5 / 9.4 | -17.0 / 2.9 | — / — | 5–10% |
| writes | trigger-audit / Full / prepared | 0.926 / 1.269 | 139.3 / 9.3 | -23.3 / 4.3 | — / — | 5–10% |
