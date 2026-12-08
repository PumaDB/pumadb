# M16.6–M16.10 measured overview

Slowdown is managed median / pinned native SQLite median. Paired values retain the reversed run order; positive managed change means slower. Counts are cumulative and require both unrounded ratios strictly below each threshold. Cohorts overlap in workload coverage and must not be summed into one denominator.

| Cohort | Cases | Before <1.2 / <1.6 / <2× | Current <1.2 / <1.6 / <2× | Repeated >10% time / ratio / prepare flags |
| --- | ---: | ---: | ---: | ---: |
| layers (`docs/performance/performance-m16-execution-c24-layers.md`) | 70 | 4 / 14 / 23 | 11 / 25 / 39 | 1 / 1 / 1 |
| layers-default (`docs/performance/performance-m16-execution-c24-layers-default.md`) | 70 | 6 / 15 / 24 | 14 / 26 / 38 | 0 / 0 / 6 |
| spill (`docs/performance/performance-m16-execution-c24-spill.md`) | 15 | 0 / 1 / 1 | 3 / 3 / 6 | 0 / 0 / 0 |
| tiny (`docs/performance/performance-m16-execution-c24-tiny.md`) | 21 | 1 / 1 / 3 | 1 / 2 / 7 | 0 / 0 / 0 |
| overflow (`docs/performance/performance-m16-execution-c24-overflow.md`) | 6 | 1 / 2 / 2 | 1 / 2 / 2 | 0 / 0 / 0 |
| rtree-scale (`docs/performance/performance-m16-execution-c24-rtree-scale.md`) | 6 | 0 / 1 / 2 | 2 / 2 / 4 | 0 / 0 / 0 |
| rtree-zero (`docs/performance/performance-m16-execution-c24-rtree-zero.md`) | 6 | 0 / 1 / 1 | 1 / 3 / 4 | 0 / 0 / 0 |
| rtree-tiny (`docs/performance/performance-m16-execution-c24-rtree-tiny.md`) | 6 | 0 / 1 / 1 | 1 / 3 / 4 | 0 / 0 / 0 |
| reads (`docs/performance/performance-m16-execution-c24-reads.md`) | 74 | 14 / 16 / 21 | 14 / 16 / 21 | 1 / 1 / 1 |
| default (`docs/performance/performance-m16-execution-c24-default.md`) | 74 | 14 / 14 / 18 | 14 / 14 / 16 | 1 / 2 / 0 |
| wal (`docs/performance/performance-m16-execution-c24-wal.md`) | 12 | 0 / 11 / 12 | 0 / 11 / 12 | 0 / 0 / 0 |
| [qualification](performance-m16-execution-c24-qualification-scenarios.md) | 448 | 157 / 229 / 282 | 154 / 232 / 285 | 1 / 4 / 0 |
| retained (`docs/performance/performance-m16-execution-c24-retained.md`) | 120 | 28 / 42 / 60 | 24 / 42 / 63 | 0 / 3 / 0 |
| default-retained (`docs/performance/performance-m16-execution-c24-default-retained.md`) | 68 | 14 / 25 / 34 | 17 / 25 / 36 | 3 / 0 / 0 |
| startup8 (`docs/performance/performance-m16-execution-c24-startup8.md`) | 8 | 0 / 0 / 1 | 0 / 0 / 1 | 0 / 0 / 0 |
| UTF-8 (`docs/performance/performance-m16-execution-c24-UTF-8.md`) | 6 | 1 / 2 / 2 | 1 / 3 / 3 | 0 / 0 / 0 |
| UTF-16le (`docs/performance/performance-m16-execution-c24-UTF-16le.md`) | 6 | 1 / 2 / 2 | 1 / 2 / 2 | 0 / 0 / 0 |
| UTF-16be (`docs/performance/performance-m16-execution-c24-UTF-16be.md`) | 6 | 1 / 2 / 2 | 1 / 2 / 2 | 0 / 0 / 0 |

## Original 448 families

| Family | Cases | Current <1.2 / <1.6 / <2× | Below / crossing / above 1.2× | Native slowdown range × |
| --- | ---: | ---: | ---: | ---: |
| m1-codecs | 1 | 1 / 1 / 1 | 1 / 0 / 0 | 0.498–0.511 |
| m1-codecs-representative | 12 | 6 / 10 / 11 | 6 / 0 / 6 | 0.482–2.574 |
| m1-codecs-records | 16 | 16 / 16 / 16 | 16 / 0 / 0 | 0.473–1.095 |
| m1-codecs-values | 27 | 24 / 27 / 27 | 24 / 1 / 2 | 0.427–1.346 |
| m1-codecs-comparisons | 1 | 1 / 1 / 1 | 1 / 0 / 0 | 1.011–1.047 |
| m1-codecs-checksums | 12 | 10 / 12 / 12 | 10 / 0 / 2 | 0.732–1.350 |
| m2-vfs | 10 | 6 / 6 / 7 | 6 / 0 / 4 | 0.964–59.473 |
| m3-pager-basic | 5 | 1 / 3 / 5 | 1 / 0 / 4 | 1.077–1.861 |
| m3-savepoints | 1 | 1 / 1 / 1 | 1 / 0 / 0 | 0.229–0.233 |
| m3-pager | 13 | 8 / 10 / 13 | 8 / 1 / 4 | 0.565–1.854 |
| m4-btree | 6 | 4 / 5 / 6 | 4 / 0 / 2 | 0.543–1.661 |
| m4-indexes | 1 | 0 / 1 / 1 | 0 / 0 / 1 | 1.397–1.412 |
| m4-indexes-owned | 1 | 1 / 1 / 1 | 1 / 0 / 0 | 1.115–1.132 |
| m5-prepare | 44 | 11 / 31 / 36 | 11 / 4 / 29 | 0.617–3.457 |
| m6-execution | 7 | 7 / 7 / 7 | 7 / 0 / 0 | 0.327–1.143 |
| m7-dml | 10 | 10 / 10 / 10 | 10 / 0 / 0 | 0.905–1.183 |
| m7-dml-long | 7 | 5 / 7 / 7 | 5 / 2 / 0 | 0.998–1.201 |
| m7-maintenance | 5 | 5 / 5 / 5 | 5 / 0 / 0 | 0.330–1.104 |
| sql | 6 | 4 / 6 / 6 | 4 / 1 / 1 | 1.029–1.454 |
| queries | 38 | 4 / 6 / 13 | 4 / 0 / 34 | 0.529–7.756 |
| builtins | 60 | 4 / 12 / 22 | 4 / 1 / 55 | 0.987–9.983 |
| api | 14 | 4 / 8 / 11 | 4 / 0 / 10 | 0.288–3.170 |
| extensions | 39 | 1 / 13 / 16 | 1 / 0 / 38 | 0.839–8.919 |
| fts-maintenance | 12 | 0 / 0 / 2 | 0 / 0 / 12 | 1.684–7.510 |
| fts-lookup | 49 | 13 / 13 / 22 | 13 / 0 / 36 | 0.180–4.539 |
| fts-merge | 11 | 0 / 4 / 5 | 0 / 2 / 9 | 0.959–6.120 |
| parity-functions | 28 | 6 / 10 / 13 | 6 / 1 / 21 | 0.634–9.377 |
| parity-maintenance | 12 | 1 / 6 / 8 | 1 / 1 / 10 | 1.141–2.670 |

Ranges include labelled ownership and subsystem diagnostics; they are not workload-weighted overall speedups.

## New execution scenarios at 10k rows

| Scenario | Before × | Current × | Managed elapsed change % | Before → current B/op |
| --- | ---: | ---: | ---: | ---: |
| numeric-small | 2.572 / 2.512 | 2.699 / 2.727 | 6.8 / 4.8 | 562776 / 562776 → 562800 / 562800 |
| numeric-very-long | 1.565 / 1.561 | 1.524 / 1.532 | -3.6 / -3.4 | 567832 / 567832 → 564912 / 564912 |
| numeric-long | 2.103 / 2.098 | 1.813 / 1.827 | -13.0 / -13.6 | 563352 / 563352 → 563416 / 563416 |
| numeric-dense | 2.225 / 2.202 | 1.872 / 1.929 | -15.7 / -15.0 | 563352 / 563352 → 563416 / 563416 |
| numeric-sparse | 3.949 / 3.929 | 4.387 / 4.387 | 11.0 / 11.7 | 16344 / 16344 → 16408 / 16408 |
| numeric-mixed | 2.195 / 2.172 | 2.050 / 2.181 | -7.4 / -3.1 | 691128 / 691128 → 691176 / 691176 |
| numeric-point | 1.632 / 1.506 | 1.440 / 1.518 | -11.8 / -3.1 | 0 / 0 → 0 / 0 |
| group-low | 3.935 / 3.979 | 0.903 / 0.997 | -77.3 / -75.2 | 10999896 / 10999896 → 17496 / 17496 |
| group-high | 4.395 / 4.394 | 4.370 / 4.408 | -0.8 / 0.8 | 21865838 / 21865838 → 21865858 / 21865870 |
| group-expression | 4.034 / 3.987 | 1.200 / 1.201 | -70.8 / -69.8 | 10996794 / 10996792 → 15848 / 15848 |
| group-mixed | 3.390 / 3.396 | 3.570 / 3.418 | 5.1 / 1.7 | 12599564 / 12599562 → 12599581 / 12599584 |
| group-desc | 18.955 / 18.515 | 1.587 / 1.513 | -91.7 / -91.4 | 10356432 / 10356432 → 11024 / 11024 |
| group-range | 12.060 / 11.801 | 1.648 / 1.589 | -86.7 / -86.6 | 5178184 / 5178184 → 7264 / 7264 |
| window-control | 1.225 / 1.225 | 1.159 / 1.208 | -0.1 / -1.0 | 8591863 / 8591863 → 8591871 / 8591871 |
| sort-ascending | 3.574 / 3.708 | 3.702 / 3.952 | 2.1 / 7.4 | 32072 / 32072 → 23384 / 23384 |
| sort-descending | 3.108 / 3.170 | 2.677 / 2.743 | -16.6 / -13.6 | 2170472 / 2170472 → 23384 / 23384 |
| sort-ties | 3.291 / 3.269 | 3.280 / 3.599 | 0.6 / 9.1 | 73328 / 73328 → 23384 / 23384 |
| sort-mixed | 2.671 / 2.695 | 2.695 / 3.015 | 4.2 / 12.1 | 200488 / 200488 → 151192 / 151192 |
| sort-expression | 2.912 / 3.011 | 2.959 / 3.156 | -1.7 / 5.7 | 121592 / 121592 → 23480 / 23480 |
| sort-hidden | 3.046 / 3.163 | 3.214 / 3.360 | 1.5 / 7.6 | 90080 / 90080 → 90104 / 90104 |
| sort-offset | 2.842 / 2.931 | 2.874 / 2.996 | -2.1 / 2.6 | 280640 / 280640 → 64568 / 64568 |
| sort-wide | 2.699 / 2.834 | 2.802 / 2.872 | 2.2 / 4.3 | 2918912 / 2918912 → 2826648 / 2826648 |
| sort-full | 1.825 / 1.843 | 1.808 / 1.836 | -0.3 / 1.4 | 2426104 / 2426104 → 2426128 / 2426128 |
| rtree-selective | 1.828 / 1.801 | 1.659 / 1.732 | -3.4 / -4.9 | 6712 / 6712 → 4616 / 4616 |
| rtree-empty | 1.989 / 1.947 | 1.838 / 1.954 | -2.3 / 7.0 | 3136 / 3136 → 3024 / 3024 |
| rtree-broad | 2.282 / 2.355 | 1.619 / 1.557 | -31.6 / -33.4 | 2717656 / 2717656 → 563080 / 563080 |
| rtree-limit | 3.934 / 3.966 | 1.267 / 1.305 | -66.1 / -65.7 | 19616 / 19616 → 3080 / 3080 |
| rtree-coordinates | 1.275 / 1.275 | 0.997 / 0.992 | -21.9 / -20.8 | 3997912 / 3997912 → 1843336 / 1843336 |
| rtree-aux-control | 2.182 / 2.127 | 2.065 / 2.135 | 0.9 / 3.7 | 3752 / 3752 → 3344 / 3344 |
| record-length | 1.202 / 1.269 | 0.696 / 0.685 | -45.3 / -43.7 | 2800000 / 2800000 → 0 / 0 |
| record-type | 1.338 / 1.325 | 0.821 / 0.801 | -39.2 / -40.4 | 2800000 / 2800000 → 0 / 0 |
| record-projection | 2.841 / 2.869 | 3.076 / 3.103 | 4.7 / 5.1 | 562832 / 562832 → 562856 / 562856 |
| record-owned | 1.296 / 1.302 | 1.320 / 1.319 | 1.0 / 1.0 | 3682896 / 3682896 → 3682920 / 3682920 |
| record-set | 2.070 / 2.067 | 1.360 / 1.370 | -33.7 / -35.1 | 8904 / 8904 → 6080 / 6080 |
| record-set-limit | 3.321 / 3.519 | 2.204 / 2.323 | -37.2 / -36.8 | 7336 / 7336 → 4432 / 4432 |

## Preparation and latency contracts

These 10k untiered observations separate fresh prepare/finalize, first returned row and complete consumption. Cold measurements are one observation per fresh process/history, not a statistically qualified startup median. The complete raw reports retain all seven timing and allocation samples, default-runtime counterparts and early-reset checks.

| Scenario | Current prepare slowdown × | Managed first row ms | Managed complete query ms | Cold before → current ms |
| --- | ---: | ---: | ---: | ---: |
| numeric-small | 2.580 / 2.612 | 0.0030 / 0.0031 | 1.2703 / 1.2813 | 1.5472 / 1.6250 → 1.7574 / 1.8579 |
| numeric-very-long | 1.358 / 1.311 | 0.0041 / 0.0041 | 4.4886 / 4.4768 | 4.6078 / 4.6345 → 4.5193 / 4.4679 |
| numeric-long | 2.694 / 2.817 | 0.0032 / 0.0033 | 1.5023 / 1.5116 | 1.8162 / 1.8405 → 1.4677 / 1.4668 |
| numeric-dense | 2.929 / 3.004 | 0.0032 / 0.0032 | 1.5775 / 1.6032 | 1.8670 / 1.9012 → 1.5177 / 1.5380 |
| numeric-sparse | 2.875 / 3.016 | 0.0057 / 0.0056 | 0.7847 / 0.7882 | 0.8154 / 0.7715 → 0.7187 / 0.7610 |
| numeric-mixed | 2.362 / 2.421 | 0.0007 / 0.0008 | 1.5707 / 1.6478 | 1.7810 / 1.7692 → 1.8010 / 1.8724 |
| numeric-point | 1.989 / 2.021 | 0.0002 / 0.0002 | 0.0003 / 0.0003 | 0.0108 / 0.0097 → 0.0090 / 0.0090 |
| group-low | 3.344 / 3.295 | 1.0349 / 1.1429 | 1.0375 / 1.1455 | 4.5406 / 4.3761 → 1.1154 / 1.1825 |
| group-high | 3.251 / 3.204 | 3.0091 / 3.1228 | 8.4546 / 8.5605 | 7.7754 / 7.6217 → 7.9131 / 7.6499 |
| group-expression | 2.971 / 3.110 | 1.5179 / 1.5564 | 1.5208 / 1.5594 | 5.1972 / 5.2060 → 1.5610 / 1.5763 |
| group-mixed | 3.113 / 3.046 | 3.6606 / 3.4415 | 6.9574 / 6.6992 | 6.5193 / 6.5952 → 6.4875 / 6.4907 |
| group-desc | 3.425 / 3.413 | 0.0338 / 0.0336 | 0.3257 / 0.3296 | 3.6319 / 3.5613 → 0.4404 / 0.4790 |
| group-range | 3.061 / 3.069 | 0.0432 / 0.0434 | 0.2108 / 0.2117 | 1.2189 / 1.2038 → 0.2137 / 0.2153 |
| window-control | 1.646 / 1.692 | 4.9289 / 4.9006 | 5.4329 / 5.3973 | 4.8527 / 4.8027 → 5.6022 / 8.3875 |
| sort-ascending | 1.999 / 2.047 | 0.8113 / 0.8648 | 0.8162 / 0.8697 | 0.8501 / 0.8667 → 0.8673 / 0.9390 |
| sort-descending | 2.073 / 2.032 | 1.9712 / 2.0309 | 1.9765 / 2.0358 | 3.5659 / 3.4720 → 1.9954 / 2.0467 |
| sort-ties | 1.919 / 1.923 | 0.8497 / 0.9178 | 0.8546 / 0.9227 | 0.8639 / 0.8646 → 0.8757 / 0.9096 |
| sort-mixed | 1.928 / 1.968 | 0.6552 / 0.7078 | 0.6602 / 0.7126 | 0.7659 / 0.7403 → 0.7592 / 0.8309 |
| sort-expression | 2.274 / 2.118 | 0.9700 / 1.0340 | 0.9750 / 1.0388 | 1.0763 / 1.1135 → 1.1302 / 1.1291 |
| sort-hidden | 2.226 / 2.258 | 0.8946 / 0.9564 | 0.8988 / 0.9607 | 0.8937 / 0.9118 → 0.9375 / 1.0210 |
| sort-offset | 2.063 / 2.017 | 1.0268 / 1.0802 | 1.0320 / 1.0853 | 1.0883 / 1.0940 → 1.0541 / 1.1094 |
| sort-wide | 2.204 / 2.156 | 1.0829 / 1.1347 | 1.1104 / 1.1623 | 1.0924 / 1.0987 → 1.0901 / 1.1382 |
| sort-full | 2.045 / 2.086 | 2.3869 / 2.4264 | 2.8385 / 2.8966 | 2.7854 / 2.7860 → 2.6946 / 2.7726 |
| rtree-selective | 3.520 / 3.574 | 0.0010 / 0.0010 | 0.0034 / 0.0033 | 0.0201 / 0.0199 → 0.0190 / 0.0190 |
| rtree-empty | 2.762 / 2.729 | 0.0008 / 0.0009 | 0.0009 / 0.0009 | 0.0021 / 0.0023 → 0.0023 / 0.0024 |
| rtree-broad | 3.057 / 2.938 | 0.0009 / 0.0009 | 0.8731 / 0.8606 | 1.3160 / 1.2876 → 1.1055 / 1.1339 |
| rtree-limit | 2.927 / 2.912 | 0.0007 / 0.0007 | 0.0009 / 0.0009 | 0.0050 / 0.0047 → 0.0030 / 0.0025 |
| rtree-coordinates | 3.198 / 3.277 | 0.0010 / 0.0013 | 1.4114 / 1.4183 | 2.0955 / 1.9823 → 1.4662 / 1.4830 |
| rtree-aux-control | 3.080 / 3.103 | 0.0008 / 0.0009 | 0.0011 / 0.0011 | 0.0268 / 0.0256 → 0.0256 / 0.0286 |
| record-length | 3.481 / 3.420 | 0.0028 / 0.0027 | 0.8687 / 0.9061 | 1.6641 / 1.7002 → 0.9502 / 0.9362 |
| record-type | 3.263 / 3.226 | 0.0026 / 0.0026 | 0.7460 / 0.7444 | 1.6748 / 1.3615 → 0.8071 / 0.7418 |
| record-projection | 2.428 / 2.412 | 0.0033 / 0.0031 | 1.2043 / 1.2431 | 1.2085 / 1.1882 → 1.1768 / 1.2033 |
| record-owned | 2.446 / 2.458 | 0.0042 / 0.0040 | 3.7144 / 3.7449 | 3.7119 / 3.7808 → 3.7013 / 3.6472 |
| record-set | 2.369 / 2.440 | 0.0027 / 0.0026 | 0.0035 / 0.0034 | 0.0234 / 0.0276 → 0.0211 / 0.0207 |
| record-set-limit | 2.359 / 2.327 | 0.0026 / 0.0026 | 0.0029 / 0.0030 | 0.0101 / 0.0120 → 0.0087 / 0.0087 |

## Retained movements requiring disposition

Every >5% increase in both pairs is retained below, including preparation. A >10% flag means investigation is required; a targeted follow-up does not replace these original cohort rows. See the completion report for source attribution, follow-ups and unresolved limits.

| Cohort | Scenario | Current × | Managed time change % | Native-ratio change % | Prepare change % | >10% flag |
| --- | --- | ---: | ---: | ---: | ---: | --- |
| layers | numeric-sparse / 1000 / 256 / 16777216 | 3.364 / 3.386 | 6.4 / 6.4 | 6.5 / 6.0 | 4.2 / 0.9 | 5–10% |
| layers | numeric-point / 1000 / 256 / 16777216 | 1.526 / 1.637 | -10.6 / 152.4 | -9.8 / -4.1 | 11.6 / 22.8 | yes |
| layers | numeric-dense / 10000 / 256 / 16777216 | 1.872 / 1.929 | -15.7 / -15.0 | -15.9 / -12.4 | 5.4 / 5.6 | 5–10% |
| layers | numeric-sparse / 10000 / 256 / 16777216 | 4.387 / 4.387 | 11.0 / 11.7 | 11.1 / 11.7 | 2.9 / 0.6 | yes |
| layers | sort-hidden / 10000 / 256 / 16777216 | 3.214 / 3.360 | 1.5 / 7.6 | 5.5 / 6.2 | -5.2 / 0.5 | 5–10% |
| layers | record-projection / 10000 / 256 / 16777216 | 3.076 / 3.103 | 4.7 / 5.1 | 8.3 / 8.1 | -2.4 / -0.1 | 5–10% |
| layers-default | numeric-long / 1000 / 256 / 16777216 | 1.367 / 1.394 | -35.9 / -28.0 | -34.8 / -27.3 | 31.9 / 8.9 | 5–10% |
| layers-default | numeric-dense / 1000 / 256 / 16777216 | 2.063 / 1.812 | -24.3 / -26.6 | -23.4 / -26.6 | 16.6 / 46.7 | yes |
| layers-default | group-low / 1000 / 256 / 16777216 | 1.316 / 1.286 | -38.0 / -41.0 | -38.2 / -40.1 | 61.7 / 78.5 | yes |
| layers-default | group-high / 1000 / 256 / 16777216 | 2.486 / 2.523 | -3.4 / -6.7 | -5.3 / -6.9 | 42.3 / 30.5 | yes |
| layers-default | window-control / 1000 / 256 / 16777216 | 0.924 / 0.862 | 15.5 / 5.9 | 14.9 / 5.0 | 3.7 / 5.9 | 5–10% |
| layers-default | sort-offset / 1000 / 256 / 16777216 | 1.780 / 1.796 | 5.9 / 6.9 | 7.3 / 7.0 | 0.7 / 3.8 | 5–10% |
| layers-default | rtree-aux-control / 1000 / 256 / 16777216 | 3.646 / 3.577 | 3.9 / 10.4 | 10.5 / 5.1 | -5.1 / -1.3 | 5–10% |
| layers-default | record-length / 1000 / 256 / 16777216 | 0.947 / 0.939 | -52.6 / -54.5 | -50.0 / -56.0 | 17.1 / 18.0 | yes |
| layers-default | record-type / 1000 / 256 / 16777216 | 1.186 / 1.176 | 4.3 / 1.7 | 0.6 / -3.6 | 18.5 / 19.9 | yes |
| layers-default | numeric-sparse / 10000 / 256 / 16777216 | 3.870 / 3.873 | 9.0 / 8.7 | 10.2 / 9.8 | 3.6 / 2.3 | 5–10% |
| layers-default | numeric-point / 10000 / 256 / 16777216 | 1.322 / 1.344 | -15.6 / -6.7 | -10.5 / -4.8 | 7.8 / 5.1 | 5–10% |
| layers-default | sort-ascending / 10000 / 256 / 16777216 | 3.208 / 3.244 | 9.3 / 8.5 | 7.6 / 8.6 | 1.9 / -1.4 | 5–10% |
| layers-default | sort-ties / 10000 / 256 / 16777216 | 2.891 / 2.896 | 9.9 / 7.6 | 9.3 / 8.0 | 1.0 / -0.5 | 5–10% |
| layers-default | record-length / 10000 / 256 / 16777216 | 0.640 / 0.617 | -52.8 / -51.7 | -52.6 / -53.4 | 13.1 / 11.5 | yes |
| spill | group-high / 1000 / 256 / 65536 | 14.006 / 13.942 | 1.5 / 2.8 | 0.9 / 0.4 | 5.3 / 6.2 | 5–10% |
| rtree-scale | rtree-aux-control / 100000 / 0 / 16777216 | 2.166 / 2.277 | 12.1 / 8.8 | 6.7 / 14.4 | -12.3 / -3.4 | 5–10% |
| reads | ordered-distinct / 1000 / 0 / 16777216 | 3.028 / 3.103 | 20.5 / 7.6 | 8.8 / 9.3 | -12.5 / 0.5 | 5–10% |
| reads | range / 10000 / 0 / 16777216 | 4.655 / 5.022 | -15.8 / 7.1 | -1.7 / 5.5 | 16.1 / 17.0 | yes |
| reads | between / 10000 / 0 / 16777216 | 4.837 / 5.062 | 18.3 / 22.7 | 20.2 / 22.7 | 3.8 / 5.1 | yes |
| reads | block-sort / 10000 / 0 / 16777216 | 1.564 / 1.625 | 3.8 / 10.7 | 8.2 / 10.0 | 2.1 / 4.9 | 5–10% |
| reads | partial-not-null / 10000 / 0 / 16777216 | 4.564 / 5.035 | 1.3 / 11.7 | 6.2 / 11.7 | 8.1 / 0.9 | 5–10% |
| reads | min / 10000 / 0 / 16777216 | 3.413 / 3.710 | 3.2 / 7.9 | 5.5 / 12.9 | 1.3 / 1.4 | 5–10% |
| reads | prefix-max / 10000 / 0 / 16777216 | 3.391 / 3.573 | 3.2 / 4.7 | 5.4 / 7.0 | 2.0 / 2.2 | 5–10% |
| default | check-unaffected / 1000 / 0 / 16777216 | 12.515 / 13.431 | 1.0 / 8.8 | 6.8 / 6.1 | -6.2 / -0.3 | 5–10% |
| default | check-affected / 1000 / 0 / 16777216 | 11.801 / 12.711 | -0.2 / 6.9 | 10.7 / 8.9 | -9.0 / 19.9 | 5–10% |
| default | count / 10000 / 0 / 16777216 | 2.009 / 2.049 | 1.4 / 5.6 | 22.6 / 10.3 | -4.6 / 3.0 | yes |
| default | clustered-count / 10000 / 0 / 16777216 | 2.739 / 2.176 | 51.6 / 18.2 | 53.4 / 16.8 | -1.5 / 1.7 | yes |
| default | topk-control / 10000 / 0 / 16777216 | 2.320 / 2.200 | 17.0 / 7.8 | 10.5 / 2.0 | -2.2 / 1.6 | 5–10% |
| qualification | m1-codecs-representative / original_6_7_byte_encode | 0.513 / 0.504 | 2.7 / 1.2 | 19.8 / 34.7 | — / — | yes |
| qualification | m1-codecs-values / decimal_affinity_utf16le | 1.141 / 1.197 | 16.7 / 8.9 | 10.0 / 7.9 | — / — | 5–10% |
| qualification | m1-codecs-values / declared_affinity_numeric | 1.121 / 1.012 | 14.0 / 0.1 | 20.8 / 5.3 | — / — | 5–10% |
| qualification | m3-pager-basic / page1_transaction_commits / FULL / checkpoint inclusive | 1.239 / 1.334 | 5.1 / 5.8 | 10.1 / 17.3 | — / — | yes |
| qualification | m7-maintenance / add_nullable_column_128_rows / NORMAL | 0.953 / 1.036 | 2.6 / 8.8 | 5.3 / 5.9 | — / — | 5–10% |
| qualification | queries / window_rank / execute | 1.635 / 1.546 | 11.5 / 9.4 | 6.8 / 6.7 | — / — | 5–10% |
| qualification | builtins / jsonb_extract / prepare | 3.032 / 3.116 | 6.4 / -2.3 | 5.7 / 7.5 | — / — | 5–10% |
| qualification | extensions / rtree / point / memory / one batch transaction | 2.336 / 2.403 | 6.0 / 4.2 | 6.3 / 7.4 | — / — | 5–10% |
| qualification | extensions / rtree / update / memory / one batch transaction | 0.839 / 0.850 | 6.1 / 6.6 | 5.2 / 7.5 | — / — | 5–10% |
| qualification | extensions / rtree / wal-update-batch / WAL/FULL / one batch transaction | 3.159 / 3.105 | 6.2 / 6.7 | 7.0 / 6.5 | — / — | 5–10% |
| qualification | extensions / fts5 / wal-update-commits / WAL/FULL / one commit per operation | 1.518 / 1.445 | 7.2 / 10.1 | 0.8 / 1.7 | — / — | 5–10% |
| qualification | fts-lookup / phrase-cold | 2.322 / 2.527 | 8.9 / 10.7 | 8.9 / 10.7 | — / — | 5–10% |
| qualification | fts-lookup / common-limit-column | 2.565 / 2.535 | 19.4 / 23.0 | 14.2 / 23.0 | — / — | yes |
| qualification | fts-lookup / common-limit-deleted | 2.712 / 2.600 | -0.3 / 11.2 | 7.7 / 16.0 | — / — | 5–10% |
| qualification | fts-lookup / common-limit-desc | 2.387 / 2.500 | 7.5 / 6.9 | 7.5 / 10.1 | — / — | 5–10% |
| qualification | fts-lookup / common-desc-none | 2.029 / 2.170 | 2.4 / 5.1 | 7.3 / 10.0 | — / — | 5–10% |
| qualification | fts-lookup / common-rowid-segments | 2.035 / 1.943 | -0.2 / -0.2 | 5.4 / 7.3 | — / — | 5–10% |
| qualification | fts-merge / step-none / WAL/NORMAL | 1.321 / 2.138 | 82.7 / 7.9 | -39.7 / 7.6 | — / — | 5–10% |
| qualification | fts-merge / step-tombstones / WAL/NORMAL | 1.769 / 1.867 | -54.4 / -3.4 | 44.1 / 10.2 | — / — | yes |
| qualification | parity-maintenance / vacuum_into_4096 | 2.376 / 2.397 | 5.9 / 1.1 | 7.0 / 18.0 | — / — | 5–10% |
| qualification | parity-maintenance / generated_transfer_small_pages | 1.625 / 1.682 | 3.9 / 7.2 | 6.1 / 13.0 | — / — | 5–10% |
| retained | extensions / not_warm_history | 1.037 / 1.049 | -17.5 / 11.6 | 12.4 / 21.7 | — / — | yes |
| retained | extensions / phrase_reverse_bound | 1.183 / 1.207 | -30.0 / 39.4 | 11.1 / 10.3 | — / — | yes |
| retained | extensions / written_managed_no_index_seek | 1.308 / 1.418 | 59.7 / -25.5 | 6.7 / 16.6 | — / — | 5–10% |
| retained | extensions / fts5_large_update | 5.469 / 5.496 | -5.5 / -2.1 | 12.1 / 10.5 | — / — | yes |
| retained | merge / request1 | 1.210 / 1.825 | 55.1 / -11.2 | 6.5 / 56.8 | — / — | 5–10% |
| default-retained | extensions / phrase_cold_limit | 1.358 / 1.801 | 117.7 / 14.3 | -25.4 / 10.8 | — / — | yes |
| default-retained | extensions / near_cold_limit | 1.086 / 1.135 | 89.5 / 69.5 | -7.5 / -8.2 | — / — | yes |
| default-retained | extensions / prefix_cold_limit | 0.746 / 0.638 | 19.2 / 24.9 | 10.6 / -6.3 | — / — | yes |
| default-retained | extensions / fts4_lookup_token19990 | 1.536 / 1.930 | 9.2 / 119.7 | 1.1 / 27.7 | — / — | 5–10% |
| default-retained | extensions / fts4_lookup_al* | 8.882 / 7.680 | 5.2 / 14.0 | -0.7 / -10.0 | — / — | 5–10% |
| default-retained | coverage / blob_write_64k_NORMAL | 1.425 / 1.314 | 7.0 / 5.0 | 1.1 / 0.7 | — / — | 5–10% |
| UTF-8 | record-type / 1000 / 0 / 16777216 | 1.373 / 1.367 | -43.0 / -41.5 | -41.4 / -41.5 | 9.8 / 6.8 | 5–10% |
| UTF-16le | record-type / 1000 / 0 / 16777216 | 2.789 / 2.806 | -36.7 / -32.1 | -38.5 / -32.9 | 6.7 / 5.1 | 5–10% |
