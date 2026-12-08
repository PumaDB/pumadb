# M16.11–M16.15 measured overview

Slowdown is managed median / pinned native SQLite median. Paired values retain the reversed run order; positive managed change means slower. Counts are cumulative and require both unrounded ratios strictly below each threshold. Cohorts overlap in workload coverage and must not be summed into one denominator.

[Implementation and remaining gates](performance-m16-tail-completion.md) · [Regression and history dispositions](performance-m16-tail-regressions.md)

| Cohort | Cases | Before <1.2 / <1.6 / <2× | Current <1.2 / <1.6 / <2× | Repeated >10% time / ratio / prepare flags |
| --- | ---: | ---: | ---: | ---: |
| layers (`docs/performance/performance-m16-tail-c10-layers.md`) | 70 | 11 / 25 / 38 | 11 / 25 / 38 | 0 / 0 / 0 |
| layers-default (`docs/performance/performance-m16-tail-c10-layers-default.md`) | 70 | 13 / 27 / 39 | 13 / 27 / 39 | 0 / 0 / 2 |
| spill (`docs/performance/performance-m16-tail-c10-spill.md`) | 15 | 3 / 3 / 8 | 3 / 3 / 5 | 0 / 0 / 0 |
| tiny (`docs/performance/performance-m16-tail-c10-tiny.md`) | 21 | 1 / 2 / 6 | 1 / 2 / 6 | 0 / 0 / 0 |
| overflow (`docs/performance/performance-m16-tail-c10-overflow.md`) | 6 | 1 / 2 / 2 | 1 / 2 / 2 | 0 / 0 / 0 |
| rtree-scale (`docs/performance/performance-m16-tail-c10-rtree-scale.md`) | 6 | 1 / 2 / 4 | 1 / 2 / 4 | 0 / 0 / 0 |
| rtree-zero (`docs/performance/performance-m16-tail-c10-rtree-zero.md`) | 6 | 1 / 3 / 4 | 1 / 2 / 4 | 0 / 0 / 0 |
| rtree-tiny (`docs/performance/performance-m16-tail-c10-rtree-tiny.md`) | 6 | 1 / 3 / 4 | 1 / 2 / 4 | 0 / 0 / 0 |
| reads (`docs/performance/performance-m16-tail-c10-reads.md`) | 74 | 14 / 16 / 22 | 14 / 18 / 23 | 0 / 0 / 0 |
| default (`docs/performance/performance-m16-tail-c10-default.md`) | 74 | 13 / 14 / 17 | 14 / 14 / 18 | 0 / 0 / 0 |
| wal (`docs/performance/performance-m16-tail-c10-wal.md`) | 12 | 1 / 10 / 11 | 0 / 11 / 12 | 0 / 0 / 0 |
| [qualification](performance-m16-tail-c10-qualification-scenarios.md) | 448 | 153 / 227 / 285 | 154 / 230 / 283 | 0 / 4 / 0 |
| retained (`docs/performance/performance-m16-tail-c10-retained.md`) | 120 | 24 / 46 / 65 | 26 / 47 / 63 | 3 / 3 / 0 |
| default-retained (`docs/performance/performance-m16-tail-c10-default-retained.md`) | 68 | 18 / 27 / 36 | 16 / 25 / 39 | 0 / 2 / 0 |
| startup8 (`docs/performance/performance-m16-tail-c10-startup8.md`) | 8 | 0 / 0 / 2 | 0 / 0 / 1 | 1 / 1 / 0 |
| UTF-8 (`docs/performance/performance-m16-tail-c10-UTF-8.md`) | 6 | 1 / 3 / 3 | 1 / 3 / 3 | 0 / 0 / 0 |
| UTF-16le (`docs/performance/performance-m16-tail-c10-UTF-16le.md`) | 6 | 1 / 2 / 2 | 1 / 2 / 2 | 0 / 0 / 0 |
| UTF-16be (`docs/performance/performance-m16-tail-c10-UTF-16be.md`) | 6 | 1 / 2 / 2 | 1 / 2 / 2 | 0 / 0 / 0 |
| front (`docs/performance/performance-m16-tail-c10-front.md`) | 22 | 0 / 3 / 8 | 0 / 4 / 8 | 0 / 0 / 0 |
| front-default (`docs/performance/performance-m16-tail-c10-front-default.md`) | 22 | 0 / 5 / 9 | 0 / 3 / 10 | 1 / 1 / 0 |
| writes (`docs/performance/performance-m16-tail-c10-writes.md`) | 44 | 4 / 25 / 28 | 9 / 41 / 44 | 0 / 0 / 0 |
| fts4 (`docs/performance/performance-m16-tail-c10-fts4.md`) | 4 | 0 / 0 / 0 | 0 / 1 / 1 | 0 / 0 / 0 |

## Original 448 families

| Family | Cases | Current <1.2 / <1.6 / <2× | Below / crossing / above 1.2× | Native slowdown range × |
| --- | ---: | ---: | ---: | ---: |
| m1-codecs | 1 | 1 / 1 / 1 | 1 / 0 / 0 | 0.457–0.497 |
| m1-codecs-representative | 12 | 6 / 10 / 10 | 6 / 0 / 6 | 0.481–2.571 |
| m1-codecs-records | 16 | 16 / 16 / 16 | 16 / 0 / 0 | 0.473–1.197 |
| m1-codecs-values | 27 | 22 / 27 / 27 | 22 / 3 / 2 | 0.433–1.353 |
| m1-codecs-comparisons | 1 | 1 / 1 / 1 | 1 / 0 / 0 | 1.019–1.079 |
| m1-codecs-checksums | 12 | 10 / 12 / 12 | 10 / 0 / 2 | 0.733–1.353 |
| m2-vfs | 10 | 6 / 6 / 7 | 6 / 0 / 4 | 1.006–57.024 |
| m3-pager-basic | 5 | 0 / 3 / 5 | 0 / 1 / 4 | 1.126–1.874 |
| m3-savepoints | 1 | 1 / 1 / 1 | 1 / 0 / 0 | 0.217–0.235 |
| m3-pager | 13 | 9 / 10 / 13 | 9 / 0 / 4 | 0.950–1.957 |
| m4-btree | 6 | 4 / 6 / 6 | 4 / 0 / 2 | 0.543–1.552 |
| m4-indexes | 1 | 0 / 1 / 1 | 0 / 0 / 1 | 1.397–1.420 |
| m4-indexes-owned | 1 | 1 / 1 / 1 | 1 / 0 / 0 | 1.110–1.130 |
| m5-prepare | 44 | 12 / 30 / 36 | 12 / 0 / 32 | 0.607–3.786 |
| m6-execution | 7 | 7 / 7 / 7 | 7 / 0 / 0 | 0.379–1.133 |
| m7-dml | 10 | 9 / 10 / 10 | 9 / 1 / 0 | 0.904–1.204 |
| m7-dml-long | 7 | 6 / 7 / 7 | 6 / 1 / 0 | 0.999–1.205 |
| m7-maintenance | 5 | 5 / 5 / 5 | 5 / 0 / 0 | 0.328–1.091 |
| sql | 6 | 3 / 6 / 6 | 3 / 2 / 1 | 1.029–1.533 |
| queries | 38 | 4 / 7 / 12 | 4 / 0 / 34 | 0.536–7.823 |
| builtins | 60 | 3 / 10 / 21 | 3 / 1 / 56 | 0.982–9.885 |
| api | 14 | 5 / 6 / 11 | 5 / 0 / 9 | 0.272–2.991 |
| extensions | 39 | 4 / 13 / 16 | 4 / 0 / 35 | 0.775–8.897 |
| fts-maintenance | 12 | 0 / 1 / 2 | 0 / 1 / 11 | 1.041–7.460 |
| fts-lookup | 49 | 13 / 14 / 23 | 13 / 0 / 36 | 0.166–4.499 |
| fts-merge | 11 | 0 / 2 / 6 | 0 / 0 / 11 | 1.248–5.833 |
| parity-functions | 28 | 6 / 10 / 12 | 6 / 1 / 21 | 0.656–10.010 |
| parity-maintenance | 12 | 0 / 7 / 8 | 0 / 3 / 9 | 1.019–2.624 |

Ranges include labelled ownership and subsystem diagnostics; they are not workload-weighted overall speedups.

## New execution scenarios at 10k rows

| Scenario | Before × | Current × | Managed elapsed change % | Before → current B/op |
| --- | ---: | ---: | ---: | ---: |
| short-control | 1.600 / 1.502 | 1.499 / 1.499 | 0.0 / 0.0 | 0 / 0 → 0 / 0 |
| point-control | 1.694 / 1.694 | 1.745 / 1.764 | 0.0 / 4.2 | 0 / 0 → 0 / 0 |
| between-control | 4.368 / 4.134 | 4.190 / 3.751 | -0.9 / -0.9 | 3416 / 3416 → 3424 / 3424 |
| ordered-distinct | 2.676 / 2.586 | 2.870 / 2.700 | 31.0 / 0.8 | 3400 / 3400 → 3408 / 3408 |
| union-pushdown | 8.048 / 7.667 | 8.025 / 7.538 | 2.6 / 6.5 | 9104 / 9104 → 9136 / 9136 |
| json-changing | 1.861 / 1.843 | 1.855 / 1.859 | -1.5 / 0.3 | 3264016 / 3264016 → 3264016 / 3264016 |
| json-constant | 1.358 / 1.417 | 1.480 / 1.342 | -3.3 / -1.3 | 136 / 136 → 136 / 136 |
| json-each-changing | 2.200 / 2.221 | 2.305 / 2.276 | 3.7 / 5.2 | 8548376 / 8548376 → 8548384 / 8548384 |
| json-tree-changing | 2.013 / 2.037 | 2.130 / 2.081 | 5.3 / 4.7 | 11988376 / 11988376 → 11988384 / 11988384 |
| json-each-constant | 3.245 / 3.245 | 2.815 / 2.773 | -14.4 / -15.8 | 15043288 / 15043288 → 13843416 / 13843416 |
| json-multiple-consumers | 3.328 / 3.317 | 2.886 / 2.928 | -13.5 / -13.4 | 30619400 / 30619400 → 28947400 / 28947400 |

## Preparation and latency contracts

These 10k untiered observations separate fresh prepare/finalize, first returned row and complete consumption. Cold measurements are one observation per fresh process/history, not a statistically qualified startup median. The complete raw reports retain all seven timing and allocation samples, default-runtime counterparts and early-reset checks.

| Scenario | Current prepare slowdown × | Managed first row ms | Managed complete query ms | Cold before → current ms |
| --- | ---: | ---: | ---: | ---: |
| short-control | 1.149 / 1.136 | 0.0000 / 0.0000 | 0.0001 / 0.0001 | 0.0019 / 0.0021 → 0.0022 / 0.0021 |
| point-control | 1.689 / 1.752 | 0.0001 / 0.0001 | 0.0002 / 0.0003 | 0.0125 / 0.0121 → 0.0127 / 0.0126 |
| between-control | 2.307 / 2.241 | 0.0006 / 0.0006 | 0.0011 / 0.0011 | 0.0157 / 0.0161 → 0.0145 / 0.0145 |
| ordered-distinct | 2.392 / 2.317 | 0.0008 / 0.0006 | 0.0016 / 0.0013 | 0.0196 / 0.0197 → 0.0193 / 0.0192 |
| union-pushdown | 3.469 / 3.597 | 0.0014 / 0.0015 | 0.0023 / 0.0024 | 0.0128 / 0.0106 → 0.0125 / 0.0129 |
| json-changing | 2.922 / 2.894 | 0.0010 / 0.0015 | 6.0447 / 6.0697 | 6.1047 / 6.2382 → 6.0900 / 6.3501 |
| json-constant | 2.493 / 2.413 | 0.0005 / 0.0005 | 0.7199 / 0.7190 | 0.8635 / 0.8449 → 0.8447 / 0.8467 |
| json-each-changing | 8.476 / 8.279 | 0.0039 / 0.0033 | 9.1743 / 9.2317 | 8.9190 / 8.7513 → 8.9705 / 9.2972 |
| json-tree-changing | 8.422 / 9.343 | 0.0027 / 0.0025 | 10.0790 / 9.9362 | 9.5997 / 9.5402 → 9.9949 / 10.0986 |
| json-each-constant | 9.549 / 9.420 | 0.0024 / 0.0017 | 5.2371 / 5.1424 | 6.1764 / 6.1802 → 5.3079 / 5.2300 |
| json-multiple-consumers | 7.704 / 7.543 | 0.0043 / 0.0043 | 16.4090 / 16.3945 | 19.5796 / 18.9411 → 17.5246 / 16.5641 |

## New writes under both durability and API contracts

Every row includes 64 individual commits per sample, two warmups and seven alternating samples. Checkpoint TRUNCATE is outside timing. Deletes continue to remove actual rows throughout the run. Endpoints are checked against SQLite. These cases are separate from the 448; NORMAL and FULL are never pooled.

| Scenario / durability / API | Before × | Current × | Managed elapsed change % | Before → current B/commit |
| --- | ---: | ---: | ---: | ---: |
| plain / Normal / ordinary | 1.619 / 1.738 | 1.667 / 1.582 | -1.6 / -7.4 | 5157 / 5157 → 5013 / 5013 |
| indexed-unchanged / Normal / ordinary | 1.621 / 1.682 | 1.637 / 1.713 | 0.9 / 4.1 | 5349 / 5349 → 5141 / 5141 |
| indexed-changing / Normal / ordinary | 1.381 / 1.459 | 1.414 / 1.400 | 0.7 / -2.2 | 5847 / 5847 → 5591 / 5591 |
| plain-delete / Normal / ordinary | 6394.482 / 6016.549 | 1.588 / 1.587 | -100.0 / -100.0 | 238628031 / 238628031 → 11171 / 11171 |
| indexed-delete / Normal / ordinary | 4713.937 / 4837.628 | 1.544 / 1.507 | -100.0 / -100.0 | 238628482 / 238628482 → 11684 / 11684 |
| generated-expression-partial / Normal / ordinary | 1.551 / 1.579 | 1.513 / 1.450 | -4.4 / -6.9 | 7535 / 7535 → 9775 / 9775 |
| partial-membership / Normal / ordinary | 1.514 / 1.562 | 1.485 / 1.496 | -2.7 / -5.5 | 7199 / 7199 → 9571 / 9571 |
| trigger-audit / Normal / ordinary | 1.371 / 1.418 | 1.397 / 1.380 | 1.2 / -0.8 | 4447 / 4447 → 4407 / 4407 |
| fk-cascade / Normal / ordinary | 9.331 / 9.567 | 1.193 / 1.203 | -87.3 / -87.5 | 1320107 / 1320107 → 21321 / 21321 |
| fk-empty / Normal / ordinary | 13.922 / 13.825 | 1.045 / 1.035 | -92.7 / -92.9 | 1310118 / 1310118 → 6060 / 6060 |
| fk-composite-parent / Normal / ordinary | 1.689 / 1.710 | 1.615 / 1.703 | -3.5 / -0.5 | 4834 / 4834 → 4922 / 4922 |
| plain / Normal / prepared | 1.413 / 1.489 | 1.461 / 1.446 | 0.4 / -0.8 | 61 / 61 → 61 / 61 |
| indexed-unchanged / Normal / prepared | 1.399 / 1.381 | 1.453 / 1.456 | -0.1 / 4.7 | 61 / 61 → 61 / 61 |
| indexed-changing / Normal / prepared | 1.200 / 1.251 | 1.252 / 1.227 | 1.6 / -0.2 | 63 / 63 → 63 / 63 |
| plain-delete / Normal / prepared | 7949.525 / 7765.822 | 1.385 / 1.362 | -100.0 / -100.0 | 238621894 / 238621894 → 4730 / 4730 |
| indexed-delete / Normal / prepared | 5638.639 / 5533.316 | 1.269 / 1.257 | -100.0 / -100.0 | 238622064 / 238622097 → 5031 / 5031 |
| generated-expression-partial / Normal / prepared | 1.522 / 1.517 | 1.291 / 1.323 | -16.5 / -12.6 | 2439 / 2439 → 663 / 663 |
| partial-membership / Normal / prepared | 1.450 / 1.440 | 1.307 / 1.283 | -12.8 / -9.4 | 2103 / 2103 → 683 / 683 |
| trigger-audit / Normal / prepared | 1.357 / 1.348 | 1.350 / 1.321 | -1.7 / 6.8 | 887 / 887 → 887 / 887 |
| fk-cascade / Normal / prepared | 10.859 / 11.410 | 1.351 / 1.360 | -88.4 / -88.3 | 1315827 / 1315827 → 17081 / 17081 |
| fk-empty / Normal / prepared | 18.430 / 19.833 | 1.252 / 1.251 | -93.8 / -93.9 | 1306022 / 1306022 → 2004 / 2004 |
| fk-composite-parent / Normal / prepared | 1.443 / 1.430 | 1.425 / 1.422 | -4.0 / -0.2 | 218 / 218 → 306 / 306 |
| plain / Full / ordinary | 1.251 / 1.213 | 1.226 / 1.178 | -6.3 / -2.7 | 5157 / 5157 → 5013 / 5013 |
| indexed-unchanged / Full / ordinary | 1.238 / 1.239 | 1.253 / 1.230 | -4.1 / -2.5 | 5349 / 5349 → 5141 / 5141 |
| indexed-changing / Full / ordinary | 1.251 / 1.213 | 1.341 / 1.229 | 6.0 / -0.6 | 5847 / 5847 → 5591 / 5591 |
| plain-delete / Full / ordinary | 1531.563 / 1811.957 | 1.229 / 1.244 | -99.9 / -99.9 | 238628031 / 238628096 → 11116 / 11116 |
| indexed-delete / Full / ordinary | 1443.057 / 1374.569 | 1.244 / 1.220 | -99.9 / -99.9 | 238628450 / 238628450 → 11597 / 11597 |
| generated-expression-partial / Full / ordinary | 1.297 / 1.263 | 1.304 / 1.233 | 3.0 / -4.4 | 7535 / 7535 → 9775 / 9775 |
| partial-membership / Full / ordinary | 1.283 / 1.284 | 1.261 / 1.254 | 3.1 / 0.5 | 7199 / 7199 → 9571 / 9571 |
| trigger-audit / Full / ordinary | 1.205 / 1.174 | 1.219 / 1.202 | 3.2 / -3.2 | 4447 / 4447 → 4407 / 4407 |
| fk-cascade / Full / ordinary | 3.015 / 3.566 | 1.080 / 1.008 | -74.7 / -73.7 | 1320107 / 1320107 → 21321 / 21321 |
| fk-empty / Full / ordinary | 5.454 / 6.318 | 1.073 / 1.117 | -83.1 / -82.1 | 1310118 / 1310118 → 6060 / 6060 |
| fk-composite-parent / Full / ordinary | 1.216 / 1.232 | 1.183 / 1.273 | -9.2 / 0.9 | 4834 / 4834 → 4922 / 4922 |
| plain / Full / prepared | 1.149 / 1.175 | 1.191 / 1.202 | -10.8 / -1.0 | 61 / 61 → 61 / 61 |
| indexed-unchanged / Full / prepared | 1.140 / 1.188 | 1.187 / 1.139 | -10.2 / 13.3 | 61 / 61 → 61 / 61 |
| indexed-changing / Full / prepared | 1.090 / 1.030 | 1.129 / 1.299 | -13.1 / 8.9 | 63 / 63 → 63 / 63 |
| plain-delete / Full / prepared | 1831.480 / 1773.036 | 1.082 / 1.133 | -99.9 / -99.9 | 238621894 / 238621894 → 4730 / 4730 |
| indexed-delete / Full / prepared | 1640.711 / 1558.454 | 1.158 / 1.175 | -99.9 / -99.9 | 238622064 / 238622064 → 5031 / 5031 |
| generated-expression-partial / Full / prepared | 1.291 / 1.288 | 1.208 / 1.226 | -5.8 / -7.2 | 2439 / 2439 → 663 / 663 |
| partial-membership / Full / prepared | 1.267 / 1.276 | 1.175 / 1.191 | -5.5 / -5.3 | 2103 / 2103 → 683 / 683 |
| trigger-audit / Full / prepared | 1.220 / 1.201 | 1.202 / 1.210 | 0.9 / 0.2 | 887 / 887 → 887 / 887 |
| fk-cascade / Full / prepared | 2.632 / 3.888 | 1.106 / 0.749 | -74.7 / -76.6 | 1315827 / 1315827 → 17081 / 17081 |
| fk-empty / Full / prepared | 5.938 / 6.789 | 1.149 / 1.171 | -83.3 / -82.7 | 1306022 / 1306022 → 2004 / 2004 |
| fk-composite-parent / Full / prepared | 1.080 / 1.157 | 1.193 / 1.234 | -12.5 / 7.0 | 218 / 218 → 306 / 306 |

## FTS4 step and completion contracts

Complete16 includes repeated bounded requests, the no-progress probe and final optimize. The step trace and final geometry are retained for every sample. Encoded input estimates bound selection to at most sixteen siblings; an oversized term/segment can exceed a requested page budget.

| Scenario | Before × | Current × | Managed change % | Before → current B/op | Current native / managed command count | Native / managed final segment bytes |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| fts4_request1 / NORMAL | 14.381 / 15.482 | 1.452 / 1.147 | -91.0 / -77.7 | 15047032 / 15047032 → 2198272 / 2198272 | 1 / 1 / 1 / 1 | 138,555 / 140,112 / 138,555 / 140,112 |
| fts4_request16 / NORMAL | 9.246 / 9.494 | 3.495 / 3.523 | -64.9 / -67.2 | 15047056 / 15047056 → 7956248 / 7956248 | 1 / 1 / 1 / 1 | 128,205 / 138,361 / 128,205 / 138,361 |
| fts4_complete16 / NORMAL | 13.496 / 14.470 | 12.956 / 12.576 | -7.6 / -11.2 | 28500856 / 28500856 → 33695912 / 33695904 | 4 / 7 / 4 / 7 | 122,991 / 124,790 / 122,991 / 124,790 |
| fts4_optimize / NORMAL | 9.971 / 9.874 | 10.660 / 10.437 | 10.3 / 6.0 | 15066776 / 15066776 → 15081336 / 15081208 | 1 / 1 / 1 / 1 | 118,824 / 118,938 / 118,824 / 118,938 |

## Dispersion and FTS collection history

The following are min–max ranges of the seven current samples in each process, not confidence intervals. Each pair keeps its own range. GC pause is the median timed pause in each process when the harness records it; “—” means not collected. New WAL and FTS4 fixtures record allocation but do not infer GC pauses from elapsed time. The original full matrix retains its separate native/managed transaction-tail diagnostics.

| Cohort / scenario | Native sample range ms, pairs 1 / 2 | Managed sample range ms, pairs 1 / 2 | Median timed GC pause ms, pairs 1 / 2 |
| --- | ---: | ---: | ---: |
| front / short-control / 10000 / 0 / 16777216 | 0.0001–0.0001 / 0.0001–0.0001 | 0.0001–0.0001 / 0.0001–0.0001 | — / — |
| front / point-control / 10000 / 0 / 16777216 | 0.0001–0.0001 / 0.0001–0.0001 | 0.0002–0.0003 / 0.0003–0.0003 | — / — |
| front / between-control / 10000 / 0 / 16777216 | 0.0003–0.0003 / 0.0003–0.0003 | 0.0011–0.0011 / 0.0011–0.0011 | — / — |
| front / ordered-distinct / 10000 / 0 / 16777216 | 0.0005–0.0007 / 0.0005–0.0005 | 0.0012–0.0018 / 0.0012–0.0013 | — / — |
| front / union-pushdown / 10000 / 0 / 16777216 | 0.0003–0.0003 / 0.0003–0.0011 | 0.0023–0.0024 / 0.0023–0.0134 | — / — |
| front / json-changing / 10000 / 0 / 16777216 | 3.2093–3.3511 / 3.1823–3.3050 | 5.9905–6.0884 / 5.9892–6.1076 | — / — |
| front / json-constant / 10000 / 0 / 16777216 | 0.4750–0.5097 / 0.5297–0.5507 | 0.7053–0.7447 / 0.7101–0.7254 | — / — |
| front / json-each-changing / 10000 / 0 / 16777216 | 3.9285–4.0513 / 3.9248–4.1465 | 8.9988–9.6144 / 9.1233–9.6359 | — / — |
| front / json-tree-changing / 10000 / 0 / 16777216 | 4.6872–4.9169 / 4.5766–4.8237 | 10.0267–10.1571 / 9.8267–10.0540 | — / — |
| front / json-each-constant / 10000 / 0 / 16777216 | 1.8362–1.9478 / 1.8376–1.9013 | 5.1822–5.3303 / 5.1320–5.2085 | — / — |
| front / json-multiple-consumers / 10000 / 0 / 16777216 | 5.6261–5.7262 / 5.4974–5.6814 | 16.1438–16.5205 / 16.3213–16.5646 | — / — |
| writes / plain / Normal / ordinary | 0.0067–0.0072 / 0.0068–0.0079 | 0.0108–0.0116 / 0.0112–0.0131 | — / — |
| writes / indexed-unchanged / Normal / ordinary | 0.0067–0.0079 / 0.0068–0.0072 | 0.0110–0.0122 / 0.0113–0.0128 | — / — |
| writes / indexed-changing / Normal / ordinary | 0.0105–0.0139 / 0.0105–0.0117 | 0.0146–0.0202 / 0.0148–0.0154 | — / — |
| writes / plain-delete / Normal / ordinary | 0.0092–0.0537 / 0.0094–0.0113 | 0.0148–0.0193 / 0.0151–0.0198 | — / — |
| writes / indexed-delete / Normal / ordinary | 0.0134–0.0171 / 0.0136–0.0160 | 0.0199–0.1049 / 0.0193–0.0970 | — / — |
| writes / generated-expression-partial / Normal / ordinary | 0.0111–0.0121 / 0.0112–0.0119 | 0.0166–0.0184 / 0.0167–0.0179 | — / — |
| writes / partial-membership / Normal / ordinary | 0.0110–0.0117 / 0.0110–0.0121 | 0.0163–0.0199 / 0.0166–0.0194 | — / — |
| writes / trigger-audit / Normal / ordinary | 0.0106–0.0122 / 0.0109–0.0130 | 0.0149–0.0166 / 0.0150–0.0162 | — / — |
| writes / fk-cascade / Normal / ordinary | 0.0246–0.0258 / 0.0245–0.0265 | 0.0296–0.0342 / 0.0294–0.0333 | — / — |
| writes / fk-empty / Normal / ordinary | 0.0153–0.0166 / 0.0153–0.0160 | 0.0158–0.0206 / 0.0157–0.0207 | — / — |
| writes / fk-composite-parent / Normal / ordinary | 0.0067–0.0075 / 0.0066–0.0076 | 0.0112–0.0122 / 0.0111–0.0123 | — / — |
| writes / plain / Normal / prepared | 0.0056–0.0059 / 0.0057–0.0062 | 0.0080–0.0089 / 0.0083–0.0093 | — / — |
| writes / indexed-unchanged / Normal / prepared | 0.0056–0.0061 / 0.0058–0.0062 | 0.0081–0.0085 / 0.0083–0.0088 | — / — |
| writes / indexed-changing / Normal / prepared | 0.0093–0.0101 / 0.0094–0.0103 | 0.0117–0.0135 / 0.0117–0.0128 | — / — |
| writes / plain-delete / Normal / prepared | 0.0076–0.0083 / 0.0075–0.0507 | 0.0101–0.0223 / 0.0108–0.1973 | — / — |
| writes / indexed-delete / Normal / prepared | 0.0111–0.0129 / 0.0112–0.0121 | 0.0143–0.0158 / 0.0143–0.0154 | — / — |
| writes / generated-expression-partial / Normal / prepared | 0.0095–0.0210 / 0.0094–0.0106 | 0.0124–0.0300 / 0.0122–0.0138 | — / — |
| writes / partial-membership / Normal / prepared | 0.0093–0.0098 / 0.0095–0.0124 | 0.0121–0.0132 / 0.0123–0.0147 | — / — |
| writes / trigger-audit / Normal / prepared | 0.0093–0.0098 / 0.0093–0.0122 | 0.0124–0.0138 / 0.0126–0.0158 | — / — |
| writes / fk-cascade / Normal / prepared | 0.0197–0.0207 / 0.0199–0.0222 | 0.0265–0.0290 / 0.0266–0.0336 | — / — |
| writes / fk-empty / Normal / prepared | 0.0106–0.0112 / 0.0106–0.0114 | 0.0130–0.0152 / 0.0131–0.0138 | — / — |
| writes / fk-composite-parent / Normal / prepared | 0.0059–0.0068 / 0.0058–0.0070 | 0.0083–0.0088 / 0.0085–0.0091 | — / — |
| writes / plain / Full / ordinary | 0.0319–0.0333 / 0.0318–0.0348 | 0.0385–0.0420 / 0.0375–0.0414 | — / — |
| writes / indexed-unchanged / Full / ordinary | 0.0307–0.0330 / 0.0308–0.0332 | 0.0378–0.0403 / 0.0380–0.0404 | — / — |
| writes / indexed-changing / Full / ordinary | 0.0358–0.0374 / 0.0344–0.0375 | 0.0473–0.0596 / 0.0438–0.0544 | — / — |
| writes / plain-delete / Full / ordinary | 0.0380–0.0407 / 0.0369–0.3058 | 0.0453–0.0487 / 0.0460–0.0805 | — / — |
| writes / indexed-delete / Full / ordinary | 0.0408–0.1430 / 0.0410–0.0431 | 0.0515–0.0659 / 0.0494–0.0538 | — / — |
| writes / generated-expression-partial / Full / ordinary | 0.0359–0.4346 / 0.0363–0.0383 | 0.0468–0.0859 / 0.0455–0.0476 | — / — |
| writes / partial-membership / Full / ordinary | 0.0355–0.0371 / 0.0357–0.0386 | 0.0453–0.0501 / 0.0452–0.0520 | — / — |
| writes / trigger-audit / Full / ordinary | 0.0347–0.0383 / 0.0370–0.0385 | 0.0444–0.0459 / 0.0432–0.0469 | — / — |
| writes / fk-cascade / Full / ordinary | 0.0605–0.1048 / 0.0691–0.0917 | 0.0644–0.0784 / 0.0711–0.0803 | — / — |
| writes / fk-empty / Full / ordinary | 0.0396–0.0499 / 0.0398–0.0430 | 0.0438–0.0507 / 0.0450–0.0501 | — / — |
| writes / fk-composite-parent / Full / ordinary | 0.0344–0.0383 / 0.0320–0.0337 | 0.0399–0.0465 / 0.0390–0.0430 | — / — |
| writes / plain / Full / prepared | 0.0304–0.0327 / 0.0307–0.0322 | 0.0349–0.0381 / 0.0360–0.0388 | — / — |
| writes / indexed-unchanged / Full / prepared | 0.0305–0.0326 / 0.0310–0.0780 | 0.0363–0.0379 / 0.0373–0.0700 | — / — |
| writes / indexed-changing / Full / prepared | 0.0349–0.0359 / 0.0344–0.0363 | 0.0388–0.0412 / 0.0440–0.0474 | — / — |
| writes / plain-delete / Full / prepared | 0.0359–0.0407 / 0.0349–0.0370 | 0.0390–0.0472 / 0.0392–0.0419 | — / — |
| writes / indexed-delete / Full / prepared | 0.0374–0.0412 / 0.0382–0.0420 | 0.0428–0.0487 / 0.0450–0.0495 | — / — |
| writes / generated-expression-partial / Full / prepared | 0.0342–0.0362 / 0.0344–0.0361 | 0.0407–0.0442 / 0.0410–0.0437 | — / — |
| writes / partial-membership / Full / prepared | 0.0345–0.0358 / 0.0349–0.0364 | 0.0404–0.0438 / 0.0408–0.0472 | — / — |
| writes / trigger-audit / Full / prepared | 0.0349–0.0377 / 0.0350–0.0358 | 0.0423–0.0441 / 0.0414–0.0442 | — / — |
| writes / fk-cascade / Full / prepared | 0.0541–0.1128 / 0.0586–0.0966 | 0.0619–0.0703 / 0.0636–0.0677 | — / — |
| writes / fk-empty / Full / prepared | 0.0359–0.0383 / 0.0356–0.1098 | 0.0416–0.0437 / 0.0428–0.0669 | — / — |
| writes / fk-composite-parent / Full / prepared | 0.0299–0.0328 / 0.0302–0.0348 | 0.0360–0.0379 / 0.0369–0.0411 | — / — |
| fts4 / fts4 / fts4_request1 / NORMAL | 0.7007–0.8949 / 0.7190–2.6502 | 1.0669–1.9898 / 2.0386–3.1401 | — / — |
| fts4 / fts4 / fts4_request16 / NORMAL | 1.1780–1.2949 / 1.1720–1.3340 | 3.7030–5.0458 / 3.5132–5.2345 | — / — |
| fts4 / fts4 / fts4_complete16 / NORMAL | 1.4643–1.8801 / 1.5051–1.8867 | 16.7068–22.9010 / 16.4705–22.6162 | — / — |
| fts4 / fts4 / fts4_optimize / NORMAL | 1.3218–2.0430 / 1.3296–1.6274 | 10.4655–17.0128 / 12.0158–17.7603 | — / — |
| retained / extensions / phrase_cold_limit | 0.1770–0.1970 / 0.1930–0.2160 | 0.2203–0.2796 / 0.2341–0.3021 | 0.0000 / 0.0000 |
| retained / extensions / phrase_cold_complete | 1.6880–1.8860 / 1.7590–1.9180 | 3.9487–4.0970 / 3.9040–4.0820 | 0.0000 / 0.0000 |
| retained / extensions / phrase_warm_history | 0.4660–1.2060 / 0.4740–0.4910 | 0.4142–0.4825 / 0.4328–0.5056 | 0.0000 / 0.0000 |
| default-retained / extensions / phrase_cold_limit | 0.2340–0.2960 / 0.3700–0.4220 | 0.4068–0.5115 / 0.3742–0.5520 | 0.0000 / 0.0000 |
| default-retained / extensions / phrase_cold_complete | 2.1790–2.3950 / 1.8100–1.9790 | 17.5954–20.4546 / 18.6518–20.1949 | 0.0000 / 0.0000 |
| default-retained / extensions / phrase_warm_history | 0.5360–0.5770 / 0.4720–0.6520 | 1.2051–1.3585 / 1.1254–1.4880 | 0.0000 / 0.0000 |

## Retained movements requiring disposition

Every >5% increase in both pairs is retained below, including preparation. A >10% flag means investigation is required; a targeted follow-up does not replace these original cohort rows. See the completion report for source attribution, follow-ups and unresolved limits.

| Cohort | Scenario | Current × | Managed time change % | Native-ratio change % | Prepare change % | >10% flag |
| --- | --- | ---: | ---: | ---: | ---: | --- |
| layers-default | numeric-mixed / 1000 / 256 / 16777216 | 3.096 / 3.153 | -0.4 / 0.1 | 4.2 / 0.5 | 13.2 / 12.5 | yes |
| layers-default | numeric-point / 1000 / 256 / 16777216 | 2.030 / 2.185 | 1.4 / 0.0 | -4.2 / 0.0 | 5.4 / 29.1 | 5–10% |
| layers-default | sort-full / 10000 / 256 / 16777216 | 1.549 / 1.436 | 13.3 / 0.5 | 12.8 / 5.5 | -1.5 / -1.1 | 5–10% |
| layers-default | rtree-broad / 10000 / 256 / 16777216 | 1.266 / 1.250 | -0.4 / -2.7 | 0.7 / -0.9 | 28.1 / 15.4 | yes |
| layers-default | rtree-limit / 10000 / 256 / 16777216 | 0.951 / 0.940 | 0.0 / -11.8 | 3.6 / -0.5 | 6.7 / 15.9 | 5–10% |
| spill | sort-ascending / 1000 / 256 / 65536 | 2.786 / 2.908 | 6.1 / 17.8 | 4.5 / 4.9 | -1.0 / 6.4 | 5–10% |
| tiny | rtree-limit / 1000 / 256 / 1024 | 1.533 / 1.503 | 6.0 / 5.8 | 2.9 / 0.0 | 0.9 / 3.4 | 5–10% |
| reads | derived / 1000 / 0 / 16777216 | 4.750 / 4.547 | 1.1 / -9.6 | 0.0 / -11.0 | 8.0 / 6.1 | 5–10% |
| reads | miss-join / 10000 / 0 / 16777216 | 0.864 / 0.884 | -0.8 / 2.2 | 0.3 / 2.7 | 5.1 / 7.8 | 5–10% |
| default | check-unaffected / 1000 / 0 / 16777216 | 13.114 / 12.608 | 6.2 / 1.7 | 7.8 / 10.8 | 0.1 / -0.6 | 5–10% |
| default | between / 10000 / 0 / 16777216 | 4.838 / 4.571 | 21.3 / 5.3 | 19.5 / 0.3 | 5.2 / 5.1 | 5–10% |
| qualification | m1-codecs-values / integer_affinity_utf8 | 0.732 / 0.780 | 6.2 / 9.2 | 2.5 / 9.7 | — / — | 5–10% |
| qualification | m1-codecs-values / declared_affinity_integer | 0.875 / 0.795 | -0.0 / 14.3 | 25.0 / 13.6 | — / — | yes |
| qualification | m1-codecs-values / declared_affinity_numeric | 1.037 / 1.127 | 9.0 / 14.3 | 7.5 / 14.0 | — / — | 5–10% |
| qualification | m3-pager / growing_wal_3000_commits / FULL / native-default | 1.088 / 1.061 | 103.8 / -4.8 | 112.4 / 126.9 | — / — | yes |
| qualification | m4-btree / insert_3000_single_transaction / NORMAL | 0.957 / 1.029 | 1.9 / 9.1 | 6.1 / 7.5 | — / — | 5–10% |
| qualification | m5-prepare / first_statement_long_tail / held_read / preencoded_utf8 | 2.805 / 2.898 | 6.9 / 8.9 | 10.4 / 14.0 | — / — | yes |
| qualification | m6-execution / prepared_narrow_scan_unordered | 1.133 / 1.075 | 12.3 / 0.5 | 13.4 / 6.4 | — / — | 5–10% |
| qualification | m6-execution / sparse_parameter_name_and_index | 0.379 / 0.421 | 7.4 / 11.9 | 10.8 / 34.4 | — / — | yes |
| qualification | m7-maintenance / add_nullable_column_128_rows / NORMAL | 1.007 / 0.964 | 8.1 / 5.8 | 6.0 / 1.1 | — / — | 5–10% |
| qualification | sql / batched_insert / NORMAL | 1.198 / 1.202 | 7.4 / 1.5 | 7.1 / 5.9 | — / — | 5–10% |
| qualification | extensions / fts5 / term / memory / one batch transaction | 2.846 / 2.852 | 3.9 / 2.4 | 5.1 / 6.1 | — / — | 5–10% |
| qualification | fts-lookup / common-limit-none | 1.853 / 2.131 | 8.0 / 31.7 | 8.0 / 11.4 | — / — | 5–10% |
| qualification | parity-functions / json_filtered_key / execute | 2.955 / 2.911 | 5.9 / 7.2 | 4.4 / 7.3 | — / — | 5–10% |
| qualification | parity-maintenance / generated_transfer_small_pages | 1.613 / 1.640 | 13.1 / -7.2 | 6.3 / 6.4 | — / — | 5–10% |
| retained | maintenance / rebuild_1024_to_4096 / NORMAL | 1.740 / 2.048 | -2.1 / -6.4 | 23.1 / 34.8 | — / — | yes |
| retained | maintenance / rebuild_1024_to_4096 / FULL | 2.091 / 1.803 | 22.4 / 3.9 | 42.5 / 15.5 | — / — | yes |
| retained | extensions / phrase_cold_limit | 1.208 / 1.256 | -47.7 / 16.2 | 6.0 / 5.6 | — / — | 5–10% |
| retained | extensions / written_managed_reverse | 0.907 / 1.117 | 219.0 / 33.7 | -7.8 / 1.9 | — / — | yes |
| retained | extensions / written_managed_no_index_seek | 1.334 / 1.286 | 81.3 / 124.5 | 2.1 / 3.7 | — / — | yes |
| retained | extensions / written_managed_no_index_reverse | 1.231 / 1.191 | 108.8 / 150.9 | 15.3 / -2.8 | — / — | yes |
| retained | extensions / fts5_large_insert | 3.877 / 3.611 | -4.2 / -6.9 | 31.4 / 6.6 | — / — | 5–10% |
| retained | coverage / eight_readers_one_writer_NORMAL | 1.928 / 2.833 | 5.6 / 14.1 | 29.6 / 66.8 | — / — | yes |
| default-retained | extensions / not_cold_complete | 1.796 / 1.772 | -10.1 / -11.5 | 16.0 / 9.8 | — / — | 5–10% |
| default-retained | extensions / prefix_cold_limit | 0.625 / 0.653 | -10.5 / -31.7 | 13.5 / 8.4 | — / — | 5–10% |
| default-retained | extensions / prefix_cold_complete | 1.731 / 1.679 | 5.5 / -5.7 | 21.8 / 14.3 | — / — | yes |
| default-retained | extensions / fts4_lookup_"alpha beta" | 13.601 / 13.691 | -2.7 / -2.6 | 114.5 / 20.8 | — / — | yes |
| default-retained | extensions / fts4_external_large_insert | 4.039 / 3.334 | 24.9 / -2.1 | 26.6 / 9.5 | — / — | 5–10% |
| default-retained | extensions / skewed5_point | 1.616 / 1.634 | 6.3 / 20.1 | 5.8 / 26.0 | — / — | 5–10% |
| default-retained | extensions / skewed5_changing | 1.528 / 1.623 | 8.8 / 9.0 | -6.4 / -6.3 | — / — | 5–10% |
| default-retained | coverage / blob_write_64k_NORMAL | 1.248 / 1.483 | 9.3 / 5.0 | -2.5 / 18.2 | — / — | 5–10% |
| default-retained | coverage / blob_write_64k_FULL | 1.514 / 1.727 | 5.2 / 11.2 | -13.1 / 10.4 | — / — | 5–10% |
| startup8 | extensions / phrase_cold_limit | 2.344 / 1.753 | 7.8 / 6.3 | 12.2 / 0.3 | — / — | 5–10% |
| startup8 | extensions / fts5_large_update | 8.175 / 8.639 | -12.7 / -10.9 | 8.0 / 10.2 | — / — | 5–10% |
| startup8 | coverage / blob_write_64k_NORMAL | 1.854 / 2.252 | 4.9 / 11.6 | 9.0 / 42.2 | — / — | 5–10% |
| startup8 | coverage / eight_readers_one_writer_NORMAL | 3.806 / 3.558 | 58.2 / 25.2 | 84.8 / 23.2 | — / — | yes |
| front-default | json-changing / 1000 / 0 / 16777216 | 1.776 / 1.746 | 14.4 / 13.0 | 14.1 / 11.9 | -0.3 / -5.5 | yes |
| writes | fk-composite-parent / Full / prepared | 1.193 / 1.234 | -12.5 / 7.0 | 10.5 / 6.7 | — / — | 5–10% |
| fts4 | fts4 / fts4_optimize / NORMAL | 10.660 / 10.437 | 10.3 / 6.0 | 6.9 / 5.7 | — / — | 5–10% |
