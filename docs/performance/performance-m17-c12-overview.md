# M17.0–M17.2 measured overview

Slowdown is managed median / pinned native SQLite median. Paired values retain the reversed run order; positive managed change means slower. Counts are cumulative and require both unrounded ratios strictly below each threshold. Cohorts overlap in workload coverage and must not be summed into one denominator.

[Implementation and remaining gates](performance-m17-preparation.md)

| Cohort | Cases | Before <1 / <1.2 / <1.6 / <2 / <5× | Current <1 / <1.2 / <1.6 / <2 / <5× | Repeated >10% time / ratio / prepare flags |
| --- | ---: | ---: | ---: | ---: |
| layers (`docs/performance/performance-m17-c12-layers.md`) | 70 | 7 / 11 / 27 / 39 / 70 | 7 / 11 / 27 / 40 / 70 | 0 / 0 / 0 |
| layers-default (`docs/performance/performance-m17-c12-layers-default.md`) | 70 | 7 / 12 / 26 / 39 / 68 | 5 / 12 / 24 / 36 / 67 | 1 / 1 / 2 |
| spill (`docs/performance/performance-m17-c12-spill.md`) | 15 | 1 / 3 / 3 / 5 / 12 | 1 / 3 / 3 / 5 / 12 | 0 / 0 / 0 |
| tiny (`docs/performance/performance-m17-c12-tiny.md`) | 21 | 1 / 1 / 2 / 7 / 8 | 0 / 1 / 2 / 6 / 8 | 0 / 0 / 0 |
| overflow (`docs/performance/performance-m17-c12-overflow.md`) | 6 | 0 / 1 / 2 / 2 / 3 | 0 / 1 / 2 / 2 / 2 | 0 / 0 / 0 |
| rtree-scale (`docs/performance/performance-m17-c12-rtree-scale.md`) | 6 | 0 / 1 / 2 / 4 / 6 | 0 / 1 / 2 / 3 / 6 | 0 / 0 / 0 |
| rtree-zero (`docs/performance/performance-m17-c12-rtree-zero.md`) | 6 | 0 / 1 / 2 / 4 / 5 | 0 / 1 / 3 / 4 / 5 | 0 / 0 / 0 |
| rtree-tiny (`docs/performance/performance-m17-c12-rtree-tiny.md`) | 6 | 0 / 1 / 2 / 4 / 5 | 0 / 1 / 2 / 4 / 5 | 0 / 0 / 0 |
| reads (`docs/performance/performance-m17-c12-reads.md`) | 74 | 10 / 14 / 18 / 23 / 66 | 10 / 14 / 17 / 22 / 65 | 0 / 0 / 0 |
| default (`docs/performance/performance-m17-c12-default.md`) | 74 | 14 / 14 / 14 / 18 / 33 | 13 / 14 / 14 / 17 / 33 | 1 / 3 / 0 |
| wal (`docs/performance/performance-m17-c12-wal.md`) | 12 | 0 / 2 / 11 / 12 / 12 | 0 / 1 / 11 / 12 / 12 | 0 / 0 / 0 |
| qualification (`docs/performance/performance-m17-c12-qualification-scenarios.md`) | 448 | 77 / 159 / 233 / 283 / 437 | 72 / 170 / 239 / 307 / 439 | 3 / 7 / 0 |
| retained (`docs/performance/performance-m17-c12-retained.md`) | 120 | 15 / 23 / 49 / 65 / 105 | 16 / 28 / 48 / 63 / 107 | 1 / 2 / 0 |
| default-retained (`docs/performance/performance-m17-c12-default-retained.md`) | 68 | 11 / 15 / 25 / 37 / 57 | 7 / 15 / 28 / 39 / 57 | 1 / 2 / 0 |
| startup8 (`docs/performance/performance-m17-c12-startup8.md`) | 8 | 0 / 0 / 0 / 1 / 6 | 0 / 0 / 0 / 1 / 6 | 0 / 1 / 0 |
| UTF-8 (`docs/performance/performance-m17-c12-UTF-8.md`) | 6 | 0 / 1 / 3 / 3 / 6 | 0 / 1 / 3 / 3 / 6 | 0 / 0 / 0 |
| UTF-16le (`docs/performance/performance-m17-c12-UTF-16le.md`) | 6 | 0 / 1 / 2 / 2 / 5 | 0 / 1 / 2 / 2 / 5 | 0 / 0 / 0 |
| UTF-16be (`docs/performance/performance-m17-c12-UTF-16be.md`) | 6 | 0 / 1 / 2 / 2 / 5 | 0 / 1 / 2 / 2 / 5 | 0 / 0 / 0 |
| front (`docs/performance/performance-m17-c12-front.md`) | 22 | 0 / 0 / 4 / 8 / 19 | 0 / 0 / 4 / 8 / 19 | 0 / 0 / 0 |
| front-default (`docs/performance/performance-m17-c12-front-default.md`) | 22 | 0 / 0 / 5 / 9 / 16 | 0 / 0 / 5 / 10 / 16 | 1 / 0 / 0 |
| writes (`docs/performance/performance-m17-c12-writes.md`) | 44 | 0 / 12 / 41 / 44 / 44 | 1 / 9 / 41 / 44 / 44 | 0 / 0 / 0 |
| fts4 (`docs/performance/performance-m17-c12-fts4.md`) | 4 | 0 / 0 / 0 / 1 / 2 | 0 / 0 / 1 / 1 / 2 | 0 / 0 / 0 |

## Original 448 families

| Family | Cases | Current <1 / <1.2 / <1.6 / <2 / <5× | Below / crossing / above 1.2× | Native slowdown range × |
| --- | ---: | ---: | ---: | ---: |
| m1-codecs | 1 | 1 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 0.502–0.504 |
| m1-codecs-representative | 12 | 6 / 6 / 10 / 11 / 12 | 6 / 0 / 6 | 0.469–2.746 |
| m1-codecs-records | 16 | 11 / 16 / 16 / 16 / 16 | 16 / 0 / 0 | 0.478–1.199 |
| m1-codecs-values | 27 | 13 / 25 / 27 / 27 / 27 | 25 / 0 / 2 | 0.440–1.395 |
| m1-codecs-comparisons | 1 | 0 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 1.029–1.111 |
| m1-codecs-checksums | 12 | 3 / 10 / 12 / 12 / 12 | 10 / 0 / 2 | 0.734–1.351 |
| m2-vfs | 10 | 0 / 6 / 6 / 8 / 9 | 6 / 0 / 4 | 1.007–59.720 |
| m3-pager-basic | 5 | 0 / 1 / 3 / 5 / 5 | 1 / 0 / 4 | 1.135–1.825 |
| m3-savepoints | 1 | 1 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 0.229–0.230 |
| m3-pager | 13 | 3 / 10 / 10 / 13 / 13 | 10 / 0 / 3 | 0.535–1.897 |
| m4-btree | 6 | 2 / 4 / 5 / 6 / 6 | 4 / 0 / 2 | 0.548–1.711 |
| m4-indexes | 1 | 0 / 0 / 1 / 1 / 1 | 0 / 0 / 1 | 1.427–1.474 |
| m4-indexes-owned | 1 | 0 / 1 / 1 / 1 / 1 | 1 / 0 / 0 | 1.116–1.120 |
| m5-prepare | 44 | 4 / 18 / 34 / 36 / 44 | 18 / 3 / 23 | 0.554–3.480 |
| m6-execution | 7 | 2 / 7 / 7 / 7 / 7 | 7 / 0 / 0 | 0.357–1.121 |
| m7-dml | 10 | 2 / 9 / 10 / 10 / 10 | 9 / 1 / 0 | 0.911–1.211 |
| m7-dml-long | 7 | 0 / 6 / 7 / 7 / 7 | 6 / 0 / 1 | 1.011–1.215 |
| m7-maintenance | 5 | 2 / 5 / 5 / 5 / 5 | 5 / 0 / 0 | 0.082–1.161 |
| sql | 6 | 0 / 5 / 6 / 6 / 6 | 5 / 0 / 1 | 0.644–1.452 |
| queries | 38 | 2 / 5 / 10 / 19 / 38 | 5 / 0 / 33 | 0.524–4.231 |
| builtins | 60 | 0 / 3 / 13 / 36 / 58 | 3 / 0 / 57 | 1.016–5.153 |
| api | 14 | 2 / 4 / 6 / 11 / 14 | 4 / 0 / 10 | 0.307–3.138 |
| extensions | 39 | 1 / 4 / 13 / 16 / 36 | 4 / 0 / 35 | 0.823–8.937 |
| fts-maintenance | 12 | 0 / 0 / 0 / 2 / 11 | 0 / 0 / 12 | 1.374–7.416 |
| fts-lookup | 49 | 13 / 13 / 14 / 24 / 49 | 13 / 0 / 36 | 0.169–4.346 |
| fts-merge | 11 | 0 / 0 / 1 / 4 / 9 | 0 / 0 / 11 | 1.378–5.776 |
| parity-functions | 28 | 4 / 6 / 11 / 13 / 28 | 6 / 1 / 21 | 0.647–4.978 |
| parity-maintenance | 12 | 0 / 3 / 8 / 8 / 12 | 3 / 0 / 9 | 1.091–2.678 |

Ranges include labelled ownership and subsystem diagnostics; they are not workload-weighted overall speedups.

## New execution scenarios at 10k rows

| Scenario | Before × | Current × | Managed elapsed change % | Before → current B/op |
| --- | ---: | ---: | ---: | ---: |
| short-control | 1.499 / 1.502 | 1.499 / 1.502 | 0.0 / 0.0 | 0 / 0 → 0 / 0 |
| point-control | 1.764 / 1.818 | 1.694 / 1.745 | -4.0 / -4.0 | 0 / 0 → 0 / 0 |
| between-control | 4.367 / 4.319 | 4.394 / 4.485 | 7.2 / -2.6 | 3424 / 3424 → 3424 / 3424 |
| ordered-distinct | 2.695 / 2.815 | 2.752 / 2.749 | 3.9 / 3.9 | 3408 / 3408 → 3408 / 3408 |
| union-pushdown | 7.733 / 8.381 | 8.186 / 8.174 | 0.0 / 0.4 | 9136 / 9136 → 9136 / 9136 |
| json-changing | 1.910 / 1.951 | 1.859 / 1.876 | -3.2 / -4.3 | 3264016 / 3264016 → 3264016 / 3264016 |
| json-constant | 1.340 / 1.413 | 1.504 / 1.385 | 0.5 / -1.6 | 136 / 136 → 136 / 136 |
| json-each-changing | 2.268 / 2.326 | 2.276 / 2.307 | 0.7 / 1.8 | 8548384 / 8548384 → 8548384 / 8548384 |
| json-tree-changing | 2.091 / 2.067 | 2.110 / 2.138 | -0.1 / 0.6 | 11988384 / 11988384 → 11988384 / 11988384 |
| json-each-constant | 2.817 / 2.822 | 2.826 / 2.828 | -0.1 / 0.9 | 13843416 / 13843416 → 13843416 / 13843416 |
| json-multiple-consumers | 2.918 / 2.909 | 2.705 / 2.754 | -6.0 / -5.9 | 28947400 / 28947400 → 25907400 / 25907400 |

## Preparation and latency contracts

These 10k untiered observations separate fresh prepare/finalize, first returned row and complete consumption. Cold measurements are one observation per fresh process/history, not a statistically qualified startup median. The complete raw reports retain all seven timing and allocation samples, default-runtime counterparts and early-reset checks.

| Scenario | Current prepare slowdown × | Managed first row ms | Managed complete query ms | Cold before → current ms |
| --- | ---: | ---: | ---: | ---: |
| short-control | 1.139 / 1.137 | 0.0000 / 0.0000 | 0.0001 / 0.0001 | 0.0020 / 0.0022 → 0.0017 / 0.0021 |
| point-control | 1.580 / 1.604 | 0.0001 / 0.0001 | 0.0002 / 0.0002 | 0.0140 / 0.0132 → 0.0172 / 0.0124 |
| between-control | 1.740 / 1.645 | 0.0007 / 0.0007 | 0.0012 / 0.0011 | 0.0164 / 0.0157 → 0.0165 / 0.0150 |
| ordered-distinct | 1.747 / 1.842 | 0.0006 / 0.0006 | 0.0013 / 0.0013 | 0.0201 / 0.0192 → 0.0203 / 0.0200 |
| union-pushdown | 2.776 / 2.757 | 0.0014 / 0.0014 | 0.0023 / 0.0024 | 0.0116 / 0.0116 → 0.0121 / 0.0118 |
| json-changing | 1.919 / 1.849 | 0.0010 / 0.0011 | 6.1187 / 6.1050 | 6.1824 / 6.4627 → 6.2375 / 6.1924 |
| json-constant | 1.799 / 1.740 | 0.0006 / 0.0006 | 0.7352 / 0.7349 | 0.8532 / 0.8543 → 0.8497 / 0.8511 |
| json-each-changing | 4.799 / 4.787 | 0.0027 / 0.0028 | 9.1710 / 9.2628 | 9.3252 / 9.2799 → 9.2191 / 9.7522 |
| json-tree-changing | 4.780 / 4.666 | 0.0031 / 0.0026 | 9.9270 / 9.9233 | 9.9984 / 9.8980 → 10.1250 / 9.8380 |
| json-each-constant | 5.622 / 5.677 | 0.0018 / 0.0019 | 5.2719 / 5.2476 | 5.2011 / 5.2570 → 5.3758 / 5.4246 |
| json-multiple-consumers | 4.296 / 4.364 | 0.0034 / 0.0043 | 15.3574 / 15.4887 | 16.3195 / 16.4104 → 15.3388 / 15.5660 |

## New writes under both durability and API contracts

Every row includes 64 individual commits per sample, two warmups and seven alternating samples. Checkpoint TRUNCATE is outside timing. Deletes continue to remove actual rows throughout the run. Endpoints are checked against SQLite. These cases are separate from the 448; NORMAL and FULL are never pooled.

| Scenario / durability / API | Before × | Current × | Managed elapsed change % | Before → current B/commit |
| --- | ---: | ---: | ---: | ---: |
| plain / Normal / ordinary | 1.580 / 1.615 | 1.639 / 1.647 | 1.7 / -1.7 | 5013 / 5013 → 5029 / 5029 |
| indexed-unchanged / Normal / ordinary | 1.627 / 1.604 | 1.665 / 1.622 | 0.8 / -4.1 | 5141 / 5141 → 5157 / 5157 |
| indexed-changing / Normal / ordinary | 1.389 / 1.374 | 1.399 / 1.399 | -0.2 / 1.6 | 5591 / 5591 → 5607 / 5607 |
| plain-delete / Normal / ordinary | 1.534 / 1.578 | 1.483 / 1.472 | -5.0 / -5.7 | 11171 / 11171 → 10482 / 10482 |
| indexed-delete / Normal / ordinary | 1.497 / 1.462 | 1.360 / 1.385 | -10.1 / -8.4 | 11684 / 11684 → 11076 / 11076 |
| generated-expression-partial / Normal / ordinary | 1.530 / 1.517 | 1.472 / 1.490 | -0.9 / -5.1 | 9775 / 9775 → 9791 / 9791 |
| partial-membership / Normal / ordinary | 1.486 / 1.460 | 1.473 / 1.467 | -3.0 / -1.2 | 9571 / 9571 → 9587 / 9587 |
| trigger-audit / Normal / ordinary | 1.414 / 1.411 | 1.388 / 1.324 | 1.5 / 10.9 | 4407 / 4407 → 4423 / 4423 |
| fk-cascade / Normal / ordinary | 1.208 / 1.204 | 1.197 / 1.198 | -1.7 / -1.9 | 21321 / 21321 → 21417 / 21417 |
| fk-empty / Normal / ordinary | 1.060 / 1.027 | 0.982 / 1.074 | 1.4 / 2.3 | 6060 / 6060 → 6092 / 6092 |
| fk-composite-parent / Normal / ordinary | 1.632 / 1.647 | 1.690 / 1.679 | -0.7 / 2.4 | 4922 / 4922 → 4938 / 4938 |
| plain / Normal / prepared | 1.483 / 1.377 | 1.411 / 1.409 | -21.2 / 0.2 | 61 / 61 → 61 / 61 |
| indexed-unchanged / Normal / prepared | 1.378 / 1.401 | 1.407 / 1.387 | -9.9 / 0.9 | 61 / 61 → 61 / 61 |
| indexed-changing / Normal / prepared | 1.167 / 1.244 | 1.266 / 1.260 | 0.3 / -0.7 | 63 / 63 → 63 / 63 |
| plain-delete / Normal / prepared | 1.332 / 1.345 | 1.331 / 1.346 | -5.1 / -2.6 | 4730 / 4730 → 4730 / 4730 |
| indexed-delete / Normal / prepared | 1.256 / 1.221 | 1.271 / 1.248 | -0.5 / -15.0 | 5031 / 5031 → 5031 / 5031 |
| generated-expression-partial / Normal / prepared | 1.264 / 1.327 | 1.300 / 1.318 | -6.7 / -3.7 | 663 / 663 → 663 / 663 |
| partial-membership / Normal / prepared | 1.303 / 1.288 | 1.316 / 1.277 | -0.3 / -0.5 | 683 / 683 → 683 / 683 |
| trigger-audit / Normal / prepared | 1.326 / 1.381 | 1.341 / 1.440 | -1.5 / -7.1 | 887 / 887 → 887 / 887 |
| fk-cascade / Normal / prepared | 1.385 / 1.456 | 1.349 / 1.340 | -0.9 / -6.6 | 17081 / 17081 → 17161 / 17161 |
| fk-empty / Normal / prepared | 1.222 / 1.234 | 1.244 / 1.238 | 0.3 / 0.5 | 2004 / 2004 → 2020 / 2020 |
| fk-composite-parent / Normal / prepared | 1.403 / 1.415 | 1.409 / 1.434 | -2.5 / 1.1 | 306 / 306 → 306 / 306 |
| plain / Full / ordinary | 1.153 / 1.153 | 1.228 / 1.140 | -6.1 / 3.7 | 5013 / 5013 → 5029 / 5029 |
| indexed-unchanged / Full / ordinary | 1.170 / 1.159 | 1.220 / 1.196 | -9.0 / -2.2 | 5141 / 5141 → 5157 / 5157 |
| indexed-changing / Full / ordinary | 1.257 / 1.262 | 1.231 / 1.233 | -4.3 / -4.3 | 5591 / 5591 → 5607 / 5607 |
| plain-delete / Full / ordinary | 1.149 / 1.130 | 1.181 / 1.149 | -6.0 / -9.0 | 11116 / 11116 → 10472 / 10472 |
| indexed-delete / Full / ordinary | 0.723 / 1.238 | 1.211 / 1.193 | -7.8 / -5.9 | 11597 / 11597 → 10989 / 11076 |
| generated-expression-partial / Full / ordinary | 1.252 / 1.293 | 1.259 / 1.288 | -5.3 / -3.6 | 9775 / 9775 → 9791 / 9791 |
| partial-membership / Full / ordinary | 1.235 / 1.283 | 1.242 / 1.307 | -0.4 / -7.2 | 9571 / 9571 → 9587 / 9587 |
| trigger-audit / Full / ordinary | 1.183 / 1.175 | 1.254 / 1.216 | -5.2 / -11.4 | 4407 / 4407 → 4423 / 4423 |
| fk-cascade / Full / ordinary | 1.174 / 0.837 | 0.813 / 1.162 | -4.2 / -7.1 | 21321 / 21321 → 21417 / 21417 |
| fk-empty / Full / ordinary | 1.096 / 1.089 | 1.173 / 1.139 | 3.0 / 0.9 | 6060 / 6060 → 6092 / 6092 |
| fk-composite-parent / Full / ordinary | 1.243 / 1.277 | 1.271 / 1.277 | 2.6 / -2.3 | 4922 / 4922 → 4938 / 4938 |
| plain / Full / prepared | 1.176 / 1.183 | 1.226 / 1.236 | -2.7 / -1.8 | 61 / 61 → 61 / 61 |
| indexed-unchanged / Full / prepared | 1.220 / 1.265 | 1.244 / 1.232 | -0.5 / -8.8 | 61 / 61 → 61 / 61 |
| indexed-changing / Full / prepared | 1.186 / 1.166 | 1.174 / 1.185 | -2.3 / -0.2 | 63 / 63 → 63 / 63 |
| plain-delete / Full / prepared | 1.112 / 1.158 | 1.148 / 1.140 | -4.6 / 0.2 | 4730 / 4730 → 4730 / 4730 |
| indexed-delete / Full / prepared | 1.146 / 1.159 | 1.151 / 1.149 | -1.6 / -4.8 | 5031 / 5031 → 5108 / 5031 |
| generated-expression-partial / Full / prepared | 1.228 / 1.203 | 1.209 / 1.185 | -1.9 / 4.1 | 663 / 663 → 663 / 663 |
| partial-membership / Full / prepared | 1.201 / 1.234 | 1.219 / 1.147 | 3.7 / -2.7 | 683 / 683 → 683 / 683 |
| trigger-audit / Full / prepared | 1.163 / 1.206 | 1.245 / 1.211 | -10.3 / -0.7 | 887 / 887 → 887 / 887 |
| fk-cascade / Full / prepared | 1.007 / 1.029 | 0.938 / 0.864 | -26.2 / -2.5 | 17081 / 17081 → 17161 / 17161 |
| fk-empty / Full / prepared | 1.172 / 1.245 | 1.220 / 1.212 | -6.9 / -3.9 | 2004 / 2004 → 2020 / 2020 |
| fk-composite-parent / Full / prepared | 1.051 / 1.219 | 1.321 / 1.257 | 2.4 / 2.6 | 306 / 306 → 306 / 306 |

## FTS4 step and completion contracts

Complete16 includes repeated bounded requests, the no-progress probe and final optimize. The step trace and final geometry are retained for every sample. Encoded input estimates bound selection to at most sixteen siblings; an oversized term/segment can exceed a requested page budget.

| Scenario | Before × | Current × | Managed change % | Before → current B/op | Current native / managed command count | Native / managed final segment bytes |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| fts4_request1 / NORMAL | 1.652 / 1.646 | 1.566 / 1.490 | -6.1 / -5.3 | 2198272 / 2198272 → 2194344 / 2194344 | 1 / 1 / 1 / 1 | 138,555 / 140,112 / 138,555 / 140,112 |
| fts4_request16 / NORMAL | 3.456 / 3.380 | 3.321 / 3.551 | 0.2 / 5.0 | 7956248 / 7956248 → 7952320 / 7952320 | 1 / 1 / 1 / 1 | 128,205 / 138,361 / 128,205 / 138,361 |
| fts4_complete16 / NORMAL | 12.417 / 12.913 | 11.630 / 12.375 | -8.7 / -5.0 | 33695912 / 33695928 → 33691408 / 33691408 | 4 / 7 / 4 / 7 | 122,991 / 124,790 / 122,991 / 124,790 |
| fts4_optimize / NORMAL | 10.717 / 10.844 | 10.726 / 10.430 | -2.8 / -1.4 | 15081336 / 15081336 → 15079688 / 15079688 | 1 / 1 / 1 / 1 | 118,824 / 118,938 / 118,824 / 118,938 |

## Dispersion and FTS collection history

The following are min–max ranges of the seven current samples in each process, not confidence intervals. Each pair keeps its own range. GC pause is the median timed pause in each process when the harness records it; “—” means not collected. New WAL and FTS4 fixtures record allocation but do not infer GC pauses from elapsed time. The original full matrix retains its separate native/managed transaction-tail diagnostics.

| Cohort / scenario | Native sample range ms, pairs 1 / 2 | Managed sample range ms, pairs 1 / 2 | Median timed GC pause ms, pairs 1 / 2 |
| --- | ---: | ---: | ---: |
| front / short-control / 10000 / 0 / 16777216 | 0.0001–0.0001 / 0.0001–0.0001 | 0.0001–0.0001 / 0.0001–0.0001 | — / — |
| front / point-control / 10000 / 0 / 16777216 | 0.0001–0.0002 / 0.0001–0.0001 | 0.0002–0.0003 / 0.0002–0.0003 | — / — |
| front / between-control / 10000 / 0 / 16777216 | 0.0003–0.0003 / 0.0002–0.0003 | 0.0011–0.0012 / 0.0011–0.0012 | — / — |
| front / ordered-distinct / 10000 / 0 / 16777216 | 0.0005–0.0007 / 0.0005–0.0007 | 0.0013–0.0737 / 0.0013–0.0747 | — / — |
| front / union-pushdown / 10000 / 0 / 16777216 | 0.0003–0.0003 / 0.0003–0.0003 | 0.0023–0.0024 / 0.0023–0.0024 | — / — |
| front / json-changing / 10000 / 0 / 16777216 | 3.2323–3.3530 / 3.2371–3.2886 | 6.0547–6.1728 / 6.0758–6.1745 | — / — |
| front / json-constant / 10000 / 0 / 16777216 | 0.4751–0.5158 / 0.5263–0.5390 | 0.7289–0.7470 / 0.7282–0.7516 | — / — |
| front / json-each-changing / 10000 / 0 / 16777216 | 3.8274–4.0928 / 3.8533–4.0543 | 9.1254–9.3053 / 9.1149–9.3177 | — / — |
| front / json-tree-changing / 10000 / 0 / 16777216 | 4.6503–4.8211 / 4.5574–4.7281 | 9.8209–10.0451 / 9.9002–9.9733 | — / — |
| front / json-each-constant / 10000 / 0 / 16777216 | 1.8542–1.8751 / 1.8379–1.8655 | 5.2422–5.3461 / 5.2355–5.2847 | — / — |
| front / json-multiple-consumers / 10000 / 0 / 16777216 | 5.5666–5.8224 / 5.5557–5.6810 | 15.2756–15.4633 / 15.3607–15.6406 | — / — |
| writes / plain / Normal / ordinary | 0.0067–0.0077 / 0.0066–0.0084 | 0.0110–0.0117 / 0.0107–0.0125 | — / — |
| writes / indexed-unchanged / Normal / ordinary | 0.0068–0.0075 / 0.0066–0.0074 | 0.0114–0.0124 / 0.0108–0.0116 | — / — |
| writes / indexed-changing / Normal / ordinary | 0.0106–0.0112 / 0.0106–0.0116 | 0.0149–0.0157 / 0.0150–0.0159 | — / — |
| writes / plain-delete / Normal / ordinary | 0.0096–0.0105 / 0.0093–0.0101 | 0.0140–0.0194 / 0.0144–0.0205 | — / — |
| writes / indexed-delete / Normal / ordinary | 0.0135–0.0144 / 0.0131–0.0141 | 0.0187–0.0999 / 0.0185–0.0990 | — / — |
| writes / generated-expression-partial / Normal / ordinary | 0.0113–0.0123 / 0.0111–0.0115 | 0.0167–0.0185 / 0.0164–0.0169 | — / — |
| writes / partial-membership / Normal / ordinary | 0.0111–0.0122 / 0.0110–0.0115 | 0.0164–0.0188 / 0.0163–0.0189 | — / — |
| writes / trigger-audit / Normal / ordinary | 0.0111–0.0120 / 0.0120–0.1711 | 0.0151–0.0163 / 0.0172–0.0608 | — / — |
| writes / fk-cascade / Normal / ordinary | 0.0249–0.0614 / 0.0241–0.0255 | 0.0295–0.0361 / 0.0293–0.0336 | — / — |
| writes / fk-empty / Normal / ordinary | 0.0157–0.0187 / 0.0152–0.0168 | 0.0160–0.0241 / 0.0158–0.0205 | — / — |
| writes / fk-composite-parent / Normal / ordinary | 0.0065–0.0074 / 0.0067–0.0073 | 0.0111–0.0162 / 0.0112–0.0171 | — / — |
| writes / plain / Normal / prepared | 0.0057–0.0060 / 0.0057–0.0062 | 0.0081–0.0085 / 0.0082–0.0088 | — / — |
| writes / indexed-unchanged / Normal / prepared | 0.0058–0.0071 / 0.0058–0.0065 | 0.0082–0.0095 / 0.0082–0.0087 | — / — |
| writes / indexed-changing / Normal / prepared | 0.0093–0.0099 / 0.0094–0.0099 | 0.0117–0.0124 / 0.0117–0.0134 | — / — |
| writes / plain-delete / Normal / prepared | 0.0076–0.0081 / 0.0077–0.0083 | 0.0102–0.0138 / 0.0102–0.0138 | — / — |
| writes / indexed-delete / Normal / prepared | 0.0111–0.0117 / 0.0112–0.0119 | 0.0142–0.0147 / 0.0140–0.0156 | — / — |
| writes / generated-expression-partial / Normal / prepared | 0.0094–0.0100 / 0.0095–0.0099 | 0.0123–0.0128 / 0.0123–0.0132 | — / — |
| writes / partial-membership / Normal / prepared | 0.0094–0.0102 / 0.0095–0.0101 | 0.0123–0.0137 / 0.0123–0.0130 | — / — |
| writes / trigger-audit / Normal / prepared | 0.0093–0.0099 / 0.0094–0.0125 | 0.0125–0.0133 / 0.0126–0.0159 | — / — |
| writes / fk-cascade / Normal / prepared | 0.0199–0.0212 / 0.0200–0.0407 | 0.0267–0.0367 / 0.0265–0.2035 | — / — |
| writes / fk-empty / Normal / prepared | 0.0107–0.0112 / 0.0108–0.0118 | 0.0132–0.0148 / 0.0133–0.0138 | — / — |
| writes / fk-composite-parent / Normal / prepared | 0.0058–0.0063 / 0.0059–0.0065 | 0.0082–0.0087 / 0.0084–0.0091 | — / — |
| writes / plain / Full / ordinary | 0.0299–0.0328 / 0.0323–0.0368 | 0.0369–0.0400 / 0.0393–0.0408 | — / — |
| writes / indexed-unchanged / Full / ordinary | 0.0293–0.0322 / 0.0322–0.0346 | 0.0367–0.0393 / 0.0394–0.0410 | — / — |
| writes / indexed-changing / Full / ordinary | 0.0353–0.0374 / 0.0347–0.0369 | 0.0445–0.0470 / 0.0435–0.0474 | — / — |
| writes / plain-delete / Full / ordinary | 0.0388–0.0418 / 0.0375–0.0425 | 0.0438–0.0523 / 0.0411–0.0500 | — / — |
| writes / indexed-delete / Full / ordinary | 0.0412–0.0465 / 0.0423–0.0446 | 0.0484–0.0654 / 0.0496–0.0541 | — / — |
| writes / generated-expression-partial / Full / ordinary | 0.0367–0.0381 / 0.0368–0.1601 | 0.0450–0.0509 / 0.0457–0.0489 | — / — |
| writes / partial-membership / Full / ordinary | 0.0380–0.0423 / 0.0362–0.0372 | 0.0451–0.0521 / 0.0462–0.0511 | — / — |
| writes / trigger-audit / Full / ordinary | 0.0359–0.0377 / 0.0365–0.0688 | 0.0453–0.0474 / 0.0440–0.2783 | — / — |
| writes / fk-cascade / Full / ordinary | 0.0785–0.6327 / 0.0594–0.0731 | 0.0702–0.0942 / 0.0720–0.0837 | — / — |
| writes / fk-empty / Full / ordinary | 0.0415–0.0434 / 0.0406–0.0433 | 0.0473–0.0619 / 0.0469–0.0600 | — / — |
| writes / fk-composite-parent / Full / ordinary | 0.0336–0.0365 / 0.0315–0.0340 | 0.0398–0.0452 / 0.0402–0.0442 | — / — |
| writes / plain / Full / prepared | 0.0289–0.0321 / 0.0270–0.0310 | 0.0376–0.0389 / 0.0351–3.9145 | — / — |
| writes / indexed-unchanged / Full / prepared | 0.0303–0.0314 / 0.0281–0.0301 | 0.0369–0.0392 / 0.0339–0.0361 | — / — |
| writes / indexed-changing / Full / prepared | 0.0358–0.0383 / 0.0358–0.0381 | 0.0407–0.0440 / 0.0401–0.0445 | — / — |
| writes / plain-delete / Full / prepared | 0.0358–0.0391 / 0.0360–0.0515 | 0.0411–0.0553 / 0.0411–2.2494 | — / — |
| writes / indexed-delete / Full / prepared | 0.0400–0.0429 / 0.0380–0.0417 | 0.0470–0.0511 / 0.0437–0.0520 | — / — |
| writes / generated-expression-partial / Full / prepared | 0.0348–0.0371 / 0.0361–0.4958 | 0.0428–0.0454 / 0.0405–0.8188 | — / — |
| writes / partial-membership / Full / prepared | 0.0327–0.3106 / 0.0343–0.0381 | 0.0400–1.8767 / 0.0392–0.0471 | — / — |
| writes / trigger-audit / Full / prepared | 0.0360–0.0400 / 0.0357–0.0381 | 0.0432–0.0478 / 0.0431–0.0462 | — / — |
| writes / fk-cascade / Full / prepared | 0.0612–0.0955 / 0.0631–0.0965 | 0.0669–0.0760 / 0.0659–0.0735 | — / — |
| writes / fk-empty / Full / prepared | 0.0361–0.0392 / 0.0375–0.0415 | 0.0440–0.0465 / 0.0451–0.0500 | — / — |
| writes / fk-composite-parent / Full / prepared | 0.0299–0.0363 / 0.0285–0.0358 | 0.0383–8.8003 / 0.0342–3.2207 | — / — |
| fts4 / fts4 / fts4_request1 / NORMAL | 0.7526–0.9199 / 0.7415–0.8972 | 1.2602–2.2626 / 1.1566–2.0822 | — / — |
| fts4 / fts4 / fts4_request16 / NORMAL | 1.2283–1.5186 / 1.1563–1.3466 | 4.4160–5.2350 / 4.0457–5.1586 | — / — |
| fts4 / fts4 / fts4_complete16 / NORMAL | 1.5557–1.7651 / 1.4749–1.8043 | 16.1000–22.4010 / 16.2980–22.4553 | — / — |
| fts4 / fts4 / fts4_optimize / NORMAL | 1.3574–1.4208 / 1.3337–1.6491 | 11.0324–17.1219 / 10.5553–17.8934 | — / — |
| retained / extensions / phrase_cold_limit | 0.1510–0.2530 / 0.1530–0.2080 | 0.1858–0.2975 / 0.1863–0.2778 | 0.0000 / 0.0000 |
| retained / extensions / phrase_cold_complete | 1.7490–1.8400 / 1.7040–1.8360 | 3.8679–4.0095 / 3.8643–4.0227 | 0.0000 / 0.0000 |
| retained / extensions / phrase_warm_history | 0.4700–0.7420 / 0.4350–0.4880 | 0.4333–1.0844 / 0.4129–0.4674 | 0.0000 / 0.0000 |
| default-retained / extensions / phrase_cold_limit | 0.4110–0.4590 / 0.1610–0.2450 | 0.3582–0.6415 / 0.3105–0.4675 | 0.0000 / 0.0000 |
| default-retained / extensions / phrase_cold_complete | 2.1730–2.4230 / 1.7230–1.8160 | 16.3874–20.2618 / 18.2812–20.2344 | 0.0000 / 0.0000 |
| default-retained / extensions / phrase_warm_history | 0.4820–0.5380 / 0.4810–0.5360 | 1.1211–1.4140 / 1.1365–1.2828 | 0.0000 / 0.0000 |

## Retained movements requiring disposition

Every >5% increase in both pairs is retained below, including preparation. A >10% flag means investigation is required; a targeted follow-up does not replace these original cohort rows. See the completion report for source attribution, follow-ups and unresolved limits.

| Cohort | Scenario | Current × | Managed time change % | Native-ratio change % | Prepare change % | >10% flag |
| --- | --- | ---: | ---: | ---: | ---: | --- |
| layers-default | rtree-broad / 10000 / 256 / 16777216 | 1.262 / 2.581 | -2.3 / 102.6 | -0.3 / 103.8 | 16.3 / 22.7 | yes |
| layers-default | rtree-limit / 10000 / 256 / 16777216 | 1.281 / 1.652 | 27.9 / 74.6 | 33.4 / 70.5 | 36.8 / 13.3 | yes |
| reads | range / 10000 / 0 / 16777216 | 4.468 / 4.545 | 7.1 / 9.6 | 8.7 / 8.0 | -22.1 / -23.4 | 5–10% |
| default | check-unaffected / 1000 / 0 / 16777216 | 13.360 / 14.873 | 6.1 / 12.9 | 6.9 / 19.3 | 7.5 / -14.8 | 5–10% |
| default | composite / 10000 / 0 / 16777216 | 9.343 / 9.453 | 163.5 / 4.5 | 159.6 / 14.1 | -19.6 / -8.3 | yes |
| default | clustered / 10000 / 0 / 16777216 | 13.951 / 13.530 | 117.4 / -17.3 | 122.5 / 14.6 | -18.5 / -11.3 | yes |
| default | scalar-once / 10000 / 0 / 16777216 | 6.585 / 6.585 | 32.1 / 0.5 | 32.1 / 5.6 | -6.3 / -8.1 | 5–10% |
| default | block-offset / 10000 / 0 / 16777216 | 2.139 / 2.231 | 61.1 / 2.8 | 55.3 / 11.8 | -15.2 / -7.3 | yes |
| default | ordered-distinct / 10000 / 0 / 16777216 | 7.864 / 8.168 | 249.5 / 0.8 | 246.4 / 6.4 | -7.6 / -3.5 | 5–10% |
| default | union-pushdown / 10000 / 0 / 16777216 | 15.551 / 16.061 | 86.2 / 6.8 | 75.8 / 6.8 | -11.1 / -10.3 | 5–10% |
| default | partial-not-null / 10000 / 0 / 16777216 | 9.543 / 9.817 | 142.0 / 35.5 | 130.5 / 1.1 | -15.0 / -5.2 | yes |
| default | min / 10000 / 0 / 16777216 | 7.840 / 8.183 | 153.4 / 2.7 | 136.6 / 5.1 | -7.4 / -11.0 | 5–10% |
| default | mixed-distinct / 10000 / 0 / 16777216 | 4.786 / 4.721 | 4.2 / -1.1 | 11.9 / 7.7 | 1.5 / -5.6 | 5–10% |
| default | update-control / 10000 / 0 / 16777216 | 7.243 / 7.220 | 2.4 / 0.3 | 5.1 / 5.5 | -1.2 / 0.2 | 5–10% |
| qualification | m1-codecs-representative / packed_record_header_decode | 2.746 / 2.533 | 9.8 / 0.0 | 14.8 / 9.4 | — / — | 5–10% |
| qualification | m1-codecs-records / record_wide_numeric_encode_owned | 1.199 / 1.124 | 0.2 / 16.1 | 8.3 / 9.4 | — / — | 5–10% |
| qualification | m1-codecs-records / record_wide_all_nulls_encode_owned | 0.687 / 0.681 | 9.9 / 6.5 | 7.5 / 8.3 | — / — | 5–10% |
| qualification | m1-codecs-values / decimal_affinity_utf8 | 1.075 / 1.171 | 10.8 / 7.7 | 10.9 / 10.9 | — / — | yes |
| qualification | m1-codecs-values / text_utf16le_short_to_utf8 | 1.045 / 1.009 | -0.3 / -0.0 | 5.9 / 5.8 | — / — | 5–10% |
| qualification | m1-codecs-values / declared_affinity | 0.470 / 0.584 | 2.1 / -1.6 | 6.0 / 24.6 | — / — | 5–10% |
| qualification | m4-btree / insert_3000_single_transaction / FULL | 1.148 / 0.979 | 23.8 / -4.0 | 30.2 / 15.0 | — / — | yes |
| qualification | m5-prepare / first_statement_late_unicode_tail / autocommit / preencoded_utf8 | 2.617 / 2.625 | 12.2 / 24.5 | 13.2 / 28.5 | — / — | yes |
| qualification | m6-execution / sparse_parameter_name_and_index | 0.382 / 0.357 | 4.7 / -2.2 | 14.9 / 13.5 | — / — | yes |
| qualification | queries / scan / execute | 0.743 / 0.740 | 6.5 / 2.6 | 5.6 / 7.1 | — / — | 5–10% |
| qualification | api / scalar_callback | 1.662 / 1.674 | 2.0 / 15.5 | 5.3 / 8.2 | — / — | 5–10% |
| qualification | api / window_callback | 1.729 / 1.766 | 7.0 / 8.3 | 5.4 / 8.8 | — / — | 5–10% |
| qualification | fts-lookup / rare-small | 3.313 / 3.480 | 28.1 / 24.6 | 36.6 / 32.9 | — / — | yes |
| qualification | fts-merge / step-16 / WAL/NORMAL | 2.011 / 1.538 | 20.3 / -32.1 | 35.1 / 12.2 | — / — | yes |
| qualification | fts-merge / step-none / WAL/NORMAL | 2.033 / 1.973 | 13.3 / 11.5 | 13.5 / 15.1 | — / — | yes |
| qualification | fts-merge / step-column / WAL/NORMAL | 1.445 / 1.946 | 9.4 / 23.4 | 8.4 / 36.7 | — / — | 5–10% |
| qualification | parity-maintenance / vacuum_into_4096 | 2.678 / 2.335 | 13.8 / -0.6 | 19.0 / 8.0 | — / — | 5–10% |
| qualification | parity-maintenance / generated_transfer_no_index | 1.108 / 1.186 | -3.1 / 0.5 | 8.8 / 11.3 | — / — | 5–10% |
| retained | query / group_budget1024 | 3.298 / 3.640 | -0.4 / 4.0 | 27.8 / 7.6 | — / — | 5–10% |
| retained | maintenance / backup_same / FULL | 1.342 / 1.384 | -13.2 / -9.0 | 5.7 / 5.1 | — / — | 5–10% |
| retained | coverage / blob_write_64k_NORMAL | 1.521 / 1.475 | -0.3 / 6.8 | 11.1 / 11.9 | — / — | yes |
| retained | coverage / eight_readers_one_writer_NORMAL | 2.320 / 1.793 | -4.4 / -0.0 | 29.1 / 14.0 | — / — | yes |
| retained | merge / request1 | 1.413 / 1.088 | 43.6 / 14.4 | -6.8 / -31.2 | — / — | yes |
| default-retained | extensions / phrase_cold_limit | 1.281 / 1.734 | 66.1 / 19.8 | -22.3 / 8.7 | — / — | yes |
| default-retained | extensions / near_warm_history | 1.887 / 1.981 | 1.6 / 5.6 | 10.5 / 8.7 | — / — | 5–10% |
| default-retained | extensions / and_cold_limit | 1.028 / 1.110 | 6.0 / 16.3 | 11.1 / 21.8 | — / — | yes |
| default-retained | extensions / and_warm_history | 0.802 / 0.805 | 4.6 / 4.5 | 11.9 / 5.6 | — / — | 5–10% |
| default-retained | extensions / or_cold_limit | 1.032 / 1.153 | 5.7 / 23.8 | 15.0 / 21.1 | — / — | yes |
| default-retained | extensions / not_warm_history | 0.778 / 0.933 | 2.3 / 23.5 | 7.4 / 82.2 | — / — | 5–10% |
| default-retained | extensions / phrase_offset | 1.481 / 1.998 | 26.8 / 6.2 | -20.1 / 13.9 | — / — | 5–10% |
| default-retained | extensions / fts5_large_update_explicit_bounds | 4.084 / 4.079 | 5.3 / 5.6 | 9.0 / 8.9 | — / — | 5–10% |
| default-retained | extensions / fts5_large_delete | 3.676 / 4.252 | -5.2 / 8.7 | 6.2 / 19.1 | — / — | 5–10% |
| default-retained | extensions / clustered3_changing | 2.391 / 2.117 | 7.3 / 9.5 | -9.9 / -20.7 | — / — | 5–10% |
| startup8 | coverage / blob_read_64k | 1.963 / 2.070 | -6.4 / 6.2 | 5.7 / 13.4 | — / — | 5–10% |
| startup8 | coverage / eight_readers_one_writer_NORMAL | 3.645 / 3.325 | 8.3 / 29.5 | 20.0 / 35.2 | — / — | yes |
| front-default | ordered-distinct / 10000 / 0 / 16777216 | 2.442 / 2.462 | 5.5 / 5.3 | 2.7 / 5.3 | 7.0 / -2.7 | 5–10% |
| front-default | union-pushdown / 10000 / 0 / 16777216 | 8.742 / 9.210 | 10.9 / 13.5 | 9.3 / 18.4 | 1.8 / -6.2 | yes |
