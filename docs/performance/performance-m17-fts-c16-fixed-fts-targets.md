# M17 FTS fixed targets: m17-fts-c16-fixed

Slowdown is managed/native median elapsed time. Both unrounded ratios must be
strictly below the threshold. Supplemental/default populations stay separate.

Measured 57 of 57 assigned original misses; full run population: 448.

Target closure also requires the independent m17-fts-c16-qualification history.

## M17.6: 5/34 measured targets below 2×

| Scenario | Before × | Current × | Managed change % | Allocation B/op before → current | Confirmation × |
| --- | ---: | ---: | ---: | ---: | ---: |
| extensions / fts4 / term / memory / one batch transaction | 2.019 / 2.032 | 1.922 / 1.884 | -6.9 / -7.1 | 6259 / 6259 → 5443 / 5443 | 1.874 / 1.892 |
| extensions / fts4 / prefix / memory / one batch transaction | 3.389 / 3.448 | 3.393 / 3.390 | -1.7 / -0.1 | 80724 / 80724 → 79908 / 79908 | 3.387 / 3.379 |
| extensions / fts4 / prefix-indexed / memory / one batch transaction | 2.171 / 2.255 | 1.901 / 1.882 | -14.1 / -15.2 | 6563 / 6563 → 5747 / 5747 | 1.926 / 1.931 |
| extensions / fts4 / rowid-point / memory / one batch transaction | 5.199 / 5.082 | 4.016 / 4.123 | -23.8 / -19.1 | 4928 / 4928 → 3456 / 3456 | 3.938 / 3.903 |
| extensions / fts4 / snippet / memory / one batch transaction | 3.674 / 3.796 | 2.481 / 2.514 | -34.1 / -33.9 | 2017600 / 2017600 → 984782 / 984782 | 2.510 / 2.449 |
| extensions / fts5 / term / memory / one batch transaction | 2.701 / 2.801 | 2.579 / 2.558 | -7.0 / -7.3 | 9460 / 9460 → 8644 / 8644 | 2.547 / 2.521 |
| extensions / fts5 / phrase / memory / one batch transaction | 2.985 / 2.884 | 2.783 / 2.847 | -4.2 / -3.2 | 102548 / 102548 → 101732 / 101732 | 2.799 / 2.796 |
| extensions / fts5 / prefix / memory / one batch transaction | 2.989 / 2.907 | 2.787 / 2.802 | -5.5 / -3.6 | 80940 / 80940 → 80124 / 80124 | 2.766 / 2.800 |
| extensions / fts5 / prefix-indexed / memory / one batch transaction | 2.974 / 3.015 | 2.732 / 2.651 | -8.7 / -9.4 | 10148 / 10148 → 9332 / 9332 | 2.715 / 2.692 |
| extensions / fts5 / rowid-point / memory / one batch transaction | 4.073 / 4.166 | 2.997 / 3.144 | -27.1 / -23.9 | 4832 / 4832 → 3392 / 3392 | 3.062 / 3.007 |
| extensions / fts5 / snippet / memory / one batch transaction | 3.181 / 3.231 | 1.755 / 1.781 | -45.1 / -44.5 | 1660730 / 1660730 → 1410312 / 1410312 | 1.714 / 1.614 |
| fts-lookup / rare-small | 2.957 / 3.487 | 2.738 / 3.041 | -14.0 / -1.1 | 51704 / 51704 → 50392 / 50392 | 2.478 / 3.014 |
| fts-lookup / rare-cold | 3.082 / 2.629 | 2.872 / 2.900 | -1.3 / 3.8 | 68720 / 68720 → 67384 / 67384 | 3.029 / 3.053 |
| fts-lookup / absent-cold | 2.405 / 2.771 | 2.775 / 2.688 | -2.8 / -3.0 | 61240 / 61240 → 59904 / 59904 | 2.875 / 2.429 |
| fts-lookup / common-cold | 4.154 / 4.271 | 3.618 / 3.463 | -14.1 / -14.2 | 1833616 / 1833616 → 1832280 / 1832280 | 3.577 / 3.585 |
| fts-lookup / common-warm | 2.500 / 2.612 | 2.449 / 2.338 | -6.7 / -7.1 | 42529 / 42529 → 41702 / 41702 | 2.394 / 2.477 |
| fts-lookup / phrase-cold | 2.517 / 2.171 | 2.127 / 1.843 | -24.2 / -15.1 | 88504 / 88504 → 87120 / 87120 | 1.950 / 2.185 |
| fts-lookup / common-large-cold | 4.328 / 4.377 | 3.666 / 3.570 | -14.0 / -13.9 | 4090936 / 4090936 → 4093696 / 4093696 | 3.805 / 3.784 |
| fts-lookup / common-large-warm | 2.628 / 2.584 | 2.453 / 2.325 | -6.1 / -5.8 | 87758 / 87758 → 86931 / 86931 | 2.450 / 2.470 |
| fts-lookup / common-limit | 2.052 / 2.200 | 2.063 / 2.154 | -16.8 / 10.7 | 67520 / 67520 → 66160 / 66160 | 2.392 / 2.161 |
| fts-lookup / boolean-cold | 2.333 / 2.417 | 2.033 / 2.496 | -12.9 / 7.6 | 92120 / 92120 → 90424 / 90424 | 2.738 / 2.467 |
| fts-lookup / prefix-cold | 2.896 / 3.725 | 3.305 / 3.283 | -11.3 / -36.7 | 153376 / 153376 → 152040 / 152040 | 3.504 / 3.164 |
| fts-lookup / prefix-indexed | 4.172 / 4.360 | 3.724 / 3.366 | -13.0 / -19.4 | 1835848 / 1835848 → 1834824 / 1834824 | 3.419 / 3.558 |
| fts-lookup / detail-none | 2.767 / 2.841 | 2.606 / 2.725 | 0.5 / -9.7 | 60464 / 60464 → 59128 / 59128 | 2.594 / 2.276 |
| fts-lookup / detail-column | 2.719 / 2.783 | 2.769 / 2.919 | 1.8 / -6.8 | 62488 / 62488 → 61152 / 61152 | 2.641 / 2.594 |
| fts-lookup / common-limit-none | 1.848 / 1.700 | 1.831 / 1.617 | -7.3 / -4.9 | 93448 / 93448 → 92016 / 92016 | 1.633 / 1.657 |
| fts-lookup / common-limit-column | 2.035 / 2.009 | 1.932 / 1.922 | -9.2 / -4.3 | 67360 / 67360 → 66000 / 66000 | 1.830 / 1.878 |
| fts-lookup / common-limit-offset | 3.806 / 3.836 | 3.313 / 3.296 | -17.1 / -16.4 | 2893856 / 2893856 → 2892496 / 2892496 | 3.368 / 3.310 |
| fts-lookup / common-limit-rowid | 2.657 / 2.703 | 2.281 / 2.214 | -11.3 / -20.8 | 82984 / 82984 → 81496 / 81496 | 2.071 / 2.271 |
| fts-lookup / common-limit-desc | 2.329 / 2.619 | 2.570 / 2.461 | -2.7 / -8.9 | 106200 / 106200 → 104840 / 104840 | 2.209 / 2.323 |
| fts-lookup / common-desc-column | 2.400 / 2.259 | 2.397 / 2.477 | -0.1 / 2.8 | 103368 / 103368 → 102008 / 102008 | 2.106 / 2.142 |
| fts-lookup / common-desc-scan | 2.783 / 2.835 | 2.642 / 2.493 | -9.4 / -9.4 | 7529056 / 7529056 → 7527696 / 7527696 | 2.522 / 2.614 |
| fts-lookup / common-desc-multilevel | 2.297 / 2.386 | 2.397 / 2.400 | 1.0 / 0.6 | 62872 / 62872 → 61512 / 61512 | 2.366 / 2.176 |
| fts-lookup / common-desc-no-index | 2.102 / 2.304 | 2.200 / 2.096 | -3.1 / -10.7 | 294672 / 294672 → 293312 / 293312 | 2.169 / 2.048 |

## M17.7: 1/18 measured targets below 2×

| Scenario | Before × | Current × | Managed change % | Allocation B/op before → current | Confirmation × |
| --- | ---: | ---: | ---: | ---: | ---: |
| extensions / fts4 / insert / memory / one batch transaction | 4.755 / 4.885 | 4.271 / 4.138 | -11.8 / -11.7 | 5567 / 5567 → 4829 / 4829 | 4.317 / 4.184 |
| extensions / fts4 / delete / memory / one batch transaction | 4.028 / 4.111 | 3.712 / 3.704 | -7.8 / -8.8 | 8280 / 8280 → 6807 / 6807 | 3.754 / 3.662 |
| extensions / fts4 / wal-update-commits / WAL/NORMAL / one commit per operation | 2.022 / 1.999 | 1.929 / 1.947 | -3.0 / -4.6 | 71638 / 71638 → 68928 / 68928 | 2.114 / 1.963 |
| extensions / fts5 / insert / memory / one batch transaction | 8.843 / 8.782 | 7.260 / 7.284 | -19.2 / -18.3 | 5738 / 5738 → 4890 / 4890 | 7.272 / 7.219 |
| extensions / fts5 / delete / memory / one batch transaction | 5.939 / 6.249 | 5.632 / 5.718 | -7.4 / -8.0 | 8198 / 8198 → 6757 / 6757 | 5.669 / 5.625 |
| fts-maintenance / delete-batch / memory | 2.341 / 2.324 | 2.043 / 2.072 | -15.1 / -11.6 | 6093 / 6093 → 4652 / 4652 | 1.986 / 1.999 |
| fts-maintenance / update-batch / memory | 7.346 / 7.452 | 6.714 / 6.762 | -10.4 / -8.0 | 14706 / 14706 → 12937 / 12937 | 6.621 / 6.700 |
| fts-maintenance / insert-commits / memory | 2.202 / 2.144 | 2.124 / 2.085 | -5.5 / -4.6 | 50172 / 50172 → 44404 / 44404 | 2.064 / 2.056 |
| fts-maintenance / update-commits / memory | 2.453 / 2.354 | 2.251 / 2.216 | -9.0 / -7.2 | 61465 / 61465 → 53929 / 53929 | 2.189 / 2.204 |
| fts-maintenance / delete-commits / memory | 2.066 / 1.996 | 1.913 / 1.927 | -7.8 / -4.2 | 14168 / 14168 → 12391 / 12391 | 1.905 / 1.888 |
| fts-maintenance / delete-threshold / memory | 3.360 / 3.324 | 2.943 / 2.815 | -11.8 / -14.9 | 10786 / 10794 → 9352 / 9352 | 2.902 / 3.915 |
| fts-maintenance / detail-none / memory | 2.370 / 2.315 | 2.187 / 2.205 | -8.2 / -6.0 | 60568 / 60568 → 53032 / 53032 | 2.197 / 2.178 |
| fts-maintenance / detail-column / memory | 2.395 / 2.353 | 2.197 / 2.207 | -8.0 / -6.2 | 61465 / 61465 → 53929 / 53929 | 2.203 / 2.168 |
| fts-maintenance / wal-update-batch / WAL/NORMAL | 4.821 / 4.696 | 4.117 / 4.271 | -14.9 / -11.7 | 14758 / 14758 → 12988 / 12988 | 4.174 / 4.299 |
| fts-maintenance / wal-update-batch / WAL/FULL | 4.524 / 4.545 | 4.007 / 4.122 | -12.2 / -10.2 | 14758 / 14758 → 12988 / 12988 | 4.046 / 4.019 |
| fts-lookup / contentless-deleted | 2.835 / 2.944 | 2.825 / 2.750 | -6.2 / -17.0 | 78248 / 78248 → 76912 / 76912 | 2.710 / 2.853 |
| fts-lookup / common-limit-deleted | 2.750 / 2.608 | 2.208 / 2.717 | -25.9 / 0.0 | 98432 / 98432 → 97072 / 97072 | 2.150 / 2.348 |
| fts-lookup / common-desc-deleted | 2.552 / 2.394 | 2.410 / 2.456 | -11.3 / 2.6 | 137112 / 137112 → 135752 / 135752 | 2.444 / 2.441 |

## M17.8: 0/5 measured targets below 2×

| Scenario | Before × | Current × | Managed change % | Allocation B/op before → current | Confirmation × |
| --- | ---: | ---: | ---: | ---: | ---: |
| fts-merge / complete-16 / WAL/NORMAL | 2.449 / 2.425 | 2.365 / 2.307 | -3.9 / -6.4 | 10968416 / 10968416 → 10921360 / 10921360 | 2.409 / 2.392 |
| fts-merge / optimize / WAL/NORMAL | 2.595 / 2.336 | 2.485 / 2.242 | -7.0 / -4.4 | 5706072 / 5706072 → 5703224 / 5703224 | 2.428 / 2.523 |
| fts-merge / default-inserts-normal / WAL/NORMAL | 5.484 / 5.582 | 5.169 / 4.837 | -4.3 / -11.0 | 238494 / 238494 → 236641 / 236669 | 5.312 / 5.110 |
| fts-merge / default-inserts-full / WAL/FULL | 3.390 / 3.559 | 3.379 / 3.266 | -4.4 / -6.8 | 238470 / 238473 → 236673 / 236659 | 3.493 / 3.540 |
| fts-merge / crisis-inserts / WAL/NORMAL | 5.693 / 5.638 | 5.556 / 5.518 | -4.8 / -8.9 | 472112 / 472112 → 470842 / 470842 | 5.452 / 5.544 |

## Complete measured population

| Threshold | Before | Current |
| --- | ---: | ---: |
| below1.0x | 76 | 82 |
| below1.2x | 156 | 173 |
| below1.6x | 233 | 254 |
| below2.0x | 286 | 329 |
| below5.0x | 437 | 439 |

Repeated >10% managed-time or ratio flags: 4.
These require attribution; a count alone does not waive a regression.

Raw paired summary (`benchmarks/results/m17-fts-c16-fixed-summary.json`)
