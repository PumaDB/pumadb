# M17 FTS work attribution

WORK-only process totals include setup, warmups, preparation and cleanup. Timing is diagnostic only. Lookup fixtures are native-written; extension/maintenance totals include managed fixture ingestion. No phase SQL retention.

Counters accumulate over the entire process. They are not per-query values,
native VM steps, physical disk traffic, heap peaks, or acceptance timings.

| Scenario | Structure reads | B-tree seeks | Decoded payload B | Segment decoded position B | Short leaf advances / single positions | Content reads | Document token B / tokens | Merged rows / output B |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| rare-small | 10 | 20 | 45,330 | 10 | 0 / 10 | 0 | 0 / 0 | 0 / 0 |
| rare-cold | 10 | 30 | 85,820 | 10 | 0 / 10 | 0 | 0 / 0 | 0 / 0 |
| absent-cold | 10 | 30 | 86,110 | 0 | 0 / 0 | 0 | 0 / 0 | 0 / 0 |
| rare-warm | 10 | 30 | 85,820 | 10 | 0 / 10 | 0 | 0 / 0 | 0 / 0 |
| rotating-terms | 10 | 20,010 | 54,848,180 | 10,000 | 0 / 10,000 | 0 | 0 / 0 | 0 / 0 |
| common-cold | 10 | 30 | 693,700 | 200,000 | 199,830 / 200,000 | 0 | 0 / 0 | 0 / 0 |
| common-warm | 10 | 30 | 693,700 | 200,000 | 199,830 / 200,000 | 0 | 0 / 0 | 0 / 0 |
| phrase-cold | 10 | 50 | 207,570 | 20 | 2,820 / 20 | 0 | 0 / 0 | 0 / 0 |
| phrase-warm | 10 | 50 | 815,320 | 20 | 2,820 / 20 | 0 | 0 / 0 | 0 / 0 |
| common-large-cold | 10 | 40 | 1,949,120 | 600,000 | 599,520 / 600,000 | 0 | 0 / 0 | 0 / 0 |
| common-large-warm | 10 | 40 | 1,949,120 | 600,000 | 599,520 / 600,000 | 0 | 0 / 0 | 0 / 0 |
| common-limit | 10 | 40 | 126,550 | 0 | 0 / 0 | 0 | 0 / 0 | 0 / 0 |
| boolean-cold | 10 | 50 | 166,820 | 0 | 0 / 0 | 0 | 0 / 0 | 0 / 0 |
| prefix-cold | 10 | 30 | 85,900 | 0 | 0 / 0 | 0 | 0 / 0 | 0 / 0 |
| prefix-indexed | 10 | 30 | 693,830 | 200,000 | 199,830 / 200,000 | 0 | 0 / 0 | 0 / 0 |
| rank-cold | 10 | 60 | 167,020 | 0 | 0 / 0 | 0 | 0 / 0 | 0 / 0 |
| detail-none | 10 | 30 | 85,960 | 0 | 0 / 0 | 0 | 0 / 0 | 0 / 0 |
| detail-column | 10 | 30 | 85,990 | 10 | 0 / 10 | 0 | 0 / 0 | 0 / 0 |
| contentless-deleted | 10 | 30 | 126,280 | 10 | 0 / 10 | 0 | 0 / 0 | 0 / 0 |
| common-limit-warm | 10 | 40 | 126,550 | 0 | 0 / 0 | 0 | 0 / 0 | 0 / 0 |
| common-limit-none | 10 | 70 | 146,440 | 0 | 0 / 0 | 0 | 0 / 0 | 0 / 0 |
| common-limit-column | 10 | 40 | 126,690 | 0 | 0 / 0 | 0 | 0 / 0 | 0 / 0 |
| common-limit-deleted | 10 | 40 | 248,050 | 0 | 0 / 0 | 0 | 0 / 0 | 0 / 0 |
| common-limit-segments | 10 | 90 | 329,550 | 0 | 0 / 0 | 0 | 0 / 0 | 0 / 0 |
| common-limit-offset | 10 | 40 | 1,949,120 | 599,900 | 599,430 / 599,900 | 0 | 0 / 0 | 0 / 0 |
| common-limit-rowid | 10 | 40 | 249,040 | 0 | 13,710 / 0 | 0 | 0 / 0 | 0 / 0 |
| common-limit-desc | 10 | 40 | 249,040 | 0 | 0 / 0 | 0 | 0 / 0 | 0 / 0 |
| common-desc-warm | 10 | 40 | 244,035,010 | 0 | 0 / 0 | 0 | 0 / 0 | 0 / 0 |
| common-desc-none | 10 | 70 | 227,740 | 0 | 0 / 0 | 0 | 0 / 0 | 0 / 0 |
| common-desc-column | 10 | 40 | 249,170 | 0 | 0 / 0 | 0 | 0 / 0 | 0 / 0 |
| common-desc-deleted | 10 | 40 | 370,540 | 0 | 0 / 0 | 0 | 0 / 0 | 0 / 0 |
| common-desc-segments | 10 | 90 | 654,750 | 0 | 0 / 0 | 0 | 0 / 0 | 0 / 0 |
| common-desc-scan | 10 | 40 | 2,112,130 | 600,000 | 0 / 600,000 | 0 | 0 / 0 | 0 / 0 |
| common-desc-rowid | 10 | 40 | 289,540 | 0 | 0 / 0 | 0 | 0 / 0 | 0 / 0 |
| common-rowid-segments | 10 | 90 | 654,750 | 0 | 13,900 / 0 | 0 | 0 / 0 | 0 / 0 |
| common-rowid-multilevel | 10 | 40 | 13,610 | 0 | 320 / 0 | 0 | 0 / 0 | 0 / 0 |
| common-desc-multilevel | 10 | 40 | 13,600 | 0 | 0 / 0 | 0 | 0 / 0 | 0 / 0 |
| common-rowid-no-index | 10 | 40 | 1,949,120 | 0 | 599,420 / 0 | 0 | 0 / 0 | 0 / 0 |
| common-desc-no-index | 10 | 40 | 1,949,120 | 0 | 0 / 0 | 0 | 0 / 0 | 0 / 0 |
| cached-desc | 10 | 40 | 2,112,130 | 600,000 | 0 / 600,000 | 0 | 0 / 0 | 0 / 0 |
| cached-asc | 10 | 40 | 1,949,120 | 600,000 | 599,520 / 600,000 | 0 | 0 / 0 | 0 / 0 |
| cached-rowid | 10 | 40 | 1,949,120 | 600,000 | 599,520 / 600,000 | 0 | 0 / 0 | 0 / 0 |
| cached-desc-rowid | 10 | 40 | 2,112,130 | 600,000 | 0 / 600,000 | 0 | 0 / 0 | 0 / 0 |
| cached-column | 10 | 40 | 2,112,130 | 600,000 | 0 / 600,000 | 0 | 0 / 0 | 0 / 0 |
| cached-prefix | 10 | 40 | 2,112,410 | 600,000 | 0 / 600,000 | 0 | 0 / 0 | 0 / 0 |
| cached-none | 10 | 70 | 794,740 | 0 | 0 / 0 | 0 | 0 / 0 | 0 / 0 |
| cached-column-detail | 10 | 40 | 2,071,750 | 600,000 | 0 / 600,000 | 0 | 0 / 0 | 0 / 0 |
| cached-deleted | 10 | 40 | 3,367,070 | 514,290 | 0 / 514,290 | 0 | 0 / 0 | 0 / 0 |
| cached-desc-scan | 10 | 40 | 2,112,130 | 600,000 | 0 / 600,000 | 0 | 0 / 0 | 0 / 0 |
| fts4-term | 0 | 50 | 368,090 | 0 | 0 / 0 | 10,000 | 308,000 / 48,000 | 0 / 0 |
| fts4-prefix | 0 | 50 | 368,090 | 0 | 0 / 0 | 10,000 | 308,000 / 48,000 | 0 / 0 |
| fts4-prefix-indexed | 0 | 60 | 368,200 | 0 | 0 / 0 | 10,000 | 308,000 / 48,000 | 0 / 0 |
| fts4-rowid-point | 0 | 50 | 368,090 | 0 | 0 / 0 | 10,000 | 308,000 / 48,000 | 0 / 0 |
| fts4-snippet | 0 | 50 | 3,868,090 | 0 | 0 / 0 | 110,000 | 308,000 / 48,000 | 0 / 0 |
| fts5-term | 10 | 20 | 362,280 | 0 | 0 / 0 | 10,000 | 308,000 / 48,000 | 0 / 0 |
| fts5-phrase | 10 | 20 | 362,280 | 0 | 0 / 0 | 10,000 | 308,000 / 48,000 | 0 / 0 |
| fts5-prefix | 10 | 20 | 362,280 | 0 | 0 / 0 | 10,000 | 308,000 / 48,000 | 0 / 0 |
| fts5-prefix-indexed | 10 | 20 | 362,390 | 0 | 0 / 0 | 10,000 | 308,000 / 48,000 | 0 / 0 |
| fts5-rowid-point | 10 | 20 | 362,280 | 0 | 0 / 0 | 10,000 | 308,000 / 48,000 | 0 / 0 |
| fts5-snippet | 10 | 20 | 3,862,280 | 0 | 0 / 0 | 110,000 | 308,000 / 48,000 | 0 / 0 |
| contentless-maintenance | 11,860 | 14,900 | 31,406,310 | 223,480 | 573,130 / 223,480 | 24,440 | 11,145,670 / 1,512,200 | 270,000 / 891,910 |
| fts4-completion | 0 | 1,098 | 63,381,960 | 0 | 0 / 0 | 0 | 0 / 0 | 856,080 / 3,085,497 |
| fts5-completion | 477 | 5,814 | 97,388,262 | 306,990 | 1,989,333 / 306,990 | 0 | 0 / 0 | 1,672,569 / 6,140,664 |
| large-update | 19 | 65 | 3,803,658 | 180,000 | 181,602 / 180,000 | 5,400 | 56,700 / 10,800 | 0 / 0 |
| complete-phrase | 22 | 804 | 7,585,906 | 931,304 | 403,458 / 232,552 | 0 | 0 / 0 | 0 / 0 |

All 49 original lookup controls are profiled, including the original 26 misses
and the 23 initial ledger lookup targets assigned to M17.6. The 11 assigned
extension read targets retain their setup-inclusive scope. Counts alone do not
establish exclusive latency shares; clean paired timings and ownership/GC reports
remain the acceptance evidence. MergeOutputBytes counts published data leaves;
Position bytes cover FTS5 SegmentCursor.DecodePositions, not every FTS decoder.
Token bytes/counts cover document ingestion, not query/auxiliary tokenization.
FTS4 inline roots and separate directory/doclist-index metadata are excluded.
The completion reports retain total index geometry separately.

Hashed manifest (`benchmarks/results/m17-fts-c16-work-manifest.json`)
