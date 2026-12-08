# M17.9–M17.11 work attribution

These are instrumented process totals, including fixture setup, preparation, warmups, execution and disposal. They are not per-query counts or acceptance timings. Native callback order/count is checked separately by differential tests. An absent older counter is unavailable, not evidence of zero work.
Conditional calls and their arguments are removed from ordinary Release builds. All raw counters and hashes remain in the manifest and JSON summary.

## RTREE

| Scenario | Node visits / validated bytes | Coordinate loads / bytes / decoded arrays | Shadow reads / writes | Published nodes / bytes / encoded cell bytes | Publication slots inspected | Unchanged recomputed bounds / cursor reuses | Choose cells / splits / reinserted cells | Cache peak bytes |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| rtree-range | 70,490 / 24,560 | 4,722,140 / 18,888,560 / 0 | 10,300 / 28,810 | 11,830 / 14,527,240 / 623,280 | 37,500 | 0 / 10,010 | 165,160 / 280 / 0 | 156,744 |
| rtree-point | 200,490 / 24,560 | 52,140 / 208,560 / 0 | 110,300 / 28,810 | 11,830 / 14,527,240 / 623,280 | 37,500 | 0 / 100,010 | 165,160 / 280 / 0 | 156,744 |
| rtree-update | 5,490 / 24,560 | 62,140 / 248,560 / 0 | 15,300 / 28,840 | 11,840 / 14,539,520 / 628,560 | 37,720 | 10 / 2,510 | 165,450 / 280 / 0 | 156,744 |
| rtree-update-changing | 5,490 / 24,560 | 62,140 / 248,560 / 0 | 15,300 / 36,310 | 14,330 / 17,597,240 / 688,320 | 40,210 | 2,500 / 2,510 | 237,660 / 280 / 0 | 156,744 |
| rtree-insert | 580 / 24,560 | 62,230 / 248,920 / 0 | 12,890 / 36,600 | 15,070 / 18,505,960 / 804,960 | 50,920 | 0 / 10 | 267,880 / 370 / 0 | 198,996 |
| rtree-delete | 5,450 / 24,560 | 49,180 / 196,720 / 0 | 15,300 / 34,450 | 14,610 / 17,941,080 / 1,926,000 | 95,360 | 2,240 / 2,510 | 182,220 / 280 / 320 | 156,744 |
| rtree-wal-update-batch | 10,980 / 49,120 | 124,280 / 497,120 / 0 | 30,600 / 72,620 | 28,660 / 35,194,480 / 1,376,640 | 80,420 | 5,000 / 5,020 | 475,320 / 560 / 0 | 156,744 |
| rtree-wal-update-commits | 2,180 / 49,120 | 106,680 / 426,720 / 0 | 21,800 / 59,420 | 24,260 / 29,791,280 / 1,271,040 | 76,020 | 600 / 620 | 347,720 / 560 / 0 | 156,744 |

## Callbacks and collations

| Scenario | Aggregate steps / inverses | Direct / copied argument values | Custom comparisons / transcoded bytes | Sort comparisons / admissions |
| --- | ---: | ---: | ---: | ---: |
| api-scalar_callback | 0 / 0 | 0 / 0 | 0 / 0 | 0 / 0 |
| api-aggregate_callback | 1,000,000 / 0 | 1,000,000 / 0 | 0 / 0 | 0 / 0 |
| api-window_callback | 200,000 / 199,400 | 0 / 0 | 0 / 0 | 1,388,400 / 200,000 |
| api-custom_collation_sort | 0 / 0 | 0 / 0 | 4,624,000 / 0 | 4,624,000 / 500,000 |
| api-bind_and_columns | 0 / 0 | 0 / 0 | 0 / 0 | 0 / 0 |
| api-column_metadata | 0 / 0 | 0 / 0 | 0 / 0 | 0 / 0 |
| api-trace_scan | 0 / 0 | 0 / 0 | 0 / 0 | 0 / 0 |
| api-progress_scan | 0 / 0 | 0 / 0 | 0 / 0 | 0 / 0 |
| api-client_data | 0 / 0 | 0 / 0 | 0 / 0 | 0 / 0 |
| api-format_helper | 0 / 0 | 0 / 0 | 0 / 0 | 0 / 0 |
| api-custom_collation_distinct | 0 / 0 | 0 / 0 | 1,284,400 / 0 | 0 / 0 |
| api-scalar_callback_scan | 0 / 0 | 0 / 0 | 0 / 0 | 0 / 0 |
| api-multiple_window_callbacks | 400,000 / 398,400 | 0 / 0 | 0 / 0 | 2,776,800 / 400,000 |
| api-custom_collation_partitions | 0 / 0 | 0 / 0 | 1,233,700 / 0 | 1,133,800 / 100,000 |

## Maintenance

| Scenario | Copied backup pages | Index records / payload bytes | Source pages / overflow bytes | Promotions | Destination buffer / scratch peak bytes | Source ancestor page-byte bound | Ownership set peak entries |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| maintenance-backup_same_4096 | 2,970 | 0 / 0 | 0 / 0 | 0 | 0 / 0 | 0 | 0 |
| maintenance-backup_1024_to_4096 | 20,440 | 20,000 / 138,720 | 230 / 0 | 40 | 8,192 / 0 | 2,048 | 22 |
| maintenance-backup_4096_to_512 | 2,970 | 20,000 / 138,720 | 70 / 0 | 400 | 1,536 / 0 | 8,192 | 6 |
| maintenance-vacuum_into_4096 | 0 | 20,000 / 138,720 | 70 / 0 | 40 | 8,192 / 0 | 8,192 | 6 |
| maintenance-vacuum_into_1024 | 0 | 20,000 / 138,720 | 70 / 0 | 190 | 2,048 / 0 | 8,192 | 6 |
| index-maintenance | 373,860 | 1,200,000 / 541,711,350 | 111,570 / 271,485,150 | 103,440 | 16,384 / 16,384 | 16,384 | 3,218 |

Cache and buffer peaks are gauges; other counters accumulate across the process. Coordinate bytes are four times the count of packed 32-bit loads, including validation, decoding and filtering; repeated loads count again. They are not distinct bytes or disk I/O. The destination-buffer gauge excludes source ancestor nodes, object headers and the ownership set. The ancestor-page bound is maximum traversal depth times source page size; it excludes parsed cell descriptors and may conservatively include a no-longer-live ancestor at its final child. Scratch is the largest pooled overflow-record array, not total allocation. The ownership set scales with visited pages; bounded record retention does not imply constant total memory. The rich maintenance process contains all 18 durability/page-size cases.

## Exclusive final backup conversion

This isolated build times only final B-tree CopyTo, excluding remaining page copies, schema-cookie publication, commit and probe file output. Work instrumentation is enabled, so these are attribution timings, not clean acceptance ratios. Three warmups are retained but excluded from the seven-sample medians. Native backup adopts its source geometry and has no equivalent logical conversion phase. Clean first/last Step and complete timings are in the maintenance report.

| Profile / source → destination / mode / fullfsync | Conversion median, ms | Conversion allocation, B |
| --- | ---: | ---: |
| maintenance-backup_1024_to_4096 / 1024 → 4096 / Normal / False | 1.2056 | 269,296 |
| maintenance-backup_4096_to_512 / 4096 → 512 / Normal / False | 1.4182 | 1,429,576 |
| index-maintenance / 1024 → 4096 / Normal / False | 7.2599 | 2,166,424 |
| index-maintenance / 1024 → 4096 / Full / False | 7.0358 | 2,166,424 |
| index-maintenance / 1024 → 4096 / Full / True | 8.4868 | 2,166,424 |
| index-maintenance / 4096 → 512 / Normal / False | 13.2662 | 5,911,048 |
| index-maintenance / 4096 → 512 / Full / False | 13.5715 | 5,911,048 |
| index-maintenance / 4096 → 512 / Full / True | 17.6210 | 5,911,048 |
