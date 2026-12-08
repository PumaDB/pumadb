# Engine architecture

The optional **PumaDB.Async** package and its implemented coverage are documented in
[the async API and architecture](../design/async-api.md). The native inventory and
synchronous API below retain their original meaning; async coverage is tracked by
family in that separate contract and [M14 tests](../testing/m14-async.md).

Status: M0–M11 implementation, with macOS arm64, Windows x64 and Linux x64 development coverage, including managed SQL execution,
B-tree storage, advanced query planning/execution and maintenance. Built-ins, JSON/JSONB,
runtime configuration and [managed API equivalents](../milestones/milestones-m10.md) are implemented;
[FTS4/FTS5/RTREE](../milestones/milestones-m11.md) are integrated through the virtual-table framework. The reference is the vendored SQLite 3.54.0 source;
see [storage evidence](../milestones/milestones-m0-m3.md), [SQL evidence](../milestones/milestones-m5-m7.md) and [advanced query evidence](../milestones/milestones-m8.md). [design.md](design.md) defines compatibility and API policy;
[todo.md](../todo.md) defines implementation order and acceptance tasks.

M21 retains small replacements inside existing owners: schema-owned index
membership, concrete row-part arrays, JSON header/offset reuse, packed FTS inputs,
FTS writer boundary reuse, intrusive RTREE cache entries and resident-page BLOB
lookup. Cache budgets and the single-parser/single-executor design remain unchanged.
The native disk adapters now use SQLite's powersafe-overwrite assumption, with
an explicit conservative override; this changes FULL WAL padding, not FULL syncs.
See the [integration review](../performance/performance-m21-integration.md) for
ownership, invalidation, rejected experiments and the final qualification scope.

M10 extends the existing VM and transaction boundaries for the public API. Custom
scalar functions use projection registers; execution scopes retain reusable callback
contexts and clear auxdata at completion/reset. Compiled scalar frames cache the
context for their execution scope; nested scopes resolve their own context.
Eligible ungrouped table and covering-index aggregates consume a reusable row frame
directly in the cursor loop. Plain column median/percentile calls bind physical columns
and constant fraction operands once; their scan feeds accumulator state directly.
Selected-column decoding still validates the complete record, and ordered groups reuse
numeric buffers. First-row ownership and cursor restoration preserve bare-column and
reentrant-statement behavior. DISTINCT and ORDER BY keys/arguments own the values they retain.
M15.5 extends cursor-local accumulation to pure filtered/computed arguments,
bounded covering-index ranges and already ordered groups. Single-source bindings
address a fixed row layout; covering operands can address index cells directly.
Distinct/ordered aggregates, custom callbacks and min/max bare-row selection keep
their existing general paths. Eligible numeric `ROWS … PRECEDING … CURRENT ROW`
windows in ascending rowid order stream through a bounded history ring. The budget
check includes accumulator state, and complex frames, partitions and callback
windows retain the general storage policy. Only owned result arrays escape a Step.
M21.4 makes each existing `SqlRow` part vector a concrete array, removing
interface dispatch and boxed enumeration without changing frame/result lifetimes.
Correlated preparation copies its short prefix vector once. The single-part
array uses 8 B more than the former compiler-generated collection; measured
join, sort and window gains justify that small representation tradeoff.
Hook publication is explicit: commit veto
precedes the pager commit, while WAL notification follows publication. `Interrupt`
uses a volatile snapshot of pager references so it never waits on the executing
connection monitor.

M16.0–M16.5 add proofs to these existing bindings and executors. Schema-owned CHECK
dependencies include generated-column closure; UPDATE binds the syntactically assigned
columns. Pure CHECK instruction templates are immutable, with private registers for
each prepared statement. Unaffected checks are omitted; self-assignment remains affected.
Custom collations and unsupported expressions retain runtime evaluation.

An eligible COUNT(*) walks validated B-tree pages and counts leaf cells plus index
interior entries. MIN/MAX chooses a compatible ordered access path and stops after
the first qualifying non-NULL value. The selected query binding also retains uniqueness,
group contiguity, ORDER BY prefix and direction facts. DISTINCT uses a uniqueness proof,
adjacent owned keys or the existing spillable set. Statistics may justify seeking past
a complete duplicate prefix. Pure partial-order queries sort one equal-prefix block
with the existing bounded sorter, charge their lookahead and stop after LIMIT/OFFSET.

Partial-index implication adds conservative non-NULL and OR proofs. Compatible direct
UNION ALL arms receive duplicated predicates and projection demand while the outer
residual remains. Materialization, width, affinity, collation, LIMIT/OFFSET, window,
aggregate, outer-join and callback boundaries restrict the rewrite. Join planning reuses
metadata and bounded candidates keyed by the available source set; it retains the
64-source limit and selected access paths. Automatic indexes keep demanded payload
columns and private probe/result frames. Their build cost is separate from probe/fanout
cost. Pure unordered literal LIMIT/OFFSET can bound the expected final-loop probes;
unknown limits, ordering, DISTINCT and aggregate/window output retain full-input costs.
Uncommon selected-access facts have a lazy owner, so every rejected index candidate
does not reserve their arrays and flags. Negative property proofs use direct loops.
Virtual and derived sources return their own iterators directly; physical cursor
dispatch does not add a per-row layer. Query dispatch separates general streaming
from aggregate shortcuts and block sorting without evaluating LIMIT callbacks early.
Reverse table scans have a smaller iterator and cache the text encoding before
borrowing a record, preserving one-page-cache ownership. Skip-scan costing charges
one seek per estimated distinct prefix, so a direct ordered range index can beat
repeated prefix seeks followed by a sort. The Bloom filter is an experiment only,
because small resident lookups regress.
See [M16 implementation and measurements](../performance/performance-m16-read-transfers.md)
for the eligibility guards, tests and remaining numerical targets.

Generated-column transfer can copy a validated local table cell unchanged, or append
a validated encoded index record after a strict key-order check. It copies source
bytes into bounded owned scratch before destination writes can evict their page;
overflow, rowid remapping, incompatible layouts and callback collations use safe
fallbacks. Fresh maintenance table rebuilds use one leaf buffer and descriptors
for one interior page per tree level. Index and WITHOUT ROWID rebuilds still use the
existing materialized builder. `VACUUM INTO` performs one rebuild/commit for every
destination geometry and increments the output schema cookie as SQLite does.
Cross-page-size online backup retains its staging and final rebuild behavior;
`Step(n)` does not promise to bound the final conversion's CPU time.

Prepared math calls operate on numeric registers without repeated function
name lookup or argument-array copies. JSON key/fullkey equality pushdown retains
native rowid/parent numbering and general traversal for rejected branches;
it does not return borrowed public JSON values. Auxdata tracks only nonconstant
argument slots for per-call cleanup; constant/parameter entries remain scoped to
statement execution. See the [M15.5–M15.8 report](../performance/performance-m15-query-engine.md)
for source comparisons, ownership tests and measured limitations.

Built-in collation values keep their fast comparison paths. Application collations
receive connection-owned numeric identities. Query sort/key comparers resolve
callback entries once and check their lifetime at invocation. Registration replacement
invalidates entries, prepared bindings and schema collations. Arbitrary callbacks
provide ordering but no compatible hash: custom-collation DISTINCT/compound keysets
use ordered sets and window partitions use the bounded sorting path. Built-in
collations retain hash lookup. Other custom-collation hash users, including automatic
join lookups and scalar IN sets, still need separate optimization. Callback ownership,
managed configuration adaptations and native source
comparisons are detailed in [M10 coverage](../milestones/milestones-m10.md).

M11 adds managed extension codecs, tokenizers, query evaluation and spatial trees in
`Extensions/`. `ShadowStore` owns cached internal prepared statements while core SQL
retains authorization, rollback and WAL responsibilities. FTS writes accumulate pending
terms with a change journal for statement/savepoint rollback; commit flushes native
segments before WAL publication. FTS5 packs terms into leaves and supports continuation
pages; simple query paths reuse ordered postings and build auxiliary positions lazily.
Rowid-only FTS access uses the content B-tree without loading the posting index. RTREE
caches read nodes by pager image version and writes only dirty nodes/changed mappings.
Application callbacks retain ownership and exception guards across these direct built-in
paths. Remaining complex-query/write materialization and RTREE tree-geometry differences
are documented in [M11 implementation and limits](../milestones/milestones-m11.md).

Ordinary owned-content FTS4/FTS5 and contentless-delete FTS5 writes keep a partial
index containing pending terms. Ordinary deletion retokenizes the old owned row;
contentless deletion buffers `(origin,rowid)` tombstones. Fresh small tables may
retain a complete write view under an 8 MiB estimated admission budget. A historical
full query view is not automatically admitted as a write cache. MATCH reads selected
historical terms and overlays pending changes. Merge/optimize stream sorted segment
records. FTS4/FTS5 external and legacy contentless inserts with docsize also use
partial views. A present FTS4 docsize row can describe an empty document, so the
historical posting-existence check remains on replacement. Secure-delete, FTS4
compaction, external replacement/deletion and tables without docsize can still
require a complete logical index. Flush writes
native tombstone hashes once per changed page; savepoint
rollback restores the deletion list/length and posting journal together. Compaction
retains origin ranges, so docsize records do not need rewriting. Native partial-merge
metadata survives append/configuration operations.

Cold FTS5 MATCH follows native split-key seeks and leaf continuation records. Read
structures/postings are invalidated by pager image version and module revision;
the retained query cache has 128 entries and an 8 MiB estimated-byte budget, plus
up to sixteen 64 KiB tombstone hash pages. Large simple postings use immutable
rowid/offset/position arrays. Active cursors can retain evicted data and build
auxiliary views on demand. Full maintenance/external-content indexes and fallback
active query results remain outside this budget. SQL reverse index seeks/traversal let the native-style
split-key query consume ORDER BY/LIMIT without sorting its entire candidate range.
Cold MATCH streams in either rowid direction. M15 adds candidate-based phrase,
NEAR, AND/OR/NOT and bounded prefix/synonym streams. Position lists are decoded
only for candidates that need them, using reusable per-cursor buffers. Warm cached
queries, rank ordering, token-data and larger prefix expansions retain the existing
evaluator. Prefix streaming is selected for ordered/limited consumers, with at most
16 expanded keys per prefix and 64 term streams per expression. Complete-term
admission budgets are divided across these streams; the decoded cache is not enlarged.
Optional native doclist indexes jump near integer bounds; reverse streams retain offsets for one leaf.
Secure-delete version 5 and segments without accelerators use leaf traversal.
It publishes
packed cache entries only on complete scans; limited or rowid-shortened streams
never publish partial results. Native-format level merges retain input/output page
bounds, origins and `nMerge`, trim consumed leaves, and resume across engine
reopens. Automatic maintenance follows the 64-unit work counter and crisis
thresholds; page budgets can overshoot to finish a term, as in SQLite. Bounded
rowid shadow DELETE statements reuse core range traversal while retaining
candidate ownership and triggers. See [optimization 3](../performance/performance-m11-optimization-3.md)
for merge source mappings and measurements. [Optimization 4](../performance/performance-m11-optimization-4.md)
adds doclist seeks and reverse streams. Its snapshot-scoped source retains at most
eight owned encoded blocks totaling 64 KiB, plus one search key of at most 2 KiB
and at most 64 segment split results. This is additional to the decoded posting
budget above; active cursors may retain evicted blocks. Scalar reads preserve the
ordinary statement/authorization/transaction path while avoiding result arrays.

[Optimization 5](../performance/performance-m11-optimization-5.md) uses directional intervals
over immutable decoded rowids, binary-searches SQL bounds, and checks column/initial
positions lazily. A decoded cache hit no longer sorts or copies every row for LIMIT.
Starting reverse leaves can share immutable offsets under a separate eight-entry /
64 KiB offset-payload bound, plus metadata; leaves with fewer than 32 records are
excluded. Keys distinguish the page and posting boundaries. Snapshot/revision
invalidation and active borrower ownership apply to this cache too.

Flush retains one structure through tombstone writes, pending-term output and
scheduling, then publishes it once. A complete write cache may supply a whole-index
merge when all inputs are included and a conservative bound proves that output
fits the work budget. This reuse never loads a historical index to enable the
optimization; large records, tight budgets, partial caches and resumed/subset
merges retain segment streaming.

FTS4 cold queries descend native interior term separators and decode only selected
leaf/doclist ranges, preserving language, prefix and segment precedence. A separate
128-entry / 8 MiB estimated decoded cache replaces indefinite full-index retention
for these reads. One immutable ascending rowid vector for simple term/prefix queries
shares that entry/byte budget, avoiding a key-array copy on every Filter. It does
not retain the decoded source dictionary after eviction; active cursors retain
their own immutable borrow. Image/revision changes invalidate both caches.
Pending overlays are cursor-owned. FTS4 compaction/rebuild still uses a complete
representation.

Pending undo coalesces repeated changes after child savepoint release. At a flush,
each active checkpoint retains only its original pending image, rather than every
intervening batch. Position lists in these images are immutable; rollback restores
them alongside pager state. Partial write views publish those completed lists to
pending state without another copy; replacing a row removes its old entries before
tokenization. Memory scales with pending thresholds and savepoint
depth, plus an oversized individual document, rather than total flushed batches.

Managed FTS5 writers emit native optional doclist indexes, including multilevel
nodes and zero deltas for rowid-less continuation leaves. Directory entries are
published once when their last term completes. A bounded 64 KiB batch of encoded
doclist nodes preserves ascending leaf insertion before publishing higher index
rowids; it drains before a merge step returns. This adds write scratch, not query
cache capacity. A single oversized document can extend a doclist node beyond
64 KiB with rowless-page markers; these nodes bypass batch admission and remain
readable. The 16-bit-offset leaf limit does not apply to doclist nodes. Position
varints remain contiguous across leaf boundaries.
Streaming merge and ordinary pending-flush leaves charge actual encoded directory
bytes and fill through the boundary position varint, matching SQLite's incremental
writer. Both paths retain 16-bit
leaf-offset headroom; page budgets still finish the current term before yielding.

BM25 document frequency counts simple/indexed-prefix postings without constructing
another hit dictionary. Packed simple-term cursors retain their packed owner while
counting; column/initial filters inspect positions. Cursor-local frequency scratch
accumulates all phrases in one pass per score call, and docsize reads sum varints
without an intermediate column-size array. Weights are recomputed for each call.
General phrases, synonyms, token-data and no-docsize paths retain their existing
matching and retokenization behavior; this does not remove general result
materialization or enlarge the read caches.

Private in-memory and deserialized pagers own their filesystem. Their WAL index
uses rented 32 KiB heap blocks, following SQLite's `WAL_HEAPMEMORY_MODE`, instead
of a maximum-sized native shared mapping. WAL commit, rollback and checkpoint
logic is unchanged. Closing the owner releases private storage after its final
file/mapping lease closes; an unlinked mapping remains valid while borrowed.
Caller-supplied filesystems keep their shared mapping and persistence behavior.
Private WAL files grow in 64 KiB chunks, avoiding whole-buffer copies and
large-object allocations from repeated contiguous growth. Rented chunks are
zeroed before use and returned on release or promotion to an explicit native
mapping. Reads, holes and truncation work across chunk boundaries; logical file
limits and pager durability policies are unchanged. This private representation
does not alter the public MemoryVfs crash/fault model.

RTREE mutations exclusively borrow decoded nodes from the existing bounded snapshot
cache when there are no active readers. Successful writes publish the new nodes; failures
invalidate the cache. Splits reuse sort-index and cumulative-bounds arrays. ChooseLeaf
first selects the smallest containing rectangle, following the pinned native code.
Each cell has immutable identity/coordinates and a last-published owner tag, so unchanged
mapping rows do not require a rebuilt dictionary. Moving a cell updates that tag only
after its rowid/parent mapping succeeds. Ancestor bounds change only when needed; identical-coordinate
updates skip tree deletion/reinsertion. Underflow removes a node and reinserts its
cells at the original height, preserving its descendant subtrees. Split scoring
sorts once per dimension by lower then upper bound, with native tie ordering, and
uses margin/overlap/area selection. The pinned SQLite revision does not invoke
insertion-time forced reinsertion. Root/underflow choices can still produce
different geometry; native integrity and post-mutation range controls are retained.

RTREE node allocation reads the rightmost shadow-table key instead of running a
wrapped MAX aggregate over the node table. Prepared shadow statements retain
`PERSISTENT | NO_VTAB`, including trigger dependencies; trigger program reuse keys
include the owning statement's prepare options. Reused encoded node buffers bind as
borrowed values through synchronous Step/reset, so callback `OwnedCopy` detaches the
bytes. Publication scans from the first changed slot; deletion shifts lower that
boundary, and splits/root reshaping invalidate the whole prefix. Removed encoded
tails are still cleared. The additional node metadata is charged to the existing
cache budget. A recursive write is rejected while a mutation owns its nodes. Enlisting or
rolling back that rejected inner statement preserves the outer mutation's pending
publication.

Eligible explicit single-row REPLACE statements use prepared insert registers and
the positioned B-tree overwrite, following native `OE_Replace`/`OP_Insert`.
This removes redundant table deletion/reinsertion for common shadow-node writes.
Tables with secondary indexes, triggers or outgoing/incoming foreign-key
dependencies retain the general path, even if dependency settings are currently
disabled. Existing exclusions for auto-increment, WITHOUT ROWID, RETURNING,
UPSERT and progress callbacks remain. Authorization, constraints, owned values,
update hooks, changes, schema invalidation and rollback remain normal statement
responsibilities. See the [M15.9–M15.12 revisit](../performance/performance-m15-extension-revisit.md)
for measured gains, regression investigations and the still-open numerical gates.

Private memory databases and deserialized images use a volatile `MemoryVfs` mode:
live pages, locks, mappings, WAL publication and undo remain in effect, while simulated
durable copies and operation history are omitted. Public `MemoryVfs` construction
retains its complete deterministic fault/crash model. This follows native `MEMDB`'s
no-sync behavior without changing the file-backed WAL/NORMAL or WAL/FULL paths.

## Architectural boundaries

The SQL engine will be managed C# targeting .NET 10 / C# 14 without preview
features. Native calls will supply operating-system primitives where required for
correct I/O, locking, shared memory, and durability. Production execution must not
delegate SQL, planning, storage, or WAL handling to native SQLite. A separately
built native SQLite library will provide the test and performance reference.

Keep SQLite's major algorithms and boundaries: tokenizer, generated parser,
semantic analysis, cost-based planner and code generator, register-based VDBE,
B-tree, pager/page cache, WAL, and VFS. Translate representations for C# rather than
transliterating pointer arithmetic or replacing the engine with a different design.

Persistent databases use WAL only, with FULL as the conservative default and NORMAL
as an explicit choice. Rollback-journal modes are excluded. Transaction rollback,
statement rollback, savepoints, private in-memory databases, and temporary storage
remain necessary engine capabilities. FTS4, FTS5, RTREE, and the subsequently requested
math and percentile/median functions are explicit additions to the unmodified
amalgamation's default feature set. Other disabled-by-default
features are excluded; a compiled-in feature remains in scope when its runtime
default is off, including foreign keys, recursive triggers, URI opt-in, memory
mapping, query-planner stability configuration, and auto-vacuum. Shared cache,
permissive double-quoted string literals, schema formats 1–3, obsolete APIs/VFS
variants and the public FTS3 alias are explicit legacy exclusions, not claims about
upstream defaults. FTS4 retains the shared FTS3/4 implementation it requires.

Native disk VFS files use SQLite's default powersafe-overwrite assumption: failed
writes leave bytes outside their requested range intact. The pager derives this
from the main file, reduces its effective sector blast radius to 512 bytes, and
omits FULL WAL sector padding; the FULL sync and publication ordering remain.
`PagerOptions.PowerSafeOverwrite=false` or an enabled URI's `psow=0` restores
conservative padding and neighbor protection. Custom VFS files default to the
conservative contract. Generic byte-range locks retain their exact range semantics;
the separate database-SHARED acquisition already reuses process ownership as
SQLite's `unixLock` does.

```mermaid
flowchart TD
    API[Managed connection and statement API] --> Compiler[Tokenizer with UTF-8 offsets and generated parser]
    Compiler --> Semantics[AST, schema and name resolution]
    Semantics --> Planner[Planner and VDBE code generation]
    Planner --> VM[Register-based VDBE]
    API --> VM
    VM --> Builtins[SQL functions, collations and JSON]
    VM --> VTables[Managed virtual tables: FTS4, FTS5, RTREE]
    VM --> BTree[B-tree, records and cursors]
    VTables --> BTree
    BTree --> Pager[Pager and page cache]
    VM --> Temp[Sorter and temporary storage]
    Pager --> WAL[WAL and wal-index]
    Pager --> VFS[VFS contract]
    WAL --> VFS
    Temp --> VFS
    VFS --> OS[macOS, Windows and Linux primitives]
```

This is a responsibility diagram. Virtual-table modules may issue internal SQL
through the engine under a controlled reentrancy contract, as upstream does.
No storage layer may call the public API or introduce an independent SQL evaluator.

## Module and reference-source map

Use the split source to understand and review each subsystem; use the amalgamation
to establish the exact compiled feature baseline. Preserve an upstream source and
symbol mapping alongside ports so future SQLite fixes can be assessed accurately.

| Proposed module | Responsibility | Principal upstream references |
| --- | --- | --- |
| `Api` | Connection/statement lifecycle, binding, results, hooks, limits, errors | [main.c](../../vendor/sqlite/source/src/main.c), [prepare.c](../../vendor/sqlite/source/src/prepare.c), [vdbeapi.c](../../vendor/sqlite/source/src/vdbeapi.c), [sqlite3.h](../../vendor/sqlite/amalgamation/sqlite3.h) |
| `Sql` | Managed-text tokenization with UTF-8 offsets, generated grammar, AST, expression rules | [tokenize.c](../../vendor/sqlite/source/src/tokenize.c), [parse.y](../../vendor/sqlite/source/src/parse.y), [expr.c](../../vendor/sqlite/source/src/expr.c), [Lemon](../../vendor/sqlite/source/tool/lemon.c) |
| `Schema` | Name resolution, schema catalog, DDL, dependency invalidation | [resolve.c](../../vendor/sqlite/source/src/resolve.c), [build.c](../../vendor/sqlite/source/src/build.c), [alter.c](../../vendor/sqlite/source/src/alter.c) |
| `Planner` | Join order, index selection, rewrites, bytecode generation | [where.c](../../vendor/sqlite/source/src/where.c), [wherecode.c](../../vendor/sqlite/source/src/wherecode.c), [select.c](../../vendor/sqlite/source/src/select.c), [insert.c](../../vendor/sqlite/source/src/insert.c), [update.c](../../vendor/sqlite/source/src/update.c), [delete.c](../../vendor/sqlite/source/src/delete.c) |
| `Vm` | Opcodes, value cells, registers, cursors, execution and sorters | [vdbe.c](../../vendor/sqlite/source/src/vdbe.c), [vdbeaux.c](../../vendor/sqlite/source/src/vdbeaux.c), [vdbemem.c](../../vendor/sqlite/source/src/vdbemem.c), [vdbesort.c](../../vendor/sqlite/source/src/vdbesort.c) |
| `Storage` | Records, B-tree balancing, overflow, freelists, page cache | [btree.c](../../vendor/sqlite/source/src/btree.c), [pager.c](../../vendor/sqlite/source/src/pager.c), [pcache.c](../../vendor/sqlite/source/src/pcache.c), [pcache1.c](../../vendor/sqlite/source/src/pcache1.c) |
| `Wal` | Snapshots, frames, commit, recovery, shared index, checkpoints | [wal.c](../../vendor/sqlite/source/src/wal.c), [wal.h](../../vendor/sqlite/source/src/wal.h) |
| `Platform` | File operations, locks, mappings, sync, time and randomness | [os.h](../../vendor/sqlite/source/src/os.h), [os_unix.c](../../vendor/sqlite/source/src/os_unix.c), [os_win.c](../../vendor/sqlite/source/src/os_win.c), [memdb.c](../../vendor/sqlite/source/src/memdb.c) |
| `Values` / `Vm` / `Json` | Scalar, aggregate/window, date/time, JSON, collations | [func.c](../../vendor/sqlite/source/src/func.c), [date.c](../../vendor/sqlite/source/src/date.c), [window.c](../../vendor/sqlite/source/src/window.c), [json.c](../../vendor/sqlite/source/src/json.c) |
| `Api` / `Extensions` | Managed module protocol, full-text/spatial codecs and included modules | [vtab.c](../../vendor/sqlite/source/src/vtab.c), [FTS3/4](../../vendor/sqlite/source/ext/fts3), [FTS5](../../vendor/sqlite/source/ext/fts5), [RTREE](../../vendor/sqlite/source/ext/rtree) |
| `Maintenance` | Backup, vacuum, integrity and incremental blob operations | [backup.c](../../vendor/sqlite/source/src/backup.c), [vacuum.c](../../vendor/sqlite/source/src/vacuum.c), [vdbeblob.c](../../vendor/sqlite/source/src/vdbeblob.c) |

## Compiler and execution model

Generate deterministic C# parser tables from the pinned Lemon grammar and a reviewed
C# backend/template. Retain precedence, productions, fallback tokens, error handling,
and generated token/opcode metadata. Grammar updates must be diffable against the
upstream grammar; parser state tables must not be maintained by hand.

Keep schema resolution and code generation recognizable relative to SQLite. Port
expression affinity, collation propagation, three-valued logic, integer/real
arithmetic, conversions, constant folding, subqueries, triggers, foreign keys,
recursive CTEs, aggregates and windows without substituting .NET semantics.
Schema version changes must invalidate or reprepare statements with the applicable
SQLite behavior. Preserve query planner statistics and default planner heuristics.

Use a register-based VM with compact opcode arrays and tagged value cells. Begin
with a switch-based interpreter and explicit instruction operands. Avoid delegates,
boxing, closures, or polymorphic dispatch for each opcode or value. Keep opcode
tracing and EXPLAIN support so differential failures can be localized. Optimize
dispatch or selected kernels only after correctness and measurements justify it.

Virtual-table planning must expose SQLite's constraint, ordering, estimated cost,
and estimated row-count contracts to managed implementations. FTS4/FTS5 tokenizers,
auxiliary functions, segment formats and RTREE shadow tables belong to the managed
engine. The virtual-table API is not a mechanism to load native C extensions.

## Representation, ownership and lifetime

| Resource | Owner and lifetime |
| --- | --- |
| Connection | Owns configuration, schema state, error state, functions, attached database handles and statement registry; explicitly disposable. |
| Prepared statement | Owns bytecode, bindings, registers, cursors and transient arenas; reset releases execution state, disposal releases the program. |
| Value cell | Tagged null/integer/real/text/blob storage with explicit ownership and encoding; borrowed values cannot outlive their owner. |
| Page | Pager owns the backing buffer; a scoped lease pins logical cache membership until released. A logical pin need not be a GC pin. |
| Temporary buffer | Owning operation rents and returns it exactly once; nested operations cannot retain an expired span or pooled buffer. |
| OS handle or mapping | Safe-handle-backed owner provides deterministic cleanup; no pooled object owns an untracked native lifetime. |
| Callback registration | Connection or explicit registration object roots the callback until deregistration and completion of any active invocation. |

SQL byte APIs and token/error/tail offsets use UTF-8. The lexer scans managed
characters directly, avoiding an encode/decode round trip for string inputs while
retaining UTF-8 replacement and offset semantics. Stored values use explicit byte
encodings. Use `ReadOnlySpan<byte>` and `Span<byte>` for bounded record/text
operations, arrays for stable storage, and pooled scratch buffers. Preserve
existing SQLite UTF-16 database encodings and encoding-sensitive collations;
never silently change an existing database's encoding.
Numeric parsing bounds the first 18 integer digits before entering SQLite's
long-mantissa truncation path; exact rounding and malformed-prefix semantics remain
shared. UTF-16 conversion reserves at most three UTF-8 output bytes per complete
input code unit, including SQLite's permissive surrogate handling.

Use structs for compact values and descriptors when copying is cheap; avoid large
struct copies and object-per-cell/page-entry layouts. Use explicit endian codecs
and checked bounds for persistent data, not casts to CLR struct layouts. Bound
`stackalloc`, pool growth and recursion. Keep `unsafe` code within reviewed mapping,
interop, or proven hot-path helpers with safe callers and malformed-input tests.

Do not retain a span beyond its lease, store a `ref struct` in a heap object, or
allow an API result span to survive step/reset/disposal. Provide owned copy APIs
alongside clearly scoped zero-copy reads. Preserve SQLite's byte lengths, embedded
NUL handling, result types, and numeric conversion rules across these boundaries.

UTF-16 conversion keeps fewer than eight code units in the SQLite-compatible
scalar loop. Larger native-endian inputs use the runtime converter for valid
prefixes, with replacement disabled, then resume SQLite's permissive decoder at
the first malformed unit. Opposite-endian input is swapped into native-endian
scratch before following the same path. Scratch uses at most 512 stack bytes;
larger inputs rent a temporary buffer proportional to the input length. Every
scratch unit is initialized before translation, allowing stack clearing to be
omitted. Surrogate pairing, odd tails and owned output match SQLite.

Record encoding retains `OP_MakeRecord`'s sizing and output passes. It chooses an
integer's serial type and payload size together, then writes the known field width
through a checked span. Public numeric getters retain their type checks; the
encoder accesses numeric bits only after the sizing pass has established the
serial type. Validated field sizes bound serial types to 32 bits, allowing their
varint lengths to be calculated inline. Wide records whose serial-byte count
equals the column count use a writer without per-field varint dispatch.
Records with at least eight fields can group consecutive NULLs in both passes;
their zero serial bytes remain present, so this is not NULL trimming. Small records
use a separate generic specialization without that grouping logic. Text conversion
stays in a cold helper, with the converted row owned until encoding completes.
Scratch remains bounded to 512 stack bytes with larger serial arrays pooled.
Public results retain independent ownership and exact logical lengths.

Owned record decoding no longer stages serial types in a scratch array. It counts
one-byte headers with a bounded vector scan, retaining a complete varint walk for
other headers, then decodes directly from the original header. Integer payloads
use a bounded eight-byte load and arithmetic shift when eight record bytes remain;
the final fields retain exact-width reads. Reserved types, noncanonical nine-byte
serials, column limits, truncated payloads and unclaimed bytes are still checked.

The bounded varint reader tests continuation bits directly, producing ARM64
bit-test branches. It retains the single nine-byte bounds proof and individually
checked short-span fallback. Canonical, noncanonical and truncated inputs are
compared with pinned SQLite; a guard-page test prevents accidental overread at
physical page boundaries. The public span contract does not inherit SQLite's
assumption that bytes beyond a short input remain accessible.

Header and cursor reads combine resident-image validation with span acquisition;
recycled, expired or replaced references return no bytes. The final-index-leaf
shortcut is retired when a prefix search moves to another leaf, matching the
lifetime of SQLite's last-page cursor shortcut. Interior table searches reuse the
separator comparisons to retain safe ancestor bounds. Sixty-four fixed resident
hints reduce repeated lookups for ordinary multi-page working sets; all hits keep
the same identity and layout checks. Retired cache metadata drops its memory view
only after the last public pin, so hints do not retain returned buffers. Public
rows still own their data.

## Pager and WAL transaction flow

The pager owns page identity, cache state, dirty tracking, eviction and transaction
state. The B-tree owns logical page content. The WAL owns commit visibility and
snapshot lookup. Page-cache eviction must never accidentally expose uncommitted
changes or permit reuse of a leased buffer. Database and WAL formats must remain
interoperable with the pinned native engine; tests must cover both directions.

`IVfsFile.WriteGathered` permits a frame header and payload to share one native
write. The macOS implementation uses two bounded `iovec` entries and retries
interrupted/partial writes. Windows combines the header/page pair in bounded stack
or pooled storage for one buffered `WriteFile`; its unbuffered `WriteFileGather`
requirements do not fit this path. The default adapter performs two ordinary writes.
WAL crash observers retain separate header/payload writes and events. This changes
syscall overhead without changing checksum, synchronization or commit publication.

The M3 cache retains pages across transactions only after comparing a reliable complete WAL
snapshot header. A private read-only index is not a trustworthy cache identity and forces
invalidation. A pinned page version is retired rather than mutated; its final lease releases
the buffer. Dirty current versions are pooled and reusable until captured by a savepoint,
which makes that version immutable. Commit consumes resident buffers directly; nonresident
spilled versions use reusable scratch storage. After migration, up to eight active spill
pages remain writable within the same private-memory budget. Eviction flushes their final
images; captured versions are flushed before their buffers receive a new version/offset.
A leaf-only WAL commit does not force page 1 dirty; a resize
still publishes the new database size in page 1. Cache lookup uses power-of-two
buckets and intrusive collision chains, following `pcache1.c`. LRU links use
recyclable integer slots to avoid repeated GC reference-write barriers; ordering
remains exact and slot reuse is independent of retired public lease lifetimes.
`CopyPageRange` copies a checked range directly into caller-owned storage without
allocating a public pin. Its internal borrow ends before the method returns;
retained read leases keep their independent immutable-image contract.
Explicit writer entry and every commit/spill check pathname
identity before persistent mutation. Private staging within an active writer avoids repeated
path probes; staging after replacement can succeed, but persistence fails with
`ReadOnlyDatabaseMoved`. See [performance improvements](../performance/performance-improvements.md).

1. **Open:** identify the file, acquire required locks, validate headers and mode,
   and establish the appropriate read-only or writable WAL state. Recognize a hot
   rollback journal and reject the unsupported recovery case without deleting it.
   A clean rollback-mode database may open read-only after journal safety checks;
   writable access requires conversion to WAL by native SQLite first. No built-in
   rollback-mode conversion or recovery path is planned. Preserve all files when
   journal state is uncertain and report the unsupported operation explicitly.
2. **Read:** acquire a WAL read mark and snapshot end frame; resolve each page from
   the latest visible WAL frame or the database. Preserve that snapshot until the
   read transaction ends, even while another connection commits or checkpoints.
3. **Write:** obtain the single-writer lock, verify snapshot upgrade eligibility,
   and modify private cached pages. Implement busy handling and `BUSY_SNAPSHOT`
   outcomes. Spill only through the transaction-aware pager/WAL path.
4. **Savepoint/rollback:** track WAL savepoints and before-images required for
   statement and nested rollback, restoring logical page and cache state. Support
   bounded temporary spill for undo data. This internal machinery does not expose
   rollback-journal modes for persistent databases.
5. **Commit:** append valid frames, checksums and a commit marker; perform the sync
   sequence required by the configured durability level before reporting success;
   publish wal-index state with the required memory ordering and release locks.
6. **Checkpoint:** honor active readers, transfer eligible committed pages, and
   sync in SQLite's order before reset/reuse/truncation is permitted. Support
   PASSIVE, FULL, RESTART, TRUNCATE and NOOP plus automatic checkpoint policy.
7. **Recovery:** under recovery locks, validate header, salts, frame checksums and
   commit boundaries, reconstruct the wal-index, and ignore incomplete trailing
   transactions. Test interruption at each write, sync, publication and lock step.

The ordering above is conceptual; the port must translate the exact state machine
and error paths in [wal.c](../../vendor/sqlite/source/src/wal.c), not infer a new
protocol from this list. FULL synchronizes the WAL on transaction commit; NORMAL
usually avoids that per-commit synchronization and can lose recent commits after a
power failure while preserving consistency under SQLite's platform assumptions.
Both modes still require the checkpoint/reuse synchronization protocol. A process
kill alone cannot establish power-loss durability.

In WAL mode, attached databases have per-database crash atomicity; a transaction
spanning multiple attached files is not made atomically durable as a group. Keep
this SQLite limitation visible in transaction documentation and recovery tests.

## VFS, concurrency and platform boundary

The VFS contract includes offset reads/writes, short-read behavior, truncate, file
size, file identity, open/delete, file and directory synchronization, lock ranges,
shared-memory mapping/locking/barriers, memory-mapped database reads, sector/device
capabilities, time and randomness. Expose SQLite-style error results with native
error detail. The pager must not depend directly on platform P/Invoke declarations.

Current development implements and tests macOS arm64, Windows x64 and Linux x64 backends.
`PlatformVfs.Default` selects the host adapter for persistent databases and query
temporary files. The [Windows](windows-vfs.md) and [Linux](linux-vfs.md) designs
record native semantics, SQLite source mappings and qualification limits.
[M12 qualification](../testing/m12-qualification.md) records the actual macOS arm64,
Windows x64 and Ubuntu 24.04 x64 filesystem, recovery and deployment evidence.
Additional architectures and physical power cuts remain open. Use managed I/O where
its guarantees meet the contract and narrow native wrappers elsewhere.
Map POSIX advisory locks and Windows lock ranges faithfully, including inode/file
identity, aliases, handle duplication and close behavior. Report only device
capabilities actually guaranteed. Map sync flags to each platform's appropriate
operations; do not assume a generic stream flush is a durable storage barrier.

Database shared-lock acquisition and generic byte-range acquisition are distinct
operations. Like `unixLock`, the database operation may reuse another local
reader's process lock without reacquiring the pending byte. An explicit generic
pending-byte request must still observe an external owner. A volatile complete
range proof permits an already-held fast return; partial unlock invalidates it
and disposal clears it before descriptor closure. Exact generic lock types remain
observable, including downgrades. Per-owner ranges remain disjoint; fragmented
native reconciliation uses a bounded 32-endpoint stack buffer with a checked
array fallback. Registry ownership, deferred descriptor closes and actual
kernel lock state remain coordinated under the registry gate.

Performance attribution separates public VFS calls from kernel calls. The local
Darwin observer reads only its own `PROC_PIDTASKINFO` counters and records an empty
window; these process-wide totals do not identify individual syscall names.
Instrumented clocks do not replace clean paired timings.

The `-shm` wal-index must match native SQLite's layout, lock slots, initialization,
read marks and publication protocol. It is platform-specific shared state, not a
serialized CLR object. Review aligned atomic access and memory barriers separately
on x64 and arm64. Database mmap reads must retain mapping leases and respect file
growth, checkpointing and replacement. WAL shared-memory mapping is a distinct
correctness requirement even when database mmap is disabled.

Serialize operations on each connection by default; separate connections may run
concurrently. Interrupt must be safe from another thread. Define permitted callback
reentrancy explicitly and enforce lock ordering. Never invoke arbitrary application
callbacks while holding a global file-registry lock. Core execution remains
synchronous; an asynchronous convenience layer must not imply asynchronous commit
semantics or concurrent use of one statement.

Use a process-wide registry keyed by stable file identity to coordinate managed
connections and POSIX handle/lock lifetime rules. This is not SQLite shared-cache
mode, which is excluded. Cross-process interoperability with native SQLite is a
release requirement. Concurrent native and managed access to the same database
inside one process is unsupported until a common lock/handle coordination strategy
is proven; independent POSIX lock registries can invalidate one another's locks.
Use separate processes for native interoperability tests and performance runs.

WAL requires shared memory and locking that all participating processes can rely
on. Initial supported persistent storage is local storage meeting that contract;
network filesystems and exotic VFS implementations are outside the platform scope.
Read-only and private-memory configurations need explicit capability tests rather
than assuming every VFS provides writable shared memory.

## API and test seams

Keep the public C# API independent of internal representations. Managed connection,
statement, row/value, blob, backup and transaction objects replace raw pointers and
manual finalization. Preserve primary/extended result codes and native-equivalent
prepare/bind/step/reset/error semantics; optional throwing convenience methods must
not alter them. Managed function, collation, authorizer, progress, trace, update,
commit and rollback callbacks require documented lifetime and error propagation.
Preserve serialize/deserialize through owned buffers and private-memory storage;
adapt VACUUM and VACUUM INTO to the supported storage paths. Support explicit
managed extension registration, with loading policy defined at the API boundary.
Native ABI compatibility, loadable C extensions and obsolete APIs are explicit
scope exclusions; map each retained native entry point in the implementation
inventory, including current metadata, formatting, limits and result APIs.

Use injectable VFS, clock/random sources, allocation-budget hooks and opcode/page
observers as internal test seams. Keep production hot paths direct and measure any
abstraction overhead. Add unit tests as modules arrive, then differential SQL and
file-format tests, concurrent process tests, malformed-file fuzzing and a VFS that
can simulate torn writes, reordered persistence, dropped writes and sync failures.
Test the native oracle separately so its compile options and behavior are known.

A small recurring benchmark suite measures prepared reads, scans/joins, WAL write
batches and selected FTS/RTREE operations. Record NORMAL and FULL independently,
with equal SQL, data, settings, cache state and transaction sizes; record plans as
diagnostics rather than requiring identical plan choices. Report time slowdown as
`managed elapsed / native elapsed`; for throughput report the equivalent
`native throughput / managed throughput`. Values below 1 mean the port is faster.
Retain raw timings, variance, allocation/GC data and environment metadata alongside
ratios. Current implementation and measured evidence are tracked separately in the
[M8 optimization report](../performance/performance-m8-optimization-3.md); this architecture also describes later planned layers.

## Repository layout and remaining modules

```text
src/PumaDB/                   Core, Values, Memory, Configuration, Platform, Storage,
                              Api, Sql, Schema, Vm, Maintenance
                              Planned: Planner, Functions, VirtualTables
tests/PumaDB.Tests/            Unit, native differential, VFS, recovery and process tests
tests/PumaDB.Tests/Native/     Typed native oracle and deterministic fixtures
benchmarks/PumaDB.PrimitiveBench/  Paired internal codec benchmark
benchmarks/PumaDB.PagerBench/  Paired internal page/WAL benchmark
benchmarks/PumaDB.BtreeBench/  Paired internal B-tree benchmark
benchmarks/PumaDB.SqlBench/    Paired public SQL API benchmark
benchmarks/results/           Native baselines and measured slowdown reports
tools/                        Native builds, inventories, local verification
                              StorageWorker process-crash helper; parser/catalog generation
vendor/sqlite/                Unmodified pinned source, amalgamation and provenance
docs/todo.md                  Implementation roadmap and acceptance checklist
docs/design/                  Engine design, architecture and SQL front end
docs/reference/               Managed API contracts and API/feature inventories
docs/milestones/              Implementation coverage and validation evidence
docs/performance/             Benchmarks, investigations and optimization reports
docs/testing/                 Fixture and test instructions
docs/examples/                Compiled API usage examples
```

These are logical module boundaries within one engine assembly initially. Split
assemblies only when a concrete deployment, testing or ownership requirement
justifies the extra public surface. Native SQLite remains a test dependency.

## Implemented SQL execution boundary

`Api/Database` owns connections and per-schema pager/catalog snapshots. `Sql` contains
managed-text tokenization with UTF-8 offsets, all 412 pinned Lemon productions,
syntax/expressions and name scopes. Public parsing can retain the lossless syntax
tree; execution runs the same transitions with bounded stack/pool state storage.
Execution validates/numbers parameters and feeds the generated grammar directly
while tokenizing, through a statically dispatched observer. Context-sensitive
WINDOW/OVER/FILTER tokens defer grammar input from that token until contextual
classification finishes. A grammar failure is remembered until later lexical and
parameter checks finish, preserving error priority. Only empty reductions can
grow the state stack, matching Lemon's capacity rule.
Generated tables use byte/short/ushort spans according to their verified ranges.
Token dispatch uses SQLite's character classes. Small parameter maps keep two
bindings inline and append additional proven-new names; wider named lookup builds
a dictionary lazily. One owned growable token vector supports lexing, numbering and semantic parsing;
its public view is read-only and hides spare capacity. Capacity estimates use a
bounded prefix and stop at possible statement boundaries, preserving unused-tail
allocation limits. String preparation similarly avoids counting every UTF-8 byte
when three bytes per UTF-16 code unit prove the entire input fits; near a lowered
limit it still counts the full input, including bytes after NUL. UTF-8 preparation
continues to own and decode the complete input eagerly, so reading `Statement.Sql`
never triggers deferred tail conversion. UTF-8 preparation checks the whole raw byte limit, then avoids
recounting normalized text when three bytes per input byte provably fit the SQL
length limit; near that limit it retains the exact normalized-prefix check. Single-result/source SELECTs
avoid temporary lists. Schema name hashing uses the runtime's randomized bulk
hash, while equality retains SQLite's ASCII-only identifier rules.
Multiple projection items use 16 inline expression/name entries, then pooled
scratch if needed; final expressions, names and derived-name ordinals own their
arrays. Pool returns clear all references. The semantic token cursor uses one span
and is passed by reference; recursive expressions borrow immutable tokens instead
of copying them into each parsing frame. Result names
slice original expression spans, preserving comments and spacing. Direct unaliased
columns use their resolved declaration names; explicit aliases retain their spelling.
Two recent identifier spellings are shared only within the current tokenization;
canonical short numbered-parameter spellings use a bounded immutable table. Bounded immutable
literal/parameter leaves share syntax only; bindings and execution state remain
statement-owned. Owned unqualified-name nodes store their single name directly;
public caller-provided name lists preserve their observable contents. Simple Pratt
prefixes are separated from complex expression forms, retaining grammar and depth
checks. ASCII space runs retain the same trivia and token boundaries.
Literal/parameter binding keeps its depth check outside the general resolver.
Authorization request construction is skipped when no callback is installed;
installed callbacks keep the same ordering, substitution and exception handling.
`Vm/SqlProgram` binds commands and emits compact switch-dispatched programs;
`VmMachine` owns registers, buffered result rows and statement cleanup. Scalar expression
operations use existing unboxed `SqlValue` cells. Schema and DML helpers coordinate the
same B-tree/pager stack, with no production native SQLite reference.

The current VM runs eligible projections, rowid lookups and scans through reusable
register programs and selected-field decoding. General queries use a resumable
coroutine driver over managed access, join, aggregate, sort, compound and window
operators. Buffers that need retained rows have a per-operator memory budget and
spill through temporary managed B-trees or sorted runs. Supported single-row
INSERT/IPK UPDATE programs bind row, assignment, index and constraint metadata once;
schema expressions load only referenced columns and literal defaults bypass repeated
expression execution. A single schema operation reads its operands directly from
the current row; multiple operations retain private intermediate registers.
Comparison operations bind affinity once and test integer pairs before conversion,
matching VDBE ordering. Direct parameter assignments skip the empty operation loop.
Constraint storage-class masks, conflict actions, sparse
defaults, CHECK programs and generated-column order are bound at preparation.
STRICT regular inputs are validated before generated-column evaluation, matching
the native type-check ordering. Unchanged ordinary indexes are omitted from UPDATE programs;
local index deletion consumes unpacked values. Only internal bytes emitted by
RecordCodec may bypass insertion format validation. Public record insertion and
on-disk page validation retain their checks. Complex statements retain dedicated
managed operations. Query execution preserves SQLite's operator families while
fusing their inner work into typed C# methods. EXPLAIN shows the actual driver
instructions and its attached pipeline; it does not invent native opcodes that the
managed engine never dispatches. See the [M8 source and coverage mapping](../milestones/milestones-m8.md).

General query preparation now binds common expression operands to source/column
positions, affinity and collation. Immutable bindings live in an optional plan
object; scalar and simple rowid programs avoid its allocation. Prepared masks skip
unused text/BLOB materialization. Pure single-source and join pipelines may reuse private
input cells while publishing owned outputs. Aggregation copies only retained bare
rows and min/max representatives; subqueries and other retaining consumers keep
owned input rows. Input reuse never extends a borrowed page span across cursor
movement or another page access.

Chosen access constraints retain their originating predicate identities. A residual
can be removed only when the cursor enforces the complete term, including affinity,
collation, strict bounds and NULL rejection. Outer-join post-filters remain separate.
Removing an expression predicate can make a non-covering index covering; required
columns are recomputed only when that can change the candidate's coverage. General
expression-cell substitution remains future work.

An entire pure residual that can read only index cells may execute before logical
row creation or table lookup on a single streaming rowid source. Its bound index
ordinals retain table-column REAL affinity and comparison semantics. Unsupported
expressions and join/window paths keep their existing evaluation. Index payloads
remain fully validated and decoded; selective field decoding is separate work.

The N-best join search retains its winning access-path chain, as SQLite retains
winning WhereLoop objects. Final predicate placement uses that chain without
repeating index selection. Rewrites that change sources invalidate the chain.
Single-source consumers use their WHERE/ON residuals directly, avoiding unused
join-only availability partitions. Planning still completes during preparation.

Nested probes rent cursors, key cells and decode scratch from their execution
context. A stack per access path permits nested use without sharing live mutable
frames. Bindings use the actual left or outer scope. Return/reset clears cells;
cached cursors hold validated, unpinned page references rather than retained spans.
Ordered aggregation keeps current/previous group keys in two arrays.

ORDER BY with a bounded LIMIT+OFFSET retains a stable worst-first heap while it
fits the operator budget, then falls back to external sorted runs if retained
payloads grow. Pure projections keep borrowed register/key values until admission,
then create owned sorter records. Window evaluation completes its required input
before final LIMIT sorting, and skips the heap when the input already fits the
limit. `row_number()` needs only a counter; other windows retain their peer/frame
state. Worker count is capped by the number of minimum run buffers the
budget supports. See the [optimization evidence](../performance/performance-m8-optimization-3.md)
for lifetime tests, spill tests, preparation costs and remaining execution gaps.

Window partition/order/argument operands and collations are immutable prepared
metadata shared by the memory and spill paths. Per-execution partition lookup
borrows a scratch key and copies only a new partition's retained key. Simple
window output can borrow result/key cells until top-N admission; admitted records
and published results own their arrays. Full annotations precede final trimming,
and DISTINCT, scalar callbacks/subqueries and small lookahead inputs retain their
existing ownership and evaluation contracts.

Single window results occupy a compact per-row slot; a dictionary is allocated only
when the row has multiple distinct window expressions. Ordinary ROWS frames omit
peer lists unless a ranking function or exclusion requires them. Retained callback
arguments and results remain owned across spills and reset. Formatting starts with
128 bytes of stack output, grows into owned storage when necessary, and transfers
that storage into the result without a final copy. Short public format strings are
also encoded on the stack. See [M10 optimization evidence](../performance/performance-m10-optimization-1.md).

Schema versions include every attached/temp schema. Preparation reuses loaded
catalogs, and failed resolution checks for an external schema change before retrying.
Execution checks the cookie; reprepare preserves bindings and rebuilds programs
when catalog revisions change. Write scopes acquire only participating databases.
Eligible single writes finish SQL constraints/encoding before mutation and omit
statement undo; a subsequent storage failure aborts the transaction. General writes
retain statement undo, and user savepoints always remain effective. Undo captures
the first changed version of each affected page instead of cloning the dirty map.
Later trigger writes can enlist another schema. Rollback restores table/index/schema
pages together; WAL commits remain atomic per file. Trigger programs and sets have
schema/limit/FK guards, and each recursive frame owns its OLD/NEW row context and
reusable buffers. Per-fire authorizer checks remain.
Trigger bindings retain compiled program references and prepared INSERTs record
the relevant BEFORE/AFTER timings. An active-invocation stack preserves recursive
identity tracking through nested failures; statement bodies use indexed traversal.

Trigger execution still consumes managed call frames. The configured recursion
limit is also bounded by the caller's available stack: the engine returns
`triggers nested too deep` before stack exhaustion. In the Windows qualification,
the smaller main-thread stack reaches this guard before some depth-1000 SQLite
tests. The Tcl test worker uses an explicit 8 MiB thread so those unchanged tests
can run; this does not change the public API's caller-stack requirement. Moving
recursive trigger execution to explicit heap frames, as SQLite's `OP_Program`
does, remains an architectural follow-up. It must preserve statement rollback,
RAISE behavior, OLD/NEW ownership and the fast path for ordinary shallow triggers.

Live statement/BLOB/backup scopes retain the schemas they use. Completion and abort
transfer participating schema ownership to an explicit transaction before releasing
the scope. Catalog refresh alone does not make a schema busy for DETACH, and idle-read
cleanup preserves owned snapshots.
Each scope holds its first participating schema directly; additional schemas use
lazy lists. Transaction ownership retains a last-schema hint, with rollback/commit
invalidation. Cross-schema triggers use the same enlist/release rules.
Explicit IMMEDIATE/EXCLUSIVE BEGIN acquires transactions across attached databases;
deferred writes acquire them on first mutation.

B-tree cursors retain traversal paths and restore by key after invalidating writes,
undo or snapshot changes. Resident layout/record validation is tied to the exact
image and content version. Internal page references carry no public pin and must
be revalidated before use; public leases retain independent immutable old bytes.
Sixty-four bounded resident-page hints retain those references across alternating roots;
recycling, writes, changed layout bounds and retirement invalidate their proofs.
Immediate borrowing combines the relevant version/layout/record checks before
returning a span, avoiding repeated proof checks without an unchecked accessor.
During an in-memory write transaction, the private undo image also serves as the
internal resident page. Lazy descriptors carry its layout/record validation;
mutations advance their version, and copy-on-write, rollback, truncation, migration
and buffer release retire or refresh them before reuse. Public read leases still
own independent cache copies. Writes expire those copies without patching them
again; unpinned buffers remain available for reload, while pinned copies retire
unchanged. Resident spill working pages use the same reference/version proofs. Only
write-through spills without a private resident page retain the public cache-update path.
Commit transfers validation only from the exact current private bytes copied into
the cache. This preserves initialized page metadata across transactions without
reviving old references. Private memory budgets, append-only spill offsets and
independent savepoint ownership remain unchanged. The first 16 storage-slot
reference counts are inline; larger offsets use the sparse map, including after
spill migration.
Two bounded table positions and a rightmost index position avoid repeated searches.
An index deletion can also retain its vacated leaf slot for the next exact-key
seek. Reuse requires the current database image, resident version and a complete
key comparison; root rebuilds and topology changes invalidate the position.
The table positions can also retain old and new leaves of a rowid-changing UPDATE;
a local edit to one leaf preserves the other leaf's unchanged parent bounds.
Only successful, topology-preserving owned edits may advance their image proof;
arbitrary pager writes and reloads retain the invalidation path. Local edits patch
changed ranges, while growing replacements balance occupancy. Structural edits
and single-range payload writes share one pager publication path specialized
by ref-struct patch types, with the same undo, pin retirement and failure handling.
Resident patches bypass snapshot-reference work when there are no active snapshots.
Captured-page copying and first-write/nonresident-spill staging use separate methods so their
stack/pool workspaces are absent from ordinary edit frames.
Local cell insertion/deletion shifts pointer suffixes inside the private page.
Contiguous table appends encode directly into that page. A failed unique-prefix
seek can likewise supply a guarded leaf slot for direct index insertion when
the contiguous gap fits; its root, image, field identity and owned prefix must
still match. Freeblocks, overflow and page splits retain their general paths.
Other local changes stage only new cell bytes; coalescing links are computed
from the validated old image before publication. Resizing a local table cell models
the coalesced free list before mutation and patches only the old cell, freeblock
links, pointer and new cell; full-page scratch is reserved for defragmentation.
Prepared UPDATE can combine a local root-leaf key replacement in one typed patch,
retaining private undo, immutable public pins and fault handling. Equal-size
cells only reorder their pointer and overwrite their bytes. Growing or shrinking
cells use the same virtual freeblock/coalescing plan as local table resizing.
The root leaf proves the complete key range; insufficient contiguous space,
overflow, duplicate destinations and interior roots keep the delete/insert path.
Nonleaf rejection hints carry the resident content version and expire on writes,
retirement or reuse. Local table seeks also consume validated payload spans
without rebuilding overflow metadata for ordinary records.
Index deletion uses a local predecessor patch when the separator size is unchanged and
the predecessor leaf remains nonempty, otherwise repairing siblings/ancestors.
A proven immediate parent/child slot can accompany the deletion hint. When an
ordinary leaf deletion or an interior predecessor removal would leave its leaf
more than two-thirds free, a bounded
three-sibling redistribution follows SQLite's `balance_nonroot` packing rule.
All source and output images are staged before writes so a one-page cache cannot
invalidate borrowed input. Overflow, auto-vacuum and parent split/collapse cases
keep the general path. A version-checked deletion hint can test the immediately
preceding slot as well as the successor, always comparing the full key; this
works together with redistribution to reduce repeated interior deletions.
Increasing index keys can fill the left page densely before allocating the next
leaf. CREATE INDEX streams eligible rows into a single unpacked-key sort and writes
encoded leaf records directly. An all-integer first field sorts a pooled contiguous
prefix with the owned keys, then compares complete suffixes within equal-prefix
runs; mixed/NULL prefixes and complex index expressions retain their generic path.
A growing separator can still
take rebuild fallback. Full VACUUM and some DML candidate queues retain input-
proportional memory costs. M8 query working structures use per-operator budgets
and spill; metadata and individual large values can exceed those budgets.
See [the current audit](../performance/performance-m8-optimization-3.md).


## M9 built-ins and configuration implementation

See [the M9 coverage matrix](../milestones/milestones-m9.md), [completion evidence](../performance/performance-m9.md)
and the current [optimization report](../performance/performance-m9-optimization-2.md).
`Values` owns SQLite-compatible numeric formatting, Unicode and date calculations;
`Vm/ExpressionRuntime.Builtins` dispatches scalar calls, and `Json` owns the native
JSONB format, JSON5 parsing, mutation, aggregation and internal virtual cursors.
Strict scalar calls use reusable argument registers. Constant calls use owned
statement-local slots cleared at reset; lazy conditional branches stay lazy.
BINARY collation follows database encoding, while NOCASE/RTRIM retain SQLite's
UTF-8 rules. Date functions read an injectable clock once per statement step. Date text
and modifiers are scanned as UTF-8 spans; fixed date/time output writes directly
to its owned buffer. strftime appends byte runs and numeric fields through a
bounded stack buffer that grows into private owned storage when needed.

Internal JSON cursors advance JSONB offsets with a bounded parent stack. Pure
built-in virtual-query operands are bound once, and proven non-retaining consumers
reuse private row frames. Retaining consumers keep owned rows; predicates still
containing virtual omissions use their existing per-row interpreter semantics.
Application virtual tables retain callback/lifetime guards. Scalar JSON paths
stay in UTF-8 rather than round-tripping through managed strings.

Correlated JSON scans now rent internal cursor/argument frames from the current query
execution. A stack per plan permits nested use; reset clears input references and private
rows before reuse. Only built-ins with an explicit reset contract opt in. Scalar filters
take internal value spans; application modules keep immutable public argument wrappers.
JSON rowids identify positions within each filtered document, so distinct IN inputs do
not deduplicate merely because their positions match.

JSON quoting copies byte runs directly into the owned builder. Pretty-print indentation
stays in UTF-8. Scalar replacement nodes and changed ancestors allocate their final
binary extents once; unchanged-size edits preserve nonminimal native headers. Multi-path
edits still rebuild ancestors separately. Printf writes integer fields and quoted text
directly to its writer, preserving native flags and floating algorithms; its result is
converted to database encoding, including byte-precision truncation in UTF-16 databases.

`Sql/RuntimeCatalog` is generated from native registrations and PRAGMA metadata.
It drives actual feature reporting, names/columns and lazy PRAGMA table modules.
`Database.Configuration` separates connection defaults from schema/pager settings.
Settings reach cache, WAL, mapping, private spill and VFS code rather than only
changing reported values. Runtime-off capabilities remain implemented. Heap-limit
PRAGMAs count resource-budgeted buffer leases, not the complete GC heap; this
managed adaptation and WAL-only policy are explicit in the coverage matrix.

JSON results retain immutable owners. SQL subtype 74 is preserved through ordered
aggregate spills using private sorter metadata and cleared at relational storage
boundaries. Native extension loading is excluded; M11 extension names are not
advertised by runtime registration lists until implemented.


### M16 execution and retained storage

Pure arithmetic projections may use a bounded integer/NULL lane (6–64 operations,
at most 128 registers). Constants and bindings are converted at execution start;
row inputs are guarded before evaluation. Unchanged input/copy outputs keep their
original value metadata through a source-register tag in the existing slot padding. An unsupported storage class, subtype or
overflow runs the existing value implementation before any result is published.
Programs retain immutable operation/input metadata and independent active register
frames. Temporary arithmetic results may overwrite dead operands; constants,
parameters and live outputs remain pinned. Production never dynamically compiles SQL.
Temporary release uses expression lifetime rather than scanning all constants.
The bounded numeric loop and new sorter/ordinary RTREE kernels request optimized
JIT compilation after default-runtime measurements exposed prolonged Tier0
instrumentation. The shared overflow-safe multiplication helper is explicitly
inlined so its Tier0 implementation cannot remain inside the optimized numeric
loop. The same static code remains available to AOT.

Eligible unordered numeric GROUP BY retains a charged prefix of at most 128 groups,
using at most half the operator budget and at most 256 KiB. Each group owns its first
representative and existing accumulator states. On exhaustion, the remaining rows
enter the stable spill sorter under the remaining budget. Merging the sorted prefix
keys with the sorted tail appends inputs to the original states in access order.
Both comparisons use the connection encoding, including UTF-16 BINARY ordering.
It neither replays input nor combines partial floating sums. Custom collations,
callbacks, DISTINCT/ordered aggregate inputs and percentiles retain their existing
strategies. Group contiguity is independent of an index's direction. Grouped-index
binding uses a direct preparation loop so it does not capture the ordinary scan
state. The pure accumulator Step method requests inlining after generated-code
and default-runtime measurements exposed its per-input call cost.

A top-K sorter may reference ORDER BY columns in its owned projected result instead of
copying separate keys. Replacing a top-K survivor can recycle its private entry and
result array before any row is published. Hidden keys and observable expressions
retain their established evaluation timing. The private PMA envelope still carries
stable sequence numbers and subtype tags; shared-key runs store the payload once.
Full sorts retain direct key arrays because the shared form regressed measured
default-runtime controls. A separate projected-key comparer keeps this choice out
of ordinary full-sort, aggregate and window comparison loops. Nearly unique GROUP BY prefixes with matching ANALYZE
estimates choose sorting directly; unknown statistics keep bounded hash fallback.

RTREE read snapshots own shadow-table scalar bytes. Ordinary traversal retains a
bounded-depth ancestor path and reads coordinates directly from validated packed
nodes. Geometry/scored callbacks use the priority queue and synchronous coordinate
scratch. Mutations exclude active spatial readers and exclusively borrow decoded
cache owners. Failed mutations discard those owners; pager image changes invalidate
them before reuse. Replacing a cache snapshot reuses
private bookkeeping and reuses the final encoded bytes already produced by a write,
without a second encoding pass or per-write dictionary. A byte-accounted LRU
evicts leaves before branches under the former 256-decoded-node memory envelope,
independent of sorter/query memory and pager cache_size, including zero/tiny settings. Active
cursor owners remain valid when a cache entry is evicted. Image/rollback/schema and
unknown writer changes retain conservative invalidation. No per-match mapping probes
were added to bounds reads.

M17.9 retains thirteen direct prepared-shadow slots with a disposal generation,
one cleared ordinary cursor lease, and validated parent mappings. Normal statement
Step still performs authorization, schema reprepare and write scopes. Rename and
rollback invalidate slots and image owners. Mutations publish final node images
after deletion/reinsertion, except a conflicting-row replacement publishes the
first deletion before looking up the second row. Cell IDs and coordinates remain
immutable; a last-published owner tag changes only after its mapping write succeeds.
The first changed slot bounds publication work, with identity checks inside that
suffix. Split/reorder invalidates the prefix proof, and shrinking clears the
removed encoded tail. Unchanged bounding unions avoid ancestor writes.
The encoded-cell references, parent field and changed-slot metadata are charged
within the same node-cache envelope. An evicted packed entry does not release a decoded node's
encoded owner; re-admission wraps and charges that same buffer. Fixed-dimensional
area/containment calculations and SQLite's dimension merge sort remove loop and
comparer overhead while retaining tie order. Spatial choice, split, underflow,
rounding and full-node corruption validation remain unchanged.

Bounded direct record projections answer length/octet_length/typeof from validated
serial metadata where possible. They validate the complete record, retain ordinary
UTF-16 conversion where required, and produce owned public values. BLOB overflow
payload acquisition remains an independent cost. Ascending literal rowid IN sets
(up to 64 entries) can reuse a validated leaf for required probes. Sparse gaps and
any image change use rooted seeks; general IN affinity/deduplication remains intact.
The existing full-key index resume remains authoritative. Finer tree generations
are deferred until all page ownership, rollback and external-write facts can be
proved; no global invalidation safety was removed.

### M17 SQL ownership and execution refinement

M17.3–M17.5 adds a bounded recurring SQL source cache. The public full-SQL/tail
contract stays unchanged; parsing, authorization
and binding still run on every preparation. Source cache misses use ordinary
full decoding, and changing inputs trigger a bounded backoff. Batch suffixes
remain eagerly decoded: a deferred-window experiment changed the setup GC
history and regressed timed FTS updates. The representation, memory limits,
rejected ownership experiments and consuming benchmarks are
documented in the [M17 execution report](../performance/performance-m17-execution.md).

Scalar rowid/index iterators and numeric index decoding feed execution-private
registers through the existing operators. OR rowids use a bounded typed set with
the established B-tree spill fallback. Covering aggregate operands and compound
first-arm plans retain immutable preparation facts; independent executions still
own cursors, bindings and accumulators. JSON constructors bypass text parsing
only after proving canonical binary equivalence, and the four-entry JSON cache
uses SQLite's LRU promotion policy. No result cache or native execution fallback
is introduced.

Fixed join-column positions are used only when preparation proves that the
source and loop orders match; outer-scope, view and derived operands retain
identity-based lookup. Prepared predicates branch on SQL three-valued truth
without materializing an intermediate SQL cell. The fixed `sqlite_schema`
definition belongs to its loaded catalog and is invalidated on catalog refresh.
PRAGMA enumeration results remain current, and each virtual-cursor filter
performs the underlying PRAGMA authorization, including deny and ignore.

### M17 FTS read, auxiliary and merge refinement

Dependent FTS filters participate in the execution-local reusable-cursor protocol.
Constraint layouts are immutable; bound values, posting streams, auxiliary data
and borrowed content are reset between filters. Proven integer rowid equality
uses the content/docsize B-tree directly. Exact-row results still apply all other
bounds and language constraints, and content remains lazy. Custom external rowid
mapping and non-integer comparisons retain the general path.

Tokenizers use configured ASCII classification tables and borrow already-folded
runs. Folding scratch belongs to one tokenizer invocation, preserving reentrant
callbacks and byte offsets. Unicode and non-ASCII token semantics remain in the
general decoder. FTS4 snippet selection uses the native 64-bit phrase/highlight
masks with private fragment scratch; rendering owns its final output.

FTS5 has a validated in-leaf path for short rowid/position headers and one-byte
positions. General boundary, overflow, literal-rowid and reverse handling remains
separate. A merge reuses its already-validated structure. Read/cache budgets and
snapshot lifetimes are unchanged. Streaming NEAR retains concrete private hit
lists and the last accepted position per phrase, matching the native monotone
position-list writers. Duplicate accepted hits require no hash table; these
lists remain valid only until the corresponding stream advances.
NEAR parsing follows SQLite's empty-phrase rule: mixed groups omit phrases
with no tokens; an entirely empty group keeps one empty phrase. Auxiliary
phrase numbers remain contiguous, and stream alignment checks EOF before
accessing rowids.

Independent FTS reads and RTREE retain the established shared virtual iterator.
Pooling remains enabled for dependent FTS filters. Routing all independent FTS
reads away from the shared iterator regressed RTREE's default-runtime history;
routing RTREE to the new iterator then regressed its standalone execution family.
Those broader routes are rejected. Cursor lifetime, callback guards, IN fallback,
spatial traversal and node-cache bounds remain unchanged.

Explicit FTS4 merge and optimize stream encoded input leaves. Each input owns
one leaf and a reusable term buffer; a heap orders term, signed rowid and age.
The newest raw position list wins and partial merges preserve tombstones. Output
leaves publish sequentially, with a single inline root retained until a second
leaf is required. The directory publishes before input deletion under statement
undo. Memory includes the input leaves, heap, output leaf/root and one complete
term doclist; oversized terms can exceed a page request. Automatic FTS4 compaction
retains its complete write-cache path. FTS5 still pauses at term boundaries.

The [M17 FTS evidence](../performance/performance-m17-fts.md) records rejected
token-key and docsize ownership candidates: their lower allocation shifted GC
into timed maintenance and did not satisfy the complete-history regression gate.

### M16 write dependencies, parsed documents and FTS ownership

Pure CHECK/default/generated expressions may share schema-owned immutable programs.
One statement-private scratch array serves sequential CHECK/default/generated expressions; each
program initializes its own literals before evaluation. Pure programs capture the
schema text encoding for BINARY comparisons and pre-encode their literals. Active statements never
share mutable registers. Prepared generated/partial/expression-index updates retain
separate OLD/NEW key arrays with shared statement-private evaluation scratch, test membership before encoding, and reuse the current
key between uniqueness validation and maintenance. Callback expressions and
unsupported conflict policies keep the general path. General mutation queues use
separate rowid, primary-key or view-row lists, with an assignment list only for
UPDATE FROM. A view's OLD owner contains its target fields, not joined source
parts. Queued targets reload before mutation and retain the multirow Halloween
barrier. Candidate enumeration still materializes rows before extracting identities;
this reduces replay retention, without claiming an identity-only initial scan.
A provably uncorrelated built-in scalar
COUNT/min/max target can feed a point DELETE; it is evaluated once against the
current image with a fresh scalar-result scope for each trigger invocation.

Foreign-key plans cache schema facts under catalog identity. Qualified parent
existence probes use borrowed index records; encoding is obtained before borrowing,
including with a one-page cache. Child adjacency is retained for at most 128
incoming keys. Child probes require matching affinities, parent collation and a
complete plain leading key (including reordered composite and WITHOUT ROWID keys).
RESTRICT needs existence; cascades own matching rows before writing. Incompatible
or callback comparisons use the general scan. Parent lookup coercion and the
comparison between two columns used by cascade triggers remain distinct rules.

JSON virtual-table filters reuse the same four-entry, statement-local validated
JSONB parse cache as scalar functions. Identity comparison is followed by full
byte comparison; retained input owns its bytes. Changing documents still validate
completely before selection. Object lookup/editing shares the decoded label
header with comparison, and rendering returns each child's validated next offset
to its parent. Explicit virtual-table roots share one UTF-8 conversion between
lookup and published path text. The M21 wider-cache/buffer experiments remain
outside production because misses and budget-boundary churn regressed.
No provider cache, object-tree representation or
borrowed public result was introduced. Deserialize configures the live image pager
with supplied cache/undo/durability/read-only settings; image headers determine
page size, and connection-owned callbacks are installed on that actual pager.

FTS5 readers retain ordered segment metadata and existing bounded encoded page/
split caches within one image/revision. Cursors remain private. FTS4 compaction
for explicit merge requests selects at most sixteen oldest sibling segments at one relative level, publishes
at the next level and removes only those inputs under statement undo. Tombstones
are retained across partial batches. Automatic compaction keeps the existing complete
write cache after sibling rereads regressed individual WAL commits. The encoded-input estimate is a scheduling
budget, not a strict bound on an oversized term. FTS5 persisted merges still stop
between terms: finer continuation must reconstruct a literal first rowid and
position header, output split/doclist indexes, input trimming and origin/tombstone
accounting together. Breaking a loop mid-term alone is not a valid persisted state.
Compact pending append/delta storage remains a measured test-only prototype;
current graph-dependent consumers and nested snapshot ownership prevent a simple
representation substitution.

### M17 callback ownership and fresh maintenance rebuilds

Aggregate step/inverse callbacks consume errors and validate discarded results
without converting a result value; value/final callbacks retain result conversion.
Contiguous direct argument registers can be borrowed only during a synchronous
step. Computed, ordered and DISTINCT inputs retain private argument storage.
Contexts, recursion guards, auxdata destructors and public owned values keep
their lifetimes. Custom DISTINCT admission uses one ordered-set descent; a
nonprojected top-N replacement can reuse the removed entry and its key/value
arrays. UTF-8 collation inputs already in the requested encoding need no copy.

Managed ROWS windows use a separate cursor loop after the existing bounded/spillable
input preparation. Frame offsets are validated once per partition and kept as
64-bit values for empty-frame tests and FOLLOWING offset differences; only row
positions are clipped to the partition. Leaving rows are inversed before the
next incoming step, including SQLite's interleaved initial fill for FOLLOWING
frames. A window that never steps still receives value calls and disposes its
managed state, but does not receive a final callback. Ordinary empty aggregates
still finalize. Input/key byte accounting uses spans instead of allocating array
enumerators; the charged bytes and spill budgets are unchanged. Large evaluator
methods retain normal tiered compilation: forced optimized first-use compilation
increased startup latency without a repeatable sustained benefit.

Fresh backup/VACUUM destinations stream index and WITHOUT ROWID records as well
as rowid tables. The index builder retains one destination page per level, one
encoded pending divider and one pooled overflow-record scratch. Interior keys
are real records promoted out of children. A one-record lookahead keeps ordinary
leaves full; the final tail is redistributed to avoid an empty leaf. Pointer-map
owners follow moved child/overflow keys. Source ancestor nodes are bounded by
tree depth; a visited-page set still grows with the source image to reject shared
or cyclic ownership. In-place VACUUM retains its existing materialization path.

Maintenance keeps WAL/NORMAL, WAL/FULL, fullfsync and checkpoint policies.
Fresh VACUUM output backfill can combine only adjacent selected WAL frames that
map to adjacent database pages. Ordinary checkpoints keep single-page copying:
extending the pooled batch workspace to them shifted GC into FTS updates in
complete-history measurements. A pooled buffer of at most 64 KiB includes frame headers,
which are removed before the main-file write. Observer-enabled paths retain
individual page boundaries. Syncs, safe read marks, latest-page selection and
backfill publication stay in their original order. Private undo migration
similarly batches contiguous existing slots with at most 64 KiB of temporary
workspace; holes, captured versions, resident budgets and rollback remain intact.
