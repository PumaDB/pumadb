# M21.9 API first-operation and sustained runtime controls

These complete 14-case histories are supplemental. They never replace the original --api family or the 448 cases. Each first-operation row is a single execution without workload warmup, after setup/prepare and any earlier cases in this process. It is not isolated process startup or a confidence interval. Sustained rows retain original operation counts and add 30 whole-batch warmups before seven alternating samples to check later tier/PGO behavior. No forced GC. Both runtime histories use the default runtime.

## first-operation

| Scenario | Before slowdown × | Current slowdown × | Before managed ms | Current managed ms | Managed change % | Current allocation B/op |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| scalar_callback / first-operation | 3528.956 / unavailable | unavailable / unavailable | 3.5287 / 3.3090 | 3.2811 / 3.2342 | -7.0 / -2.3 | 1784.0 / 1784.0 |
| aggregate_callback / first-operation | 1367.199 / 1489.098 | 1479.981 / 1364.360 | 17.7736 / 17.8693 | 17.7599 / 17.7367 | -0.1 / -0.7 | 9784.0 / 9784.0 |
| window_callback / first-operation | 62.690 / 60.976 | 59.677 / 59.371 | 12.8514 / 12.6220 | 12.5919 / 12.5866 | -2.0 / -0.3 | 713864.0 / 713864.0 |
| custom_collation_sort / first-operation | 40.936 / 40.282 | 38.504 / 39.466 | 3.8889 / 3.7865 | 3.8504 / 3.8677 | -1.0 / 2.1 | 40056.0 / 40056.0 |
| bind_and_columns / first-operation | unavailable / unavailable | 268.519 / 258.319 | 0.2668 / 0.2678 | 0.2685 / 0.2583 | 0.6 / -3.5 | 1016.0 / 1016.0 |
| column_metadata / first-operation | unavailable / unavailable | unavailable / unavailable | 1.0051 / 0.9734 | 0.9887 / 0.9653 | -1.6 / -0.8 | 352.0 / 352.0 |
| trace_scan / first-operation | 43.096 / 37.082 | 43.122 / 41.986 | 1.1636 / 1.0754 | 1.1643 / 1.1756 | 0.1 / 9.3 | 1240.0 / 1240.0 |
| progress_scan / first-operation | 4.529 / 5.321 | 4.568 / 5.496 | 0.1268 / 0.1543 | 0.1279 / 0.1539 | 0.9 / -0.3 | 3688.0 / 3688.0 |
| client_data / first-operation | unavailable / unavailable | unavailable / unavailable | 0.0108 / 0.0113 | 0.0111 / 0.0102 | 2.8 / -9.7 | 0.0 / 0.0 |
| format_helper / first-operation | unavailable / 5399.791 | 5584.605 / unavailable | 5.6204 / 5.3994 | 5.5842 / 5.4830 | -0.6 / 1.5 | 216.0 / 216.0 |
| custom_collation_distinct / first-operation | 11.384 / 11.185 | 11.725 / 11.709 | 1.4230 / 1.4205 | 1.4070 / 1.4168 | -1.1 / -0.3 | 144000.0 / 144000.0 |
| scalar_callback_scan / first-operation | 5.029 / 5.065 | 5.324 / 5.016 | 0.1559 / 0.1570 | 0.1810 / 0.1555 | 16.1 / -1.0 | 2176.0 / 2176.0 |
| multiple_window_callbacks / first-operation | 3.478 / 3.295 | 2.954 / 3.311 | 1.4989 / 1.3970 | 1.4089 / 1.4535 | -6.0 / 4.0 | 1258392.0 / 1258392.0 |
| custom_collation_partitions / first-operation | 2.605 / 2.750 | 2.683 / 2.477 | 0.7347 / 0.7591 | 0.7379 / 0.7035 | 0.4 / -7.3 | 1236120.0 / 1236120.0 |

## sustained

| Scenario | Before slowdown × | Current slowdown × | Before managed ms | Current managed ms | Managed change % | Current allocation B/op |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| scalar_callback / sustained | 7.547 / 7.747 | 8.804 / 8.764 | 4.7771 / 4.8263 | 5.0801 / 5.0041 | 6.3 / 3.7 | 0.2 / 0.2 |
| aggregate_callback / sustained | 7.701 / 7.454 | 7.926 / 7.684 | 8.7333 / 8.6090 | 8.7341 / 8.6065 | 0.0 / -0.0 | 3835.0 / 3835.0 |
| window_callback / sustained | 5.184 / 5.143 | 4.926 / 4.921 | 21.1310 / 20.6402 | 19.7633 / 19.9444 | -6.5 / -3.4 | 699094.8 / 699094.8 |
| custom_collation_sort / sustained | 1.507 / 1.440 | 1.435 / 1.469 | 6.7005 / 6.7416 | 6.6515 / 6.6684 | -0.7 / -1.1 | 39429.9 / 39429.9 |
| bind_and_columns / sustained | 1.205 / 1.104 | 1.204 / 1.151 | 1.2823 / 1.2842 | 1.2968 / 1.2940 | 1.1 / 0.8 | 64.1 / 64.1 |
| column_metadata / sustained | 0.477 / 0.427 | 0.485 / 0.472 | 0.3256 / 0.3298 | 0.3313 / 0.3302 | 1.8 / 0.1 | 0.0 / 0.0 |
| trace_scan / sustained | 2.048 / 1.932 | 2.062 / 1.960 | 1.4072 / 1.3407 | 1.3961 / 1.3409 | -0.8 / 0.0 | 49.6 / 49.6 |
| progress_scan / sustained | 1.704 / 1.581 | 1.627 / 1.591 | 1.1164 / 1.1190 | 1.1226 / 1.1139 | 0.6 / -0.5 | 147.5 / 147.5 |
| client_data / sustained | 2.379 / 2.254 | 2.332 / 2.319 | 0.8755 / 0.8879 | 0.8885 / 0.8741 | 1.5 / -1.6 | 0.0 / 0.0 |
| format_helper / sustained | 3.108 / 3.247 | 3.269 / 3.119 | 1.7467 / 1.7696 | 1.7555 / 1.7497 | 0.5 / -1.1 | 216.0 / 216.0 |
| custom_collation_distinct / sustained | 2.563 / 2.562 | 2.557 / 2.575 | 2.7192 / 2.7205 | 3.0966 / 2.6961 | 13.9 / -0.9 | 139436.0 / 139436.0 |
| scalar_callback_scan / sustained | 1.958 / 1.785 | 1.845 / 1.906 | 5.3813 / 5.3565 | 5.3897 / 5.4000 | 0.2 / 0.8 | 21.8 / 21.8 |
| multiple_window_callbacks / sustained | 1.033 / 1.056 | 0.991 / 1.054 | 8.7244 / 8.7888 | 8.4305 / 8.9685 | -3.4 / 2.0 | 1258124.8 / 1258124.8 |
| custom_collation_partitions / sustained | 1.470 / 1.297 | 1.473 / 1.357 | 4.0071 / 3.6657 | 3.9823 / 3.6816 | -0.6 / 0.4 | 1232145.6 / 1232145.6 |
