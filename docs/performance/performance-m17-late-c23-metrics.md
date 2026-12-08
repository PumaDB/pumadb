# M17.9–M17.11: API controls and RTREE geometry

[Implementation and regression review](performance-m17-late.md). Each pair uses its complete original family/history. Default runtime is separate from untiered acceptance. Memory and geometry are sampled outside the timed loop.

## All 14 API controls: qualification

| Scenario | Before × | Current × | Managed change % | Managed batch ms | Operations / batch | Allocation B/op |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| scalar_callback | 1.585 / 1.493 | 1.622 / 1.604 | -3.3 / -3.9 | 0.9442 / 0.9286 | 10000 | 0.2 / 0.2 |
| aggregate_callback | 2.538 / 2.510 | 1.920 / 1.909 | -23.4 / -22.2 | 2.1309 / 2.1381 | 100 | 3778.8 / 3778.8 |
| window_callback | 1.724 / 1.798 | 1.444 / 1.415 | -18.2 / -20.1 | 5.6342 / 5.6298 | 20 | 850606.0 / 850606.0 |
| custom_collation_sort | 2.327 / 2.322 | 1.934 / 1.906 | -18.9 / -21.1 | 8.8548 / 8.7114 | 50 | 39245.6 / 39245.6 |
| bind_and_columns | 0.944 / 0.964 | 0.905 / 0.976 | -3.5 / 0.4 | 1.0621 / 1.0614 | 10000 | 64.1 / 64.1 |
| column_metadata | 0.295 / 0.317 | 0.293 / 0.294 | 1.7 / -1.0 | 0.2106 / 0.2064 | 20000 | 0.0 / 0.0 |
| trace_scan | 1.072 / 1.104 | 1.048 / 1.135 | 1.1 / 1.6 | 0.7668 / 0.7693 | 25 | 47.0 / 47.0 |
| progress_scan | 0.998 / 1.084 | 1.060 / 1.085 | 3.4 / 3.4 | 0.7336 / 0.7376 | 25 | 150.1 / 150.1 |
| client_data | 1.519 / 1.268 | 1.421 / 1.347 | -1.8 / -1.4 | 0.5415 / 0.4875 | 20000 | 0.0 / 0.0 |
| format_helper | 1.491 / 1.490 | 1.546 / 1.557 | 1.0 / 1.1 | 0.8614 / 0.8750 | 10000 | 216.0 / 216.0 |
| custom_collation_distinct | 2.993 / 3.021 | 1.674 / 1.772 | -44.1 / -41.9 | 1.8011 / 1.8622 | 10 | 139378.4 / 139378.4 |
| scalar_callback_scan | 1.596 / 1.705 | 1.480 / 1.588 | -2.8 / -6.5 | 4.5465 / 4.5300 | 100 | 17.1 / 17.1 |
| multiple_window_callbacks | 1.628 / 1.651 | 1.395 / 1.327 | -18.3 / -18.3 | 11.4269 / 11.4237 | 20 | 1552636.0 / 1552636.0 |
| custom_collation_partitions | 1.480 / 1.485 | 1.447 / 1.443 | -2.4 / -4.1 | 3.9194 / 3.8981 | 10 | 1111504.0 / 1111504.0 |

## All 14 API controls: default-families

| Scenario | Before × | Current × | Managed change % | Managed batch ms | Operations / batch | Allocation B/op |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| scalar_callback | 6.250 / 6.087 | 6.697 / 6.484 | -0.8 / -0.8 | 3.9111 / 3.8903 | 10000 | 0.2 / 0.2 |
| aggregate_callback | 12.508 / 12.464 | 11.145 / 11.409 | -10.7 / -9.3 | 12.5042 / 12.6413 | 100 | 3778.8 / 3778.8 |
| window_callback | 3.493 / 5.717 | 2.190 / 2.435 | -37.0 / -56.8 | 8.8380 / 9.8868 | 20 | 850606.0 / 850606.0 |
| custom_collation_sort | 4.621 / 6.911 | 4.089 / 4.030 | -13.5 / -41.8 | 18.9304 / 18.6784 | 50 | 39245.6 / 39245.6 |
| bind_and_columns | 1.781 / 2.552 | 3.227 / 1.748 | 81.8 / -30.1 | 3.6041 / 1.9718 | 10000 | 64.1 / 64.1 |
| column_metadata | 0.445 / 0.435 | 0.455 / 0.451 | 4.6 / 4.3 | 0.3281 / 0.3255 | 20000 | 0.0 / 0.0 |
| trace_scan | 2.291 / 2.676 | 2.481 / 2.300 | -1.7 / -15.2 | 1.6029 / 1.5752 | 25 | 47.0 / 47.0 |
| progress_scan | 1.896 / 2.334 | 2.056 / 1.892 | 1.8 / -19.7 | 1.3181 / 1.3203 | 25 | 152.0 / 152.0 |
| client_data | 1.934 / 1.869 | 2.077 / 1.879 | 2.4 / 2.6 | 0.7208 / 0.7327 | 20000 | 0.0 / 0.0 |
| format_helper | 4.305 / 4.122 | 4.711 / 3.828 | 14.8 / -8.9 | 2.6241 / 2.1973 | 10000 | 216.0 / 216.0 |
| custom_collation_distinct | 8.203 / 9.228 | 4.935 / 4.705 | -41.6 / -48.8 | 5.1566 / 4.9406 | 10 | 139378.4 / 139378.4 |
| scalar_callback_scan | 3.909 / 4.266 | 3.693 / 3.676 | 0.1 / -13.3 | 10.7685 / 10.6675 | 100 | 17.1 / 17.1 |
| multiple_window_callbacks | 1.759 / 3.838 | 1.657 / 1.610 | -5.6 / -59.3 | 13.9544 / 13.4035 | 20 | 1552636.0 / 1552636.0 |
| custom_collation_partitions | 2.810 / 3.801 | 2.534 / 2.557 | -10.2 / -32.1 | 6.7904 / 6.8280 | 10 | 1111092.0 / 1111092.0 |

## Spatial geometry and ownership

Each geometry entry is node count / encoded bytes / root depth. Tables show pair 1; pair 2 is retained in the JSON. Native-readable validity does not require identical shape. Existing underflow shapes can differ from SQLite; comparison with the immediate anchor identifies whether this work changed them. Retained heap delta follows forced GC and is neither a peak nor a cache-budget measurement.

| Cohort / scenario | Slowdown × | Before managed geometry | Current managed geometry | Current native geometry | Allocation B/batch | Retained heap delta B |
| --- | ---: | --- | --- | --- | ---: | ---: |
| retained / clustered3_range | 1.567 / 1.586 | 612 / 1,001,232 / 2 | 612 / 1,001,232 / 2 | 612 / 1,001,232 / 2 | 3518328 / 3518328 | -106088 / -106088 |
| retained / clustered3_point | 1.538 / 1.613 | 612 / 1,001,232 / 2 | 612 / 1,001,232 / 2 | 612 / 1,001,232 / 2 | 365176 / 365176 | 346976 / 346976 |
| retained / clustered3_changing | 1.227 / 1.361 | 620 / 1,014,320 / 2 | 620 / 1,014,320 / 2 | 620 / 1,014,320 / 2 | 2671304 / 2671304 | 3010720 / 3010696 |
| retained / skewed5_range | 1.640 / 1.812 | 621 / 1,522,692 / 2 | 621 / 1,522,692 / 2 | 621 / 1,522,692 / 2 | 10804184 / 10804184 | 486848 / 486848 |
| retained / skewed5_point | 1.436 / 1.556 | 621 / 1,522,692 / 2 | 621 / 1,522,692 / 2 | 621 / 1,522,692 / 2 | 433016 / 433016 | 418008 / 417968 |
| retained / skewed5_changing | 1.133 / 1.103 | 632 / 1,549,664 / 2 | 632 / 1,549,664 / 2 | 632 / 1,549,664 / 2 | 3659736 / 3659736 | 4102664 / 4102664 |
| retained / underflow2_delete | 1.065 / 1.055 | 98 / 43,904 / 2 | 98 / 43,904 / 2 | 108 / 48,384 / 3 | 9825880 / 9825880 | 590504 / 590504 |
| retained / underflow5_delete | 1.145 / 1.189 | 199 / 89,152 / 4 | 199 / 89,152 / 4 | 209 / 93,632 / 4 | 17174208 / 17174208 | 992112 / 992112 |
| default-retained / clustered3_range | 1.600 / 1.527 | 612 / 1,001,232 / 2 | 612 / 1,001,232 / 2 | 612 / 1,001,232 / 2 | 3518328 / 3518328 | 54896 / -105336 |
| default-retained / clustered3_point | 1.630 / 1.738 | 612 / 1,001,232 / 2 | 612 / 1,001,232 / 2 | 612 / 1,001,232 / 2 | 365176 / 365176 | 383696 / 346976 |
| default-retained / clustered3_changing | 1.732 / 1.688 | 620 / 1,014,320 / 2 | 620 / 1,014,320 / 2 | 620 / 1,014,320 / 2 | 2627752 / 2627752 | 2971608 / 2971280 |
| default-retained / skewed5_range | 1.481 / 1.438 | 621 / 1,522,692 / 2 | 621 / 1,522,692 / 2 | 621 / 1,522,692 / 2 | 10804184 / 10804184 | 486848 / 486848 |
| default-retained / skewed5_point | 1.413 / 1.492 | 621 / 1,522,692 / 2 | 621 / 1,522,692 / 2 | 621 / 1,522,692 / 2 | 433016 / 433016 | 417984 / 417984 |
| default-retained / skewed5_changing | 1.164 / 1.077 | 632 / 1,549,664 / 2 | 632 / 1,549,664 / 2 | 632 / 1,549,664 / 2 | 3615640 / 3615640 | 4102808 / 4102808 |

## Large-tree and cache controls

The six workloads in each complete cohort are unchanged. Auxiliary-column lookups at cache_size=0/1 retain their large residual ratios; faster ordinary RTREE queries do not close those cases.

| Cohort / workload | Before × | Current × | Managed change % |
| --- | ---: | ---: | ---: |
| rtree-scale / rtree-selective | 1.738 / 1.831 | 1.504 / 1.452 | -12.4 / -18.1 |
| rtree-scale / rtree-empty | 2.333 / 2.326 | 1.881 / 1.745 | -17.1 / -22.6 |
| rtree-scale / rtree-broad | 1.948 / 1.879 | 1.808 / 1.789 | -8.3 / -5.7 |
| rtree-scale / rtree-limit | 1.235 / 1.200 | 1.088 / 1.143 | -17.1 / -6.2 |
| rtree-scale / rtree-coordinates | 1.139 / 1.144 | 1.073 / 1.082 | -4.7 / -2.1 |
| rtree-scale / rtree-aux-control | 2.066 / 2.100 | 1.600 / 1.800 | -24.3 / -14.3 |
| rtree-zero / rtree-selective | 1.745 / 1.772 | 1.454 / 1.486 | -8.4 / -13.3 |
| rtree-zero / rtree-empty | 2.182 / 2.175 | 1.911 / 1.863 | -14.0 / 7.2 |
| rtree-zero / rtree-broad | 1.495 / 1.477 | 1.482 / 1.448 | -1.6 / 2.6 |
| rtree-zero / rtree-limit | 1.369 / 1.351 | 1.244 / 1.406 | -12.4 / 30.9 |
| rtree-zero / rtree-coordinates | 0.926 / 0.943 | 0.927 / 0.942 | -1.5 / -2.1 |
| rtree-zero / rtree-aux-control | 9.933 / 9.357 | 9.086 / 8.789 | -5.5 / -2.4 |
| rtree-tiny / rtree-selective | 1.820 / 1.763 | 1.533 / 1.531 | -15.4 / -11.7 |
| rtree-tiny / rtree-empty | 2.186 / 2.182 | 1.857 / 2.011 | -12.7 / -7.0 |
| rtree-tiny / rtree-broad | 1.488 / 1.500 | 1.453 / 1.437 | -3.8 / 0.2 |
| rtree-tiny / rtree-limit | 1.434 / 1.390 | 1.265 / 1.264 | -11.2 / -6.3 |
| rtree-tiny / rtree-coordinates | 0.929 / 0.965 | 0.939 / 0.950 | -0.2 / -0.5 |
| rtree-tiny / rtree-aux-control | 9.732 / 9.357 | 9.332 / 9.098 | -6.4 / -2.0 |

## Exact eight-case startup controls

| Scenario | Before × | Current × | Managed change % |
| --- | ---: | ---: | ---: |
| phrase_cold_limit | 1.689 / 1.707 | 1.632 / 1.773 | -19.3 / -4.6 |
| phrase_warm_history | 2.156 / 2.643 | 2.286 / 2.127 | 0.9 / -18.7 |
| fts5_large_update | 8.025 / 8.418 | 8.092 / 8.172 | -5.3 / 1.7 |
| external_large_insert | 4.987 / 5.196 | 5.460 / 5.667 | -7.5 / -1.5 |
| skewed5_changing | 2.432 / 2.265 | 1.394 / 1.499 | -36.3 / -38.6 |
| blob_read_64k | 2.002 / 1.914 | 1.870 / 2.013 | 5.7 / 3.1 |
| blob_write_64k_NORMAL | 1.686 / 1.675 | 1.753 / 2.147 | -0.2 / -3.9 |
| eight_readers_one_writer_NORMAL | 3.337 / 3.379 | 3.621 / 4.308 | 31.9 / 0.5 |

[Instrumented node visits, validation and coordinate bytes, shadow calls and choose/split counts](performance-m17-late-c23-work.md).
[Clean maintenance phases and page/WAL geometry](performance-m17-late-c23-maintenance-clean.md), I/O attribution (`docs/performance/performance-m17-late-c23-maintenance.md`).
