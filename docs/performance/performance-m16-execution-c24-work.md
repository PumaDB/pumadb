# M16 execution work attribution

These are instrumented process totals: fixture reads, cold execution, warmups, all measured batches, preparations, reset and disposal are included. They are not per-query counts, native VM-step equivalents, allocator high-water marks or acceptance timings. Conditional instrumentation and argument evaluation are absent from ordinary Release IL. Gauge columns are maxima; all other counters accumulate.

| Scenario | Numeric attempts / fallbacks / operations | Record decodes / fields | Decoded TEXT/BLOB bytes / deferred logical bytes | Cursor seeks / same-leaf set reuse |
| --- | ---: | ---: | ---: | ---: |
| numeric-long | 501,001 / 0 / 6,012,012 | 501,028 / 1,002,115 | 1,194 / 0 | 502 / 0 |
| numeric-mixed | 501,001 / 300,600 / 2,004,010 | 501,028 / 501,114 | 411,012 / 0 | 502 / 0 |
| group-low | 0 / 0 / 0 | 502,027 / 1,004,113 | 1,194 / 0 | 502 / 0 |
| group-high | 0 / 0 / 0 | 502,027 / 1,004,113 | 1,194 / 0 | 502 / 0 |
| group-desc | 0 / 0 / 0 | 501,128 / 1,503,416 | 1,194 / 0 | 502 / 0 |
| sort-descending | 0 / 0 / 0 | 502,027 / 502,113 | 1,194 / 0 | 502 / 0 |
| sort-full | 0 / 0 / 0 | 502,027 / 502,113 | 1,194 / 0 | 502 / 0 |
| rtree-selective | 0 / 0 / 0 | 20 / 84 | 5,975 / 1,228 | 0 / 0 |
| rtree-broad | 0 / 0 / 0 | 144,455 / 144,519 | 177,372,155 / 1,228 | 0 / 0 |
| rtree-coordinates | 0 / 0 / 0 | 63 / 127 | 58,779 / 1,228 | 0 / 0 |
| record-length | 0 / 0 / 0 | 16 / 80 | 1,063 / 384,768,768 | 502 / 0 |
| record-owned | 0 / 0 / 0 | 501,028 / 501,114 | 128,257,450 / 0 | 502 / 0 |
| record-set | 0 / 0 / 0 | 6,553 / 6,639 | 1,194 / 0 | 5,522 / 1,004 |

Decoded byte counts cover materialized TEXT/BLOB payloads; numeric decoding is represented by field counts. Deferred logical bytes count each metadata consumer; repeated length/typeof uses may count the same field again. Complete record header/payload-bound validation still occurs. Overflow payload acquisition is independent of avoiding materialization.

| Scenario | Hash input visits / admitted groups / cumulative state charge B | Key comparisons | Sort admissions / comparisons / resident peak B | Statement spill bytes including warmup |
| --- | ---: | ---: | ---: | ---: |
| group-low | 502,000 / 5,020 / 5,943,680 | 505,514 | 0 / 0 / 0 | 0 |
| group-high | 0 / 0 / 0 | 500,500 | 502,000 / 3,484,884 / 320,000 | 0 |
| group-desc | 0 / 0 / 0 | 500,599 | 0 / 0 / 0 | 0 |
| sort-descending | 0 / 0 / 0 | 0 | 502,000 / 7,071,172 / 16,000 | 0 |
| sort-full | 0 / 0 / 0 | 0 | 502,000 / 5,112,368 / 224,000 | 0 |

Group counters describe the bounded hash path; ordered/sorted aggregation has no hash admissions. State charge is cumulative over executions, while sort resident peak is a gauge. Clean forced-spill cohorts retain actual spill bytes and resource policies separately.

| Scenario / input rows | Node bytes validated / coordinate reads / coordinate arrays | Node visits | Cache hits / evictions | Cache peak B / cumulative admissions B |
| --- | ---: | ---: | ---: | ---: |
| rtree-selective / 1,000 | 4,912 / 136,331 / 0 | 1,505 | 1,502 / 0 | 4,260 / 5,680 |
| rtree-broad / 100,000 | 177,371,092 / 15,825,935 / 0 | 153,051 | 8,613 / 143,521 | 1,302,140 / 205,103,380 |
| rtree-coordinates / 1,000 | 57,716 / 2,554,457 / 0 | 23,048 | 23,002 / 0 | 65,320 / 66,740 |

The broad 100k fixture deliberately exceeds cache capacity. Cache peak charges resident cache owners under the unchanged decoded-node envelope; active cursor owners and the whole GC heap are separate. Native cold VM steps remain in raw query reports and have a different scope.

Hashed work manifest (`benchmarks/results/m16-execution-c24-work-manifest.json`)
