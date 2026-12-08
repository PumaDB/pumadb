# Alternative-sample review

This is the original engine-sample review. M14 subsequently added AsyncUsage,
and M20 added [ProviderUsage](ProviderUsage/) for the new thin ADO.NET wrapper.
The catalog now contains 26 programs. The original four exclusions below remain
historical porting decisions: they have not silently become completed ports.
Dapper and DataTable consumer bodies now run in the provider differential tests;
EF Core still requires an integration adapter for its function registrations.
See the [current migration profile](../docs/design/m20-provider-migration.md).

Reviewed all **23** supplied projects under `tmp/samples`. Nineteen are ported under
their original names; five additional projects demonstrate the current API. The
[review manifest](porting-review.json) records every input project and SHA-256 of
its supplied source/documentation files, excluding generated `bin`/`obj` contents.
No files under `tmp/` were modified. No alternative engine/provider was copied.

The [catalog](catalog.json) retains independently specified original outputs and
file queries for the ports, with explicit adjustments described below. Tests do
not generate expected values from sample output. The source helpers call the real
public API and are visibly under `samples/Shared`; they are not a compatibility
layer implementing Microsoft.Data.Sqlite.

| Input | Disposition and adaptation |
| --- | --- |
| BasicUsage | Prepared Statement, typed binding, ROW/DONE; memory query retained |
| GettingStarted | Database.Open returns a new connection; explicit SQL transaction and full RETURNING consumption |
| DataTypes | Typed storage-class bindings; explicit invariant date/GUID/decimal text instead of provider conversions |
| SchemaEvolution | Original migrations/constraints/generated-column and index SQL retained |
| Transactions | Original savepoint/trigger/FK/UPSERT workflow retained via SQL transaction commands |
| QueryRecipes | Original joins/windows/recursive/set-operation SQL retained |
| PreparedAndStreaming | Bind/Step/Reset reuse and synchronous row iteration replace command/readers; CSV remains deliberately minimal |
| JsonDocuments | Original JSON/JSONB and expression-index SQL retained |
| BlobAttachments | BlobHandle offset Read/Write and chunk hashing replace SqliteBlob/reader Stream APIs; error codes replace provider exceptions |
| ManagedFunctions | RegisterScalar/Aggregate/Collation and owned registrations replace provider CreateFunction APIs |
| Fts5Search | Original external-content view/triggers, MATCH/rank/snippet and maintenance SQL retained |
| Fts4Search | Original external-content/triggers, vocabulary, matchinfo and maintenance SQL retained |
| SpatialCatalog | Original RTREE candidate/exact filtering SQL retained |
| MemoryAndAttachedDatabases | Private memory/TEMP/ATTACH retained. Shared-cache memory is outside scope; replace that subsection with independent-memory isolation and fresh-reopen checks (`isolatedTables`, `privateAfterReopen`) |
| ConcurrencyAndWal | Original snapshot/interleaved-reader/BUSY/checkpoint behavior retained. Use current OS adapters on all three platforms and a 20-ms busy timeout; remove obsolete macOS/Linux-only provider check |
| ResourceBudgets | QueryMemoryBytes, EngineLimits, StatementStatus.SpillBytes, Interrupt/progress replace provider-specific controls. Rename runtime instruction-budget result to `progressInterrupted`; do not misrepresent VdbeOperations as a runtime quota |
| BackupAndMaintenance | Incremental BeginBackup/Step/Finish and read-only DatabaseOptions replace provider BackupDatabase; original maintenance/data checks retained |
| ProjectTracker | Retain schema, command set, business rules, recursive/FTS/window queries and idempotent activity |
| EnterpriseOrders | Retain every command and separate schema/service/report/outbox files. Preserve transaction rollback, optimistic versions, inventory reconciliation and idempotent payments/delivery |
| DapperOrders | **Not ported:** requires an ADO.NET IDbConnection provider for Dapper; Database/Statement do not implement that contract |
| EfCoreCatalog | **Not ported:** requires an EF Core provider, UsePumaDB, DbContext/migration/change-tracking services |
| ProviderConsumer | **Not ported as a provider sample:** requires DbProviderFactories/ADO.NET and alternative-specific plan/work counters. Its supported SQL/module operations are demonstrated by the ports/new samples; existing tools/PumaDB.PlatformSmoke covers engine deployment independently |
| ConsumerIntegration | **Not ported:** requires ADO.NET/Dapper/EF Core/design services, provider async methods and DELETE journal mode |

The four unavailable samples are scope exclusions, not ignored failing NUnit tests.
Implementing providers, shared cache, async methods or journal modes is outside this
sample-port task. The new SqlOwnership, SerializedImages, HooksAndDiagnostics,
WindowAndStatistics and CustomVirtualTables samples cover current features directly.

Current behavior also differs intentionally in lifetime/error form: connection
Dispose is deferred, TryClose is strict, reset/finalize of executed DML RETURNING
can finish its implicit commit, and the last writable BLOB close may commit.
Samples use explicit transactions when rollback must remain caller-controlled.
Persistent databases stay WAL/NORMAL or WAL/FULL; there is no native SQLite fallback.
