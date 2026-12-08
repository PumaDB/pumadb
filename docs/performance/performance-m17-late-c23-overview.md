# M17.9–M17.11 measured overview

Slowdown is managed median / pinned native SQLite median. Paired values retain the reversed run order; positive managed change means slower. Counts are cumulative and require both unrounded ratios strictly below each threshold. Cohorts overlap in workload coverage and must not be summed into one denominator.

[Implementation and remaining gates](performance-m17-late.md)

| Cohort | Cases | Before <1 / <1.2 / <1.6 / <2 / <5× | Current <1 / <1.2 / <1.6 / <2 / <5× | Repeated >10% time / ratio / prepare flags |
| --- | ---: | ---: | ---: | ---: |
| layers (`docs/performance/performance-m17-late-c23-layers.md`) | 70 | 9 / 12 / 29 / 41 / 70 | 9 / 12 / 33 / 44 / 70 | 0 / 0 / 0 |
| layers-default (`docs/performance/performance-m17-late-c23-layers-default.md`) | 70 | 7 / 12 / 26 / 37 / 67 | 8 / 12 / 26 / 38 / 68 | 0 / 0 / 0 |
| spill (`docs/performance/performance-m17-late-c23-spill.md`) | 15 | 1 / 3 / 5 / 7 / 12 | 1 / 3 / 5 / 7 / 12 | 0 / 0 / 0 |
| tiny (`docs/performance/performance-m17-late-c23-tiny.md`) | 21 | 1 / 1 / 5 / 6 / 8 | 1 / 1 / 5 / 8 / 8 | 0 / 0 / 0 |
| overflow (`docs/performance/performance-m17-late-c23-overflow.md`) | 6 | 0 / 1 / 2 / 2 / 3 | 0 / 1 / 2 / 2 / 2 | 0 / 0 / 0 |
| rtree-scale (`docs/performance/performance-m17-late-c23-rtree-scale.md`) | 6 | 0 / 1 / 2 / 4 / 6 | 0 / 2 / 3 / 6 / 6 | 0 / 0 / 0 |
| rtree-zero (`docs/performance/performance-m17-late-c23-rtree-zero.md`) | 6 | 1 / 1 / 3 / 4 / 5 | 1 / 1 / 4 / 5 / 5 | 0 / 0 / 0 |
| rtree-tiny (`docs/performance/performance-m17-late-c23-rtree-tiny.md`) | 6 | 1 / 1 / 3 / 4 / 5 | 1 / 1 / 4 / 4 / 5 | 0 / 0 / 0 |
| reads (`docs/performance/performance-m17-late-c23-reads.md`) | 74 | 14 / 14 / 20 / 25 / 68 | 14 / 14 / 20 / 25 / 67 | 0 / 0 / 0 |
| default (`docs/performance/performance-m17-late-c23-default.md`) | 74 | 13 / 13 / 14 / 17 / 33 | 13 / 14 / 15 / 17 / 33 | 0 / 0 / 0 |
| wal (`docs/performance/performance-m17-late-c23-wal.md`) | 12 | 0 / 1 / 11 / 12 / 12 | 0 / 1 / 11 / 12 / 12 | 0 / 0 / 0 |
| qualification (`docs/performance/performance-m17-late-c23-qualification-scenarios.md`) | 448 | 78 / 178 / 251 / 331 / 439 | 79 / 179 / 255 / 344 / 440 | 1 / 3 / 0 |
| retained (`docs/performance/performance-m17-late-c23-retained.md`) | 120 | 14 / 27 / 48 / 70 / 106 | 16 / 35 / 58 / 76 / 107 | 0 / 1 / 0 |
| default-retained (`docs/performance/performance-m17-late-c23-default-retained.md`) | 68 | 8 / 17 / 31 / 39 / 58 | 8 / 17 / 32 / 39 / 58 | 3 / 0 / 0 |
| startup8 (`docs/performance/performance-m17-late-c23-startup8.md`) | 8 | 0 / 0 / 0 / 2 / 6 | 0 / 0 / 1 / 2 / 6 | 0 / 0 / 0 |
| UTF-8 (`docs/performance/performance-m17-late-c23-UTF-8.md`) | 6 | 0 / 1 / 3 / 4 / 6 | 0 / 1 / 3 / 4 / 6 | 0 / 0 / 0 |
| UTF-16le (`docs/performance/performance-m17-late-c23-UTF-16le.md`) | 6 | 0 / 1 / 2 / 3 / 5 | 0 / 1 / 2 / 3 / 5 | 0 / 0 / 0 |
| UTF-16be (`docs/performance/performance-m17-late-c23-UTF-16be.md`) | 6 | 0 / 1 / 2 / 3 / 5 | 0 / 1 / 2 / 3 / 5 | 0 / 0 / 0 |
| front (`docs/performance/performance-m17-late-c23-front.md`) | 22 | 0 / 0 / 4 / 8 / 20 | 0 / 0 / 4 / 8 / 20 | 0 / 0 / 0 |
| front-default (`docs/performance/performance-m17-late-c23-front-default.md`) | 22 | 0 / 0 / 3 / 10 / 16 | 0 / 0 / 3 / 8 / 16 | 0 / 0 / 0 |
| writes (`docs/performance/performance-m17-late-c23-writes.md`) | 44 | 0 / 9 / 39 / 42 / 44 | 0 / 3 / 41 / 44 / 44 | 0 / 0 / 0 |
| fts4 (`docs/performance/performance-m17-late-c23-fts4.md`) | 4 | 0 / 1 / 2 / 2 / 4 | 0 / 2 / 2 / 2 / 4 | 1 / 0 / 0 |

## Original 448 families

| Family | Cases | Current <1 / <1.2 / <1.6 / <2 / <5× | Below / crossing / above 1.2× | Native slowdown range × |
| --- | ---: | ---: | ---: | ---: |
| m1-codecs | 1 | 1 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 0.491–0.500 |
| m1-codecs-representative | 12 | 6 / 6 / 10 / 10 / 12 | 6 / 0 / 6 | 0.415–2.647 |
| m1-codecs-records | 16 | 12 / 16 / 16 / 16 / 16 | 16 / 0 / 0 | 0.458–1.118 |
| m1-codecs-values | 27 | 13 / 25 / 27 / 27 / 27 | 25 / 1 / 1 | 0.420–1.360 |
| m1-codecs-comparisons | 1 | 0 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 1.014–1.080 |
| m1-codecs-checksums | 12 | 3 / 10 / 12 / 12 / 12 | 10 / 0 / 2 | 0.738–1.350 |
| m2-vfs | 10 | 0 / 6 / 6 / 7 / 9 | 6 / 0 / 4 | 1.003–57.790 |
| m3-pager-basic | 5 | 0 / 0 / 3 / 5 / 5 | 0 / 0 / 5 | 1.218–1.839 |
| m3-savepoints | 1 | 1 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 0.228–0.231 |
| m3-pager | 13 | 1 / 8 / 10 / 13 / 13 | 8 / 0 / 5 | 0.932–1.876 |
| m4-btree | 6 | 4 / 4 / 6 / 6 / 6 | 4 / 0 / 2 | 0.583–1.586 |
| m4-indexes | 1 | 0 / 0 / 1 / 1 / 1 | 0 / 0 / 1 | 1.448–1.451 |
| m4-indexes-owned | 1 | 0 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 1.128–1.145 |
| m5-prepare | 44 | 4 / 24 / 41 / 44 / 44 | 24 / 1 / 19 | 0.546–1.691 |
| m6-execution | 7 | 2 / 7 / 7 / 7 / 7 | 7 / 0 / 0 | 0.363–1.122 |
| m7-dml | 10 | 2 / 9 / 10 / 10 / 10 | 9 / 1 / 0 | 0.930–1.233 |
| m7-dml-long | 7 | 0 / 6 / 7 / 7 / 7 | 6 / 1 / 0 | 1.013–1.218 |
| m7-maintenance | 5 | 3 / 5 / 5 / 5 / 5 | 5 / 0 / 0 | 0.093–1.065 |
| sql | 6 | 0 / 4 / 6 / 6 / 6 | 4 / 1 / 1 | 1.015–1.536 |
| queries | 38 | 3 / 4 / 9 / 23 / 38 | 4 / 1 / 33 | 0.493–4.146 |
| builtins | 60 | 0 / 3 / 15 / 42 / 58 | 3 / 4 / 53 | 0.995–5.365 |
| api | 14 | 2 / 4 / 10 / 14 / 14 | 4 / 0 / 10 | 0.293–1.934 |
| extensions | 39 | 4 / 11 / 15 / 27 / 37 | 11 / 0 / 28 | 0.655–6.955 |
| fts-maintenance | 12 | 0 / 0 / 1 / 3 / 11 | 0 / 0 / 12 | 1.575–6.714 |
| fts-lookup | 49 | 14 / 14 / 15 / 25 / 49 | 14 / 0 / 35 | 0.149–3.778 |
| fts-merge | 11 | 0 / 0 / 1 / 6 / 9 | 0 / 2 / 9 | 1.113–5.676 |
| parity-functions | 28 | 4 / 7 / 11 / 13 / 28 | 7 / 0 / 21 | 0.656–4.910 |
| parity-maintenance | 12 | 0 / 2 / 7 / 11 / 12 | 2 / 3 / 7 | 1.062–2.046 |

Ranges include labelled ownership and subsystem diagnostics; they are not workload-weighted overall speedups.

## New execution scenarios at 10k rows

| Scenario | Before × | Current × | Managed elapsed change % | Before → current B/op |
| --- | ---: | ---: | ---: | ---: |
| short-control | 1.412 / 1.499 | 1.528 / 1.499 | 40.0 / 0.0 | 0 / 0 → 0 / 0 |
| point-control | 1.764 / 1.766 | 1.818 / 1.764 | 0.0 / 0.0 | 0 / 0 → 0 / 0 |
| between-control | 3.581 / 3.691 | 3.636 / 3.975 | 3.1 / 6.0 | 3128 / 3128 → 3128 / 3128 |
| ordered-distinct | 2.636 / 2.737 | 2.719 / 2.924 | 4.1 / 3.1 | 3384 / 3384 → 3384 / 3384 |
| union-pushdown | 5.946 / 5.822 | 5.809 / 6.226 | 0.6 / 8.5 | 7072 / 7072 → 7072 / 7072 |
| json-changing | 1.776 / 1.751 | 1.760 / 1.735 | 1.4 / -1.7 | 3264016 / 3264016 → 3264016 / 3264016 |
| json-constant | 1.314 / 1.341 | 1.355 / 1.419 | 1.4 / -2.0 | 136 / 136 → 136 / 136 |
| json-each-changing | 2.077 / 2.118 | 2.088 / 2.073 | -1.0 / -0.4 | 8548376 / 8548376 → 8548376 / 8548376 |
| json-tree-changing | 2.037 / 1.997 | 2.023 / 2.018 | 0.2 / 0.5 | 11988376 / 11988376 → 11988376 / 11988376 |
| json-each-constant | 2.462 / 2.510 | 2.460 / 2.491 | 0.3 / 1.0 | 13523264 / 13523264 → 13523264 / 13523264 |
| json-multiple-consumers | 2.557 / 2.554 | 2.543 / 2.517 | -0.7 / -1.2 | 25907392 / 25907392 → 25907392 / 25907392 |

## Preparation and latency contracts

These 10k untiered observations separate fresh prepare/finalize, first returned row and complete consumption. Cold measurements are one observation per fresh process/history, not a statistically qualified startup median. The complete raw reports retain all seven timing and allocation samples, default-runtime counterparts and early-reset checks.

| Scenario | Current prepare slowdown × | Managed first row ms | Managed complete query ms | Cold before → current ms |
| --- | ---: | ---: | ---: | ---: |
| short-control | 0.914 / 1.127 | 0.0000 / 0.0000 | 0.0001 / 0.0001 | 0.0017 / 0.0020 → 0.0021 / 0.0021 |
| point-control | 1.541 / 1.594 | 0.0001 / 0.0001 | 0.0003 / 0.0003 | 0.0109 / 0.0118 → 0.0127 / 0.0110 |
| between-control | 1.734 / 1.739 | 0.0006 / 0.0006 | 0.0010 / 0.0011 | 0.0147 / 0.0149 → 0.0167 / 0.0147 |
| ordered-distinct | 1.901 / 1.944 | 0.0006 / 0.0007 | 0.0013 / 0.0013 | 0.0213 / 0.0211 → 0.0219 / 0.0210 |
| union-pushdown | 2.694 / 2.730 | 0.0008 / 0.0009 | 0.0017 / 0.0018 | 0.0089 / 0.0091 → 0.0090 / 0.0088 |
| json-changing | 1.810 / 1.856 | 0.0031 / 0.0014 | 5.9163 / 5.6885 | 5.7850 / 5.7199 → 5.8800 / 5.7907 |
| json-constant | 1.620 / 1.720 | 0.0006 / 0.0006 | 0.7373 / 0.7129 | 0.8798 / 0.8553 → 0.8478 / 0.8388 |
| json-each-changing | 4.869 / 4.974 | 0.0025 / 0.0021 | 8.4271 / 8.3568 | 8.4885 / 8.4130 → 8.4489 / 8.4301 |
| json-tree-changing | 4.607 / 4.899 | 0.0030 / 0.0045 | 9.7082 / 9.5450 | 9.4916 / 9.5925 → 9.6959 / 9.5775 |
| json-each-constant | 5.534 / 5.669 | 0.0017 / 0.0020 | 4.6450 / 4.6541 | 5.0457 / 4.8165 → 4.7461 / 4.7610 |
| json-multiple-consumers | 3.999 / 4.291 | 0.0048 / 0.0034 | 14.3029 / 14.1887 | 14.5033 / 14.4728 → 14.9957 / 14.6146 |

## New writes under both durability and API contracts

Every row includes 64 individual commits per sample, two warmups and seven alternating samples. Checkpoint TRUNCATE is outside timing. Deletes continue to remove actual rows throughout the run. Endpoints are checked against SQLite. These cases are separate from the 448; NORMAL and FULL are never pooled.

| Scenario / durability / API | Before × | Current × | Managed elapsed change % | Before → current B/commit |
| --- | ---: | ---: | ---: | ---: |
| plain / Normal / ordinary | 1.565 / 1.628 | 1.608 / 1.543 | 0.5 / -1.1 | 5029 / 5029 → 5029 / 5029 |
| indexed-unchanged / Normal / ordinary | 1.597 / 1.613 | 1.583 / 1.602 | -3.1 / -2.5 | 5157 / 5157 → 5157 / 5157 |
| indexed-changing / Normal / ordinary | 1.375 / 1.368 | 1.383 / 1.372 | -2.2 / 0.4 | 5607 / 5607 → 5607 / 5607 |
| plain-delete / Normal / ordinary | 1.485 / 1.590 | 1.518 / 1.475 | -1.7 / -6.7 | 10474 / 10474 → 10474 / 10474 |
| indexed-delete / Normal / ordinary | 1.492 / 1.374 | 1.481 / 1.421 | -0.9 / 0.8 | 11068 / 11068 → 11068 / 11068 |
| generated-expression-partial / Normal / ordinary | 1.457 / 1.435 | 1.443 / 1.459 | -0.1 / 0.3 | 9791 / 9791 → 9791 / 9791 |
| partial-membership / Normal / ordinary | 1.479 / 1.436 | 1.498 / 1.478 | 0.1 / 0.4 | 9587 / 9587 → 9587 / 9587 |
| trigger-audit / Normal / ordinary | 1.298 / 1.365 | 1.421 / 1.357 | -10.3 / 1.2 | 4423 / 4423 → 4423 / 4423 |
| fk-cascade / Normal / ordinary | 1.162 / 1.193 | 1.211 / 1.200 | 1.7 / 4.0 | 21417 / 21417 → 21417 / 21417 |
| fk-empty / Normal / ordinary | 1.082 / 1.030 | 1.047 / 1.029 | 0.1 / -1.2 | 6092 / 6092 → 6092 / 6092 |
| fk-composite-parent / Normal / ordinary | 1.621 / 1.598 | 1.738 / 1.604 | 21.8 / 0.4 | 4938 / 4938 → 4938 / 4938 |
| plain / Normal / prepared | 1.399 / 1.400 | 1.477 / 1.423 | -16.9 / -0.6 | 61 / 61 → 61 / 61 |
| indexed-unchanged / Normal / prepared | 1.401 / 1.361 | 1.423 / 1.457 | 0.8 / 2.0 | 61 / 61 → 61 / 61 |
| indexed-changing / Normal / prepared | 1.232 / 1.255 | 1.240 / 1.274 | -3.2 / 0.2 | 63 / 63 → 63 / 63 |
| plain-delete / Normal / prepared | 1.278 / 1.363 | 1.359 / 1.346 | 0.3 / -1.4 | 4706 / 4706 → 4706 / 4706 |
| indexed-delete / Normal / prepared | 1.202 / 1.288 | 1.221 / 1.283 | -0.3 / 1.7 | 5007 / 5007 → 5007 / 5007 |
| generated-expression-partial / Normal / prepared | 1.293 / 1.331 | 1.308 / 1.326 | -4.8 / -1.7 | 663 / 663 → 663 / 663 |
| partial-membership / Normal / prepared | 1.321 / 1.334 | 1.354 / 1.316 | -6.6 / 0.2 | 683 / 683 → 683 / 683 |
| trigger-audit / Normal / prepared | 1.306 / 1.323 | 1.331 / 1.359 | -15.1 / -4.9 | 887 / 887 → 887 / 887 |
| fk-cascade / Normal / prepared | 1.424 / 1.341 | 1.348 / 1.357 | -8.8 / -1.9 | 17161 / 17161 → 17161 / 17161 |
| fk-empty / Normal / prepared | 1.205 / 1.176 | 1.205 / 1.218 | -3.6 / 2.0 | 2020 / 2020 → 2020 / 2020 |
| fk-composite-parent / Normal / prepared | 1.389 / 1.408 | 1.475 / 1.399 | -0.2 / 0.5 | 306 / 306 → 306 / 306 |
| plain / Full / ordinary | 1.195 / 1.203 | 1.217 / 1.244 | -5.2 / 9.8 | 5029 / 5029 → 5029 / 5029 |
| indexed-unchanged / Full / ordinary | 1.258 / 1.213 | 1.170 / 1.315 | 5.0 / 11.0 | 5157 / 5157 → 5157 / 5157 |
| indexed-changing / Full / ordinary | 1.195 / 1.225 | 1.321 / 1.278 | 2.0 / 11.6 | 5607 / 5607 → 5607 / 5607 |
| plain-delete / Full / ordinary | 1.169 / 1.193 | 1.193 / 1.283 | -7.3 / -6.6 | 10464 / 10464 → 10464 / 10464 |
| indexed-delete / Full / ordinary | 2.601 / 1.305 | 1.190 / 1.247 | -53.5 / 0.5 | 10981 / 10981 → 10981 / 10981 |
| generated-expression-partial / Full / ordinary | 1.326 / 1.335 | 1.330 / 1.336 | -3.8 / -0.0 | 9791 / 9791 → 9791 / 9791 |
| partial-membership / Full / ordinary | 1.322 / 1.313 | 1.348 / 1.312 | -3.8 / -2.9 | 9587 / 9587 → 9587 / 9587 |
| trigger-audit / Full / ordinary | 1.252 / 1.282 | 1.264 / 1.322 | -4.1 / -0.7 | 4423 / 4423 → 4423 / 4423 |
| fk-cascade / Full / ordinary | 4.625 / 1.310 | 1.348 / 1.288 | -72.3 / -0.5 | 21417 / 21417 → 21417 / 21417 |
| fk-empty / Full / ordinary | 1.155 / 1.173 | 1.281 / 1.134 | 6.4 / 7.5 | 6092 / 6092 → 6092 / 6092 |
| fk-composite-parent / Full / ordinary | 1.259 / 1.201 | 1.247 / 1.247 | -3.8 / -0.8 | 4938 / 4938 → 4938 / 4938 |
| plain / Full / prepared | 1.194 / 1.128 | 1.173 / 1.171 | -4.6 / -2.5 | 61 / 61 → 61 / 61 |
| indexed-unchanged / Full / prepared | 1.188 / 1.186 | 1.242 / 1.189 | -7.4 / 5.0 | 61 / 61 → 61 / 61 |
| indexed-changing / Full / prepared | 1.278 / 1.255 | 1.255 / 1.204 | -0.1 / -7.8 | 63 / 63 → 63 / 63 |
| plain-delete / Full / prepared | 1.091 / 1.143 | 1.084 / 1.151 | 0.6 / -3.6 | 4706 / 4706 → 4706 / 4706 |
| indexed-delete / Full / prepared | 1.151 / 1.230 | 1.245 / 1.294 | 9.2 / -0.0 | 5007 / 5007 → 5007 / 5007 |
| generated-expression-partial / Full / prepared | 1.295 / 1.190 | 1.299 / 1.218 | -2.0 / -1.3 | 663 / 663 → 663 / 663 |
| partial-membership / Full / prepared | 1.201 / 1.173 | 1.287 / 1.259 | 2.3 / 2.2 | 683 / 683 → 683 / 683 |
| trigger-audit / Full / prepared | 1.232 / 1.270 | 1.247 / 1.235 | 2.7 / -8.5 | 887 / 887 → 887 / 887 |
| fk-cascade / Full / prepared | 1.233 / 1.287 | 1.346 / 1.312 | 12.0 / 4.4 | 17161 / 17161 → 17161 / 17161 |
| fk-empty / Full / prepared | 1.193 / 1.193 | 1.332 / 1.284 | 5.8 / 2.5 | 2020 / 2020 → 2020 / 2020 |
| fk-composite-parent / Full / prepared | 1.138 / 1.179 | 1.267 / 1.296 | 6.3 / 4.8 | 306 / 306 → 306 / 306 |

## FTS4 step and completion contracts

Complete16 includes repeated bounded requests, the no-progress probe and final optimize. The step trace and final geometry are retained for every sample. Encoded input estimates bound selection to at most sixteen siblings; an oversized term/segment can exceed a requested page budget.

| Scenario | Before × | Current × | Managed change % | Before → current B/op | Current native / managed command count | Native / managed final segment bytes |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| fts4_request1 / NORMAL | 1.049 / 1.147 | 1.029 / 1.126 | 172.4 / 24.9 | 960984 / 960984 → 960648 / 960648 | 1 / 1 / 1 / 1 | 138,555 / 140,112 / 138,555 / 140,112 |
| fts4_request16 / NORMAL | 1.173 / 1.229 | 1.182 / 1.130 | -2.2 / -11.9 | 3415464 / 3415464 → 3415128 / 3415128 | 1 / 1 / 1 / 1 | 128,205 / 138,361 / 128,205 / 138,361 |
| fts4_complete16 / NORMAL | 3.062 / 2.889 | 2.983 / 3.169 | -6.2 / 2.3 | 13061120 / 13061120 → 13058720 / 13058720 | 4 / 7 / 4 / 7 | 122,991 / 124,790 / 122,991 / 124,790 |
| fts4_optimize / NORMAL | 2.969 / 2.999 | 2.901 / 3.058 | -1.8 / -2.6 | 9528120 / 9528120 → 9527784 / 9527784 | 1 / 1 / 1 / 1 | 118,824 / 118,938 / 118,824 / 118,938 |

## Dispersion and FTS collection history

The following are min–max ranges of the seven current samples in each process, not confidence intervals. Each pair keeps its own range. GC pause is the median timed pause in each process when the harness records it; “—” means not collected. New WAL and FTS4 fixtures record allocation but do not infer GC pauses from elapsed time. The original full matrix retains its separate native/managed transaction-tail diagnostics.

| Cohort / scenario | Native sample range ms, pairs 1 / 2 | Managed sample range ms, pairs 1 / 2 | Median timed GC pause ms, pairs 1 / 2 |
| --- | ---: | ---: | ---: |
| front / short-control / 10000 / 0 / 16777216 | 0.0001–0.0001 / 0.0001–0.0001 | 0.0001–0.0002 / 0.0001–0.0001 | — / — |
| front / point-control / 10000 / 0 / 16777216 | 0.0001–0.0001 / 0.0001–0.0001 | 0.0002–0.0003 / 0.0003–0.0003 | — / — |
| front / between-control / 10000 / 0 / 16777216 | 0.0002–0.0013 / 0.0003–0.0003 | 0.0010–0.0012 / 0.0010–0.0011 | — / — |
| front / ordered-distinct / 10000 / 0 / 16777216 | 0.0004–0.0005 / 0.0005–0.0005 | 0.0012–0.0013 / 0.0013–0.0014 | — / — |
| front / union-pushdown / 10000 / 0 / 16777216 | 0.0003–0.0003 / 0.0003–0.0003 | 0.0016–0.0017 / 0.0018–0.0018 | — / — |
| front / json-changing / 10000 / 0 / 16777216 | 3.2501–3.8248 / 3.1861–3.3144 | 5.7626–6.4926 / 5.6783–5.7304 | — / — |
| front / json-constant / 10000 / 0 / 16777216 | 0.5254–0.5542 / 0.4965–0.5245 | 0.7181–0.7549 / 0.7102–0.7218 | — / — |
| front / json-each-changing / 10000 / 0 / 16777216 | 3.9719–4.1048 / 3.9556–4.0507 | 8.3869–8.4509 / 8.2965–8.4287 | — / — |
| front / json-tree-changing / 10000 / 0 / 16777216 | 4.7064–4.8438 / 4.6514–4.8020 | 9.6931–9.9476 / 9.4194–10.0046 | — / — |
| front / json-each-constant / 10000 / 0 / 16777216 | 1.7518–2.0137 / 1.8458–1.9169 | 4.6077–4.8656 / 4.6163–4.9406 | — / — |
| front / json-multiple-consumers / 10000 / 0 / 16777216 | 5.4965–6.1191 / 5.6040–5.7623 | 14.1915–14.3682 / 14.1459–14.5921 | — / — |
| writes / plain / Normal / ordinary | 0.0069–0.0077 / 0.0069–0.0077 | 0.0108–0.0121 / 0.0109–0.0114 | — / — |
| writes / indexed-unchanged / Normal / ordinary | 0.0068–0.0072 / 0.0068–0.0072 | 0.0109–0.0123 / 0.0109–0.0111 | — / — |
| writes / indexed-changing / Normal / ordinary | 0.0106–0.0121 / 0.0106–0.0113 | 0.0147–0.0152 / 0.0145–0.0158 | — / — |
| writes / plain-delete / Normal / ordinary | 0.0094–0.0100 / 0.0094–0.0098 | 0.0142–0.0200 / 0.0141–0.0195 | — / — |
| writes / indexed-delete / Normal / ordinary | 0.0135–0.0145 / 0.0131–0.0140 | 0.0186–0.0949 / 0.0185–0.0982 | — / — |
| writes / generated-expression-partial / Normal / ordinary | 0.0114–0.0128 / 0.0115–0.0124 | 0.0164–0.0177 / 0.0165–0.0197 | — / — |
| writes / partial-membership / Normal / ordinary | 0.0111–0.0113 / 0.0113–0.0130 | 0.0162–0.0187 / 0.0163–0.0194 | — / — |
| writes / trigger-audit / Normal / ordinary | 0.0108–0.0114 / 0.0109–0.0117 | 0.0150–0.0164 / 0.0151–0.0177 | — / — |
| writes / fk-cascade / Normal / ordinary | 0.0246–0.0260 / 0.0252–0.0586 | 0.0295–0.0338 / 0.0298–0.1554 | — / — |
| writes / fk-empty / Normal / ordinary | 0.0159–0.0172 / 0.0155–0.0167 | 0.0163–0.0232 / 0.0159–0.0215 | — / — |
| writes / fk-composite-parent / Normal / ordinary | 0.0074–0.0508 / 0.0067–0.0074 | 0.0123–0.1319 / 0.0112–0.0173 | — / — |
| writes / plain / Normal / prepared | 0.0057–0.0066 / 0.0057–0.0059 | 0.0082–0.0089 / 0.0080–0.0088 | — / — |
| writes / indexed-unchanged / Normal / prepared | 0.0058–0.0063 / 0.0057–0.0064 | 0.0083–0.0126 / 0.0082–0.0104 | — / — |
| writes / indexed-changing / Normal / prepared | 0.0093–0.0109 / 0.0091–0.0096 | 0.0116–0.0121 / 0.0117–0.0127 | — / — |
| writes / plain-delete / Normal / prepared | 0.0075–0.0082 / 0.0075–0.0081 | 0.0100–0.0139 / 0.0103–0.0172 | — / — |
| writes / indexed-delete / Normal / prepared | 0.0113–0.0120 / 0.0112–0.0120 | 0.0139–0.0154 / 0.0143–0.0169 | — / — |
| writes / generated-expression-partial / Normal / prepared | 0.0093–0.0106 / 0.0092–0.0096 | 0.0125–0.0138 / 0.0123–0.0130 | — / — |
| writes / partial-membership / Normal / prepared | 0.0092–0.0096 / 0.0092–0.0105 | 0.0121–0.0130 / 0.0123–0.0134 | — / — |
| writes / trigger-audit / Normal / prepared | 0.0092–0.0101 / 0.0093–0.0104 | 0.0125–0.0136 / 0.0126–0.0141 | — / — |
| writes / fk-cascade / Normal / prepared | 0.0198–0.0206 / 0.0198–0.0206 | 0.0265–0.0377 / 0.0268–0.0379 | — / — |
| writes / fk-empty / Normal / prepared | 0.0107–0.0113 / 0.0110–0.0127 | 0.0131–0.0137 / 0.0133–0.0137 | — / — |
| writes / fk-composite-parent / Normal / prepared | 0.0057–0.0062 / 0.0059–0.0067 | 0.0082–0.0097 / 0.0084–0.0103 | — / — |
| writes / plain / Full / ordinary | 0.0316–0.0331 / 0.0344–0.0382 | 0.0384–0.0407 / 0.0438–0.0503 | — / — |
| writes / indexed-unchanged / Full / ordinary | 0.0318–0.1028 / 0.0332–0.0352 | 0.0395–0.0711 / 0.0436–0.0477 | — / — |
| writes / indexed-changing / Full / ordinary | 0.0359–0.0374 / 0.0393–0.0430 | 0.0449–0.0518 / 0.0512–0.0540 | — / — |
| writes / plain-delete / Full / ordinary | 0.0361–0.0490 / 0.0388–0.0418 | 0.0427–0.0530 / 0.0500–0.0537 | — / — |
| writes / indexed-delete / Full / ordinary | 0.0399–0.0446 / 0.0446–0.0540 | 0.0504–0.0558 / 0.0553–0.0614 | — / — |
| writes / generated-expression-partial / Full / ordinary | 0.0370–0.0384 / 0.0381–0.0421 | 0.0473–0.0541 / 0.0523–0.0549 | — / — |
| writes / partial-membership / Full / ordinary | 0.0371–0.0382 / 0.0381–0.0422 | 0.0467–0.0507 / 0.0521–0.0576 | — / — |
| writes / trigger-audit / Full / ordinary | 0.0374–0.0393 / 0.0377–0.0422 | 0.0457–0.0521 / 0.0512–0.0522 | — / — |
| writes / fk-cascade / Full / ordinary | 0.0537–0.0592 / 0.0588–0.0854 | 0.0722–0.0810 / 0.0739–0.1952 | — / — |
| writes / fk-empty / Full / ordinary | 0.0416–0.1305 / 0.0470–0.0496 | 0.0478–0.0850 / 0.0533–0.0641 | — / — |
| writes / fk-composite-parent / Full / ordinary | 0.0322–0.0340 / 0.0325–0.0355 | 0.0398–0.0420 / 0.0405–0.0421 | — / — |
| writes / plain / Full / prepared | 0.0301–3.6598 / 0.0317–0.0336 | 0.0358–0.0603 / 0.0370–0.0383 | — / — |
| writes / indexed-unchanged / Full / prepared | 0.0270–0.0309 / 0.0310–0.0323 | 0.0333–0.0380 / 0.0367–0.0388 | — / — |
| writes / indexed-changing / Full / prepared | 0.0359–0.0379 / 0.0330–0.0382 | 0.0414–0.0475 / 0.0423–5.4738 | — / — |
| writes / plain-delete / Full / prepared | 0.0361–0.0405 / 0.0322–0.0374 | 0.0413–0.0527 / 0.0391–0.0484 | — / — |
| writes / indexed-delete / Full / prepared | 0.0395–0.0422 / 0.0392–0.0415 | 0.0473–0.0529 / 0.0472–3.5000 | — / — |
| writes / generated-expression-partial / Full / prepared | 0.0338–0.0357 / 0.0323–0.0369 | 0.0429–0.0477 / 0.0412–0.0459 | — / — |
| writes / partial-membership / Full / prepared | 0.0351–0.0356 / 0.0365–0.0774 | 0.0425–0.0486 / 0.0433–0.0860 | — / — |
| writes / trigger-audit / Full / prepared | 0.0361–0.0383 / 0.0326–0.0375 | 0.0419–0.0496 / 0.0400–0.0468 | — / — |
| writes / fk-cascade / Full / prepared | 0.0518–0.0580 / 0.0523–0.0575 | 0.0653–0.1527 / 0.0663–0.0757 | — / — |
| writes / fk-empty / Full / prepared | 0.0356–0.0390 / 0.0375–0.0401 | 0.0449–0.0500 / 0.0462–0.0511 | — / — |
| writes / fk-composite-parent / Full / prepared | 0.0303–0.0331 / 0.0302–0.0323 | 0.0377–0.0401 / 0.0371–0.0413 | — / — |
| fts4 / fts4 / fts4_request1 / NORMAL | 2.2673–2.4281 / 0.7628–1.1375 | 2.3297–2.4961 / 0.9562–1.1027 | — / — |
| fts4 / fts4 / fts4_request16 / NORMAL | 1.1737–1.2648 / 1.1771–1.2428 | 1.3650–2.3835 / 1.3203–2.6301 | — / — |
| fts4 / fts4 / fts4_complete16 / NORMAL | 1.4394–3.2165 / 1.4351–1.5097 | 4.1454–6.4529 / 4.1858–5.0313 | — / — |
| fts4 / fts4 / fts4_optimize / NORMAL | 1.2441–1.4247 / 1.2521–1.3483 | 3.7377–4.5131 / 3.7052–4.5465 | — / — |
| retained / extensions / phrase_cold_limit | 0.2390–0.2840 / 0.1920–0.2730 | 0.2530–0.3327 / 0.2188–0.2913 | 0.0000 / 0.0000 |
| retained / extensions / phrase_cold_complete | 1.7530–2.1150 / 1.7490–1.9380 | 3.5371–3.8775 / 3.4465–3.6328 | 0.0000 / 0.0000 |
| retained / extensions / phrase_warm_history | 0.5010–0.5610 / 0.4390–0.5140 | 0.4503–0.8236 / 0.4079–0.4945 | 0.0000 / 0.0000 |
| default-retained / extensions / phrase_cold_limit | 0.1570–0.4440 / 0.1950–0.2120 | 0.3063–1.4387 / 0.3289–0.4237 | 0.0000 / 0.0000 |
| default-retained / extensions / phrase_cold_complete | 1.7810–4.2020 / 1.7550–1.8280 | 15.0080–20.7402 / 14.7134–16.0700 | 0.0000 / 0.0000 |
| default-retained / extensions / phrase_warm_history | 0.5050–0.5550 / 0.4490–0.5200 | 1.1123–1.1980 / 1.0860–1.2265 | 0.0000 / 0.0000 |

## Retained movements requiring disposition

Every >5% increase in both pairs is retained below, including preparation. A >10% flag means investigation is required; a targeted follow-up does not replace these original cohort rows. See the completion report for source attribution, follow-ups and unresolved limits.

| Cohort | Scenario | Current × | Managed time change % | Native-ratio change % | Prepare change % | >10% flag |
| --- | --- | ---: | ---: | ---: | ---: | --- |
| layers | group-expression / 10000 / 256 / 16777216 | 1.217 / 1.208 | 11.8 / 8.8 | 10.7 / 7.4 | -0.1 / -1.4 | 5–10% |
| layers | window-control / 10000 / 256 / 16777216 | 1.167 / 1.161 | -10.3 / -10.0 | -10.0 / -10.5 | 13.0 / 5.7 | 5–10% |
| reads | aggregate-control / 10000 / 0 / 16777216 | 1.370 / 1.386 | -0.6 / -1.6 | -2.9 / -4.7 | 7.6 / 5.6 | 5–10% |
| wal | unaffected / Full / prepared | 1.232 / 1.186 | 13.9 / 5.8 | 3.0 / -2.1 | — / — | 5–10% |
| qualification | m1-codecs-values / declared_affinity_varchar | 0.917 / 0.748 | 1.3 / 3.1 | 23.8 / 12.3 | — / — | yes |
| qualification | m1-codecs-values / declared_affinity_blob | 0.917 / 0.842 | 10.0 / 9.2 | 10.0 / 33.8 | — / — | yes |
| qualification | m1-codecs-values / decimal_signed_utf8 | 1.127 / 1.179 | 7.6 / 7.2 | 4.6 / 5.2 | — / — | 5–10% |
| qualification | m3-pager / cyclic_64_pages_cache_8_copy_range / native-default | 1.124 / 1.094 | 5.7 / -2.3 | 5.4 / 9.7 | — / — | 5–10% |
| qualification | fts-maintenance / detail-none / memory | 3.026 / 2.976 | 37.7 / 37.2 | 37.6 / 35.9 | — / — | yes |
| qualification | fts-lookup / absent-cold | 2.535 / 2.575 | 7.7 / 8.4 | 1.4 / 1.6 | — / — | 5–10% |
| qualification | fts-merge / step-1 / WAL/NORMAL | 1.519 / 1.634 | -3.4 / 15.0 | 6.9 / 30.1 | — / — | 5–10% |
| retained | query / topn_budget16777216 | 2.394 / 2.473 | 9.1 / 8.0 | 4.7 / 8.0 | — / — | 5–10% |
| retained | query / json_sparse | 1.657 / 1.700 | -0.2 / 2.0 | 6.5 / 5.4 | — / — | 5–10% |
| retained | extensions / written_managed_reverse | 1.075 / 1.056 | 73.1 / 5.7 | -5.0 / 3.3 | — / — | 5–10% |
| retained | extensions / fts5_large_update | 4.740 / 4.640 | 5.2 / 0.1 | 8.2 / 12.5 | — / — | 5–10% |
| retained | extensions / fts4_contentless_large_insert | 4.710 / 3.933 | 35.5 / 3.5 | 20.3 / 7.1 | — / — | 5–10% |
| retained | coverage / eight_readers_one_writer_NORMAL | 2.328 / 2.477 | 10.5 / 2.6 | 47.8 / 58.2 | — / — | yes |
| default-retained | extensions / phrase_cold_limit | 2.066 / 1.762 | 23.3 / 7.0 | 19.0 / 6.5 | — / — | 5–10% |
| default-retained | extensions / and_cold_limit | 1.105 / 1.070 | 25.5 / 7.4 | 3.1 / -1.3 | — / — | 5–10% |
| default-retained | extensions / or_warm_history | 0.842 / 0.860 | 29.3 / 12.5 | 7.6 / 8.7 | — / — | yes |
| default-retained | extensions / not_cold_limit | 1.049 / 1.067 | 8.0 / 11.2 | -1.6 / -6.3 | — / — | 5–10% |
| default-retained | extensions / written_native_seek | 1.199 / 1.163 | 5.2 / 42.1 | 2.5 / 2.7 | — / — | 5–10% |
| default-retained | extensions / written_native_reverse | 1.166 / 1.243 | 15.0 / 36.8 | -22.1 / -1.4 | — / — | yes |
| default-retained | extensions / written_managed_seek | 1.099 / 1.155 | 7.2 / 73.4 | 3.7 / 18.9 | — / — | 5–10% |
| default-retained | extensions / written_managed_no_index_reverse | 1.163 / 1.215 | 72.9 / 11.9 | 7.4 / 22.7 | — / — | yes |
| default-retained | extensions / contentless_large_update | 2.643 / 2.600 | -1.5 / -2.1 | 10.6 / 6.1 | — / — | 5–10% |
| startup8 | extensions / external_large_insert | 5.460 / 5.667 | -7.5 / -1.5 | 9.5 / 9.1 | — / — | 5–10% |
| startup8 | coverage / eight_readers_one_writer_NORMAL | 3.621 / 4.308 | 31.9 / 0.5 | 8.5 / 27.5 | — / — | 5–10% |
| front | between-control / 1000 / 0 / 16777216 | 4.577 / 4.925 | 0.5 / -2.0 | 10.6 / 7.6 | -2.4 / -4.1 | 5–10% |
| writes | indexed-unchanged / Full / ordinary | 1.170 / 1.315 | 5.0 / 11.0 | -6.9 / 8.4 | — / — | 5–10% |
| writes | fk-empty / Full / ordinary | 1.281 / 1.134 | 6.4 / 7.5 | 10.9 / -3.3 | — / — | 5–10% |
| writes | indexed-delete / Full / prepared | 1.245 / 1.294 | 9.2 / -0.0 | 8.2 / 5.2 | — / — | 5–10% |
| writes | partial-membership / Full / prepared | 1.287 / 1.259 | 2.3 / 2.2 | 7.2 / 7.3 | — / — | 5–10% |
| writes | fk-empty / Full / prepared | 1.332 / 1.284 | 5.8 / 2.5 | 11.6 / 7.6 | — / — | 5–10% |
| writes | fk-composite-parent / Full / prepared | 1.267 / 1.296 | 6.3 / 4.8 | 11.3 / 9.9 | — / — | 5–10% |
| fts4 | fts4 / fts4_request1 / NORMAL | 1.029 / 1.126 | 172.4 / 24.9 | -1.9 / -1.8 | — / — | yes |
