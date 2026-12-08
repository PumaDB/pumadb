# M4: managed B-tree and record storage

M4 adds native-compatible rowid tables and index B-trees on the existing WAL pager.
Development and verification remain local macOS arm64. Production storage does not
call native SQLite; native SQLite 3.54.0 is a separate test and benchmark oracle.

## Implementation and source mapping

| Managed component | Pinned SQLite reference | Behavior |
| --- | --- | --- |
| [BtreeDatabase.cs](../../src/PumaDB/Storage/BtreeDatabase.cs) | `btree.c` page initialization, cell parsing, payload reading and cursor seek; `btreeInt.h` page flags | Page-1 offset, all four page types, signed rowid ordering, binary search, local/overflow payload formulas, record comparisons, text encoding and metadata. |
| [BtreeMutation.cs](../../src/PumaDB/Storage/BtreeMutation.cs) | `allocateBtreePage`, `freePage2`, `fillInCell`, `sqlite3BtreeCreateTable`, `sqlite3BtreeDropTable` | Root allocation, packed page cells, freelist trunks/leaves, overflow chains, native index/table serialization and bulk builders. |
| [BtreeBalance.cs](../../src/PumaDB/Storage/BtreeBalance.cs), [BtreeIndexBalance.cs](../../src/PumaDB/Storage/BtreeIndexBalance.cs) | `balance`, `balance_deeper`, `balance_nonroot`, table/index insertion | Incremental upward split propagation, table upper-bound separators and index record promotion, root splitting, ownership repair for moved overflow/child pointers. |
| [BtreeCursor.cs](../../src/PumaDB/Storage/BtreeCursor.cs) | `sqlite3BtreeFirst/Last/Next/Previous`, cursor save/restore | Forward/reverse traversal with cached ancestor pages, lower-bound seek, rowid bookmarks, explicit restore and greatest-rowid lookup without copying record payloads. |
| [BtreeVacuum.cs](../../src/PumaDB/Storage/BtreeVacuum.cs) | `ptrmapPut/Get`, `relocatePage`, `incrVacuumStep`, integrity checking; `vacuum.c` logical rebuild | Pointer maps, packed auto-vacuum roots, relocation, incremental tail reclamation, full logical compaction and schema root updates. |

The exact upstream source is [vendor/sqlite/source/src/btree.c](../../vendor/sqlite/source/src/btree.c).
This is a managed implementation of its storage format and B-tree design, rather
than a line-for-line translation of its page-balancing implementation.

## Ownership and transactions

`BtreeDatabase` borrows a `PagePager`; callers commit or roll back through that pager.
Mutations join the current write transaction. The SQL layer supplies statement
savepoints and coordinates the table, its indexes and schema changes atomically.
A storage exception after mutation requires statement or transaction rollback.
Records returned by `ReadTable`, `ReadIndex`, seeks and cursors own their byte arrays.
No returned record points into an unpinned page or a temporary decoding buffer.

`PagePager.ImageVersion` changes for private writes, truncation, savepoint rollback,
discarded private images and newly admitted snapshots. Cursors retain their decoded
traversal path only while this version matches. After a change, a move restores the
saved rowid against the current image. Payload arrays already returned remain valid.
A changed WAL salt/checksum/snapshot also invalidates the pager cache as before.

`ReadTable`/`ReadIndex` and bulk replacement materialize their input. Cursor traversal
retains an ancestor path and one leaf, independent of table row count. Overflow
reads and seeks detect cycles, invalid page numbers and impossible lengths.

## Format and schema contracts

- All supported page sizes, 512 through 65,536 bytes, use SQLite's local-payload and
  overflow formulas. Reserved bytes are excluded from usable B-tree space.
- UTF-8, UTF-16 little-endian and UTF-16 big-endian records use existing record codecs.
- Rowid tables accept the complete signed 64-bit range. SQL AUTOINCREMENT and
  `sqlite_sequence` bookkeeping belong to the schema/execution layer; `LastRowId`
  supplies the fast storage primitive for ordinary rowid allocation.
- Index records use `KeyField` metadata for collation, descending order and NULL
  placement. WITHOUT ROWID tables share this index storage. Partial/expression index
  filtering, expression evaluation, primary-key column layout and uniqueness are
  schema/execution responsibilities.
- Ordinary secondary indexes contain the rowid suffix, including indexes that
  explicitly include an INTEGER PRIMARY KEY alias as a key field.
- `DropTree` returns the old highest root moved into the freed root slot in an
  auto-vacuum file. The caller updates the corresponding `sqlite_schema.rootpage`.
- FULL auto-vacuum reclamation is requested before transaction commit by the SQL
  layer; incremental reclamation accepts a maximum number of reclaimed pages.
  FULL/INCREMENTAL policy switches preserve existing pointer maps and root metadata.
  `Rebuild` repacks every tree, preserves the current mode by default, and can add
  or remove pointer maps on a populated database when given a target mode.

## Correctness evidence

[BtreeTests.cs](../../tests/PumaDB.Tests/BtreeTests.cs) exercises:

- Native read/write/integrity interoperability for every combination of eight page
  sizes and three encodings, including rowid extremes and large overflow records.
- Native-created descending/NOCASE indexes and composite WITHOUT ROWID trees,
  rewritten by managed storage and modified again by native SQLite.
- Randomized insert/update/delete histories with transaction rollback, savepoints,
  spilled undo and one-page caches, compared with an independent sorted model.
- Deep incremental table/index splits with 2,200 shuffled records, both with and
  without pointer maps, followed by coordinated managed deletions, native full integrity
  and further native writes.
- Root collapse, free-page reuse, auto-vacuum root relocation, exact root-slot reuse,
  overflow relocation, bounded incremental vacuum and full compaction. Native
  integrity and savepoint rollback cover FULL/INCREMENTAL switches and complete
  NONE→FULL→INCREMENTAL→NONE pointer-map rebuilds.
- Forward/reverse cursor movement and restoration after private writes, rollback to
  savepoints, commits and external snapshots.
- Malformed cell offsets, cyclic overflow, invalid freelists and page ownership.

The structural integrity checker verifies page/freeblock coverage, ordering of
rowid bounds, common child depth, single page ownership, overflow length, freelist
counts and pointer-map parents. SQL-level constraint and table/index-content checks
are separate responsibilities. Native `PRAGMA integrity_check` is exercised for
files with coordinated table and index contents.

## Performance and remaining work

The [paired B-tree runner](../../benchmarks/PumaDB.BtreeBench/Program.cs) compares direct
managed storage operations with original internal SQLite B-tree calls. Its workloads
are 3,000 inserts in one NORMAL/FULL transaction, 30,000 random rowid seeks and repeated
cursor scans. Both read paths copy complete record payloads and checksum every byte. Reports include raw
samples, slowdown (`managed elapsed / native elapsed`), allocations, GC collections
and untimed managed VFS operation/byte counts.

The local paired report (`benchmarks/results/m4-btree.json`) was recorded after
the 600-test Release suite passed, in an exclusive timing window on macOS 26.6.2
arm64 / .NET 10.0.12 with tiered compilation disabled. Three warmups precede seven
alternating native/managed repetitions. Times are medians for each complete batch;
allocations are managed bytes per batch. Every returned record contributes all
its bytes to the checked checksum.

| Batch | Native ms | Managed ms | Slowdown | Managed allocation MB |
| --- | ---: | ---: | ---: | ---: |
| 3,000 inserts, one NORMAL transaction | 0.373 | 7.449 | 19.96× | 46.51 |
| 3,000 inserts, one FULL transaction | 0.383 | 7.378 | 19.24× | 46.51 |
| 30,000 random rowid seeks and payload copies | 2.349 | 8.111 | 3.45× | 5.04 |
| 30,000 scanned records and payload copies | 0.306 | 3.047 | 9.96× | 6.53 |

Insertion allocations average approximately 15.5 KB per inserted 67-byte record,
with five or six generation-0 collections per batch. This is consistent with the
current page parsing, cell-list reconstruction and page compaction paths; those
paths are optimization candidates, not a measured allocation-stack profile. The
untimed diagnostic reports 230,752 WAL bytes and one WAL sync for NORMAL versus
234,872 bytes and two WAL syncs for FULL. Native uses its default macOS device
capabilities; managed storage retains conservative FULL padding/synchronization.

Both warmed read workloads perform zero VFS operations during the measured work.
Their remaining overhead is above file I/O: owned record arrays, page leases,
cursor/node decoding and managed control flow. Seek allocation averages 168 bytes
per record; scan allocation averages 218 bytes. These are B-tree subsystem ratios,
not SQL throughput, and the small difference between the two insertion batches
does not establish that FULL is faster than NORMAL.

Known implementation differences and optimization opportunities:

- Insert splitting and ordinary leaf updates/deletes are local. Removing the last
  cell from a non-root leaf, or deleting an interior index record, currently invokes
  the packed tree builder to preserve equal depth and collapse roots. This can cause
  more allocation and page writes than SQLite's sibling redistribution.
- Page-local mutations compact cells instead of incrementally maintaining holes and
  freeblocks. Native-created freeblocks/fragments are read and validated correctly.
- Every index comparison decodes record values; decoded key metadata and page-local
  record comparisons remain optimization opportunities.
- Full VACUUM compaction and bulk replacement materialize source records.
  A streaming bounded-memory rebuild is future work for very large databases.
- B-tree structural integrity does not by itself validate SQL CHECK/NOT NULL/foreign
  key constraints, expression/partial-index contents or user collations.

These differences do not change the serialized format or transaction undo contract.
They do prevent claiming instruction-for-instruction parity, bounded-memory full
VACUUM, or native-equivalent throughput for every mutation pattern.
