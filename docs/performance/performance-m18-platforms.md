# M18 final platform inventories

Five cumulative counts; both unrounded observations strictly below the threshold. Each platform, engine and runtime history is independent. Windows HAS_MOVED stays unavailable in denominator 448. Flags and lost passes are retained, not automatically waived.

| Platform | Measured / population | <1× | <1.2× | <1.6× | <2× | <5× | Meets 241 / 361 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| macos | 448 / 448 | 82 | 180 | 259 | 343 | 442 | No; short 61 / 102 |
| windows | 447 / 448 | 76 | 135 | 231 | 320 | 441 | No; short 106 / 130 |
| linux | 448 / 448 | 68 | 108 | 201 | 259 | 434 | No; short 133 / 160 |

## macos

Every scenario and ratio (`docs/performance/performance-m18-final-macos-full-scenarios.md`), before/after absolute times as CSV (`benchmarks/results/m18-final-macos-full-times.csv`), and [regression review](performance-m18-final-macos-regressions.md).

| Group | Population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Primitive controls | 69 | 41 | 58 | 67 | 67 | 69 |
| Storage controls | 37 | 4 | 20 | 26 | 33 | 36 |
| Shared SQL preparation | 107 | 4 | 24 | 49 | 72 | 107 |
| Ordinary SQL and DML controls | 35 | 7 | 32 | 35 | 35 | 35 |
| Query and aggregate execution | 30 | 6 | 12 | 15 | 23 | 30 |
| JSON and scalar execution | 33 | 0 | 5 | 15 | 29 | 33 |
| Managed callbacks and API | 14 | 2 | 4 | 10 | 14 | 14 |
| RTREE | 10 | 1 | 2 | 4 | 10 | 10 |
| FTS reads | 62 | 14 | 14 | 17 | 29 | 62 |
| FTS writes and merge | 39 | 3 | 8 | 13 | 20 | 34 |
| Transfer and maintenance | 12 | 0 | 1 | 8 | 11 | 12 |

| Threshold | Fresh before | Final | Gained | Lost |
| --- | ---: | ---: | ---: | ---: |
| <1× | 80 | 82 | 6 | 4 |
| <1.2× | 181 | 180 | 5 | 6 |
| <1.6× | 255 | 259 | 10 | 6 |
| <2× | 343 | 343 | 8 | 8 |
| <5× | 439 | 442 | 3 | 0 |

Repeated significant flags require the separate regression review; they are not automatically excused by other gains.

| Flagged identity | Raw managed change % | Native-ratio change % |
| --- | ---: | ---: |
| fts-lookup :: rare-cold | +12.3 / +2.5 | +12.3 / +14.6 |
| fts-merge :: step-16 / WAL/NORMAL | +10.8 / +27.1 | +1.1 / +95.1 |
| fts-merge :: optimize / WAL/NORMAL | +2.2 / -1.8 | +11.5 / +15.0 |
| parity-maintenance :: generated_transfer_no_index | -3.1 / +0.9 | +26.9 / +14.7 |

## windows

Every scenario and ratio (`docs/performance/performance-m18-final-windows-full-scenarios.md`), before/after absolute times as CSV (`benchmarks/results/m18-final-windows-full-times.csv`), and [regression review](performance-m18-final-windows-regressions.md).

| Group | Population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Primitive controls | 69 | 40 | 51 | 61 | 62 | 69 |
| Storage controls | 37 | 3 | 17 | 27 | 29 | 36 |
| Shared SQL preparation | 107 | 6 | 14 | 39 | 73 | 107 |
| Ordinary SQL and DML controls | 35 | 4 | 10 | 22 | 33 | 35 |
| Query and aggregate execution | 30 | 7 | 12 | 15 | 17 | 30 |
| JSON and scalar execution | 33 | 0 | 1 | 8 | 15 | 33 |
| Managed callbacks and API | 14 | 1 | 2 | 7 | 10 | 14 |
| RTREE | 10 | 1 | 1 | 3 | 9 | 10 |
| FTS reads | 62 | 14 | 14 | 26 | 42 | 61 |
| FTS writes and merge | 39 | 0 | 6 | 15 | 18 | 34 |
| Transfer and maintenance | 12 | 0 | 7 | 8 | 12 | 12 |

| Threshold | Fresh before | Final | Gained | Lost |
| --- | ---: | ---: | ---: | ---: |
| <1× | 73 | 76 | 3 | 0 |
| <1.2× | 128 | 135 | 9 | 2 |
| <1.6× | 222 | 231 | 11 | 2 |
| <2× | 312 | 320 | 12 | 4 |
| <5× | 441 | 441 | 0 | 0 |

Repeated significant flags require the separate regression review; they are not automatically excused by other gains.

| Flagged identity | Raw managed change % | Native-ratio change % |
| --- | ---: | ---: |
| m5-prepare :: table_point_query / held_read / string | +14.2 / +9.9 | +15.2 / +11.2 |

## linux

Every scenario and ratio (`docs/performance/performance-m18-final-linux-full-scenarios.md`), before/after absolute times as CSV (`benchmarks/results/m18-final-linux-full-times.csv`), and [regression review](performance-m18-final-linux-regressions.md).

| Group | Population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Primitive controls | 69 | 22 | 40 | 60 | 67 | 69 |
| Storage controls | 37 | 1 | 9 | 29 | 33 | 35 |
| Shared SQL preparation | 107 | 17 | 24 | 43 | 60 | 105 |
| Ordinary SQL and DML controls | 35 | 5 | 8 | 16 | 19 | 35 |
| Query and aggregate execution | 30 | 8 | 10 | 16 | 18 | 30 |
| JSON and scalar execution | 33 | 0 | 0 | 6 | 10 | 33 |
| Managed callbacks and API | 14 | 1 | 1 | 7 | 9 | 14 |
| RTREE | 10 | 0 | 2 | 2 | 3 | 10 |
| FTS reads | 62 | 14 | 14 | 14 | 21 | 60 |
| FTS writes and merge | 39 | 0 | 0 | 6 | 13 | 31 |
| Transfer and maintenance | 12 | 0 | 0 | 2 | 6 | 12 |

| Threshold | Fresh before | Final | Gained | Lost |
| --- | ---: | ---: | ---: | ---: |
| <1× | 68 | 68 | 2 | 2 |
| <1.2× | 106 | 108 | 7 | 5 |
| <1.6× | 199 | 201 | 5 | 3 |
| <2× | 254 | 259 | 9 | 4 |
| <5× | 432 | 434 | 2 | 0 |

Repeated significant flags require the separate regression review; they are not automatically excused by other gains.

| Flagged identity | Raw managed change % | Native-ratio change % |
| --- | ---: | ---: |
| None at this platform’s repeated significant threshold | — | — |
