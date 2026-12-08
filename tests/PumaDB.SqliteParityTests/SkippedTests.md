# Skipped SQLite parity tests

**188 tests remain skipped in the original imported suite.** The 386 cases in original sections 1, 3, 6, 7, 8, 9, 11, 12 and 13 are enabled and covered by the normal native-oracle run. Original section numbers remain stable here. [RestoredTests.json](RestoredTests.json) lists every restored case; [implementation and verification](../../docs/testing/sqlite-parity-features.md) describes the changes. The later M19 corpus has separate case and source-boundary ledgers; see the [M19.13 appendix](#m1913-corpus-boundaries).

`SkippedTests.json` is the discovery source of truth. Source fixtures and IDs are unchanged.

| Original section | Feature | Restored tests |
| --- | --- | ---: |
| 1 | Math functions | 67 |
| 3 | Percentile aggregates and windows | 121 |
| 6 | Live table and index cursors across rollback | 132 |
| 7 | Live RTREE cursors across rollback | 2 |
| 8 | Backup between different page sizes | 60 |
| 9 | Read-only BLOB lifetime across ROLLBACK TO | 1 |
| 11 | VACUUM INTO page-size requests | 1 |
| 12 | Compatible generated-column record transfer | 1 |
| 13 | Permissive malformed-JSONB traversal | 1 |

## 2. 148 tests

Tests rollback journal modes, journal-mode transitions, or disabled journaling; persistent storage supports WAL/NORMAL and WAL/FULL only.

- `SQLiteParity[jrnlmode3.test:32:jrnlmode3-1.1]`
- `SQLiteParity[jrnlmode3.test:41:jrnlmode3-1.2]`
- `SQLiteParity[jrnlmode3.test:53:jrnlmode3-2.1]`
- `SQLiteParity[jrnlmode3.test:63:jrnlmode3-2.2]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.1.1:{"cell":1,"from":"delete","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.1.2:{"cell":2,"from":"delete","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.1.3:{"cell":3,"from":"delete","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.1.4:{"cell":4,"from":"delete","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.1.5:{"cell":5,"from":"delete","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.1.6:{"cell":6,"from":"delete","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.2.1:{"cell":1,"from":"delete","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.2.2:{"cell":2,"from":"delete","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.2.3:{"cell":3,"from":"delete","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.2.4:{"cell":4,"from":"delete","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.2.5:{"cell":5,"from":"delete","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.2.6:{"cell":6,"from":"delete","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.3.1:{"cell":1,"from":"delete","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.3.2:{"cell":2,"from":"delete","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.3.3:{"cell":3,"from":"delete","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.3.4:{"cell":4,"from":"delete","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.3.5:{"cell":5,"from":"delete","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.3.6:{"cell":6,"from":"delete","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.4.1:{"cell":1,"from":"delete","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.4.2:{"cell":2,"from":"delete","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.4.3:{"cell":3,"from":"delete","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.4.4:{"cell":4,"from":"delete","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.4.5:{"cell":5,"from":"delete","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.4.6:{"cell":6,"from":"delete","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.5.1:{"cell":1,"from":"persist","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.5.2:{"cell":2,"from":"persist","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.5.3:{"cell":3,"from":"persist","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.5.4:{"cell":4,"from":"persist","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.5.5:{"cell":5,"from":"persist","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.5.6:{"cell":6,"from":"persist","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.6.1:{"cell":1,"from":"persist","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.6.2:{"cell":2,"from":"persist","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.6.3:{"cell":3,"from":"persist","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.6.4:{"cell":4,"from":"persist","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.6.5:{"cell":5,"from":"persist","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.6.6:{"cell":6,"from":"persist","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.7.1:{"cell":1,"from":"persist","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.7.2:{"cell":2,"from":"persist","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.7.3:{"cell":3,"from":"persist","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.7.4:{"cell":4,"from":"persist","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.7.5:{"cell":5,"from":"persist","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.7.6:{"cell":6,"from":"persist","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.8.1:{"cell":1,"from":"persist","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.8.2:{"cell":2,"from":"persist","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.8.3:{"cell":3,"from":"persist","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.8.4:{"cell":4,"from":"persist","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.8.5:{"cell":5,"from":"persist","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.8.6:{"cell":6,"from":"persist","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.9.1:{"cell":1,"from":"truncate","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.9.2:{"cell":2,"from":"truncate","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.9.3:{"cell":3,"from":"truncate","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.9.4:{"cell":4,"from":"truncate","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.9.5:{"cell":5,"from":"truncate","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.9.6:{"cell":6,"from":"truncate","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.10.1:{"cell":1,"from":"truncate","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.10.2:{"cell":2,"from":"truncate","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.10.3:{"cell":3,"from":"truncate","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.10.4:{"cell":4,"from":"truncate","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.10.5:{"cell":5,"from":"truncate","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.10.6:{"cell":6,"from":"truncate","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.11.1:{"cell":1,"from":"truncate","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.11.2:{"cell":2,"from":"truncate","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.11.3:{"cell":3,"from":"truncate","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.11.4:{"cell":4,"from":"truncate","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.11.5:{"cell":5,"from":"truncate","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.11.6:{"cell":6,"from":"truncate","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.12.1:{"cell":1,"from":"truncate","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.12.2:{"cell":2,"from":"truncate","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.12.3:{"cell":3,"from":"truncate","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.12.4:{"cell":4,"from":"truncate","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.12.5:{"cell":5,"from":"truncate","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.12.6:{"cell":6,"from":"truncate","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.13.1:{"cell":1,"from":"memory","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.13.2:{"cell":2,"from":"memory","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.13.3:{"cell":3,"from":"memory","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.13.4:{"cell":4,"from":"memory","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.13.5:{"cell":5,"from":"memory","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.13.6:{"cell":6,"from":"memory","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.14.1:{"cell":1,"from":"memory","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.14.2:{"cell":2,"from":"memory","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.14.3:{"cell":3,"from":"memory","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.14.4:{"cell":4,"from":"memory","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.14.5:{"cell":5,"from":"memory","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.14.6:{"cell":6,"from":"memory","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.15.1:{"cell":1,"from":"memory","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.15.2:{"cell":2,"from":"memory","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.15.3:{"cell":3,"from":"memory","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.15.4:{"cell":4,"from":"memory","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.15.5:{"cell":5,"from":"memory","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.15.6:{"cell":6,"from":"memory","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.16.1:{"cell":1,"from":"memory","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.16.2:{"cell":2,"from":"memory","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.16.3:{"cell":3,"from":"memory","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.16.4:{"cell":4,"from":"memory","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.16.5:{"cell":5,"from":"memory","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.16.6:{"cell":6,"from":"memory","to":"off"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.17.1:{"cell":1,"from":"off","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.17.2:{"cell":2,"from":"off","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.17.3:{"cell":3,"from":"off","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.17.4:{"cell":4,"from":"off","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.17.5:{"cell":5,"from":"off","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.17.6:{"cell":6,"from":"off","to":"delete"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.18.1:{"cell":1,"from":"off","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.18.2:{"cell":2,"from":"off","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.18.3:{"cell":3,"from":"off","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.18.4:{"cell":4,"from":"off","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.18.5:{"cell":5,"from":"off","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.18.6:{"cell":6,"from":"off","to":"persist"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.19.1:{"cell":1,"from":"off","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.19.2:{"cell":2,"from":"off","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.19.3:{"cell":3,"from":"off","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.19.4:{"cell":4,"from":"off","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.19.5:{"cell":5,"from":"off","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.19.6:{"cell":6,"from":"off","to":"truncate"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.20.1:{"cell":1,"from":"off","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.20.2:{"cell":2,"from":"off","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.20.3:{"cell":3,"from":"off","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.20.4:{"cell":4,"from":"off","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.20.5:{"cell":5,"from":"off","to":"memory"}]`
- `SQLiteParity[jrnlmode3.test:76:jrnlmode3-3.20.6:{"cell":6,"from":"off","to":"memory"}]`
- `SQLiteParity[pager3.test:24:pager3-1.1.1:{"tn":"1"}]`
- `SQLiteParity[pager3.test:24:pager3-1.2.1:{"tn":"2"}]`
- `SQLiteParity[pager3.test:24:pager3-1.3.1:{"tn":"3"}]`
- `SQLiteParity[pager3.test:24:pager3-1.4.1:{"tn":"4"}]`
- `SQLiteParity[pager3.test:24:pager3-1.5.1:{"tn":"5"}]`
- `SQLiteParity[pager3.test:24:pager3-1.6.1:{"tn":"6"}]`
- `SQLiteParity[incrvacuum3.test:87:incrvacuum3-1.1.1.1:{"journal":"delete","tn":"1"}]`
- `SQLiteParity[incrvacuum3.test:87:incrvacuum3-1.1.1.2:{"journal":"delete","tn":"1"}]`
- `SQLiteParity[incrvacuum3.test:87:incrvacuum3-1.1.2.1:{"journal":"delete","tn":"2"}]`
- `SQLiteParity[incrvacuum3.test:87:incrvacuum3-1.1.2.2:{"journal":"delete","tn":"2"}]`
- `SQLiteParity[incrvacuum3.test:87:incrvacuum3-1.1.3.1:{"journal":"delete","tn":"3"}]`
- `SQLiteParity[incrvacuum3.test:87:incrvacuum3-1.1.3.2:{"journal":"delete","tn":"3"}]`
- `SQLiteParity[incrvacuum3.test:87:incrvacuum3-1.1.4.1:{"journal":"delete","tn":"4"}]`
- `SQLiteParity[incrvacuum3.test:87:incrvacuum3-1.1.4.2:{"journal":"delete","tn":"4"}]`
- `SQLiteParity[incrvacuum3.test:87:incrvacuum3-1.1.5.1:{"journal":"delete","tn":"5"}]`
- `SQLiteParity[incrvacuum3.test:87:incrvacuum3-1.1.5.2:{"journal":"delete","tn":"5"}]`
- `SQLiteParity[incrvacuum3.test:87:incrvacuum3-1.1.6.1:{"journal":"delete","tn":"6"}]`
- `SQLiteParity[incrvacuum3.test:87:incrvacuum3-1.1.6.2:{"journal":"delete","tn":"6"}]`
- `SQLiteParity[incrvacuum3.test:87:incrvacuum3-1.1.7.1:{"journal":"delete","tn":"7"}]`
- `SQLiteParity[incrvacuum3.test:87:incrvacuum3-1.1.7.2:{"journal":"delete","tn":"7"}]`
- `SQLiteParity[incrvacuum3.test:87:incrvacuum3-1.1.8.1:{"journal":"delete","tn":"8"}]`
- `SQLiteParity[incrvacuum3.test:87:incrvacuum3-1.1.8.2:{"journal":"delete","tn":"8"}]`
- `SQLiteParity[incrvacuum3.test:148:incrvacuum3-1.1.x.1:{"journal":"delete"}]`
- `SQLiteParity[incrvacuum3.test:150:incrvacuum3-1.1.x.2:{"journal":"delete"}]`

## 4. 21 tests

Excluded legacy PRAGMA behavior (see docs/reference/feature-matrix.md).

- `SQLiteParity[without_rowid3.test:186:without_rowid3-1.3.5.2.7:{"operation":"5.2","variant":3}]`
- `SQLiteParity[without_rowid3.test:198:without_rowid3-1.4.5.2:{"operation":"5.2","variant":4}]`
- `SQLiteParity[without_rowid3.test:1502:without_rowid3-17.1.1]`
- `SQLiteParity[without_rowid3.test:1529:without_rowid3-17.1.5]`
- `SQLiteParity[without_rowid3.test:1538:without_rowid3-17.1.6]`
- `SQLiteParity[without_rowid3.test:1545:without_rowid3-17.1.7]`
- `SQLiteParity[without_rowid3.test:1548:without_rowid3-17.1.8]`
- `SQLiteParity[without_rowid3.test:1551:without_rowid3-17.1.9]`
- `SQLiteParity[without_rowid3.test:1554:without_rowid3-17.1.10]`
- `SQLiteParity[without_rowid3.test:1510:without_rowid3-17.1.2]`
- `SQLiteParity[without_rowid3.test:1562:without_rowid3-17.1.11]`
- `SQLiteParity[without_rowid3.test:1579:without_rowid3-17.2.1]`
- `SQLiteParity[without_rowid3.test:1588:without_rowid3-17.2.2]`
- `SQLiteParity[without_rowid3.test:1596:without_rowid3-17.2.3]`
- `SQLiteParity[without_rowid3.test:1599:without_rowid3-17.2.4]`
- `SQLiteParity[without_rowid3.test:1602:without_rowid3-17.2.5]`
- `SQLiteParity[without_rowid3.test:1605:without_rowid3-17.2.6]`
- `SQLiteParity[without_rowid3.test:1608:without_rowid3-17.2.7]`
- `SQLiteParity[without_rowid3.test:1611:without_rowid3-17.2.8]`
- `SQLiteParity[without_rowid3.test:1614:without_rowid3-17.2.9]`
- `SQLiteParity[without_rowid3.test:1617:without_rowid3-17.2.10]`

## 5. 18 tests

Rollback-journal locking/recovery or journal-mode transition schedule; PumaDB persists in WAL only.

- `SQLiteMac[lock2:lock2:puma:native]`
- `SQLiteMac[busy:busy:puma:native]`
- `SQLiteMac[tkt-5d863f876e:ticket:puma:native]`
- `SQLiteMac[lock2:lock2:native:puma]`
- `SQLiteMac[busy:busy:native:puma]`
- `SQLiteMac[tkt-5d863f876e:ticket:native:puma]`
- `SQLiteMac[lock2:lock2:puma:puma]`
- `SQLiteMac[busy:busy:puma:puma]`
- `SQLiteMac[tkt-5d863f876e:ticket:puma:puma]`
- `SQLiteMac[walbak:backup:puma:native:delete/delete/delete]`
- `SQLiteMac[walbak:backup:puma:native:delete/wal/wal]`
- `SQLiteMac[walbak:backup:puma:native:wal/delete/wal]`
- `SQLiteMac[walbak:backup:native:puma:delete/delete/delete]`
- `SQLiteMac[walbak:backup:native:puma:delete/wal/wal]`
- `SQLiteMac[walbak:backup:native:puma:wal/delete/wal]`
- `SQLiteMac[ioerr:recovery:puma:native:BeforeOperation]`
- `SQLiteMac[ioerr:recovery:puma:native:AfterPrefix]`
- `SQLiteMac[ioerr:recovery:puma:native:AfterOperation]`

## 10. 1 tests

Rollback-journal BEGIN EXCLUSIVE reader blocking differs from the supported WAL reader/writer concurrency contract.

- `SQLiteParity[ext/rtree/rtreeD.test:49:rtreeD-1.local.4]`


## M19.13 corpus boundaries

These are reviewed applicability dispositions, not new passing tests or an
invented total of runtime skips. The 837 named exclusions in the 641-source M19
admission denominator remain in `tests/PumaDB.SqliteParityTests/UpstreamM19/admission.json`,
with full bodies/reasons in [exclusions.json](UpstreamM19/exclusions.json).
Whole-source guards and native/binding boundaries add no execution credit.
The original imported suite's 188 skips above are unchanged.

The following 16 original ticket cases require optional enhanced FTS3 AND/OR
grammar. All other 12 cases in that file execute in both WAL policies:

- `tkt-bdc6bbbb38-1.1.3`
- `tkt-bdc6bbbb38-1.1.4`
- `tkt-bdc6bbbb38-1.1.6`
- `tkt-bdc6bbbb38-1.1.7`
- `tkt-bdc6bbbb38-1.2.3`
- `tkt-bdc6bbbb38-1.2.4`
- `tkt-bdc6bbbb38-1.2.6`
- `tkt-bdc6bbbb38-1.2.7`
- `tkt-bdc6bbbb38-2.1.3`
- `tkt-bdc6bbbb38-2.1.4`
- `tkt-bdc6bbbb38-2.1.6`
- `tkt-bdc6bbbb38-2.1.7`
- `tkt-bdc6bbbb38-2.2.3`
- `tkt-bdc6bbbb38-2.2.4`
- `tkt-bdc6bbbb38-2.2.6`
- `tkt-bdc6bbbb38-2.2.7`

The following 64 source files require optional vec1 or recovery modules. Their
shared module guards run before their assertions. Complete source/guard hashes
and every static assertion/expansion site are recorded in
[remaining-source-reviews.json](UpstreamM19/remaining-source-reviews.json);
no conditional loop population is counted as executed:

- `ext/recover/recover1.test`
- `ext/recover/recoverbuild.test`
- `ext/recover/recoverclobber.test`
- `ext/recover/recovercorrupt.test`
- `ext/recover/recovercorrupt2.test`
- `ext/recover/recovercorrupt3.test`
- `ext/recover/recovercorrupt4.test`
- `ext/recover/recoverfault.test`
- `ext/recover/recoverfault2.test`
- `ext/recover/recoverold.test`
- `ext/recover/recoverpgsz.test`
- `ext/recover/recoverrowid.test`
- `ext/recover/recoverslowidx.test`
- `ext/recover/recoversql.test`
- `ext/vec1/test/vec1aa.test`
- `ext/vec1/test/vec1ab.test`
- `ext/vec1/test/vec1ac.test`
- `ext/vec1/test/vec1alter.test`
- `ext/vec1/test/vec1binary.test`
- `ext/vec1/test/vec1binary2.test`
- `ext/vec1/test/vec1blocksize.test`
- `ext/vec1/test/vec1cat.test`
- `ext/vec1/test/vec1cat2.test`
- `ext/vec1/test/vec1config.test`
- `ext/vec1/test/vec1corrupt.test`
- `ext/vec1/test/vec1create.test`
- `ext/vec1/test/vec1delete.test`
- `ext/vec1/test/vec1error.test`
- `ext/vec1/test/vec1fault1.test`
- `ext/vec1/test/vec1fault2.test`
- `ext/vec1/test/vec1fault3.test`
- `ext/vec1/test/vec1fault4.test`
- `ext/vec1/test/vec1fault5.test`
- `ext/vec1/test/vec1fault6.test`
- `ext/vec1/test/vec1fault7.test`
- `ext/vec1/test/vec1fault8.test`
- `ext/vec1/test/vec1fault9.test`
- `ext/vec1/test/vec1fixed.test`
- `ext/vec1/test/vec1flat.test`
- `ext/vec1/test/vec1func.test`
- `ext/vec1/test/vec1growth.test`
- `ext/vec1/test/vec1intck.test`
- `ext/vec1/test/vec1intck2.test`
- `ext/vec1/test/vec1ivf.test`
- `ext/vec1/test/vec1join.test`
- `ext/vec1/test/vec1limit.test`
- `ext/vec1/test/vec1meta.test`
- `ext/vec1/test/vec1meta2.test`
- `ext/vec1/test/vec1meta3.test`
- `ext/vec1/test/vec1nan.test`
- `ext/vec1/test/vec1overflow.test`
- `ext/vec1/test/vec1pq.test`
- `ext/vec1/test/vec1query.test`
- `ext/vec1/test/vec1rollback.test`
- `ext/vec1/test/vec1rotate.test`
- `ext/vec1/test/vec1rotate2.test`
- `ext/vec1/test/vec1round.test`
- `ext/vec1/test/vec1scalar.test`
- `ext/vec1/test/vec1stream.test`
- `ext/vec1/test/vec1stream2.test`
- `ext/vec1/test/vec1train.test`
- `ext/vec1/test/vec1update.test`
- `ext/vec1/test/vec1update2.test`
- `ext/vec1/test/vec1version.test`

Other explicit boundaries:

- `amatch1`: only `amatch1-1.0`, `1.1`, `1.2` and `2.3a` are independent FTS4/vocabulary cases. The remaining approximate-match/edit-distance module assertions are excluded; the complete source and templates are pinned.
- `shell2` image fixture 1 requests a 2,147,483,647-byte CLI allocation to test shell OOM handling. It is excluded as a CLI allocation contract. Fixtures 0, 2 and 3 retain all 8,192 input bytes and native/managed corruption checks.
- `shell9` CLI options, formatting and dot-command rendering remain excluded. Its five independent SQL assertions now execute.
- `ext/jni/src/tests/000-001-ignored.test` contains the SQLTester ignored-script sentinel, not SQL assertions. Its parser rejection is a foreign binding contract.
- `memleak.test` depends on the obsolete native global `LeakList`/`memleak_check` ABI; the helper is absent from the pinned archive. No three-round execution is claimed. Actual owned-resource cleanup is checked by complete soak/mallocAll campaigns.
- `malloc4` native allocation-failure/NULL-pointer positions, `malloc5` optional native memory-management guards and `misuse` NULL native receivers remain explicit. All retained public stages and managed resource-fault schedules execute; the independent native campaign preserves actual C allocator behavior.
- `fork-test.c` inherits a live SQLite handle across POSIX fork without exec and closes native I/O methods. A live CLR connection has no supported inherited-handle equivalent. Existing fresh-process WAL schedules are separately owned.
- WASM/JNI pointer/struct layout, foreign object identity and buffer overloads, browser OPFS/SAH/kvvfs, JVM/native global auto-extension registration, proprietary SEE, and optional session/preupdate APIs have individually named group dispositions in [binding-source-reviews.json](UpstreamM19/binding-source-reviews.json). Independent public SQL/API contracts have executable C# owners.
- Native compiler/sanitizer/allocator build profiles, rollback modes and optional extension permutations have explicit entries in [permutations.json](UpstreamM19/permutations.json). Caller-selected diagnostic repetitions and CLI/raw-file export modes do not create omitted fixed engine assertions.

`test/tkt-94c04eaadb.test` and `test/where8m.test` are stale selector references
absent from the entire pinned source archive. They are neither passes nor skips.
All remaining mixed assertions have final owned/counterpart/scope dispositions in
[mixed-source-reviews.json](UpstreamM19/mixed-source-reviews.json); no later-task
routing entry counts as completion. See the
[execution and reconciliation report](../../docs/testing/m19-permutations-reconciliation.md).

## M19.14 host applicability

The Tcl bridge now runs on Windows and Linux. The old blanket bridge skips are
retired. Full three-platform qualification is still in progress; a host guard
does not grant execution credit on that host.

Windows exclusions follow the pinned original source:

- Whole-source Unix/file-permission guards: `chunksize`, `external_reader`,
  `readonly`, `pager4`, `symlink`, `syscall`, `walrestart`, `walro`, `sync2`,
  `journal1`, `journal3`, and `pagerfault`.
- The Unix `test_syscall` helper is unavailable in the Windows fixture:
  `sysfault`, `oserror`, and `mmap2`. The direct POSIX syscall-injection control
  is also excluded; actual Win32 storage owners execute separately.
- The original `fts5bigpl`, `fts5dlidx` and `fts5corruptbig` scripts return when
  Tcl's word size is below eight. The real Windows Tcl ABI reports a four-byte
  word and eight-byte pointer. This retains 457 original assertion owners as
  explicit guards in the current source ledger; the harness does not change
  Tcl's reported word size to force these scripts to run.
- `ctime-2.5.27`, in both NORMAL and FULL, represents the canonical Unix
  `HAVE_ISNAN` build option. The actual Windows fixture omits that option, so
  its original generated loop has no corresponding assertion. All actual host
  options and their complete generated population remain checked.
- `attach-6.2` and `attach-6.2.2`: Unix permission branch, occurrence 1 only.
- `uri-1.{12,15,16}.[1-4]` and `uri-2.{13,14}.[12]`: 16 original
  filename assertions guarded on Windows/Tcl 8.6. The source explicitly avoids
  colon/question-mark filenames; every other URI case remains required.
- `e_uri-1.[1-8]` and `e_uri-2.[1-4]`: 12 explicitly Unix-only global URI
  configuration/authority probes. These remain visible as NORMAL/FULL host
  exclusions; applicable filename and parameter checks execute on Windows.
- `trans-9.*.[45]-*` and `avtrans-9.*.[45]-*`: 76 Unix sync-counter assertions
  per source. The complete growth/rollback and abrupt-writer workloads remain.
- `crash8-5.[1-9].[12]`: 18 live rollback-file copy assertions.
- `exclusive-3.[0-6]`: seven live journal-inspection assertions.
- `lock-1.22`: explicitly Unix-only original concurrent-reader assertion.
- `nockpt-2.[0-5]`: six assertions requiring unlinking live files.
- `shared6-2.*`: seven occurrences requiring Unix VFS names.
- `wal2-12.*` and `wal2-13.*`: 48 Unix mode-bit/permission assertions.
- `pager1-13.1.2.*`, `pager1-13.2.1`, `pager1-13.2.2.*`, `pager1-31.1`, and
  `pager1-33.[12]`: 508 retained assertions inside original non-Windows guards.
  The four additional original-only `pager1.4.2.[2-5]` journal assertions are
  also guarded. All remaining pager assertions stay required.
- Original-only `io-4.2.2` and `rollback-2.[1-4]`: journal/Unix branches already
  outside the modern WAL counterpart.
- Fault schedules: `ioerr-7`, original-only `ioerr-9`, and original-only
  `malloc-malloc-14.{transient,persistent}` are inside non-Windows branches.
  Original `ioerr2-6` also has a Unix-only guard; its deprecated global directory
  API is already excluded from the modern source on every host.
  `misc7-6.{1,2}.*` descriptor exhaustion, `misc7-17.{1,2,3,4}` permission
  recovery and `misc7-23.[0-5]` directory permissions have explicit Unix guards;
  the other ordinary assertions and fault blocks remain required.

The eight Windows-only original `pragma-20.[1-8]` assertions exercise the
already excluded deprecated process-global `data_store_directory` API. The
complete native Windows original must pass these eight; the modern source
retains its existing explicit removal of that block.

Linux `date4` is **not** skipped: all 24,859 assertions execute the original
Linux libc-format branch, whose additional format specifiers differ from the
macOS/Windows golden. Native SQLite, libc goldens and PumaDB must agree.

`M19WindowsTclTests.NativeWindowsOriginalRetainsEveryApplicableAssertion`
adds five native-original host controls: `win32shm`, `win32lock`,
`win32longpath`, `win32nolock`, and `symlink2`. These five cases are explicitly
guarded on macOS/Linux. On the Windows SSH account, `symlink2` also reaches its
original missing-symlink-privilege guard; its zero assertions receive no pass
credit. The four native/managed NORMAL/FULL cases in
`WindowsSymlinkAndNoFollowKeepTheOriginalWindowsContract` have the same missing
host prerequisite. The other Win32 originals and managed host owners execute.
The separate elevated v44 confirmation passes all five symlink owners in both
Release and Debug, including the original Tcl source's thirteen assertions.
The ordinary SSH runs retain their explicit prerequisite skips; they are joined
to those separately pinned current-engine executions without rewriting raw
outcomes. The engine and symlink fixtures remain unchanged by the later test
transport and source-recording fixes. The WAL equivalent
checkpoints its seed before alias opens to preserve the original main-file
state. See the [qualification record](../../docs/testing/m19-three-platform-qualification.md)
and [port contracts](../../docs/testing/m19-tcl-cross-platform.md).
