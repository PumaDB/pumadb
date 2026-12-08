# M5–M7 implementation evidence

This delivery adds the managed SQL front end, first public connection/statement path,
schema/DML semantics and maintenance on local macOS arm64. SQLite 3.54.0 remains the
unmodified test/benchmark oracle. Production has no native SQLite dependency.

The detailed component evidence is in [M4 storage](milestones-m4-storage.md),
[the front-end design](../design/sql-front-end.md), and [M7 schema/maintenance](milestones-m7-schema.md).
The [task checklist](../todo.md) retains the subsequent M9–M13 work.

## Execution and source map

| Managed component | Upstream sources | Implemented responsibility |
| --- | --- | --- |
| `SqlTokenizer`, `SqlGrammar.Generated`, `SqlParser` | `tokenize.c`, `parse.y`, Lemon, `complete.c` | UTF-8 ranges, exact pinned grammar tables, parameter numbering, tails, syntax errors and completeness. |
| `SqlSemanticValidator`, `SqlNameScope`, schema models | `resolve.c`, `expr.c`, `build.c`, `prepare.c` | Schema/name binding, affinity/collation, correlated references, authorization, schema-expression restrictions, cached metadata. |
| `SqlCompiler` / `SqlProgram` | `select.c`, `insert.c`, `update.c`, `delete.c`, `vdbeaux.c` | Command lowering and compact instruction arrays for the first SQL slice. |
| `VmMachine`, `ExpressionRuntime` | `vdbe.c`, `vdbeapi.c`, `func.c` | Switch dispatch, register cells, result-row lifetime, scalar/aggregate operations, error unwinding and statement scopes. |
| `Database`, `Statement` | `main.c`, `prepare.c`, `vdbeapi.c` | Owned connection/statement handles; prepare/bind/step/reset/finalize; SQL helpers, changes/rowids and strict/deferred close. |
| Database storage/DML/transaction partials | `btree.c`, DML sources, `fkey.c`, `trigger.c`, `attach.c` | Table/index agreement, unique lookups, queued-key restoration, conflicts, FK actions, trigger frames and per-file transactions. |

The initial opcode correspondence is deliberately explicit:

| Managed instruction | Native responsibility |
| --- | --- |
| `Init`, `Halt` | Program entry, finalization, transaction completion and cleanup. |
| `Transaction`, `OpenRead` | Snapshot ownership and opening a managed query cursor. |
| `Rewind`, `Next` | Cursor iteration and conditional control flow. |
| `Filter`, `Project` | Predicate/projection stages; the current query pipeline applies filtering before grouping/ordering, then copies projected values to registers. |
| `ResultRow` | ROW/DONE boundary and current-row value ownership. |
| `ExecuteWrite` | Managed DML/DDL/control operation; helper code coordinates B-trees, expressions, trigger frames and undo. |

This is the M6 execution slice, not a claim that every native VDBE opcode has been
translated. Query candidates/results and RETURNING rows currently materialize in
managed lists in the M5–M7 checkpoint. [M8](milestones-m8.md) now supplies advanced
planning, CTEs, compounds, windows, all join forms, streaming and bounded spill.

## Public API coverage

| Native family | Implemented managed surface | Evidence |
| --- | --- | --- |
| open/close/close_v2 | `Open`, `TryOpen`, `TryClose`, deferred `Dispose` | SQL lifecycle and maintenance-child tests. |
| prepare_v2/v3, SQL tails | `Prepare(string/span)`, `PrepareOptions` | Native tokenizer/parameter/tail/error tests; `Persistent` currently expresses a hint without a separate allocation arena. |
| bind and clear bindings | Typed null/integer/real/text/blob/zeroblob/value methods, parameter names/indexes | Copied inputs, reset/rebind and range/misuse tests. |
| step/reset/finalize | Result-code methods and deterministic disposal | ROW/DONE, retryable BUSY, prior-error reset, RETURNING completion, interruption and rollback tests. |
| column access | Names, types, integer/double/text/blob and owned `CopyValue` | Typed native differential comparisons and current-row lifetime checks. |
| changes/rowid/transaction state | `Changes`, `TotalChanges`, `LastInsertRowId`, `AutoCommit`, `GetTransactionState` | Conflict/trigger/FK/randomized histories, including failed-statement counters. |
| progress/interrupt/authorizer | Connection callbacks, limits, `Interrupt` | Cancellation, callback failures, READ Ignore, default-function authorization and prepare errors. |
| WAL checkpoints | Typed `Checkpoint` and retained checkpoint PRAGMA | Existing pager fault/interoperability suites plus SQL recovery tests. |
| backup/BLOB/images | Disposable backup/BLOB children and owned image APIs | Maintenance lifecycle, concurrent source changes, native round trips and fault matrices. |

The exhaustive [API inventory](../reference/api-matrix.md) remains the scope contract. M10 still
owns the full callback/hook/status/configuration/introspection/registration surface;
native ABI pointer variants remain managed ownership adaptations. Maintenance
convenience APIs throw structured exceptions where documented in [api-contract.md](../reference/api-contract.md).

## SQL coverage and milestone boundaries

M7 implements table/index/view/trigger DDL, ALTER rewrites and constraints, CTAS,
rowid and WITHOUT ROWID DML, UPDATE FROM, chained UPSERT including expression/partial
targets, RETURNING, generated/default/STRICT semantics, conflict policies, immediate/
deferred FKs and cascades, recursive triggers, ATTACH/TEMP/savepoints, VACUUM,
integrity checks, backup, BLOB and images. See the detailed M7 evidence for limitations
and per-file WAL atomicity.

The exact default grammar is recognized, but an expression/query used within these
commands still requires its execution support. Advanced query behavior is recorded in [M8](milestones-m8.md); all retained functions,
JSON/date-time and remaining PRAGMAs are M9. FTS4, FTS5 and
RTREE modules remain M11; M8 supplies the managed virtual-table execution framework.
Those extension modules are pending, not omitted
from the original scope or delegated to native SQLite. Native grammar/function metadata
does not by itself mean the managed evaluator implements a function.

## Verification

The Release solution is built with nullable analysis and warnings enabled. The local
suite combines pre-existing M0–M3 tests with the new B-tree, parser, semantic, SQL,
transaction, randomized and maintenance suites. Final counts and performance results
are recorded in [the M4–M7 performance/validation report](../performance/performance-m4-m7.md).

- Native-readable table/index files cover all eight page sizes and three encodings.
- Four deterministic SQL histories execute 768 randomized DML operations on indexed
  rowid/WITHOUT ROWID tables with tiny pages/caches, spilled undo and nested savepoints.
- Targeted comparisons cover multiple REPLACE conflicts, re-reading queued rows after
  trigger changes, AUTOINCREMENT reservations, collation-sensitive primary-key suffixes,
  compound conflict targets and table/index integrity.
- SQL commit/checkpoint recovery runs 270 before/after failure histories: 124 NORMAL,
  146 FULL. Each recovery checks logical rows, trigger effects, header state, managed
  integrity and native integrity.
- Maintenance adds 680 backup/VACUUM/checkpoint histories. Existing pager/VFS fault,
  process-crash and native/managed interoperability suites continue to run.

These tests establish the stated local evidence. They do not replace upstream's entire
SQL regression corpus, physical power-loss qualification, or future platform testing.
