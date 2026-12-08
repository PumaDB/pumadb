# M7 schema, integrity, and maintenance implementation

Development and verification remain local macOS arm64. Production SQL, schema
changes, B-tree mutations, backup, and vacuum run in managed code. The pinned
SQLite 3.54.0 library is used only by tests and paired benchmarks.

## Schema and row semantics

| Component | Delivered behavior | Source mapping |
| --- | --- | --- |
| [Schema models and catalog](../../src/PumaDB/Schema/SchemaCatalog.cs) | Load native `sqlite_schema` records, schema cookies, native automatic-index names and ordering, UTF-8/UTF-16 SQL, table/index/view/trigger definitions. | SQLite `build.c`, `prepare.c`, `sqliteInt.h` |
| [Schema semantic actions](../../src/PumaDB/Schema/SchemaParser.cs) | Type affinities, strict types, column/table constraints, named constraints, defaults, generated columns, collations, descending keys, foreign-key actions and deferral, integer-primary-key descending exception, WITHOUT ROWID storage order. | `build.c`, `fkey.c`, pinned `parse.y` |
| [Row construction and checks](../../src/PumaDB/Schema/RowConstraints.cs) | Defaults, affinity, STRICT/ANY, generated-column dependency ordering, NOT NULL replacement, CHECK/NULL semantics, key comparison, parent affinity/collation for foreign keys, stored/virtual column decoding. | `insert.c`, `update.c`, `fkey.c`, VDBE affinity and constraint operations |
| [DDL execution](../../src/PumaDB/Api/Database.Schema.cs) | CREATE/DROP tables, indexes, views and triggers; CREATE TABLE AS with inferred affinity and parameters; REINDEX; automatic indexes and `sqlite_sequence`; ALTER add/drop/rename columns and tables; dependency rewrites; 3.54 ADD CHECK, DROP CONSTRAINT, SET/DROP NOT NULL. | `build.c`, `alter.c`, `trigger.c` |
| [DML execution](../../src/PumaDB/Api/Database.Dml.cs) | INSERT/UPDATE/DELETE, UPDATE FROM, UPSERT, RETURNING, conflicts, rowids/AUTOINCREMENT, FK actions, recursive trigger frames and statement side effects. | `insert.c`, `update.c`, `delete.c`, `fkey.c`, `trigger.c` |
| [Transactions](../../src/PumaDB/Api/Database.Transactions.cs) | Statement undo, user savepoints, immediate/deferred foreign-key validation, attached schemas, temporary objects, and writer acquisition when a schema is first changed. | `vdbe.c`, `attach.c`, `pager.c` |

Schema changes preserve native file formats and update the schema cookie. ALTER
rewrites operate on token ranges and object/column context, including view aliases,
qualified references, foreign-key parent columns, and trigger `old`/`new` references.
Dependent views are rebound before and after rename, so an invalid rewrite rolls
back with the rest of the statement. The SQL forms available inside views and
expressions still depend on the query and function coverage assigned to M8/M9;
parsing a retained grammar production is not a claim that its query executes yet.

Ordinary triggers resolve unqualified table names in their owning database.
Persistent views also bind sources in their owning database and reject references
to other schemas; temporary views retain connection-wide name resolution.
Temporary triggers may target main or attached tables and use temporary-schema
name resolution. Table/column rename and table drop update or remove associated
temporary triggers. DROP TABLE performs foreign-key actions without running that
table's DELETE triggers.

Column affinity, record storage order, and generated-column dependency order are
cached in the schema snapshot. Generated SQL is not reparsed for every row.
Reading a stored generated column preserves its stored value; only virtual columns
are recalculated. REAL affinity restores the REAL SQL value when a native record
uses SQLite's integer representation for an exact real number.

## Integrity and maintenance APIs

| API or SQL | Behavior and ownership |
| --- | --- |
| `PRAGMA integrity_check` | Structural page/freelist/pointer-map checks plus NOT NULL, CHECK, STRICT type, unique-key, partial-index membership and table/index agreement checks. |
| `PRAGMA quick_check` | Structural and row-constraint checks; omits index-content comparisons. |
| `VACUUM`, `VACUUM INTO expression` | Managed B-tree rebuild/relocation and WAL publication. INTO accepts bound filenames and rejects a pre-existing nonempty output. Header metadata, schema and row contents are preserved. |
| `Database.Serialize(schema)` | Returns a caller-owned contiguous copy of a consistent pager image, including committed WAL pages and the connection's private changes. A configurable output-size limit precedes allocation. |
| `Database.Deserialize(image, ...)` | Copies input into an independent memory database. Input ownership stays with the caller. Supports read-only images and a configured memory-file size limit. |
| `Database.BeginBackup(destination)` / `BackupSession.Step(pages)` | Holds a source snapshot and publishes the destination transaction atomically. External writers do not change the held snapshot. Writes through the source connection restart the partial copy against the new source image. An active source write transaction reports `Locked`. |
| `Database.BackupTo(destination)` | Completes the incremental backup synchronously or reports failure. |
| `Database.OpenBlob(...)` / `BlobHandle` | Fixed-length BLOB/TEXT reads and writes, bounds checks, reopen, row-update expiration and explicit disposal. Writable indexed, generated-dependent and enabled-FK child columns are rejected. |

Implementation files are [page-image/backup primitives](../../src/PumaDB/Maintenance/DatabaseImage.cs)
and [public maintenance ownership](../../src/PumaDB/Api/Database.Maintenance.cs), mapped
to upstream `backup.c`, `vacuum.c`, `vdbeblob.c`, and `memdb.c`.

On populated databases, changes between `auto_vacuum=NONE` and a pointer-map format
take effect at the next VACUUM. FULL/INCREMENTAL policy changes within the existing
pointer-map format take effect immediately. VACUUM rebuilds all live trees and
packs free space; VACUUM INTO applies pending format changes to the output while
preserving the source. Native differential tests cover these format transitions.
The current full rebuild materializes records, so bounded-memory VACUUM for large
databases remains an optimization task.

Backup requires matching page sizes for the WAL-backed destination. While a backup
session owns the destination, preparing SQL on that connection reports `Busy`.
Source and destination handles remain alive until the session is disposed. Writable
BLOB handles share an implicit write scope. Multiple pending RETURNING statements
and writable BLOB handles commit when the final active writer finishes; closing
handles out of order is supported. Explicit ROLLBACK and ROLLBACK TO expire BLOB
handles, while buffered RETURNING rows may still be consumed. Incremental BLOB writes
do not invoke UPDATE triggers, change the value length, or recheck CHECK constraints.

A serialized image is not a reference to an external WAL. The managed importer
accepts a **complete** standalone image, copies it, and configures its private
memory pager for WAL internally. Copying only a live database's main file while
ignoring its external WAL is still invalid. The image API is an owned managed
adaptation, not the native allocator/`SQLITE_DESERIALIZE_FREEONCLOSE` ABI.

Multi-file WAL transactions retain per-database crash atomicity. There is no
cross-file durable group-commit guarantee. Attached-database operations and TEMP
objects participate in user/statement savepoints, including schemas created after a
savepoint was opened.

Connection scopes track actual schema use separately from catalog reads. DETACH
rejects a schema held by a live reader, RETURNING writer, BLOB, backup, or transaction,
while allowing an unrelated idle schema to detach. BEGIN IMMEDIATE/EXCLUSIVE acquires
transactions across attached schemas, with read transactions for read-only files;
failed acquisition releases newly acquired transactions so a later retry can succeed.
Ordinary deferred writes still acquire only the schemas they change.

## Executable evidence

- [SchemaTests](../../tests/PumaDB.Tests/SchemaTests.cs): native UTF-16 catalog loading,
  default/constraint metadata, implicit-index names, WITHOUT ROWID ordering,
  generated dependencies, STRICT types, FK comparison, and image ownership.
- [SqlSchemaMaintenanceTests](../../tests/PumaDB.Tests/SqlSchemaMaintenanceTests.cs):
  native differential ALTER/DDL, bound CREATE TABLE AS/VACUUM INTO, view and trigger
  dependencies, attached/TEMP trigger resolution, collation inheritance, logical
  integrity corruption, BLOB lifetimes, backup restart/concurrency and fault cleanup.
- [SqlMaintenanceFaultTests](../../tests/PumaDB.Tests/SqlMaintenanceFaultTests.cs):
  faults immediately before and after each observed write, sync, truncate, and
  directory-sync operation during VACUUM, backup and the following checkpoint.
  Every recovered image receives managed and native integrity checks.

The maintenance matrix completed **680 histories**: backup/checkpoint 192 NORMAL
and 198 FULL; VACUUM/checkpoint 134 NORMAL and 156 FULL. Backup recovery accepts
only a complete old or new logical image. Acknowledged FULL backups must retain
the new image under the modeled storage guarantees. VACUUM preserves logical
contents across every tested failure boundary.

These fault histories model storage persistence; they do not qualify physical
power-loss behavior or additional operating systems. Cross-platform qualification
remains M12. They also do not substitute for the rest of SQLite's upstream SQL
regression corpus or the remaining M8–M11 implementation.

Run the focused suites on the local development machine:

```sh
dotnet test tests/PumaDB.Tests/PumaDB.Tests.csproj -c Release --filter \
  'FullyQualifiedName~SchemaTests|FullyQualifiedName~SqlSchemaMaintenanceTests|FullyQualifiedName~SqlMaintenanceFaultTests'
```

SQL performance belongs to the paired M6/M7 SQL benchmark reports; the historical
M1/M3 codec and pager ratios do not measure these schema or maintenance operations.
