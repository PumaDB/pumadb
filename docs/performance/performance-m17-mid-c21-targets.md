# M17.3–M17.5: all 32 assigned original targets

[Implementation and source comparison](performance-m17-execution.md).

Engine `9de6f61882d2d278b219e2acb2e522518b7a3e36458f8e309e0927649240a5b8`. The fixed-reference qualification and immediate C12-anchor runs each retain two native/managed process pairs. The 448 threshold counts below use the fixed-reference qualification; target closure conservatively requires both candidate histories to pass. Original M16 targets are never removed or replaced.

| Cumulative threshold, both unrounded pairs | Current / 448 | Fresh fixed control / 448 |
| --- | ---: | ---: |
| <1× | 71 | 77 |
| <1.2× | 167 | 159 |
| <1.6× | 252 | 231 |
| <2× | 328 | 284 |
| <5× | 439 | 438 |

| Owner | Assigned | Passed in both complete histories | Remaining |
| --- | ---: | ---: | ---: |
| M17.3 | 8 | 8 | 0 |
| M17.4 | 12 | 9 | 3 |
| M17.5 | 12 | 3 | 9 |

Ratios use unrounded data for classification. Allocation is bytes per complete measured operation; a query operation consumes and resets the whole statement. Absolute batch medians, operation counts, all samples, allocation and available GC fields are retained in the machine-readable report (`benchmarks/results/m17-mid-c21-execution-summary.json`).

| Owner / scenario | Before: immediate C12 × | Candidate: C12-anchor pair × | Candidate: fixed-reference pair × | Managed time change vs C12 % | Allocated B/op before → after (pair 1) | Gate |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| M17.3 · m5-prepare · first_statement_long_tail / held_read / preencoded_utf8 | 2.598 / 2.643 | 1.105 / 1.129 | 1.138 / 1.122 | -58.2 / -55.8 | 21,608 → 1,641 | pass |
| M17.3 · m5-prepare · first_statement_long_tail / autocommit / preencoded_utf8 | 2.551 / 2.608 | 1.139 / 1.138 | 1.155 / 1.184 | -56.7 / -56.0 | 21,608 → 1,641 | pass |
| M17.3 · m5-prepare · first_statement_late_unicode_tail / held_read / preencoded_utf8 | 2.548 / 2.606 | 1.175 / 1.141 | 1.140 / 1.133 | -56.2 / -56.3 | 21,616 → 1,641 | pass |
| M17.3 · m5-prepare · first_statement_late_unicode_tail / autocommit / preencoded_utf8 | 2.539 / 2.548 | 1.151 / 1.134 | 1.119 / 1.154 | -56.4 / -56.1 | 21,616 → 1,641 | pass |
| M17.3 · m5-prepare · first_statement_long_tail_read_sql / held_read / preencoded_utf8 / full SQL materialized | 2.642 / 2.657 | 1.140 / 1.200 | 1.173 / 1.170 | -57.9 / -56.6 | 21,608 → 1,641 | pass |
| M17.3 · m5-prepare · first_statement_long_tail_read_sql / autocommit / preencoded_utf8 / full SQL materialized | 2.551 / 2.650 | 1.154 / 1.162 | 1.190 / 1.171 | -56.2 / -56.8 | 21,608 → 1,641 | pass |
| M17.3 · m5-prepare · first_statement_quoted_semicolon_tail / held_read / preencoded_utf8 | 3.447 / 3.436 | 1.304 / 1.324 | 1.318 / 1.301 | -62.3 / -62.2 | 21,472 → 1,528 | pass |
| M17.3 · m5-prepare · first_statement_quoted_semicolon_tail / autocommit / preencoded_utf8 | 3.332 / 3.341 | 1.318 / 1.330 | 1.313 / 1.355 | -59.8 / -61.0 | 21,472 → 1,528 | pass |
| M17.5 · queries · sort_top100 / execute | 2.572 / 2.641 | 1.978 / 1.921 | 1.980 / 1.993 | -23.5 / -27.5 | 89,320 → 23,616 | pass |
| M17.5 · queries · join / execute | 2.744 / 2.743 | 2.248 / 2.186 | 2.270 / 2.235 | -18.3 / -19.8 | 267,872 → 126,976 | open |
| M17.5 · queries · left_join / execute | 4.324 / 4.311 | 2.405 / 2.198 | 2.333 / 2.317 | -47.4 / -49.4 | 74,752 → 17,792 | open |
| M17.5 · queries · covering_range / execute | 2.196 / 2.299 | 1.803 / 1.788 | 1.832 / 1.717 | -4.9 / -29.7 | 7,032 → 5,784 | pass |
| M17.5 · queries · expression_index / execute | 2.320 / 2.224 | 1.806 / 1.905 | 1.906 / 1.874 | -22.9 / -5.6 | 13,848 → 9,656 | pass |
| M17.5 · queries · partial_index / execute | 2.686 / 2.716 | 2.019 / 2.042 | 2.069 / 1.908 | -23.1 / -25.2 | 51,552 → 4,280 | open |
| M17.5 · queries · or_in / execute | 3.452 / 3.528 | 2.007 / 1.957 | 1.991 / 1.975 | -43.6 / -36.8 | 47,160 → 29,008 | open |
| M17.5 · queries · correlated_subquery / execute | 2.224 / 2.210 | 2.002 / 2.106 | 2.102 / 2.092 | -5.5 / -4.2 | 249,600 → 244,456 | open |
| M17.5 · queries · derived_table / execute | 2.402 / 2.342 | 2.254 / 2.225 | 2.261 / 2.357 | -7.4 / -9.2 | 35,952 → 35,952 | open |
| M17.5 · queries · union_all / execute | 2.948 / 2.881 | 2.803 / 2.741 | 2.721 / 2.732 | -12.6 / -8.9 | 10,016 → 8,544 | open |
| M17.4 · builtins · format_real / execute | 2.323 / 2.252 | 1.999 / 1.978 | 1.954 / 1.930 | -13.8 / -13.7 | 1,266,360 → 110,024 | pass |
| M17.4 · builtins · json_construct / execute | 1.791 / 1.740 | 1.661 / 1.684 | 1.777 / 1.675 | -4.5 / -4.2 | 819,200 → 819,200 | pass |
| M17.4 · builtins · jsonb_construct / execute | 2.516 / 2.541 | 1.213 / 1.234 | 1.256 / 1.210 | -52.6 / -51.3 | 1,490,936 → 819,200 | pass |
| M17.4 · builtins · json_mutate / execute | 2.113 / 2.138 | 1.921 / 1.910 | 1.919 / 1.923 | -11.4 / -11.0 | 2,184,568 → 2,184,568 | pass |
| M17.4 · builtins · jsonb_mutate / execute | 2.038 / 2.034 | 1.917 / 1.902 | 1.957 / 1.902 | -7.0 / -5.0 | 1,468,248 → 1,468,248 | pass |
| M17.4 · builtins · json_patch / execute | 2.749 / 2.757 | 1.936 / 1.872 | 1.942 / 1.930 | -30.2 / -30.6 | 3,410,096 → 1,270,520 | pass |
| M17.4 · builtins · json_pretty / execute | 2.018 / 2.020 | 1.949 / 1.903 | 1.957 / 1.941 | -4.1 / -6.0 | 121,384 → 121,360 | pass |
| M17.4 · builtins · json_window / execute | 2.233 / 2.150 | 1.653 / 1.613 | 1.607 / 1.624 | -26.4 / -26.0 | 120,448 → 97,512 | pass |
| M17.4 · builtins · json_each / execute | 2.692 / 2.700 | 2.561 / 2.484 | 2.405 / 2.369 | -10.0 / -10.5 | 57,744 → 57,736 | open |
| M17.4 · builtins · jsonb_each / execute | 2.514 / 2.432 | 2.119 / 2.343 | 2.400 / 2.270 | 1.1 / -8.9 | 3,752 → 3,752 | open |
| M17.4 · builtins · pragma_tables / execute | 2.576 / 2.512 | 1.336 / 1.417 | 1.410 / 1.407 | -45.7 / -43.6 | 10,568 → 6,544 | pass |
| M17.5 · parity-functions · median_covering_filtered / execute | 2.474 / 2.443 | 2.590 / 2.254 | 2.303 / 2.235 | 4.9 / -8.2 | 12,512 → 12,120 | open |
| M17.5 · parity-functions · median_index_range / execute | 2.135 / 2.116 | 2.000 / 1.904 | 1.999 / 1.963 | -10.8 / -6.0 | 6,208 → 6,128 | open |
| M17.4 · parity-functions · json_filtered_key / execute | 2.881 / 2.928 | 2.741 / 2.738 | 2.692 / 2.741 | -4.4 / -6.6 | 1,110,912 → 1,110,904 | open |

Complete populations: 448 fixed-reference scenarios (`docs/performance/performance-m17-mid-c21-qualification-scenarios.md`), 448 immediate-anchor scenarios (`docs/performance/performance-m17-mid-c21-anchor-scenarios.md`). Supplemental populations and default-runtime histories retain separate denominators in the [qualification overview](performance-m17-mid-c21-overview.md).
