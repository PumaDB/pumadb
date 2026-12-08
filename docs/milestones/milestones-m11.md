# M11: managed FTS4, FTS5 and RTREE

The retained full-text and spatial modules are implemented in managed C# on local
macOS arm64. They use SQLite-compatible shadow tables and index encodings, and
participate in the existing planner, statement rollback, transactions and WAL.
Production code does not invoke native SQLite. The final measurements and their
limitations are in [the performance report](../performance/performance-m11.md); every scenario is
listed in [the measurement tables](../performance/performance-m11-scenarios.md).

The unchanged reference is SQLite **3.54.0**, source id
`2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`.
FTS4, FTS5 and RTREE are explicitly enabled in the native test reference. The public
FTS3 alias, C pointer-in-BLOB registration and optional GEOPOLY remain excluded.
FTS4 retains the shared FTS3/4 internals, `fts3tokenize` and `fts4aux`.
The optional `SQLITE_ENABLE_FTS3_PARENTHESIS` branch is not enabled: FTS4 uses the
native legacy MATCH grammar of this build; FTS5 has its own boolean grammar.

## Implementation and source correspondence

| Managed implementation | Native reference and retained behavior |
| --- | --- |
| `Api/Database.VirtualTables.cs`, `Database.VirtualPlanner.cs` | `src/vtab.c`, `where.c`, `vdbe.c`: module connection, shadow names, BestIndex, omitted constraints, nested SQL, statement/transaction/savepoint callbacks and rollback. |
| `Extensions/ShadowStore.cs` | FTS prepared-statement arrays and RTREE SQL statements: prepare once, bind/reset, preserve core authorizer, ownership and error handling. |
| `Extensions/FtsModule.cs`, `FtsIndex.cs` | `ext/fts3/fts3.c`, `fts3_write.c`: content/docsize/stat tables, term segments, doclists, column/position lists, language and prefix indexes, updates/deletes and maintenance. |
| `Extensions/Fts5Index.cs`, `Fts5Storage.cs` | `ext/fts5/fts5_index.c`, `fts5_storage.c`, `fts5_config.c`: data/idx/config tables, structure records, packed leaf pages, continuation pages, detail modes, prefix indexes and content variants. |
| `Extensions/FtsQuery.cs` | `fts3_expr.c`, FTS3 evaluation in `fts3.c`, `fts5_expr.c`: phrases, prefixes, column restrictions, boolean composition, NEAR and match positions. |
| `Extensions/BuiltinFtsTokenizer.cs`, `PorterStemmer.cs`, `FtsUnicode.cs` | `fts3_tokenizer1.c`, `fts3_porter.c`, `fts3_unicode.c`, `fts3_unicode2.c`, `fts5_tokenize.c`: simple/ascii/Unicode/porter/trigram rules, UTF-8 offsets and diacritic folding. |
| `Extensions/FtsAuxiliary.cs`, `Fts5Auxiliary.cs`, `FtsVocabModule.cs` | `fts3_snippet.c`, `fts3_aux.c`, `fts5_aux.c`, `fts5_vocab.c`: matchinfo, offsets, snippets, highlighting, BM25, vocabulary and locale access. |
| `Api/FtsTokenizers.cs`, `FtsFunctions.cs`, `Database.FtsLocale.cs` | `fts5.h`, tokenizer headers and `fts5_main.c`: managed registrations, contextual tokenization, auxiliary functions, phrase instances, token data and owned state. |
| `Extensions/RtreeModule.cs`, `RtreeFunctions.cs`, `Api/RtreeCallbacks.cs` | `ext/rtree/rtree.c`, `sqlite3rtree.h`: fixed-width nodes, insertion/split/condense/search, outward float rounding, i32 coordinates, auxiliary columns, callback queries and integrity checks. |

Paths in the first column are relative to `src/PumaDB/`; reference paths are under
`vendor/sqlite/source/`. Unicode classification/folding tables are generated from
the pinned source, not from the host runtime's changing Unicode database. Run
`python3 tools/parser/generate-fts-unicode.py --check` to verify them.

## Storage and query design

FTS4 writes the native little-endian varints, prefix-compressed terms and rowid/
column/position doclists. Segment directory ordering preserves replacement and
deletion precedence across levels, language IDs, ascending/descending rowids and
prefix indexes. It retains `simple`, `porter` and `unicode61`, external/contentless
content, language IDs, `notindexed`, compression/uncompression, `matchinfo=fts3`,
`snippet`, `offsets`, matchinfo formats and `fts4aux`.

FTS5 reads and writes native big-endian varints, structure records, prefix-compressed
packed leaves, footer offsets, page-spanning postings and full/column/none detail.
The decoder reads V2 origins and native contentless-delete tombstone pages. The
[first optimization pass](../performance/performance-m11-optimization-1.md) also implements their
writer: unsigned 32/64-bit hash keys, the rowid-zero flag, collision probing,
growth/rehashing, and deletions across overlapping origin ranges during native
partial merges. Appending preserves native merge state; integrity checking ignores
obsolete split keys below a trimmed segment's first page, as native SQLite does.
The writer packs multiple terms into leaves and splits oversized position lists;
native SQLite can query, update, optimize and integrity-check these files. The
optional multilevel doclist seek index is now emitted for eligible long terms,
including rowless continuation leaves. Its native format remains optional; the
no-index reader path is retained. Encoded index blocks are deferred in a 64 KiB
batch so ordinary leaf insertion stays sequential. Content, external `content_rowid`, contentless/delete/unindexed variants,
column sizes, prefixes, locale and token data are retained. Tokenizers include
ascii, unicode61, porter wrappers and trigram. Queries support phrase concatenation,
initial-token anchors, column sets/exclusions, boolean operators and NEAR. Reduced
detail tables obey native query restrictions and reconstruct auxiliary positions
from content where available.

Ordinary owned-content FTS4/FTS5 writes retokenize the previous document and append
pending changes without decoding the historical index. A small complete view of a
new table can be retained under an estimated 8 MiB admission budget. FTS4/FTS5 external and legacy contentless inserts with docsize also use partial views; external replacement/
deletion, tables without docsize, FTS4 compaction, secure-delete and some auxiliary
views still require full logical representations. FTS4 reads descend native interior
term separators and decode selected leaf ranges; its decoded lookup cache is limited
to 128 entries/8 MiB estimated posting memory and invalidated with the snapshot.

Cold FTS5 MATCH seeks selected terms/ranges through native split keys and leaf
continuations, preserving segment precedence and probing tombstones on demand.
Clean persisted phrase, NEAR and boolean queries can align streaming rowid iterators,
decoding positions for the current candidate. Bounded prefix expansion allows up
to 16 terms per prefix and 64 total streams for ordered/limited consumers. Ranking,
token-data, dirty views, larger expansions and some warm-cache combinations retain
the general path. LIMIT/OFFSET, reverse traversal and rowid bounds retain native
results. Rowid-only content searches use the content B-tree directly; owned and
rowid-backed external content push range constraints into shadow SQL. Other external
key layouts retain the general filtered path.

Pending terms have a byte threshold. The new FTS5 read cache retains at most 128
entries and 8 MiB of estimated posting memory, with sixteen cached tombstone pages
of at most 64 KiB each. Pager image/module revision changes invalidate it; immutable
entries remain valid for active borrowers after eviction. This is **not a complete
engine-memory bound**: active results, auxiliary expansion, full write/compaction
indexes, active FTS4 results and vocabulary views remain outside it. Simple terms
and eligible compound expressions stream in both directions; fallback combinations
still materialize selected doclists. Native doclist
indexes accelerate rowid bounds. An additional snapshot-scoped encoded working set
retains at most eight blocks/64 KiB and one bounded term's segment split results.
Decoded-cache cursors borrow ascending rowids in either direction, binary-search
SQL bounds and filter positions lazily. A separate eight-entry/64 KiB offset cache
reuses reverse starting leaves with at least 32 records; keys include posting
boundaries and active cursors retain immutable ownership after eviction. See
[optimization 5](../performance/performance-m11-optimization-5.md) for history-sensitive controls.
Page and RTREE caches retain independent bounds. [Optimization 2](../performance/performance-m11-optimization-2.md)
records nineteen cold/warm lookup controls and the reverse index scan implementation.

RTREE uses the native `_node`, `_parent`, `_rowid` schemas, network-order float32 or
int32 coordinates and one through five dimensions. Float bounds round outward,
using the exact next-representable-value behavior of this SQLite revision. R*-tree
splits minimize axis margin and then overlap/area; deletion condenses underfull
nodes, reinserts leaves and collapses the root. The pinned native implementation
does not call forced reinsertion during insertion (its macro/comment is unused).
Managed split ordering/tie breaks can still produce different tree geometry. Node read caching
is bounded to 256 entries and invalidated by the pager image version. Mutations
borrow immutable cached cells, clone only the changed node list, and write dirty
nodes and changed mappings only. Split scoring reuses cumulative bounds and sort
storage; containing-subtree selection avoids unnecessary union calculations.
Identical-coordinate updates skip removal/reinsertion and update only auxiliary
columns. New row mappings are inserted after choosing the actual leaf. Search prunes bounding boxes and
supports direct rowid lookup, auxiliary columns and scored/geometry callbacks.

## Transactions, ownership and callbacks

Built-in shadow statements are owned by their module and do not keep strict close
busy after public statements are finalized. Module disposal resets/finalizes them;
creation failures leave no shadow schema debris. Shadow writes respect defensive
mode, authorizers and the ordinary engine transaction boundaries. Built-ins use a
direct cursor path; application callbacks retain the existing exception/reentrancy
guards. Virtual UPDATE/DELETE negotiate constraints before scanning, evaluate
expressions with the cursor alive, then apply collected mutations after disposing
the reader. This preserves RTREE's active-reader write rejection and FTS auxiliary
functions used in update expressions.

SQLite flushes FTS pending terms in xSavepoint, but its VM avoids statement
savepoints on eligible simple writes. The managed core conservatively establishes
more statement savepoints. Flushing on every such callback caused excessive segment
creation and merging. The port therefore journals **pending-term changes** in
memory: ordinary writes record only changed entries. Repeated changes within
a savepoint are deduplicated; child release compacts only that child's undo tail.
A flush captures the original pending image needed by active savepoints, then
discards completed-batch undo rather than retaining every flushed map. Rollback restores pending terms, totals and table names alongside
pager rollback, then reloads committed postings and reapplies restored pending
terms. Nested/repeated ROLLBACK TO, explicit flush/rebuild/optimize and failed
multirow statements have native differential tests. Successful statement release
clears history when there is no enclosing savepoint. Commit still flushes index and
statistics before WAL publication. This is a managed representation adaptation,
not a relaxation of rollback or durability.

Planning recomputes the columns a built-in cursor must read after omitted constraints
are known, but only when there are actually omitted constraints. A redundant second
expression walk increased PRAGMA preparation by about 9% in 16,000-operation samples;
the guarded walk restores timing to the M10 baseline while retaining FTS hidden-column
and RTREE projection savings.

FTS5 cursors reseek beyond their current row after a same-connection mutation, as
`fts5TripCursors`/`fts5CursorReseek` do. Auxiliary state remains owned by that cursor.
Rename, rollback, nested savepoints and drop refresh cached SQL and declarations,
including the hidden FTS table-name column.

| Public C# surface | Lifetime and behavior |
| --- | --- |
| `Database.RegisterFtsTokenizer`, `CreateFtsTokenizer` | Registration handle owns a factory; returned tokenizer leases are disposable. Replaced/deregistered factories survive until their last instance is disposed. Token callbacks use UTF-8 spans with byte offsets, context flags, language/locale and colocated synonyms. |
| `Database.RegisterFtsFunction` | Disposable FTS5 auxiliary registration. `FtsFunctionContext` exposes row/column/phrase sizes, totals, text/locale, instances, phrase queries, query/instance tokens, tokenization and cursor-owned auxdata. Context access expires at callback return; returned value/collection/byte copies are owned. |
| `Database.RegisterRtreeGeometry`, `RegisterRtreeQuery` | Typed delegates and owned SQL arguments replace pointer blobs. Query context exposes levels, queued counts, parent score/containment and leaf rowid; callback sets score/containment. Query state destructors run on completion and failure. Equal-score order is not promised. |
| SQL capabilities | `PRAGMA module_list`, `function_list`, `compile_options`, module removal, `NoVirtualTables` and defensive shadow-table checks include retained extensions. |

Callbacks serialize with their connection; spans are valid only during the call.
Registration replacement invalidates relevant bindings. Callback exceptions become
engine diagnostics; cleanup exceptions cannot strand resources. The API inventory
accounts for all 957 header entries: 739 mappings/adaptations and 218 explicit
exclusions, with no deferred extension API entries.

## Maintenance policy and remaining performance work

Rebuild, optimize, integrity checking, explicit flush and merge commands perform real
index maintenance in native-readable formats. [Optimization 3](../performance/performance-m11-optimization-3.md)
replaces the earlier full-compaction adaptation with streamed, resumable work:

- Merge commands retain minimum-segment/zero-work decisions and honor positive or
  negative page-work requests. Negative work first arranges an optimize merge;
  active inputs and the partial output survive close/reopen and can be resumed by
  native SQLite. Page work may overshoot to finish a term, matching native behavior.
- Automatic maintenance counts leaf writes and per-segment tombstone operations in
  SQLite's 64-unit work quanta. Eligible levels, interrupted merges, promotion and
  crisis thresholds use native-style scheduling. `deletemerge` selects a level by
  its deleted-entry percentage; zero disables this selection and negative values
  select the native 10% default. Reaching a deletion percentage alone does not
  demand an immediate merge.
- Contentless-delete writes append segments and buffer origin tombstones until
  flush. Each changed hash page is written once per flush; savepoints retain the
  pending deletion list and its length alongside posting undo. Merges preserve
  origin ranges without updating every docsize row, including tombstones applied
  to both input and output during an unfinished merge.
- Simple cold queries stream selected postings in both directions and decode positions on
  demand. Completed streams can populate the bounded immutable cache. Early LIMIT
  or rowid termination never publishes an incomplete cache entry. Completed reverse
  scans normalize cache rowids and positions. Eligible compound expressions also
  stream; fallback expressions, auxiliary views, historical external replacements
  and no-docsize write paths can require a complete logical representation.
- Flush publishes structure metadata once. An already-complete write cache can
  supply a whole-index merge when a conservative output bound fits the work
  budget. Partial caches, large records, tight budgets and resumed/subset merges
  retain segment streaming; historical postings are never loaded to enable reuse.
- Secure-delete still compacts; it does not erase old WAL frames, backups or
  filesystem copies. `insttoken` is retained; instance-token access is available
  through the managed auxiliary representation.
- Noninteger rowid equality with MATCH retains strict SQL filtering. The pinned
  native FTS5 planner omits that predicate while ignoring noninteger bounds,
  which can yield an unbounded MATCH instead. Optimization 4 records this
  pre-existing difference; integer equality and noninteger ranges are differential controls.
- FTS4 compaction/historical external-write memory, fallback query materialization,
  broad complete-scan dispatch, resumable-merge allocation and whole-term work
  overshoot remain optimization targets. SQL shadow access still costs more than
  native internal statements/cursors. The [M15.9–M15.12 report](../performance/performance-m15-extensions.md)
  records the current measurements and the numerical gates that remain open.

These remaining representation/algorithm adaptations are explicit. M11 acceptance
establishes implemented retained behavior and interoperability on the covered cases;
M12 fuzzing/concurrency/platform qualification and M13 performance gates remain open.

## Validation

The M15.9–M15.12 C27 Release solution builds without warnings/errors and passes
**3,557 engine tests**. Fifty-eight new cases cover selective FTS4 reads, immutable
pending/savepoint ownership, native doclist writers (including oversized position
lists), streaming-merge page/varint boundaries, cold compound streams, RTREE mutations and six additional process-crash
points, external-content pending writes, virtual BETWEEN bounds, and private
WAL chunk/lifetime/zeroed-reuse behavior. The [M15 report](../performance/performance-m15-extensions.md) records the
current performance/parity qualification. Historical optimization 5 passed
**3,334 tests**, including twelve new decoded-cursor,
typed-bound, position-filter, eviction/snapshot/reseek and shared reverse-offset cases.
Optimization 4 added eighteen doclist/reverse,
cache lifetime, typed-bound, overflow and corruption cases. Optimization 3 added
thirty-two streaming/merge and bounded-mutation cases. Optimization 2 added twenty-six reader/cache,
reverse-index and quoted-rename cases. Optimization 1 retained the original 87 extension cases,
18 additional FTS5 maintenance cases, and four private-memory transaction cases.
The eight process-crash cases now include contentless tombstone publication, with
independent managed/native recovery and checks for resurrected old terms. The extension suites are
`FtsTests`, `RtreeTests`, `Fts5MaintenanceTests`, `Fts5StreamingMergeTests`, `Fts5SeekTests`, `Fts5PackedCursorTests`, `ExtensionCompatibilityTests`, `ExtensionOptionsTests` and
`ExtensionRecoveryTests`; existing virtual-table/runtime/API suites also run.

Coverage includes native-created files read and modified by managed code and reopened
by native SQLite; split/delete/rebalance, prefix/language/detail and content variants;
independent dense NEAR/boolean/position/snippet/matchinfo comparisons; large integer
coordinates; FTS5 page settings 32, 512 and 65,536 with oversized terms/position lists;
custom tokenizers, synonyms/token data/locale and callback ownership/failure; statement
rollback, repeated nested savepoints, rename and triggers; malformed segment/structure,
size, content, mapping and node data. Managed integrity checks deliberately inspect
some docsize/seek-directory inconsistencies that native checksum paths can miss.

Eight process-termination cases cover NORMAL/FULL uncommitted writes, interrupted
frame headers, commit publication/sync and acknowledged commits with FTS4, FTS5 and
RTREE in one transaction. Each crashed image is independently recovered with native
and managed engines. These tests leave the operating-system cache alive: they verify
process-crash recovery, **not power-loss durability**. The upstream Tcl suites remain
source references; they have not been ported wholesale or claimed as executed.

See [fixtures and reproduction](../testing/fixtures.md), raw evidence manifest (`benchmarks/results/m11-evidence-manifest.json`)
and [the performance report](../performance/performance-m11.md). Linux/Windows, other architectures,
NativeAOT/trimming, large-index memory limits, fuzzing and broader concurrent access
remain qualification work under M12/M13.

## M18 encoding ownership follow-up

FTS4 segment saves now reuse one private doclist writer per language/prefix
group. A term is encoded once; its suffix is appended as a span and the same
array becomes the predecessor. FTS4/5 byte writers reset their written length
without clearing the overwritten capacity. Only initialized `WrittenSpan`
prefixes enter owned output pages; no scratch escapes the save/merge operation.
General varint formats, segment publication, undo, query caches and merge
continuation contracts are unchanged. Five additional native-interop cases
cover large-to-small reuse, signed rowids, prefixes/detail modes and rollback.
See [M18 measurements and final qualification](../performance/performance-m18.md).
