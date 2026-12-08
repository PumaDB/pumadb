# M16 work attribution

These are instrumented process totals: fixture reads, cold execution, warmups, all measured batches, preparations, reset and disposal are included. They are not per-query counts, native VM-step equivalents, allocator high-water marks or acceptance timings. Conditional instrumentation and argument evaluation are absent from ordinary Release IL. Gauge columns are maxima; all other counters accumulate.

| Scenario | Numeric attempts / fallbacks / operations | Record decodes / fields | Decoded TEXT/BLOB bytes / deferred logical bytes | Cursor seeks / same-leaf set reuse |
| --- | ---: | ---: | ---: | ---: |
| check-unaffected | 0 / 0 / 0 | 512 / 1,558 | 665 / 0 | 0 / 0 |
| check-affected | 0 / 0 / 0 | 512 / 1,558 | 665 / 0 | 0 / 0 |
| json-changing | 0 / 0 / 0 | 501,013 / 501,061 | 23,440,555 / 0 | 502 / 0 |
| json-each-constant | 0 / 0 / 0 | 501,021 / 1,503,087 | 801 / 0 | 502 / 0 |
| json-multiple-consumers | 0 / 0 / 0 | 501,021 / 501,085 | 23,440,630 / 0 | 502 / 0 |
| wal | 0 / 0 / 0 | 6,972 / 18,648 | 7,644 / 0 | 24 / 0 |
| writes | 0 / 0 / 0 | 501,000 / 1,604,948 | 97,461,880 / 0 | 65,352 / 0 |
| fts-phrase | 0 / 0 / 0 | 181,386 / 218,998 | 7,585,906 / 0 | 804 / 0 |
| fts-pending | 0 / 0 / 0 | 106,103 / 135,021 | 3,803,658 / 0 | 65 / 0 |
| fts4-merge | 0 / 0 / 0 | 29,511 / 122,454 | 56,243,754 / 0 | 1,305 / 0 |
| fts-merge | 0 / 0 / 0 | 1,736,766 / 2,101,158 | 97,404,462 / 0 | 5,814 / 0 |
| fts-maintenance | 0 / 0 / 0 | 382,710 / 510,370 | 31,406,620 / 0 | 14,900 / 0 |
| ownership | 0 / 0 / 0 | 14,103 / 47,151 | 435,051 / 0 | 4,689 / 0 |

Decoded byte counts cover materialized TEXT/BLOB payloads; numeric decoding is represented by field counts. Deferred logical bytes count each metadata consumer; repeated length/typeof uses may count the same field again. Complete record header/payload-bound validation still occurs. Overflow payload acquisition is independent of avoiding materialization.

## Write, JSON and FTS attribution

| Scenario | JSON parsed bytes / cache hits | FK child entries | Pending posting bytes | FTS4 selected segments / estimated input bytes |
| --- | ---: | ---: | ---: | ---: |
| check-unaffected | 0 / 0 | 0 | 0 | 0 / 0 |
| check-affected | 0 / 0 | 0 | 0 | 0 / 0 |
| json-changing | 23,439,829 / 1,002,002 | 0 | 0 | 0 / 0 |
| json-each-constant | 6,526 / 500,499 | 0 | 0 | 0 / 0 |
| json-multiple-consumers | 23,439,829 / 1,002,001 | 0 | 0 | 0 / 0 |
| wal | 0 / 0 | 0 | 0 | 0 / 0 |
| writes | 0 / 0 | 9,216 | 0 | 0 / 0 |
| fts-phrase | 0 / 0 | 0 | 0 | 0 / 0 |
| fts-pending | 0 / 0 | 0 | 358,074 | 0 / 0 |
| fts4-merge | 0 / 0 | 0 | 0 | 486 / 3,231,153 |
| fts-merge | 0 / 0 | 0 | 0 | 0 / 0 |
| fts-maintenance | 0 / 0 | 0 | 54,999,470 | 0 / 0 |
| ownership | 0 / 0 | 0 | 0 | 0 / 0 |

| Scenario | FTS doclist-index probes / same-leaf advances |
| --- | ---: |
| fts-phrase | 10 / 203,419 |
| fts-pending | 0 / 0 |
| fts4-merge | 0 / 0 |
| fts-merge | 0 / 0 |
| fts-maintenance | 0 / 0 |

| Scenario | CHECK evaluations / owned keys | WAL frames / merge output bytes |
| --- | ---: | ---: |
| check-unaffected | 0 / 0 | 1,002 / 0 |
| check-affected | 501 / 0 | 1,002 / 0 |
| json-changing | 0 / 0 | 0 / 0 |
| json-each-constant | 0 / 0 | 0 / 0 |
| json-multiple-consumers | 0 / 0 | 0 / 0 |
| wal | 37,056 / 0 | 10,464 / 0 |
| writes | 3,052 / 0 | 71,814 / 0 |
| fts-phrase | 0 / 0 | 0 / 0 |
| fts-pending | 0 / 0 | 144 / 0 |
| fts4-merge | 0 / 0 | 1,719 / 0 |
| fts-merge | 0 / 112,176 | 9,117 / 6,140,664 |
| fts-maintenance | 0 / 7,580 | 34,100 / 891,910 |
| ownership | 0 / 0 | 576 / 0 |

## Preparation attribution

These are inclusive process totals over all preparation calls, including fixture SQL and nested preparations. They are not exclusive phase costs or per-operation allocation. The normal final reports retain clean fresh-prepare timings. Page-copy/undo and commit phases are measured separately in the pager profile.

| Scenario | Preparations | Metadata rows / query-tree visits / access candidates |
| --- | ---: | ---: |
| check-unaffected | 503 | 0 / 0 / 0 |
| check-affected | 503 | 0 / 0 / 0 |
| json-changing | 503 | 0 / 0 / 0 |
| json-each-constant | 503 | 501 / 501 / 2,004 |
| json-multiple-consumers | 503 | 501 / 501 / 1,002 |
| wal | 3,690 | 24 / 24 / 24 |
| writes | 14,586 | 3,012 / 3,100 / 2,924 |
| fts-phrase | 144 | 74 / 74 / 74 |
| fts-pending | 183 | 43 / 43 / 43 |
| fts4-merge | 729 | 693 / 693 / 603 |
| fts-merge | 2,106 | 1,296 / 1,296 / 1,296 |
| ownership | 5,337 | 0 / 0 / 0 |

| Scenario | Phase | Visits | Instrumented ms | Instrumented allocated B |
| --- | --- | ---: | ---: | ---: |
| check-unaffected | command-ast | 503 | 9.173 | 255,720 |
| check-unaffected | input | 503 | 0.337 | 80,608 |
| check-unaffected | program-finalize | 503 | 0.010 | 28,168 |
| check-unaffected | query-binding | 503 | 0.287 | 0 |
| check-unaffected | resolve-and-optimize | 503 | 14.530 | 749,200 |
| check-unaffected | schema | 503 | 6.850 | 68,696 |
| check-unaffected | statement-ownership | 503 | 0.793 | 120,744 |
| check-unaffected | tokenize-grammar-parameters | 503 | 0.189 | 293,704 |
| check-affected | command-ast | 503 | 9.164 | 255,720 |
| check-affected | input | 503 | 0.311 | 80,608 |
| check-affected | program-finalize | 503 | 0.009 | 28,168 |
| check-affected | query-binding | 503 | 0.294 | 0 |
| check-affected | resolve-and-optimize | 503 | 14.673 | 761,536 |
| check-affected | schema | 503 | 6.742 | 68,696 |
| check-affected | statement-ownership | 503 | 0.799 | 120,744 |
| check-affected | tokenize-grammar-parameters | 503 | 0.185 | 293,704 |
| json-changing | command-ast | 503 | 12.013 | 870,800 |
| json-changing | input | 503 | 0.294 | 80,608 |
| json-changing | loop-planning | 501 | 1.702 | 36,160 |
| json-changing | name-resolution | 501 | 26.973 | 662,240 |
| json-changing | program-finalize | 503 | 0.010 | 28,168 |
| json-changing | query-binding | 503 | 15.968 | 873,968 |
| json-changing | resolve-and-optimize | 503 | 0.178 | 0 |
| json-changing | schema | 503 | 6.805 | 68,696 |
| json-changing | statement-ownership | 503 | 0.795 | 120,744 |
| json-changing | tokenize-grammar-parameters | 503 | 0.343 | 542,200 |
| json-each-constant | command-ast | 503 | 11.738 | 638,336 |
| json-each-constant | input | 503 | 0.302 | 80,608 |
| json-each-constant | loop-planning | 501 | 34.439 | 5,699,144 |
| json-each-constant | name-resolution | 501 | 25.501 | 1,911,400 |
| json-each-constant | program-finalize | 503 | 0.011 | 28,168 |
| json-each-constant | query-binding | 503 | 6.104 | 685,496 |
| json-each-constant | resolve-and-optimize | 503 | 0.180 | 0 |
| json-each-constant | schema | 503 | 6.766 | 68,696 |
| json-each-constant | statement-ownership | 503 | 0.805 | 120,744 |
| json-each-constant | tokenize-grammar-parameters | 503 | 0.326 | 377,872 |
| json-multiple-consumers | command-ast | 503 | 12.480 | 1,023,104 |
| json-multiple-consumers | input | 503 | 0.299 | 80,608 |
| json-multiple-consumers | loop-planning | 501 | 32.565 | 3,751,152 |
| json-multiple-consumers | name-resolution | 501 | 35.250 | 2,480,456 |
| json-multiple-consumers | program-finalize | 503 | 0.013 | 28,168 |
| json-multiple-consumers | query-binding | 503 | 6.773 | 769,664 |
| json-multiple-consumers | resolve-and-optimize | 503 | 0.202 | 0 |
| json-multiple-consumers | schema | 503 | 6.703 | 68,696 |
| json-multiple-consumers | statement-ownership | 503 | 0.848 | 120,744 |
| json-multiple-consumers | tokenize-grammar-parameters | 503 | 0.668 | 1,399,912 |
| wal | command-ast | 3,690 | 16.717 | 1,824,656 |
| wal | input | 3,690 | 1.022 | 976,760 |
| wal | loop-planning | 12 | 1.529 | 864 |
| wal | name-resolution | 12 | 7.657 | 15,616 |
| wal | program-finalize | 3,690 | 0.102 | 206,640 |
| wal | query-binding | 3,690 | 20.459 | 47,376 |
| wal | resolve-and-optimize | 3,690 | 34.964 | 5,707,424 |
| wal | schema | 3,690 | 22.625 | 573,808 |
| wal | statement-ownership | 3,690 | 1.432 | 885,888 |
| wal | tokenize-grammar-parameters | 3,690 | 22.085 | 2,299,240 |
| writes | command-ast | 14,586 | 23.809 | 8,837,752 |
| writes | input | 14,586 | 2.948 | 6,989,848 |
| writes | loop-planning | 44 | 0.151 | 3,168 |
| writes | name-resolution | 44 | 1.304 | 619,680 |
| writes | program-finalize | 14,586 | 0.441 | 816,816 |
| writes | query-binding | 14,586 | 41.663 | 6,430,000 |
| writes | resolve-and-optimize | 14,586 | 87.862 | 32,597,648 |
| writes | schema | 14,586 | 21.235 | 2,237,552 |
| writes | statement-ownership | 14,586 | 1.812 | 3,501,696 |
| writes | tokenize-grammar-parameters | 14,586 | 26.236 | 10,082,712 |
| fts-phrase | command-ast | 144 | 15.283 | 107,800 |
| fts-phrase | input | 144 | 0.336 | 24,616 |
| fts-phrase | loop-planning | 124 | 1.681 | 6,808 |
| fts-phrase | name-resolution | 124 | 44.932 | 353,656 |
| fts-phrase | program-finalize | 144 | 0.006 | 8,064 |
| fts-phrase | query-binding | 144 | 48.827 | 303,832 |
| fts-phrase | resolve-and-optimize | 144 | 5.459 | 2,960 |
| fts-phrase | schema | 144 | 41.153 | 675,840 |
| fts-phrase | statement-ownership | 144 | 1.178 | 37,216 |
| fts-phrase | tokenize-grammar-parameters | 144 | 16.824 | 175,184 |
| fts-pending | command-ast | 183 | 34.224 | 247,208 |
| fts-pending | input | 183 | 0.341 | 30,096 |
| fts-pending | loop-planning | 92 | 1.552 | 4,864 |
| fts-pending | name-resolution | 92 | 17.128 | 104,176 |
| fts-pending | program-finalize | 183 | 0.007 | 10,248 |
| fts-pending | query-binding | 183 | 37.402 | 182,272 |
| fts-pending | resolve-and-optimize | 183 | 17.395 | 122,624 |
| fts-pending | schema | 183 | 41.011 | 330,120 |
| fts-pending | statement-ownership | 183 | 1.191 | 50,312 |
| fts-pending | tokenize-grammar-parameters | 183 | 16.908 | 197,248 |
| fts4-merge | command-ast | 729 | 32.711 | 1,180,256 |
| fts4-merge | input | 729 | 0.927 | 131,528 |
| fts4-merge | loop-planning | 495 | 2.563 | 37,360 |
| fts4-merge | name-resolution | 495 | 31.727 | 916,848 |
| fts4-merge | program-finalize | 729 | 0.028 | 40,824 |
| fts4-merge | query-binding | 729 | 46.131 | 1,461,688 |
| fts4-merge | resolve-and-optimize | 729 | 6.505 | 333,432 |
| fts4-merge | schema | 729 | 42.421 | 1,377,168 |
| fts4-merge | statement-ownership | 729 | 1.253 | 193,392 |
| fts4-merge | tokenize-grammar-parameters | 729 | 17.705 | 728,272 |
| fts-merge | command-ast | 2,106 | 34.673 | 2,645,480 |
| fts-merge | input | 2,106 | 1.189 | 343,064 |
| fts-merge | loop-planning | 1,674 | 1.803 | 107,656 |
| fts-merge | name-resolution | 1,674 | 31.770 | 1,261,944 |
| fts-merge | program-finalize | 2,106 | 0.073 | 117,936 |
| fts-merge | query-binding | 2,106 | 46.762 | 3,711,336 |
| fts-merge | resolve-and-optimize | 2,106 | 7.003 | 563,616 |
| fts-merge | schema | 2,106 | 42.677 | 2,023,784 |
| fts-merge | statement-ownership | 2,106 | 1.474 | 539,856 |
| fts-merge | tokenize-grammar-parameters | 2,106 | 19.630 | 2,567,872 |
| ownership | command-ast | 5,337 | 53.944 | 2,769,560 |
| ownership | input | 5,337 | 3.715 | 901,784 |
| ownership | loop-planning | 4,689 | 13.838 | 225,160 |
| ownership | name-resolution | 4,689 | 141.075 | 769,712 |
| ownership | program-finalize | 5,337 | 0.113 | 298,872 |
| ownership | query-binding | 5,337 | 42.468 | 2,851,112 |
| ownership | resolve-and-optimize | 5,337 | 27.105 | 742,336 |
| ownership | schema | 5,337 | 376.492 | 35,123,192 |
| ownership | statement-ownership | 5,337 | 12.998 | 1,282,824 |
| ownership | tokenize-grammar-parameters | 5,337 | 121.557 | 3,034,264 |

Native cold VM steps remain in raw query reports and have a different scope.

Hashed work manifest (`benchmarks/results/m16-tail-c10-work-manifest.json`)

The full FTS maintenance family uses a second build of the same source with work counters only. Preparation instrumentation would retain each large setup SQL suffix in its aggregation dictionary and distort live heap/GC history. It is omitted for that profile; its work totals still include setup, and neither instrumented engine supplies acceptance timing.
