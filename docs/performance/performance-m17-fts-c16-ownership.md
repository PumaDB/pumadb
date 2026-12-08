# M17 FTS live pending and undo ownership

Nine untimed memory/NORMAL/FULL histories. Forced-GC process heap includes the database, harness and previous report objects; it is not a per-table peak. Pending/write-view values are diagnostic charges. Undo position payload counts distinct referenced lists' used positions only (8 B each), excluding list capacity, keys and metadata. Snapshot charges sum checkpoint-local term/posting estimates and may double-count shared position lists; saved deletion records are counted separately, not included in snapshot charges. No native allocator comparison or timing acceptance. Queries and integrity are verified after nested flush rollback; fresh native differential correctness lives in M17FtsWriteTests.

Values are before → current. Diagnostic charges describe logical ownership,
not managed allocation or native heap equivalence. Every history restores the
same 768 rows and MATCH results after nested replacement, flush and rollback.

| Definition / mode / stage | Pending charge B | Undo entries / position payload B | Snapshots / summed charge B | Borrowing tables |
| --- | ---: | ---: | ---: | ---: |
| fts4 / memory / committed-base | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts4 / memory / live-pending | 170,296 → 170,296 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts4 / memory / outer-undo | 262,761 → 262,761 | 2,688 → 2,688 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts4 / memory / nested-undo | 354,921 → 354,921 | 5,376 → 5,376 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts4 / memory / flushed-with-savepoints | 0 → 0 | 0 → 0 / 0 → 0 | 2 → 2 / 433,057 → 433,057 | 0 → 0 |
| fts4 / memory / inner-restored | 262,761 → 262,761 | 0 → 0 / 0 → 0 | 2 → 2 / 433,057 → 433,057 | 0 → 0 |
| fts4 / memory / committed-restored | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts4 / memory / active-first-row | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 1 → 1 |
| fts4 / memory / after-reset | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts4 / WAL/NORMAL / committed-base | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts4 / WAL/NORMAL / live-pending | 170,296 → 170,296 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts4 / WAL/NORMAL / outer-undo | 262,761 → 262,761 | 2,688 → 2,688 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts4 / WAL/NORMAL / nested-undo | 354,921 → 354,921 | 5,376 → 5,376 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts4 / WAL/NORMAL / flushed-with-savepoints | 0 → 0 | 0 → 0 / 0 → 0 | 2 → 2 / 433,057 → 433,057 | 0 → 0 |
| fts4 / WAL/NORMAL / inner-restored | 262,761 → 262,761 | 0 → 0 / 0 → 0 | 2 → 2 / 433,057 → 433,057 | 0 → 0 |
| fts4 / WAL/NORMAL / committed-restored | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts4 / WAL/NORMAL / active-first-row | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 1 → 1 |
| fts4 / WAL/NORMAL / after-reset | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts4 / WAL/FULL / committed-base | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts4 / WAL/FULL / live-pending | 170,296 → 170,296 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts4 / WAL/FULL / outer-undo | 262,761 → 262,761 | 2,688 → 2,688 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts4 / WAL/FULL / nested-undo | 354,921 → 354,921 | 5,376 → 5,376 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts4 / WAL/FULL / flushed-with-savepoints | 0 → 0 | 0 → 0 / 0 → 0 | 2 → 2 / 433,057 → 433,057 | 0 → 0 |
| fts4 / WAL/FULL / inner-restored | 262,761 → 262,761 | 0 → 0 / 0 → 0 | 2 → 2 / 433,057 → 433,057 | 0 → 0 |
| fts4 / WAL/FULL / committed-restored | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts4 / WAL/FULL / active-first-row | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 1 → 1 |
| fts4 / WAL/FULL / after-reset | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5 / memory / committed-base | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5 / memory / live-pending | 170,295 → 170,295 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5 / memory / outer-undo | 262,760 → 262,760 | 2,688 → 2,688 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5 / memory / nested-undo | 354,920 → 354,920 | 5,376 → 5,376 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5 / memory / flushed-with-savepoints | 0 → 0 | 0 → 0 / 0 → 0 | 2 → 2 / 433,055 → 433,055 | 0 → 0 |
| fts5 / memory / inner-restored | 262,760 → 262,760 | 0 → 0 / 0 → 0 | 2 → 2 / 433,055 → 433,055 | 0 → 0 |
| fts5 / memory / committed-restored | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5 / memory / active-first-row | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 1 → 1 |
| fts5 / memory / after-reset | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5 / WAL/NORMAL / committed-base | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5 / WAL/NORMAL / live-pending | 170,295 → 170,295 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5 / WAL/NORMAL / outer-undo | 262,760 → 262,760 | 2,688 → 2,688 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5 / WAL/NORMAL / nested-undo | 354,920 → 354,920 | 5,376 → 5,376 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5 / WAL/NORMAL / flushed-with-savepoints | 0 → 0 | 0 → 0 / 0 → 0 | 2 → 2 / 433,055 → 433,055 | 0 → 0 |
| fts5 / WAL/NORMAL / inner-restored | 262,760 → 262,760 | 0 → 0 / 0 → 0 | 2 → 2 / 433,055 → 433,055 | 0 → 0 |
| fts5 / WAL/NORMAL / committed-restored | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5 / WAL/NORMAL / active-first-row | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 1 → 1 |
| fts5 / WAL/NORMAL / after-reset | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5 / WAL/FULL / committed-base | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5 / WAL/FULL / live-pending | 170,295 → 170,295 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5 / WAL/FULL / outer-undo | 262,760 → 262,760 | 2,688 → 2,688 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5 / WAL/FULL / nested-undo | 354,920 → 354,920 | 5,376 → 5,376 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5 / WAL/FULL / flushed-with-savepoints | 0 → 0 | 0 → 0 / 0 → 0 | 2 → 2 / 433,055 → 433,055 | 0 → 0 |
| fts5 / WAL/FULL / inner-restored | 262,760 → 262,760 | 0 → 0 / 0 → 0 | 2 → 2 / 433,055 → 433,055 | 0 → 0 |
| fts5 / WAL/FULL / committed-restored | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5 / WAL/FULL / active-first-row | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 1 → 1 |
| fts5 / WAL/FULL / after-reset | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5-contentless / memory / committed-base | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5-contentless / memory / live-pending | 170,295 → 170,295 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5-contentless / memory / outer-undo | 255,387 → 255,387 | 2,304 → 2,304 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5-contentless / memory / nested-undo | 340,379 → 340,379 | 4,608 → 4,608 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5-contentless / memory / flushed-with-savepoints | 0 → 0 | 0 → 0 / 0 → 0 | 2 → 2 / 423,634 → 423,634 | 0 → 0 |
| fts5-contentless / memory / inner-restored | 255,387 → 255,387 | 0 → 0 / 0 → 0 | 2 → 2 / 423,634 → 423,634 | 0 → 0 |
| fts5-contentless / memory / committed-restored | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5-contentless / memory / active-first-row | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 1 → 1 |
| fts5-contentless / memory / after-reset | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5-contentless / WAL/NORMAL / committed-base | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5-contentless / WAL/NORMAL / live-pending | 170,295 → 170,295 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5-contentless / WAL/NORMAL / outer-undo | 255,387 → 255,387 | 2,304 → 2,304 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5-contentless / WAL/NORMAL / nested-undo | 340,379 → 340,379 | 4,608 → 4,608 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5-contentless / WAL/NORMAL / flushed-with-savepoints | 0 → 0 | 0 → 0 / 0 → 0 | 2 → 2 / 423,634 → 423,634 | 0 → 0 |
| fts5-contentless / WAL/NORMAL / inner-restored | 255,387 → 255,387 | 0 → 0 / 0 → 0 | 2 → 2 / 423,634 → 423,634 | 0 → 0 |
| fts5-contentless / WAL/NORMAL / committed-restored | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5-contentless / WAL/NORMAL / active-first-row | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 1 → 1 |
| fts5-contentless / WAL/NORMAL / after-reset | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5-contentless / WAL/FULL / committed-base | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5-contentless / WAL/FULL / live-pending | 170,295 → 170,295 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5-contentless / WAL/FULL / outer-undo | 255,387 → 255,387 | 2,304 → 2,304 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5-contentless / WAL/FULL / nested-undo | 340,379 → 340,379 | 4,608 → 4,608 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5-contentless / WAL/FULL / flushed-with-savepoints | 0 → 0 | 0 → 0 / 0 → 0 | 2 → 2 / 423,634 → 423,634 | 0 → 0 |
| fts5-contentless / WAL/FULL / inner-restored | 255,387 → 255,387 | 0 → 0 / 0 → 0 | 2 → 2 / 423,634 → 423,634 | 0 → 0 |
| fts5-contentless / WAL/FULL / committed-restored | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |
| fts5-contentless / WAL/FULL / active-first-row | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 1 → 1 |
| fts5-contentless / WAL/FULL / after-reset | 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 / 0 → 0 | 0 → 0 |

Raw baseline (`benchmarks/results/m17-fts-c16-ownership-baseline.json`) · Raw current (`benchmarks/results/m17-fts-c16-ownership-current.json`) · Manifest (`benchmarks/results/m17-fts-c16-ownership-manifest.json`)
