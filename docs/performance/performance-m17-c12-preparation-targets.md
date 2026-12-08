# M17 preparation: all 57 initial targets

Closure here means both original clean untiered prepare ratios below 2x. Default-runtime and regression gates also remain mandatory. Instrumented phases are attribution only, not acceptance. First execution is one complete validation run per process after plan extraction, including first-use JIT; it is not repeated throughput. Supplemental lifecycle measurements never expand the 448 denominator.

**22 / 57** pass the original <2× preparation ratios; **35 remain**.

| Family / scenario | Fresh control × | Current × | Managed µs/prepare | Time change % | Before → current B/prepare | Repeated execution × |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| queries / aggregate / prepare | 3.077 / 3.092 | 2.490 / 2.566 | 2.933 / 3.012 | -18.5 / -15.7 | 7432 / 7432 → 6920 / 6920 | 1.778 / 1.697 |
| queries / sort_top100 / prepare | 1.977 / 2.020 | 1.586 / 1.601 | 1.448 / 1.469 | -19.4 / -20.5 | 4576 / 4576 → 4280 / 4280 | 2.603 / 2.688 |
| queries / join / prepare | 7.623 / 7.578 | 4.206 / 3.976 | 5.798 / 5.494 | -44.5 / -47.7 | 15816 / 15816 → 13216 / 13216 | 2.726 / 2.771 |
| queries / left_join / prepare | 4.551 / 4.505 | 3.342 / 3.360 | 3.435 / 3.380 | -27.7 / -29.7 | 8024 / 8024 → 7336 / 7336 | 4.204 / 4.231 |
| queries / full_join / prepare | 3.658 / 3.745 | 2.589 / 2.537 | 3.445 / 3.373 | -26.9 / -28.7 | 8000 / 8000 → 7312 / 7312 | 1.640 / 1.603 |
| queries / distinct_collation / prepare | 1.965 / 2.048 | 1.592 / 1.586 | 1.181 / 1.186 | -20.8 / -21.4 | 4192 / 4192 → 3888 / 3888 | 1.011 / 0.991 |
| queries / covering_range / prepare | 2.372 / 2.311 | 1.751 / 1.698 | 2.172 / 2.210 | -27.2 / -26.0 | 5488 / 5488 → 5184 / 5184 | 2.160 / 2.173 |
| queries / expression_index / prepare | 2.263 / 2.395 | 1.904 / 1.857 | 1.350 / 1.348 | -19.0 / -20.1 | 4280 / 4280 → 3976 / 3976 | 2.233 / 2.352 |
| queries / partial_index / prepare | 2.747 / 2.828 | 1.993 / 1.998 | 1.795 / 1.780 | -27.3 / -28.0 | 4920 / 4920 → 4616 / 4616 | 2.746 / 2.749 |
| queries / or_in / prepare | 2.274 / 2.407 | 1.774 / 1.733 | 2.688 / 2.679 | -25.3 / -25.7 | 8880 / 8880 → 7896 / 7896 | 3.597 / 3.556 |
| queries / correlated_subquery / prepare | 3.594 / 3.610 | 2.817 / 2.887 | 3.724 / 3.937 | -24.3 / -20.3 | 10592 / 10592 → 9712 / 9712 | 2.785 / 2.722 |
| queries / derived_table / prepare | 3.119 / 3.124 | 2.635 / 2.752 | 4.774 / 5.016 | -20.6 / -15.5 | 12512 / 12512 → 11488 / 11488 | 2.340 / 2.257 |
| queries / union_all / prepare | 3.251 / 3.392 | 2.592 / 2.506 | 2.440 / 2.472 | -22.6 / -25.3 | 8840 / 8840 → 7800 / 7800 | 3.010 / 2.938 |
| queries / intersect / prepare | 2.093 / 2.193 | 1.653 / 1.646 | 2.417 / 2.493 | -23.4 / -25.0 | 8840 / 8840 → 7800 / 7800 | 0.524 / 0.533 |
| queries / cte_materialized / prepare | 3.186 / 3.346 | 2.492 / 2.484 | 7.584 / 7.471 | -24.6 / -25.4 | 20988 / 20988 → 19304 / 19304 | 1.701 / 1.720 |
| queries / recursive_cte / prepare | 3.171 / 3.218 | 2.687 / 2.786 | 3.999 / 4.111 | -17.3 / -15.3 | 13912 / 13912 → 13440 / 13440 | 1.267 / 1.259 |
| builtins / core_text / prepare | 3.470 / 3.256 | 2.157 / 2.170 | 2.625 / 2.661 | -37.8 / -38.6 | 7680 / 7680 → 6144 / 6144 | 1.025 / 1.016 |
| builtins / core_numeric / prepare | 3.473 / 3.414 | 2.270 / 2.197 | 2.851 / 2.931 | -36.9 / -38.4 | 7640 / 7640 → 6104 / 6104 | 1.239 / 1.214 |
| builtins / concat / prepare | 2.584 / 2.317 | 1.824 / 1.816 | 1.372 / 1.363 | -28.3 / -29.2 | 4216 / 4216 → 3616 / 3616 | 1.028 / 1.034 |
| builtins / unicode / prepare | 3.521 / 3.225 | 2.353 / 2.352 | 2.795 / 2.744 | -31.4 / -33.2 | 7760 / 7760 → 6328 / 6328 | 1.429 / 1.424 |
| builtins / format_integer / prepare | 2.754 / 2.489 | 1.880 / 1.925 | 1.282 / 1.268 | -29.3 / -31.9 | 4104 / 4104 → 3504 / 3504 | 1.502 / 1.515 |
| builtins / format_real / prepare | 2.377 / 2.109 | 1.734 / 1.723 | 1.462 / 1.517 | -27.4 / -23.5 | 4392 / 4392 → 3792 / 3792 | 2.302 / 2.268 |
| builtins / date_parse / prepare | 2.448 / 2.174 | 1.710 / 1.711 | 2.048 / 1.958 | -28.2 / -31.9 | 6584 / 6584 → 5672 / 5672 | 1.532 / 1.574 |
| builtins / date_format / prepare | 2.149 / 1.945 | 1.658 / 1.638 | 1.446 / 1.426 | -25.9 / -24.6 | 5048 / 5048 → 4448 / 4448 | 1.126 / 1.137 |
| builtins / date_diff / prepare | 2.514 / 2.232 | 1.764 / 1.766 | 1.725 / 1.744 | -27.9 / -28.4 | 5944 / 5944 → 5056 / 5056 | 1.225 / 1.223 |
| builtins / json_text_extract / prepare | 2.828 / 2.564 | 1.732 / 1.784 | 1.636 / 1.624 | -34.3 / -35.0 | 4800 / 4800 → 3888 / 3888 | 1.761 / 1.799 |
| builtins / jsonb_extract / prepare | 3.104 / 2.570 | 1.932 / 1.869 | 1.624 / 1.626 | -39.8 / -40.3 | 4824 / 4824 → 3912 / 3912 | 1.521 / 1.543 |
| builtins / json_construct / prepare | 2.797 / 2.593 | 1.872 / 1.846 | 1.818 / 1.876 | -34.5 / -34.0 | 5832 / 5832 → 4920 / 4920 | 1.724 / 1.756 |
| builtins / jsonb_construct / prepare | 2.704 / 2.517 | 1.804 / 1.834 | 1.833 / 1.856 | -33.3 / -32.4 | 5192 / 5192 → 4280 / 4280 | 2.585 / 2.554 |
| builtins / json_validate / prepare | 3.369 / 3.175 | 2.098 / 2.167 | 2.039 / 2.076 | -37.1 / -37.5 | 5480 / 5480 → 4256 / 4256 | 1.614 / 1.609 |
| builtins / json5 / prepare | 2.475 / 2.371 | 1.769 / 1.804 | 1.640 / 1.679 | -28.8 / -27.5 | 5624 / 5624 → 4736 / 4736 | 1.244 / 1.209 |
| builtins / json_mutate / prepare | 3.030 / 2.800 | 2.005 / 2.007 | 2.015 / 1.987 | -32.7 / -34.9 | 5496 / 5496 → 4584 / 4584 | 2.128 / 2.126 |
| builtins / jsonb_mutate / prepare | 3.141 / 2.697 | 1.928 / 1.986 | 2.011 / 2.039 | -38.4 / -33.9 | 5568 / 5568 → 4656 / 4656 | 2.025 / 2.073 |
| builtins / json_patch / prepare | 2.559 / 2.361 | 1.877 / 1.919 | 1.120 / 1.115 | -29.9 / -30.3 | 4008 / 4008 → 3408 / 3408 | 2.761 / 2.800 |
| builtins / json_insert_array / prepare | 2.981 / 2.728 | 1.953 / 1.944 | 1.877 / 1.917 | -36.8 / -35.3 | 5424 / 5424 → 4512 / 4512 | 1.971 / 1.965 |
| builtins / json_pretty / prepare | 4.005 / 3.519 | 2.623 / 2.677 | 1.825 / 1.832 | -33.3 / -33.4 | 5984 / 5984 → 4888 / 4888 | 2.046 / 2.052 |
| builtins / json_aggregate / prepare | 2.740 / 2.636 | 2.328 / 2.361 | 3.757 / 3.754 | -13.2 / -13.8 | 8128 / 8128 → 7616 / 7616 | 1.796 / 1.841 |
| builtins / jsonb_aggregate / prepare | 2.795 / 2.569 | 2.360 / 2.337 | 3.753 / 3.730 | -20.4 / -23.3 | 8160 / 8160 → 7648 / 7648 | 1.840 / 1.901 |
| builtins / json_each / prepare | 9.641 / 8.748 | 5.055 / 5.153 | 6.574 / 6.518 | -47.2 / -48.7 | 17953 / 17953 → 13048 / 13048 | 2.684 / 2.719 |
| builtins / json_tree / prepare | 8.526 / 7.981 | 4.914 / 5.027 | 6.458 / 6.490 | -41.4 / -42.4 | 17105 / 17105 → 12648 / 12648 | 1.715 / 1.640 |
| builtins / jsonb_each / prepare | 4.580 / 4.392 | 3.694 / 3.683 | 2.533 / 2.480 | -21.0 / -24.0 | 6696 / 6696 → 6264 / 6264 | 2.439 / 2.472 |
| builtins / jsonb_tree / prepare | 4.888 / 4.293 | 3.626 / 3.618 | 2.502 / 2.470 | -25.7 / -24.4 | 6696 / 6696 → 6264 / 6264 | 1.917 / 1.966 |
| builtins / pragma_tables / prepare | 2.760 / 2.496 | 2.129 / 2.210 | 2.301 / 2.307 | -19.4 / -19.9 | 6200 / 6200 → 5936 / 5936 | 2.559 / 2.584 |
| builtins / pragma_indexes / prepare | 4.029 / 3.800 | 2.981 / 3.012 | 3.370 / 3.341 | -26.8 / -27.1 | 7752 / 7752 → 7320 / 7320 | 1.454 / 1.492 |
| parity-functions / math_numeric / prepare | 3.564 / 3.623 | 2.269 / 2.222 | 3.624 / 3.666 | -37.1 / -36.9 | 9416 / 9416 → 7256 / 7256 | 1.170 / 1.229 |
| parity-functions / math_transcendental / prepare | 3.505 / 3.415 | 2.168 / 2.142 | 3.142 / 3.224 | -40.3 / -36.7 | 8752 / 8752 → 6904 / 6904 | 1.444 / 1.355 |
| parity-functions / median_unsorted / prepare | 3.821 / 3.860 | 2.970 / 3.004 | 1.643 / 1.680 | -23.1 / -20.9 | 5032 / 5032 → 4256 / 4256 | 1.151 / 1.150 |
| parity-functions / median_table_scan / prepare | 3.498 / 3.530 | 2.813 / 2.890 | 1.408 / 1.464 | -21.5 / -19.2 | 4136 / 4136 → 3464 / 3464 | 1.311 / 1.369 |
| parity-functions / median_covering_filtered / prepare | 3.409 / 3.468 | 2.740 / 2.679 | 2.188 / 2.212 | -28.1 / -20.6 | 5528 / 5528 → 4752 / 4752 | 2.551 / 2.483 |
| parity-functions / median_distinct / prepare | 3.451 / 3.443 | 2.596 / 2.614 | 1.679 / 1.745 | -24.1 / -20.0 | 5056 / 5056 → 4280 / 4280 | 1.047 / 1.066 |
| parity-functions / median_expression / prepare | 3.647 / 3.568 | 3.015 / 3.030 | 2.956 / 3.017 | -18.3 / -15.4 | 7280 / 7280 → 6600 / 6600 | 1.894 / 1.966 |
| parity-functions / median_index_range / prepare | 3.586 / 3.532 | 2.759 / 2.833 | 2.045 / 2.049 | -20.4 / -18.3 | 5192 / 5192 → 4520 / 4520 | 2.155 / 2.189 |
| parity-functions / aggregate_covering_control / prepare | 4.152 / 4.050 | 3.349 / 3.322 | 3.145 / 3.144 | -19.5 / -17.8 | 7512 / 7512 → 6712 / 6712 | 1.377 / 1.467 |
| parity-functions / percentiles_unsorted / prepare | 4.146 / 4.151 | 3.474 / 3.475 | 3.853 / 3.936 | -15.8 / -15.6 | 8016 / 8016 → 7216 / 7216 | 0.708 / 0.720 |
| parity-functions / percentiles_grouped / prepare | 3.111 / 3.115 | 2.603 / 2.592 | 3.198 / 3.221 | -16.2 / -14.3 | 7224 / 7224 → 6688 / 6688 | 0.881 / 0.882 |
| parity-functions / percentiles_sliding_128 / prepare | 1.876 / 1.869 | 1.585 / 1.606 | 4.178 / 4.229 | -15.0 / -15.1 | 10152 / 10152 → 9480 / 9480 | 0.725 / 0.743 |
| parity-functions / json_filtered_key / prepare | 9.179 / 9.124 | 4.978 / 4.929 | 5.239 / 5.341 | -46.6 / -47.4 | 15978 / 15978 → 11528 / 11528 | 2.867 / 2.913 |

## Phase attribution

Instrumented recurring phases exclude the first occurrence of each SQL text. These totals include instrumentation overhead. Rank within this diagnostic; do not subtract them from clean timings.

| Scenario | Largest recurring phase | Before → current µs | Before → current B | Second recurring phase | Current µs |
| --- | --- | ---: | ---: | --- | ---: |
| queries / cte_materialized / prepare | name-resolution | 2.988 → 2.746 | 4507 → 4816 | query-binding | 2.222 |
| builtins / json_each / prepare | name-resolution | 3.270 → 2.942 | 4190 → 2720 | loop-planning | 2.868 |
| builtins / json_tree / prepare | name-resolution | 3.170 → 2.690 | 4013 → 2544 | loop-planning | 2.400 |
| queries / join / prepare | loop-planning | 8.295 → 3.817 | 10496 → 8112 | name-resolution | 1.424 |
| parity-functions / json_filtered_key / prepare | name-resolution | 2.711 → 2.289 | 3950 → 2480 | loop-planning | 2.277 |
| queries / derived_table / prepare | query-binding | 2.566 → 1.783 | 4472 → 3672 | name-resolution | 1.645 |
| parity-functions / percentiles_sliding_128 / prepare | name-resolution | 2.545 → 2.058 | 3549 → 3232 | tokenize-grammar-parameters | 1.278 |
| queries / recursive_cte / prepare | name-resolution | 2.351 → 1.954 | 5428 → 5312 | query-binding | 1.217 |
| queries / correlated_subquery / prepare | query-binding | 2.980 → 2.165 | 5032 → 4408 | name-resolution | 1.585 |
| parity-functions / percentiles_unsorted / prepare | query-binding | 2.469 → 1.946 | 4240 → 3904 | name-resolution | 1.313 |
| builtins / json_aggregate / prepare | query-binding | 2.036 → 1.654 | 3280 → 3128 | name-resolution | 1.488 |
| builtins / jsonb_aggregate / prepare | query-binding | 2.038 → 1.606 | 3280 → 3128 | name-resolution | 1.475 |
| parity-functions / math_numeric / prepare | name-resolution | 3.313 → 1.399 | 2120 → 288 | query-binding | 1.158 |
| queries / full_join / prepare | query-binding | 2.988 → 1.689 | 3648 → 2896 | name-resolution | 1.316 |
| queries / left_join / prepare | query-binding | 3.001 → 1.761 | 3648 → 2896 | name-resolution | 1.315 |
| builtins / pragma_indexes / prepare | name-resolution | 1.840 → 1.680 | 2273 → 2232 | query-binding | 1.135 |
| parity-functions / math_transcendental / prepare | name-resolution | 2.961 → 1.238 | 1848 → 288 | tokenize-grammar-parameters | 0.914 |
| parity-functions / percentiles_grouped / prepare | query-binding | 1.905 → 1.493 | 3320 → 3168 | name-resolution | 1.033 |
| parity-functions / aggregate_covering_control / prepare | query-binding | 1.977 → 1.482 | 3568 → 3232 | name-resolution | 1.136 |
| parity-functions / median_expression / prepare | query-binding | 2.022 → 1.476 | 3600 → 3304 | name-resolution | 0.997 |
| queries / aggregate / prepare | query-binding | 1.849 → 1.535 | 3248 → 3096 | name-resolution | 1.018 |
| builtins / core_numeric / prepare | name-resolution | 2.490 → 1.105 | 1576 → 288 | tokenize-grammar-parameters | 0.822 |
| builtins / unicode / prepare | name-resolution | 2.296 → 1.146 | 2256 → 1032 | tokenize-grammar-parameters | 0.702 |
| queries / or_in / prepare | query-binding | 3.108 → 2.345 | 6112 → 5160 | tokenize-grammar-parameters | 0.579 |
| builtins / core_text / prepare | name-resolution | 2.353 → 1.017 | 1544 → 256 | command-ast | 0.925 |
| builtins / jsonb_each / prepare | name-resolution | 1.434 → 1.306 | 1909 → 1864 | query-binding | 0.949 |
| builtins / jsonb_tree / prepare | name-resolution | 1.485 → 1.351 | 1905 → 1864 | query-binding | 0.832 |
| queries / intersect / prepare | query-binding | 2.277 → 1.458 | 4864 → 3800 | name-resolution | 0.689 |
| queries / union_all / prepare | query-binding | 2.265 → 1.405 | 4864 → 3800 | name-resolution | 0.683 |
| builtins / pragma_tables / prepare | query-binding | 1.646 → 0.907 | 3552 → 3280 | name-resolution | 0.887 |
| parity-functions / median_covering_filtered / prepare | query-binding | 1.677 → 1.138 | 3296 → 2824 | name-resolution | 0.680 |
| queries / covering_range / prepare | query-binding | 2.115 → 1.375 | 2928 → 2616 | tokenize-grammar-parameters | 0.617 |
| builtins / json_validate / prepare | name-resolution | 1.827 → 0.778 | 1240 → 224 | tokenize-grammar-parameters | 0.598 |
| parity-functions / median_index_range / prepare | query-binding | 1.705 → 1.258 | 3000 → 2632 | name-resolution | 0.690 |
| builtins / date_parse / prepare | name-resolution | 1.407 → 0.682 | 936 → 192 | tokenize-grammar-parameters | 0.648 |
| builtins / jsonb_mutate / prepare | name-resolution | 1.513 → 0.718 | 1000 → 256 | tokenize-grammar-parameters | 0.699 |
| builtins / json_mutate / prepare | name-resolution | 1.532 → 0.736 | 1000 → 256 | tokenize-grammar-parameters | 0.621 |
| builtins / json_insert_array / prepare | name-resolution | 1.579 → 0.711 | 1000 → 256 | tokenize-grammar-parameters | 0.599 |
| builtins / json_construct / prepare | name-resolution | 1.498 → 0.633 | 968 → 224 | tokenize-grammar-parameters | 0.574 |
| builtins / jsonb_construct / prepare | name-resolution | 1.442 → 0.648 | 968 → 224 | tokenize-grammar-parameters | 0.569 |
| builtins / json_pretty / prepare | query-binding | 1.696 → 1.171 | 3464 → 2864 | name-resolution | 0.459 |
| queries / partial_index / prepare | query-binding | 1.989 → 1.350 | 3064 → 2752 | tokenize-grammar-parameters | 0.488 |
| parity-functions / median_distinct / prepare | query-binding | 1.322 → 0.985 | 3008 → 2536 | name-resolution | 0.508 |
| builtins / date_diff / prepare | command-ast | 0.464 → 0.666 | 1568 → 1568 | name-resolution | 0.588 |
| parity-functions / median_unsorted / prepare | query-binding | 1.347 → 0.993 | 3008 → 2536 | name-resolution | 0.509 |
| builtins / json5 / prepare | name-resolution | 1.172 → 0.618 | 1312 → 568 | tokenize-grammar-parameters | 0.511 |
| builtins / json_text_extract / prepare | name-resolution | 1.297 → 0.548 | 936 → 192 | tokenize-grammar-parameters | 0.485 |
| builtins / jsonb_extract / prepare | name-resolution | 1.241 → 0.605 | 936 → 192 | tokenize-grammar-parameters | 0.500 |
| builtins / format_real / prepare | tokenize-grammar-parameters | 0.521 → 0.477 | 696 → 696 | name-resolution | 0.471 |
| queries / sort_top100 / prepare | query-binding | 1.088 → 0.664 | 2336 → 2024 | tokenize-grammar-parameters | 0.452 |
| parity-functions / median_table_scan / prepare | query-binding | 0.969 → 0.630 | 2112 → 1744 | name-resolution | 0.490 |
| builtins / date_format / prepare | tokenize-grammar-parameters | 0.508 → 0.489 | 1048 → 1048 | name-resolution | 0.439 |
| builtins / concat / prepare | tokenize-grammar-parameters | 0.492 → 0.451 | 688 → 688 | name-resolution | 0.429 |
| queries / expression_index / prepare | query-binding | 1.395 → 1.003 | 2656 → 2344 | tokenize-grammar-parameters | 0.373 |
| builtins / format_integer / prepare | name-resolution | 0.864 → 0.452 | 696 → 224 | tokenize-grammar-parameters | 0.420 |
| queries / distinct_collation / prepare | query-binding | 0.925 → 0.598 | 2336 → 2024 | tokenize-grammar-parameters | 0.338 |
| builtins / json_patch / prepare | tokenize-grammar-parameters | 0.397 → 0.368 | 672 → 672 | name-resolution | 0.328 |

## First complete execution and default preparation

First-use observations include JIT and preexisting family history, with two process observations. They are neither confidence intervals nor steady throughput. See the JSON for native times, allocations, GC and per-runtime warm prepare ratios.

| Scenario | Untiered first execution native ratio × | Default first execution native ratio × | Default fresh prepare × |
| --- | ---: | ---: | ---: |
| queries / aggregate / prepare | 232.738 / 237.087 | 100.171 / 113.464 | 12.220 / 12.016 |
| queries / sort_top100 / prepare | 55.255 / 54.720 | 29.825 / 25.650 | 9.644 / 9.441 |
| queries / join / prepare | 62.618 / 54.278 | 38.613 / 41.744 | 18.146 / 18.168 |
| queries / left_join / prepare | 4.509 / 4.540 | 2.843 / 3.208 | 14.436 / 14.213 |
| queries / full_join / prepare | 10.221 / 11.112 | 6.270 / 6.975 | 11.165 / 11.320 |
| queries / distinct_collation / prepare | 7.875 / 7.194 | 4.574 / 5.268 | 8.949 / 8.933 |
| queries / covering_range / prepare | 1.312 / 1.380 | 5.493 / 4.174 | 10.146 / 9.918 |
| queries / expression_index / prepare | 1.377 / 1.372 | 3.203 / 2.581 | 10.730 / 10.699 |
| queries / partial_index / prepare | 9.847 / 10.125 | 5.416 / 5.622 | 11.848 / 11.726 |
| queries / or_in / prepare | 33.894 / 45.885 | 10.681 / 14.043 | 8.589 / 8.657 |
| queries / correlated_subquery / prepare | 8.502 / 8.570 | 10.900 / 9.382 | 13.050 / 12.828 |
| queries / derived_table / prepare | 39.249 / 37.919 | 8.907 / 13.538 | 11.122 / 10.949 |
| queries / union_all / prepare | 184.108 / 176.441 | 80.567 / 76.875 | 13.421 / 13.125 |
| queries / intersect / prepare | 10.890 / 22.877 | 6.431 / 5.901 | 8.566 / 8.371 |
| queries / cte_materialized / prepare | 33.021 / 32.047 | 18.685 / 18.019 | 9.145 / 9.397 |
| queries / recursive_cte / prepare | 589.089 / 500.500 | 198.901 / 180.646 | 11.060 / 11.218 |
| builtins / core_text / prepare | 15.316 / 12.740 | 8.109 / 5.483 | 11.135 / 11.264 |
| builtins / core_numeric / prepare | 13.798 / 14.349 | 11.253 / 11.887 | 11.014 / 10.842 |
| builtins / concat / prepare | 2.082 / 1.772 | 1.563 / 1.042 | 10.212 / 10.355 |
| builtins / unicode / prepare | 7.861 / 8.580 | 3.401 / 2.076 | 11.067 / 11.271 |
| builtins / format_integer / prepare | 8.321 / 8.545 | 6.805 / 4.218 | 10.939 / 11.140 |
| builtins / format_real / prepare | 8.893 / 9.322 | 9.138 / 12.263 | 9.897 / 9.862 |
| builtins / date_parse / prepare | 14.422 / 14.514 | 8.264 / 11.993 | 9.698 / 9.636 |
| builtins / date_format / prepare | 4.543 / 4.440 | 5.279 / 6.279 | 11.157 / 11.323 |
| builtins / date_diff / prepare | 6.286 / 4.967 | 10.802 / 7.404 | 10.694 / 7.735 |
| builtins / json_text_extract / prepare | 16.729 / 19.399 | 14.777 / 6.301 | 12.173 / 9.061 |
| builtins / jsonb_extract / prepare | 1.078 / 1.528 | 1.177 / 1.107 | 1.200 / 1.203 |
| builtins / json_construct / prepare | 4.402 / 2.687 | 1.906 / 1.116 | 1.236 / 1.235 |
| builtins / jsonb_construct / prepare | 2.322 / 1.858 | 1.728 / 1.379 | 1.158 / 1.139 |
| builtins / json_validate / prepare | 3.234 / 2.480 | 2.370 / 1.409 | 1.257 / 1.289 |
| builtins / json5 / prepare | 4.132 / 4.048 | 3.203 / 6.133 | 1.192 / 1.212 |
| builtins / json_mutate / prepare | 5.257 / 6.071 | 3.261 / 2.455 | 1.240 / 1.281 |
| builtins / jsonb_mutate / prepare | 1.226 / 1.610 | 1.330 / 1.145 | 1.209 / 1.304 |
| builtins / json_patch / prepare | 3.445 / 4.588 | 1.880 / 1.648 | 1.232 / 1.235 |
| builtins / json_insert_array / prepare | 1.627 / 1.595 | 1.391 / 1.070 | 1.207 / 1.211 |
| builtins / json_pretty / prepare | 95.129 / 91.645 | 30.636 / 14.841 | 3.908 / 4.023 |
| builtins / json_aggregate / prepare | 19.748 / 22.825 | 14.981 / 8.873 | 4.028 / 4.118 |
| builtins / jsonb_aggregate / prepare | 1.387 / 1.424 | 3.062 / 2.203 | 4.252 / 4.153 |
| builtins / json_each / prepare | 112.085 / 101.626 | 43.364 / 43.080 | 9.275 / 9.499 |
| builtins / json_tree / prepare | 17.019 / 22.068 | 13.438 / 12.678 | 8.482 / 8.315 |
| builtins / jsonb_each / prepare | 11.000 / 10.194 | 13.769 / 14.737 | 5.342 / 5.327 |
| builtins / jsonb_tree / prepare | 1.444 / 1.389 | 2.163 / 2.459 | 5.476 / 5.518 |
| builtins / pragma_tables / prepare | 2621.464 / 2401.731 | 708.058 / 713.129 | 3.396 / 3.479 |
| builtins / pragma_indexes / prepare | 339.422 / 322.450 | 128.320 / 134.363 | 4.508 / 4.548 |
| parity-functions / math_numeric / prepare | 22.827 / 23.409 | 16.367 / 16.191 | 11.139 / 11.326 |
| parity-functions / math_transcendental / prepare | 4.244 / 4.360 | 5.545 / 5.129 | 10.717 / 10.715 |
| parity-functions / median_unsorted / prepare | 223.504 / 223.840 | 103.327 / 102.218 | 15.480 / 15.501 |
| parity-functions / median_table_scan / prepare | 6.957 / 5.184 | 2.458 / 1.870 | 16.215 / 16.109 |
| parity-functions / median_covering_filtered / prepare | 68.833 / 69.797 | 65.686 / 68.652 | 16.055 / 16.118 |
| parity-functions / median_distinct / prepare | 27.282 / 29.132 | 13.161 / 12.383 | 14.358 / 15.154 |
| parity-functions / median_expression / prepare | 7.966 / 5.502 | 2.928 / 3.844 | 16.303 / 17.044 |
| parity-functions / median_index_range / prepare | 12.067 / 12.424 | 5.967 / 7.174 | 16.437 / 16.435 |
| parity-functions / aggregate_covering_control / prepare | 8.973 / 9.086 | 3.486 / 3.704 | 17.450 / 17.491 |
| parity-functions / percentiles_unsorted / prepare | 0.950 / 1.016 | 1.704 / 1.904 | 18.507 / 18.494 |
| parity-functions / percentiles_grouped / prepare | 14.163 / 15.231 | 4.617 / 7.285 | 7.166 / 12.393 |
| parity-functions / percentiles_sliding_128 / prepare | 0.804 / 0.841 | 2.010 / 1.813 | 3.455 / 3.041 |
| parity-functions / json_filtered_key / prepare | 20.859 / 24.655 | 12.499 / 11.310 | 9.149 / 9.003 |

Complete measurements and evidence hashes (`benchmarks/results/m17-c12-preparation-ledger.json`).
