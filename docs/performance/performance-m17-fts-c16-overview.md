# M17.6–M17.8 implementation and assessment measured overview

Slowdown is managed median / pinned native SQLite median. Paired values retain the reversed run order; positive managed change means slower. Counts are cumulative and require both unrounded ratios strictly below each threshold. Cohorts overlap in workload coverage and must not be summed into one denominator.

[Implementation and remaining gates](performance-m17-fts.md)

| Cohort | Cases | Before <1 / <1.2 / <1.6 / <2 / <5× | Current <1 / <1.2 / <1.6 / <2 / <5× | Repeated >10% time / ratio / prepare flags |
| --- | ---: | ---: | ---: | ---: |
| layers (`docs/performance/performance-m17-fts-c16-layers.md`) | 70 | 9 / 12 / 32 / 42 / 70 | 9 / 12 / 30 / 41 / 70 | 0 / 0 / 0 |
| layers-default (`docs/performance/performance-m17-fts-c16-layers-default.md`) | 70 | 6 / 12 / 26 / 37 / 68 | 7 / 12 / 27 / 37 / 68 | 0 / 0 / 2 |
| spill (`docs/performance/performance-m17-fts-c16-spill.md`) | 15 | 1 / 3 / 5 / 7 / 12 | 1 / 3 / 5 / 7 / 12 | 0 / 0 / 0 |
| tiny (`docs/performance/performance-m17-fts-c16-tiny.md`) | 21 | 1 / 1 / 4 / 7 / 8 | 1 / 1 / 5 / 5 / 8 | 0 / 0 / 0 |
| overflow (`docs/performance/performance-m17-fts-c16-overflow.md`) | 6 | 0 / 1 / 2 / 2 / 2 | 0 / 1 / 2 / 2 / 2 | 0 / 0 / 0 |
| rtree-scale (`docs/performance/performance-m17-fts-c16-rtree-scale.md`) | 6 | 0 / 1 / 2 / 4 / 6 | 0 / 2 / 2 / 4 / 6 | 0 / 0 / 0 |
| rtree-zero (`docs/performance/performance-m17-fts-c16-rtree-zero.md`) | 6 | 1 / 1 / 3 / 4 / 5 | 1 / 1 / 3 / 4 / 5 | 0 / 0 / 0 |
| rtree-tiny (`docs/performance/performance-m17-fts-c16-rtree-tiny.md`) | 6 | 1 / 1 / 3 / 4 / 5 | 1 / 1 / 3 / 4 / 5 | 0 / 0 / 0 |
| reads (`docs/performance/performance-m17-fts-c16-reads.md`) | 74 | 13 / 14 / 20 / 25 / 67 | 13 / 14 / 20 / 25 / 69 | 0 / 0 / 0 |
| default (`docs/performance/performance-m17-fts-c16-default.md`) | 74 | 13 / 14 / 15 / 17 / 33 | 13 / 14 / 15 / 17 / 32 | 0 / 0 / 0 |
| wal (`docs/performance/performance-m17-fts-c16-wal.md`) | 12 | 0 / 0 / 10 / 12 / 12 | 0 / 0 / 11 / 12 / 12 | 1 / 0 / 0 |
| qualification (`docs/performance/performance-m17-fts-c16-qualification-scenarios.md`) | 448 | 78 / 170 / 249 / 325 / 438 | 78 / 176 / 254 / 332 / 439 | 3 / 5 / 0 |
| retained (`docs/performance/performance-m17-fts-c16-retained.md`) | 120 | 15 / 25 / 48 / 66 / 105 | 16 / 28 / 49 / 67 / 107 | 4 / 1 / 0 |
| default-retained (`docs/performance/performance-m17-fts-c16-default-retained.md`) | 68 | 9 / 17 / 29 / 39 / 57 | 9 / 19 / 28 / 38 / 58 | 1 / 1 / 0 |
| startup8 (`docs/performance/performance-m17-fts-c16-startup8.md`) | 8 | 0 / 0 / 1 / 2 / 6 | 0 / 0 / 1 / 3 / 5 | 0 / 0 / 0 |
| UTF-8 (`docs/performance/performance-m17-fts-c16-UTF-8.md`) | 6 | 0 / 1 / 3 / 4 / 6 | 0 / 1 / 3 / 4 / 6 | 0 / 0 / 0 |
| UTF-16le (`docs/performance/performance-m17-fts-c16-UTF-16le.md`) | 6 | 0 / 1 / 2 / 3 / 5 | 0 / 1 / 2 / 3 / 5 | 0 / 0 / 0 |
| UTF-16be (`docs/performance/performance-m17-fts-c16-UTF-16be.md`) | 6 | 0 / 1 / 2 / 3 / 5 | 0 / 1 / 2 / 3 / 5 | 0 / 0 / 0 |
| front (`docs/performance/performance-m17-fts-c16-front.md`) | 22 | 0 / 0 / 1 / 8 / 20 | 0 / 0 / 3 / 8 / 20 | 0 / 0 / 0 |
| front-default (`docs/performance/performance-m17-fts-c16-front-default.md`) | 22 | 0 / 0 / 3 / 10 / 16 | 0 / 0 / 3 / 10 / 16 | 0 / 0 / 0 |
| writes (`docs/performance/performance-m17-fts-c16-writes.md`) | 44 | 0 / 8 / 42 / 44 / 44 | 0 / 10 / 41 / 44 / 44 | 0 / 0 / 0 |
| fts4 (`docs/performance/performance-m17-fts-c16-fts4.md`) | 4 | 0 / 0 / 0 / 1 / 2 | 0 / 2 / 2 / 2 / 4 | 0 / 0 / 0 |

## Original 448 families

| Family | Cases | Current <1 / <1.2 / <1.6 / <2 / <5× | Below / crossing / above 1.2× | Native slowdown range × |
| --- | ---: | ---: | ---: | ---: |
| m1-codecs | 1 | 1 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 0.520–0.524 |
| m1-codecs-representative | 12 | 6 / 6 / 10 / 11 / 12 | 6 / 1 / 5 | 0.379–2.325 |
| m1-codecs-records | 16 | 11 / 15 / 16 / 16 / 16 | 15 / 1 / 0 | 0.457–1.276 |
| m1-codecs-values | 27 | 14 / 25 / 27 / 27 / 27 | 25 / 0 / 2 | 0.438–1.337 |
| m1-codecs-comparisons | 1 | 0 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 1.025–1.047 |
| m1-codecs-checksums | 12 | 3 / 10 / 12 / 12 / 12 | 10 / 0 / 2 | 0.732–1.370 |
| m2-vfs | 10 | 0 / 6 / 6 / 7 / 9 | 6 / 0 / 4 | 1.005–59.609 |
| m3-pager-basic | 5 | 0 / 1 / 3 / 5 / 5 | 1 / 0 / 4 | 1.101–1.842 |
| m3-savepoints | 1 | 1 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 0.226–0.255 |
| m3-pager | 13 | 1 / 9 / 10 / 13 / 13 | 9 / 1 / 3 | 0.972–1.886 |
| m4-btree | 6 | 4 / 4 / 6 / 6 / 6 | 4 / 0 / 2 | 0.533–1.533 |
| m4-indexes | 1 | 0 / 0 / 1 / 1 / 1 | 0 / 0 / 1 | 1.391–1.392 |
| m4-indexes-owned | 1 | 0 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 1.119–1.143 |
| m5-prepare | 44 | 4 / 22 / 41 / 44 / 44 | 22 / 2 / 20 | 0.555–1.725 |
| m6-execution | 7 | 2 / 7 / 7 / 7 / 7 | 7 / 0 / 0 | 0.302–1.094 |
| m7-dml | 10 | 2 / 9 / 10 / 10 / 10 | 9 / 0 / 1 | 0.926–1.234 |
| m7-dml-long | 7 | 0 / 7 / 7 / 7 / 7 | 7 / 0 / 0 | 1.006–1.192 |
| m7-maintenance | 5 | 3 / 4 / 4 / 5 / 5 | 4 / 1 / 0 | 0.323–1.955 |
| sql | 6 | 0 / 5 / 6 / 6 / 6 | 5 / 0 / 1 | 1.069–1.481 |
| queries | 38 | 3 / 5 / 10 / 21 / 38 | 5 / 0 / 33 | 0.489–4.102 |
| builtins | 60 | 0 / 3 / 17 / 44 / 58 | 3 / 1 / 56 | 1.021–5.287 |
| api | 14 | 2 / 4 / 7 / 11 / 14 | 4 / 0 / 10 | 0.314–3.122 |
| extensions | 39 | 3 / 9 / 14 / 19 / 37 | 9 / 0 / 30 | 0.864–7.272 |
| fts-maintenance | 12 | 0 / 0 / 0 / 4 / 11 | 0 / 0 / 12 | 1.578–6.700 |
| fts-lookup | 49 | 14 / 14 / 14 / 24 / 49 | 14 / 0 / 35 | 0.149–3.805 |
| fts-merge | 11 | 0 / 0 / 2 / 6 / 9 | 0 / 1 / 10 | 0.959–5.544 |
| parity-functions | 28 | 4 / 7 / 12 / 14 / 27 | 7 / 0 / 21 | 0.641–5.116 |
| parity-maintenance | 12 | 0 / 0 / 8 / 8 / 12 | 0 / 4 / 8 | 1.060–2.638 |

Ranges include labelled ownership and subsystem diagnostics; they are not workload-weighted overall speedups.

## New execution scenarios at 10k rows

| Scenario | Before × | Current × | Managed elapsed change % | Before → current B/op |
| --- | ---: | ---: | ---: | ---: |
| short-control | 1.949 / 1.499 | 1.502 / 1.502 | -23.1 / 0.0 | 0 / 0 → 0 / 0 |
| point-control | 1.695 / 1.623 | 1.695 / 1.695 | 0.0 / 4.3 | 0 / 0 → 0 / 0 |
| between-control | 3.656 / 3.877 | 3.782 / 3.818 | 5.1 / 0.0 | 3128 / 3128 → 3128 / 3128 |
| ordered-distinct | 2.746 / 2.793 | 2.893 / 2.758 | 6.3 / -3.0 | 3384 / 3384 → 3384 / 3384 |
| union-pushdown | 5.761 / 5.983 | 5.933 / 6.139 | 3.0 / 4.1 | 7072 / 7072 → 7072 / 7072 |
| json-changing | 1.788 / 1.758 | 1.813 / 1.753 | -1.2 / -0.1 | 3264016 / 3264016 → 3264016 / 3264016 |
| json-constant | 1.780 / 1.368 | 1.401 / 1.353 | -25.7 / -0.8 | 136 / 136 → 136 / 136 |
| json-each-changing | 2.171 / 2.126 | 2.075 / 2.081 | -3.7 / -2.5 | 8548376 / 8548376 → 8548376 / 8548376 |
| json-tree-changing | 2.057 / 2.003 | 2.006 / 1.992 | -1.5 / -1.1 | 11988376 / 11988376 → 11988376 / 11988376 |
| json-each-constant | 2.541 / 2.582 | 2.540 / 2.484 | -0.0 / -2.8 | 13523264 / 13523264 → 13523264 / 13523264 |
| json-multiple-consumers | 2.670 / 2.589 | 2.578 / 2.554 | -1.6 / -2.4 | 25907392 / 25907392 → 25907392 / 25907392 |

## Preparation and latency contracts

These 10k untiered observations separate fresh prepare/finalize, first returned row and complete consumption. Cold measurements are one observation per fresh process/history, not a statistically qualified startup median. The complete raw reports retain all seven timing and allocation samples, default-runtime counterparts and early-reset checks.

| Scenario | Current prepare slowdown × | Managed first row ms | Managed complete query ms | Cold before → current ms |
| --- | ---: | ---: | ---: | ---: |
| short-control | 1.125 / 1.130 | 0.0000 / 0.0000 | 0.0001 / 0.0001 | 0.0020 / 0.0018 → 0.0020 / 0.0020 |
| point-control | 1.559 / 1.593 | 0.0001 / 0.0001 | 0.0002 / 0.0002 | 0.0114 / 0.0115 → 0.0117 / 0.0122 |
| between-control | 1.754 / 1.714 | 0.0006 / 0.0006 | 0.0010 / 0.0011 | 0.0152 / 0.0145 → 0.0142 / 0.0151 |
| ordered-distinct | 1.812 / 1.929 | 0.0006 / 0.0006 | 0.0014 / 0.0013 | 0.0210 / 0.0213 → 0.0208 / 0.0211 |
| union-pushdown | 2.753 / 2.816 | 0.0009 / 0.0009 | 0.0017 / 0.0018 | 0.0083 / 0.0084 → 0.0091 / 0.0087 |
| json-changing | 1.931 / 1.864 | 0.0010 / 0.0009 | 5.8117 / 5.7815 | 5.7375 / 5.6802 → 5.7256 / 5.6634 |
| json-constant | 1.799 / 1.710 | 0.0006 / 0.0006 | 0.7191 / 0.7323 | 0.9992 / 0.8527 → 0.8480 / 0.8513 |
| json-each-changing | 4.865 / 4.999 | 0.0022 / 0.0034 | 8.3677 / 8.3169 | 8.7981 / 8.5353 → 8.5856 / 8.2934 |
| json-tree-changing | 4.994 / 4.844 | 0.0031 / 0.0031 | 9.4393 / 9.3498 | 9.7101 / 9.5715 → 9.6520 / 9.3585 |
| json-each-constant | 5.873 / 5.670 | 0.0020 / 0.0020 | 4.7597 / 4.6206 | 4.9373 / 4.9763 → 5.7125 / 4.8324 |
| json-multiple-consumers | 4.342 / 4.428 | 0.0032 / 0.0027 | 14.5774 / 14.3844 | 15.1405 / 14.6538 → 14.7636 / 14.5610 |

## New writes under both durability and API contracts

Every row includes 64 individual commits per sample, two warmups and seven alternating samples. Checkpoint TRUNCATE is outside timing. Deletes continue to remove actual rows throughout the run. Endpoints are checked against SQLite. These cases are separate from the 448; NORMAL and FULL are never pooled.

| Scenario / durability / API | Before × | Current × | Managed elapsed change % | Before → current B/commit |
| --- | ---: | ---: | ---: | ---: |
| plain / Normal / ordinary | 1.677 / 1.685 | 1.650 / 1.694 | 0.3 / -1.8 | 5029 / 5029 → 5029 / 5029 |
| indexed-unchanged / Normal / ordinary | 1.564 / 1.575 | 1.607 / 1.600 | -1.1 / -0.2 | 5157 / 5157 → 5157 / 5157 |
| indexed-changing / Normal / ordinary | 1.401 / 1.378 | 1.384 / 1.422 | -3.4 / -0.8 | 5607 / 5607 → 5607 / 5607 |
| plain-delete / Normal / ordinary | 1.535 / 1.570 | 1.465 / 1.537 | -1.0 / -1.3 | 10474 / 10474 → 10474 / 10474 |
| indexed-delete / Normal / ordinary | 1.434 / 1.391 | 1.472 / 1.442 | -5.6 / 3.5 | 11068 / 11068 → 11068 / 11068 |
| generated-expression-partial / Normal / ordinary | 1.457 / 1.428 | 1.486 / 1.475 | 0.9 / 4.2 | 9791 / 9791 → 9791 / 9791 |
| partial-membership / Normal / ordinary | 1.490 / 1.386 | 1.534 / 1.539 | 4.0 / -6.7 | 9587 / 9587 → 9587 / 9587 |
| trigger-audit / Normal / ordinary | 1.420 / 1.382 | 1.376 / 1.384 | -2.1 / 0.2 | 4423 / 4423 → 4423 / 4423 |
| fk-cascade / Normal / ordinary | 1.186 / 1.202 | 1.224 / 1.189 | 2.5 / 3.3 | 21417 / 21417 → 21417 / 21417 |
| fk-empty / Normal / ordinary | 1.051 / 1.061 | 1.055 / 1.032 | -0.4 / -2.1 | 6092 / 6092 → 6092 / 6092 |
| fk-composite-parent / Normal / ordinary | 1.689 / 1.734 | 1.728 / 1.716 | 10.1 / 0.1 | 4938 / 4938 → 4938 / 4938 |
| plain / Normal / prepared | 1.450 / 1.390 | 1.407 / 1.390 | -3.8 / -2.0 | 61 / 61 → 61 / 61 |
| indexed-unchanged / Normal / prepared | 1.429 / 1.460 | 1.446 / 1.470 | 3.4 / 3.6 | 61 / 61 → 61 / 61 |
| indexed-changing / Normal / prepared | 1.359 / 1.280 | 1.242 / 1.250 | -13.5 / -1.3 | 63 / 63 → 63 / 63 |
| plain-delete / Normal / prepared | 1.363 / 1.403 | 1.311 / 1.359 | -1.0 / -5.3 | 4706 / 4706 → 4706 / 4706 |
| indexed-delete / Normal / prepared | 1.261 / 1.268 | 1.245 / 1.286 | 0.2 / 1.6 | 5007 / 5007 → 5007 / 5007 |
| generated-expression-partial / Normal / prepared | 1.328 / 1.306 | 1.306 / 1.383 | -2.0 / 4.4 | 663 / 663 → 663 / 663 |
| partial-membership / Normal / prepared | 1.311 / 1.284 | 1.334 / 1.292 | 0.8 / 0.7 | 683 / 683 → 683 / 683 |
| trigger-audit / Normal / prepared | 1.283 / 1.350 | 1.315 / 1.367 | 1.2 / -1.4 | 887 / 887 → 887 / 887 |
| fk-cascade / Normal / prepared | 1.325 / 1.418 | 1.386 / 1.333 | 2.7 / -8.0 | 17161 / 17161 → 17161 / 17161 |
| fk-empty / Normal / prepared | 1.171 / 1.241 | 1.221 / 1.249 | 1.2 / 1.4 | 2020 / 2020 → 2020 / 2020 |
| fk-composite-parent / Normal / prepared | 1.450 / 1.429 | 1.447 / 1.466 | 0.8 / 3.4 | 306 / 306 → 306 / 306 |
| plain / Full / ordinary | 1.220 / 1.223 | 1.224 / 1.254 | -1.9 / 0.0 | 5029 / 5029 → 5029 / 5029 |
| indexed-unchanged / Full / ordinary | 1.248 / 1.240 | 1.264 / 1.230 | 2.4 / -2.0 | 5157 / 5157 → 5157 / 5157 |
| indexed-changing / Full / ordinary | 1.229 / 1.234 | 1.236 / 1.221 | 0.3 / 2.1 | 5607 / 5607 → 5607 / 5607 |
| plain-delete / Full / ordinary | 1.238 / 1.191 | 1.155 / 1.168 | -2.3 / 1.5 | 10464 / 10464 → 10464 / 10464 |
| indexed-delete / Full / ordinary | 1.136 / 1.214 | 1.199 / 1.192 | 4.0 / -1.9 | 11068 / 10981 → 11068 / 11068 |
| generated-expression-partial / Full / ordinary | 1.254 / 1.250 | 1.270 / 1.236 | 0.6 / 1.5 | 9791 / 9791 → 9791 / 9791 |
| partial-membership / Full / ordinary | 1.236 / 1.278 | 1.239 / 1.241 | 0.5 / 0.6 | 9587 / 9587 → 9587 / 9587 |
| trigger-audit / Full / ordinary | 1.253 / 1.206 | 1.219 / 1.215 | -1.1 / 0.1 | 4423 / 4423 → 4423 / 4423 |
| fk-cascade / Full / ordinary | 1.290 / 1.312 | 1.324 / 1.337 | 1.3 / 3.2 | 21417 / 21417 → 21417 / 21417 |
| fk-empty / Full / ordinary | 1.149 / 1.100 | 1.165 / 1.106 | 1.1 / -0.1 | 6092 / 6092 → 6092 / 6092 |
| fk-composite-parent / Full / ordinary | 1.263 / 1.252 | 1.264 / 1.266 | 1.5 / -0.5 | 4938 / 4938 → 4938 / 4938 |
| plain / Full / prepared | 1.209 / 1.191 | 1.198 / 1.206 | -8.8 / 1.6 | 61 / 61 → 61 / 61 |
| indexed-unchanged / Full / prepared | 1.258 / 1.180 | 1.223 / 1.189 | -2.6 / 0.1 | 61 / 61 → 61 / 61 |
| indexed-changing / Full / prepared | 1.194 / 1.174 | 1.179 / 1.181 | -1.2 / 3.1 | 63 / 63 → 63 / 63 |
| plain-delete / Full / prepared | 1.198 / 1.124 | 1.141 / 1.150 | -5.7 / 0.6 | 4706 / 4706 → 4706 / 4706 |
| indexed-delete / Full / prepared | 1.097 / 1.150 | 1.152 / 1.134 | 1.8 / -1.6 | 5007 / 5007 → 5007 / 5007 |
| generated-expression-partial / Full / prepared | 1.199 / 1.214 | 1.174 / 1.193 | -2.1 / -1.0 | 663 / 663 → 663 / 663 |
| partial-membership / Full / prepared | 1.183 / 1.177 | 1.197 / 1.170 | -0.8 / -1.5 | 683 / 683 → 683 / 683 |
| trigger-audit / Full / prepared | 1.192 / 1.209 | 1.196 / 1.219 | 0.2 / -1.0 | 887 / 887 → 887 / 887 |
| fk-cascade / Full / prepared | 1.333 / 1.308 | 1.336 / 1.320 | -3.5 / 0.9 | 17161 / 17161 → 17161 / 17161 |
| fk-empty / Full / prepared | 1.172 / 1.178 | 1.191 / 1.175 | -0.9 / -1.3 | 2020 / 2020 → 2020 / 2020 |
| fk-composite-parent / Full / prepared | 1.165 / 1.198 | 1.174 / 1.230 | 6.0 / 1.9 | 306 / 306 → 306 / 306 |

## FTS4 step and completion contracts

Complete16 includes repeated bounded requests, the no-progress probe and final optimize. The step trace and final geometry are retained for every sample. Encoded input estimates bound selection to at most sixteen siblings; an oversized term/segment can exceed a requested page budget.

| Scenario | Before × | Current × | Managed change % | Before → current B/op | Current native / managed command count | Native / managed final segment bytes |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| fts4_request1 / NORMAL | 1.655 / 1.562 | 1.142 / 1.107 | -34.0 / -25.9 | 2193096 / 2193096 → 960984 / 960984 | 1 / 1 / 1 / 1 | 138,555 / 140,112 / 138,555 / 140,112 |
| fts4_request16 / NORMAL | 3.678 / 3.557 | 1.158 / 1.135 | -68.6 / -69.0 | 7950784 / 7950784 → 3415464 / 3415464 | 1 / 1 / 1 / 1 | 128,205 / 138,361 / 128,205 / 138,361 |
| fts4_complete16 / NORMAL | 12.294 / 11.959 | 3.138 / 2.988 | -75.4 / -76.0 | 33685968 / 33685968 → 13061120 / 13061120 | 4 / 7 / 4 / 7 | 122,991 / 124,790 / 122,991 / 124,790 |
| fts4_optimize / NORMAL | 10.916 / 9.877 | 2.941 / 2.856 | -74.8 / -72.1 | 15077824 / 15077824 → 9528120 / 9528120 | 1 / 1 / 1 / 1 | 118,824 / 118,938 / 118,824 / 118,938 |

## Dispersion and FTS collection history

The following are min–max ranges of the seven current samples in each process, not confidence intervals. Each pair keeps its own range. GC pause is the median timed pause in each process when the harness records it; “—” means not collected. New WAL and FTS4 fixtures record allocation but do not infer GC pauses from elapsed time. The original full matrix retains its separate native/managed transaction-tail diagnostics.

| Cohort / scenario | Native sample range ms, pairs 1 / 2 | Managed sample range ms, pairs 1 / 2 | Median timed GC pause ms, pairs 1 / 2 |
| --- | ---: | ---: | ---: |
| front / short-control / 10000 / 0 / 16777216 | 0.0001–0.0001 / 0.0001–0.0001 | 0.0001–0.0001 / 0.0001–0.0001 | — / — |
| front / point-control / 10000 / 0 / 16777216 | 0.0001–0.0001 / 0.0001–0.0001 | 0.0002–0.0003 / 0.0002–0.0003 | — / — |
| front / between-control / 10000 / 0 / 16777216 | 0.0003–0.0003 / 0.0003–0.0003 | 0.0010–0.0011 / 0.0010–0.0011 | — / — |
| front / ordered-distinct / 10000 / 0 / 16777216 | 0.0005–0.0005 / 0.0005–0.0005 | 0.0013–0.0014 / 0.0013–0.0013 | — / — |
| front / union-pushdown / 10000 / 0 / 16777216 | 0.0003–0.0003 / 0.0003–0.0003 | 0.0017–0.0018 / 0.0018–0.0018 | — / — |
| front / json-changing / 10000 / 0 / 16777216 | 3.1929–3.2791 / 3.2611–3.3158 | 5.7562–5.8811 / 5.7498–5.8888 | — / — |
| front / json-constant / 10000 / 0 / 16777216 | 0.5043–0.5342 / 0.5286–0.5529 | 0.7129–0.8246 / 0.7259–0.7422 | — / — |
| front / json-each-changing / 10000 / 0 / 16777216 | 3.9723–4.0973 / 3.9479–4.0276 | 8.3297–8.4282 / 8.2519–9.5117 | — / — |
| front / json-tree-changing / 10000 / 0 / 16777216 | 4.6648–5.2633 / 4.6125–4.7258 | 9.3347–10.9335 / 9.2677–9.4002 | — / — |
| front / json-each-constant / 10000 / 0 / 16777216 | 1.8077–1.9010 / 1.8319–1.9077 | 4.7333–5.1463 / 4.5554–4.7760 | — / — |
| front / json-multiple-consumers / 10000 / 0 / 16777216 | 5.5719–5.7793 / 5.5466–5.7251 | 14.5210–14.7945 / 14.3107–14.5292 | — / — |
| writes / plain / Normal / ordinary | 0.0067–0.0072 / 0.0065–0.0068 | 0.0108–0.0117 / 0.0109–0.0113 | — / — |
| writes / indexed-unchanged / Normal / ordinary | 0.0067–0.0072 / 0.0067–0.0075 | 0.0109–0.0124 / 0.0109–0.0121 | — / — |
| writes / indexed-changing / Normal / ordinary | 0.0104–0.0117 / 0.0105–0.0114 | 0.0146–0.0156 / 0.0147–0.0163 | — / — |
| writes / plain-delete / Normal / ordinary | 0.0092–0.0100 / 0.0093–0.0099 | 0.0142–0.0186 / 0.0141–0.0183 | — / — |
| writes / indexed-delete / Normal / ordinary | 0.0129–0.0136 / 0.0132–0.0145 | 0.0184–0.0954 / 0.0185–0.0947 | — / — |
| writes / generated-expression-partial / Normal / ordinary | 0.0110–0.0120 / 0.0110–0.0122 | 0.0165–0.0179 / 0.0166–0.0193 | — / — |
| writes / partial-membership / Normal / ordinary | 0.0110–0.0117 / 0.0108–0.0112 | 0.0163–0.0191 / 0.0162–0.0190 | — / — |
| writes / trigger-audit / Normal / ordinary | 0.0106–0.0124 / 0.0106–0.0124 | 0.0148–0.0165 / 0.0148–0.0165 | — / — |
| writes / fk-cascade / Normal / ordinary | 0.0241–0.0252 / 0.0247–0.1566 | 0.0296–0.0331 / 0.0302–0.0387 | — / — |
| writes / fk-empty / Normal / ordinary | 0.0152–0.0211 / 0.0154–0.0161 | 0.0158–0.0199 / 0.0159–0.0196 | — / — |
| writes / fk-composite-parent / Normal / ordinary | 0.0067–0.0277 / 0.0066–0.0071 | 0.0114–0.0876 / 0.0113–0.0162 | — / — |
| writes / plain / Normal / prepared | 0.0057–0.0060 / 0.0057–0.0065 | 0.0080–0.0083 / 0.0080–0.0087 | — / — |
| writes / indexed-unchanged / Normal / prepared | 0.0058–0.0062 / 0.0057–0.0064 | 0.0081–0.0086 / 0.0081–0.0096 | — / — |
| writes / indexed-changing / Normal / prepared | 0.0092–0.0101 / 0.0093–0.0100 | 0.0116–0.0122 / 0.0116–0.0124 | — / — |
| writes / plain-delete / Normal / prepared | 0.0074–0.0089 / 0.0076–0.0085 | 0.0101–0.0126 / 0.0102–0.0125 | — / — |
| writes / indexed-delete / Normal / prepared | 0.0113–0.0119 / 0.0110–0.0116 | 0.0141–0.0157 / 0.0142–0.0150 | — / — |
| writes / generated-expression-partial / Normal / prepared | 0.0093–0.0100 / 0.0093–0.0101 | 0.0122–0.0134 / 0.0123–0.0135 | — / — |
| writes / partial-membership / Normal / prepared | 0.0093–0.0098 / 0.0093–0.0102 | 0.0121–0.0130 / 0.0122–0.0134 | — / — |
| writes / trigger-audit / Normal / prepared | 0.0093–0.0102 / 0.0092–0.0103 | 0.0125–0.0132 / 0.0124–0.0135 | — / — |
| writes / fk-cascade / Normal / prepared | 0.0200–0.0210 / 0.0199–0.0212 | 0.0269–0.0376 / 0.0264–0.0390 | — / — |
| writes / fk-empty / Normal / prepared | 0.0107–0.0122 / 0.0107–0.0116 | 0.0130–0.0140 / 0.0133–0.0145 | — / — |
| writes / fk-composite-parent / Normal / prepared | 0.0057–0.0062 / 0.0059–0.0066 | 0.0083–0.0087 / 0.0083–0.0096 | — / — |
| writes / plain / Full / ordinary | 0.0312–0.0344 / 0.0317–0.0332 | 0.0381–0.0411 / 0.0401–0.0406 | — / — |
| writes / indexed-unchanged / Full / ordinary | 0.0313–0.1336 / 0.0320–0.0331 | 0.0386–0.0840 / 0.0391–0.0432 | — / — |
| writes / indexed-changing / Full / ordinary | 0.0348–0.0371 / 0.0360–0.0387 | 0.0429–0.0464 / 0.0452–0.0475 | — / — |
| writes / plain-delete / Full / ordinary | 0.0370–0.0410 / 0.0385–0.0490 | 0.0431–0.0466 / 0.0450–0.0477 | — / — |
| writes / indexed-delete / Full / ordinary | 0.0403–0.0435 / 0.0422–0.0447 | 0.0477–0.0621 / 0.0509–0.0550 | — / — |
| writes / generated-expression-partial / Full / ordinary | 0.0362–0.0377 / 0.0379–0.0396 | 0.0466–0.0499 / 0.0472–0.0497 | — / — |
| writes / partial-membership / Full / ordinary | 0.0366–0.0387 / 0.0380–0.0395 | 0.0448–0.0495 / 0.0475–0.0513 | — / — |
| writes / trigger-audit / Full / ordinary | 0.0356–0.0381 / 0.0368–0.0399 | 0.0442–0.0473 / 0.0454–0.0483 | — / — |
| writes / fk-cascade / Full / ordinary | 0.0515–0.0550 / 0.0533–0.0907 | 0.0644–0.0727 / 0.0680–0.2265 | — / — |
| writes / fk-empty / Full / ordinary | 0.0404–0.1708 / 0.0422–0.0437 | 0.0450–0.0783 / 0.0465–0.0590 | — / — |
| writes / fk-composite-parent / Full / ordinary | 0.0315–0.0335 / 0.0323–0.0333 | 0.0387–0.0415 / 0.0410–0.0429 | — / — |
| writes / plain / Full / prepared | 0.0295–0.0324 / 0.0306–0.0333 | 0.0356–0.0374 / 0.0377–0.0405 | — / — |
| writes / indexed-unchanged / Full / prepared | 0.0298–0.0313 / 0.0311–0.0331 | 0.0364–0.0394 / 0.0377–0.0394 | — / — |
| writes / indexed-changing / Full / prepared | 0.0345–0.0361 / 0.0356–4.4998 | 0.0401–0.0435 / 0.0423–0.0453 | — / — |
| writes / plain-delete / Full / prepared | 0.0331–0.0359 / 0.0355–0.0390 | 0.0388–0.0484 / 0.0394–0.0491 | — / — |
| writes / indexed-delete / Full / prepared | 0.0378–0.0403 / 0.0401–0.0419 | 0.0433–0.0462 / 0.0455–0.0474 | — / — |
| writes / generated-expression-partial / Full / prepared | 0.0339–0.0384 / 0.0356–0.0372 | 0.0409–0.0493 / 0.0426–0.0444 | — / — |
| writes / partial-membership / Full / prepared | 0.0345–0.0357 / 0.0355–0.0744 | 0.0406–0.0436 / 0.0428–1.5555 | — / — |
| writes / trigger-audit / Full / prepared | 0.0345–0.2967 / 0.0337–0.0387 | 0.0415–9.5746 / 0.0400–0.0477 | — / — |
| writes / fk-cascade / Full / prepared | 0.0452–0.0528 / 0.0491–0.0515 | 0.0625–0.0751 / 0.0629–0.0773 | — / — |
| writes / fk-empty / Full / prepared | 0.0348–0.0381 / 0.0375–0.0395 | 0.0429–0.0468 / 0.0442–0.0481 | — / — |
| writes / fk-composite-parent / Full / prepared | 0.0318–12.8472 / 0.0304–0.0324 | 0.0366–0.0418 / 0.0372–0.0395 | — / — |
| fts4 / fts4 / fts4_request1 / NORMAL | 0.6854–0.9906 / 0.7055–0.8694 | 0.7601–0.9299 / 0.7442–1.0561 | — / — |
| fts4 / fts4 / fts4_request16 / NORMAL | 1.1352–1.2087 / 1.1615–1.2859 | 1.2959–2.1910 / 1.2777–2.1609 | — / — |
| fts4 / fts4 / fts4_complete16 / NORMAL | 1.4106–3.5608 / 1.4048–1.6084 | 4.1877–4.8722 / 4.0093–4.7394 | — / — |
| fts4 / fts4 / fts4_optimize / NORMAL | 1.2637–1.3576 / 1.2860–1.3830 | 3.6936–4.5105 / 3.6420–4.3653 | — / — |
| retained / extensions / phrase_cold_limit | 0.2890–0.3380 / 0.1450–0.1970 | 0.2854–0.3960 / 0.1753–0.2422 | 0.0000 / 0.0000 |
| retained / extensions / phrase_cold_complete | 2.0740–2.1650 / 1.7350–1.8010 | 3.6451–3.8058 / 3.4395–3.6187 | 0.0000 / 0.0000 |
| retained / extensions / phrase_warm_history | 0.5040–0.5230 / 0.4560–0.5100 | 0.4769–0.5824 / 0.4079–0.4575 | 0.0000 / 0.0000 |
| default-retained / extensions / phrase_cold_limit | 0.1570–0.1940 / 0.1790–0.2110 | 0.2849–0.3468 / 0.2672–0.3659 | 0.0000 / 0.0000 |
| default-retained / extensions / phrase_cold_complete | 1.7120–1.7810 / 1.7700–1.9610 | 14.9053–17.7285 / 14.5518–17.5814 | 0.0000 / 0.0000 |
| default-retained / extensions / phrase_warm_history | 0.8280–0.9300 / 0.4360–0.4880 | 1.3224–1.6110 / 1.0594–1.1983 | 0.0000 / 0.0000 |

## Retained movements requiring disposition

Every >5% increase in both pairs is retained below, including preparation. A >10% flag means investigation is required; a targeted follow-up does not replace these original cohort rows. See the completion report for source attribution, follow-ups and unresolved limits.

| Cohort | Scenario | Current × | Managed time change % | Native-ratio change % | Prepare change % | >10% flag |
| --- | --- | ---: | ---: | ---: | ---: | --- |
| layers-default | numeric-small / 1000 / 256 / 16777216 | 12.878 / 12.435 | 3.5 / 1.5 | 6.5 / 2.5 | 31.1 / 10.2 | yes |
| layers-default | numeric-sparse / 10000 / 256 / 16777216 | 3.297 / 3.332 | 4.0 / 12.8 | 7.4 / 12.4 | -3.8 / 2.0 | 5–10% |
| layers-default | sort-expression / 10000 / 256 / 16777216 | 2.645 / 2.605 | 7.1 / 8.1 | 7.0 / 5.5 | -2.2 / 0.4 | 5–10% |
| layers-default | rtree-selective / 10000 / 256 / 16777216 | 2.584 / 2.622 | -1.2 / 63.0 | 2.7 / 62.7 | 12.0 / 13.7 | yes |
| layers-default | rtree-limit / 10000 / 256 / 16777216 | 1.628 / 1.365 | 35.6 / 6.7 | 32.5 / 8.7 | 5.9 / -1.0 | 5–10% |
| reads | membership / 1000 / 0 / 16777216 | 2.949 / 2.890 | 4.4 / 1.4 | 1.5 / -0.7 | 9.9 / 10.4 | 5–10% |
| reads | block-offset / 1000 / 0 / 16777216 | 1.938 / 1.937 | -0.5 / 0.6 | 7.3 / 9.3 | -2.4 / -1.5 | 5–10% |
| reads | residual-max / 10000 / 0 / 16777216 | 2.239 / 2.529 | 5.3 / 33.3 | 6.0 / 21.4 | 0.2 / -0.1 | 5–10% |
| reads | recursive-control / 10000 / 0 / 16777216 | 2.322 / 2.286 | 3.5 / 4.8 | 7.4 / 6.7 | 1.4 / 1.2 | 5–10% |
| default | topk-control / 10000 / 0 / 16777216 | 2.149 / 2.086 | 3.0 / 1.0 | 5.6 / 7.0 | -0.2 / 5.8 | 5–10% |
| default | check-affected / 10000 / 0 / 16777216 | 9.343 / 9.537 | 2.8 / 13.1 | 5.8 / 6.1 | 0.0 / 2.6 | 5–10% |
| wal | affected / Normal / ordinary | 1.585 / 1.330 | 17.1 / 17.5 | 10.3 / -4.9 | — / — | yes |
| qualification | m1-codecs-representative / mixed_1_9_byte_encode | 0.646 / 0.693 | -4.3 / 2.5 | 8.1 / 5.5 | — / — | 5–10% |
| qualification | m1-codecs-records / record_wide_alternating_nulls_encode_owned | 1.276 / 1.107 | 24.8 / 6.4 | 39.7 / 5.5 | — / — | 5–10% |
| qualification | m1-codecs-records / record_wide_mixed_numeric_encode_owned | 1.045 / 1.024 | 7.5 / 6.0 | 6.8 / -2.3 | — / — | 5–10% |
| qualification | m1-codecs-values / decimal_affinity_utf8 | 1.049 / 1.054 | 8.2 / 6.1 | 7.9 / 9.7 | — / — | 5–10% |
| qualification | m1-codecs-values / decimal_affinity_utf16le | 1.167 / 1.145 | 10.6 / 12.5 | 18.0 / 10.8 | — / — | yes |
| qualification | m3-pager / growing_wal_3000_commits / FULL / native-default | 1.051 / 1.085 | -5.5 / -7.7 | 161.7 / 194.6 | — / — | yes |
| qualification | m4-btree / insert_3000_single_transaction / FULL | 0.996 / 0.930 | 10.3 / 0.7 | 11.0 / 8.1 | — / — | 5–10% |
| qualification | m5-prepare / wide_projection_16 / autocommit / preencoded_utf8 | 1.284 / 1.323 | 6.0 / 5.5 | 2.4 / 6.6 | — / — | 5–10% |
| qualification | api / bind_and_columns | 0.980 / 0.992 | -3.6 / 0.9 | 9.5 / 5.4 | — / — | 5–10% |
| qualification | fts-lookup / rare-cold | 3.029 / 3.053 | 15.0 / 28.0 | -1.4 / 14.6 | — / — | yes |
| qualification | fts-lookup / prefix-cold | 3.504 / 3.164 | 5.1 / 5.3 | 5.1 / -3.1 | — / — | 5–10% |
| qualification | fts-lookup / rank-cold | 1.942 / 2.224 | 4.1 / 20.6 | 9.0 / 15.2 | — / — | 5–10% |
| qualification | fts-merge / step-16 / WAL/NORMAL | 1.214 / 1.565 | 7.6 / 7.2 | -15.8 / -1.0 | — / — | 5–10% |
| qualification | fts-merge / step-none / WAL/NORMAL | 1.927 / 1.678 | -28.9 / -6.6 | 35.2 / 33.3 | — / — | yes |
| qualification | fts-merge / resume-native / WAL/NORMAL | 1.809 / 1.528 | 14.2 / 14.0 | 14.5 / 68.1 | — / — | yes |
| qualification | fts-merge / default-inserts-full / WAL/FULL | 3.493 / 3.540 | 2.7 / 3.7 | 5.6 / 7.4 | — / — | 5–10% |
| qualification | parity-maintenance / vacuum_into_4096 | 2.396 / 2.312 | -0.5 / -1.1 | 17.6 / 14.1 | — / — | yes |
| qualification | parity-maintenance / generated_transfer_overflow | 1.182 / 1.268 | -2.7 / 3.6 | 8.6 / 15.2 | — / — | 5–10% |
| retained | query / compound_budget1024 | 115.268 / 115.151 | 6.6 / 5.5 | 6.6 / 5.5 | — / — | 5–10% |
| retained | maintenance / backup_same / FULL / fullfsync | 1.255 / 1.212 | 18.8 / 14.5 | 17.0 / 7.7 | — / — | yes |
| retained | maintenance / rebuild_same / NORMAL | 2.324 / 2.218 | 1.0 / -7.1 | 26.4 / 8.3 | — / — | 5–10% |
| retained | extensions / near_cold_limit | 1.278 / 1.114 | 21.5 / 132.3 | 156.8 / 0.2 | — / — | yes |
| retained | extensions / and_cold_limit | 1.218 / 1.137 | -14.3 / 24.1 | 13.3 / 5.9 | — / — | 5–10% |
| retained | extensions / skewed5_range | 1.699 / 1.639 | 16.0 / 21.6 | -10.1 / -12.0 | — / — | yes |
| retained | coverage / blob_write_64k_FULL | 1.953 / 1.604 | 28.0 / 12.6 | 33.7 / 14.1 | — / — | yes |
| default-retained | extensions / phrase_cold_limit | 1.669 / 1.615 | -57.8 / -42.0 | 43.8 / 23.3 | — / — | yes |
| default-retained | extensions / near_cold_limit | 1.233 / 1.217 | 8.9 / 72.5 | 11.8 / -4.1 | — / — | 5–10% |
| default-retained | extensions / written_native_reverse | 1.197 / 1.194 | 36.1 / 133.8 | -1.1 / -5.7 | — / — | yes |
| default-retained | extensions / written_managed_reverse | 1.067 / 1.029 | 7.5 / 53.6 | 8.4 / 0.7 | — / — | 5–10% |
| default-retained | extensions / skewed5_changing | 1.546 / 1.552 | 12.7 / 5.7 | -9.3 / -2.1 | — / — | 5–10% |
| default-retained | coverage / blob_write_64k_FULL | 1.894 / 1.658 | 17.6 / -2.0 | 22.6 / 10.0 | — / — | 5–10% |
| front-default | short-control / 10000 / 0 / 16777216 | 1.760 / 1.760 | 0.0 / 0.0 | 6.6 / 6.7 | -0.7 / -6.1 | 5–10% |
