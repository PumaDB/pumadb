# M16.11–M16.14 source comparison and admission decisions

The alternative project is an idea/source reference, not a performance baseline.
All paired controls load the committed PumaDB C24 engine under identical harnesses;
SQLite remains the pinned amalgamation/native helpers. The [checkpoint log](performance-m16-tail-transfers.md)
and final measured overview retain the actual gains and counterexamples.

| Layer | Native mechanism | Current implementation / transferred idea | Admission boundary |
| --- | --- | --- | --- |
| CHECK/generated expressions | [insert.c](../../vendor/sqlite/source/src/insert.c) temporary VDBE registers; [update.c](../../vendor/sqlite/source/src/update.c) changed-column dependencies | [RowWriteExpressions](../../src/PumaDB/Vm/RowWriteExpressions.cs), [schema evaluator](../../src/PumaDB/Vm/ProjectionProgram.Schema.cs): one bounded private scratch array, pure immutable schema templates | Reinitialize literals between programs; declaration/error order; no callback state in shared metadata. Prepared 61 B/update stays a control. |
| Index maintenance | update.c computes keys for constraints and later maintenance | [WriteIndexRegisters](../../src/PumaDB/Vm/WriteIndexRegisters.cs) caches pure expression/predicate templates; OLD/NEW membership and key values retained per statement | Generated columns conservatively select indexes; unsupported functions, application collations and REPLACE policies retain general evaluation. |
| Foreign keys | [fkey.c](../../vendor/sqlite/source/src/fkey.c) sqlite3FkReferences, fkLookupParent, fkScanChildren/fkActionTrigger | Alternative ForeignKeyProbes suggests compatible child-prefix scans; [ForeignChildren](../../src/PumaDB/Api/Database.ForeignChildren.cs) extends these to reordered composite and WITHOUT ROWID layouts; parent probes avoid owned payloads | Schema identity, ≤128 cached incoming keys, ≤64 child-key fields. Matching affinity/collation required for child indexes. RESTRICT existence differs from cascade payload. Child scan comparison must not use parent-insertion coercion. |
| Mutation lifetime | update.c/delete.c ONEPASS_SINGLE and deferred rowset/ephemeral identities | General queues retain rowid/PK identity and necessary assigned/view values; exact point DELETE avoids a redundant list/read/reload | Multirow Halloween/reload barrier remains. UPDATE FROM, key changes, triggers, RETURNING, savepoint/late failure retain their existing observable order. |
| Query proof/preparation | [select.c](../../vendor/sqlite/source/src/select.c) order/distinct proof and pushDownWhereTerms | Group contiguity proves adjacent DISTINCT without a synthetic order array; UNION ALL rewrite avoids repeated subtree scans, unnecessary projection clones and a duplicate plan clone | Pure predicates/compatible affinity/collation and residual outer filter remain. One-source iterator prototype is measured separately and rejected after default materialization regressed. |
| SQL/API ownership | [tokenize.c](../../vendor/sqlite/source/src/tokenize.c), [prepare.c](../../vendor/sqlite/source/src/prepare.c) retain source bytes | Alternative lazy SqlToken.Text is not a wholesale missing feature: current compact token values omit trivia, canonicalize keywords/parameters and reuse two recent identifier spellings | Full owned SQL/tail, UTF-8 offsets and malformed-input normalization remain. Parser/binder consumes most admitted token text; lazy objects add per-token state and source retention. No global AST/provider cache or artificial warmup is admitted without an end-to-end allocation win. |
| JSON | [json.c](../../vendor/sqlite/source/src/json.c) validated binary parse and four-entry statement cache | Scalar and json_each/tree now share existing JSONB parsing/ownership. Memory identity fast path precedes byte equality; changing docs remain controls | Full validation before cache admission, four entries, owned caller inputs, duplicate/escaped labels and JSON5 behavior. No alternative object tree is ported. |
| FTS metadata | [fts5_index.c](../../vendor/sqlite/source/ext/fts5/fts5_index.c) fts5IdxSelectStmt/leaf lookup; alternative BoundFtsReads | Reader owns one ordered segment array and existing scalar shadow reads/page/split cache, instead of sorting and constructing lookup SQL per term | Image/revision ownership; private cursors; current 8-page/64 KiB encoded-cache limit, packed posting/BM25/reverse/doclist/token-byte paths unchanged. |
| Phrase stream | [fts5_expr.c](../../vendor/sqlite/source/ext/fts5/fts5_expr.c) direct phrase iterator walks | Single-source term selection and one-pass EOF/rowid alignment remove generic enumeration in complete scans | Same seek/cache-admission policy, signed ordering, synonyms, NEAR/NOT and cancellation. Full default and cold LIMIT controls remain necessary. |
| FTS4 compaction | [fts3_write.c](../../vendor/sqlite/source/ext/fts3/fts3_write.c) sqlite3Fts3Incrmerge selects oldest siblings and publishes at the next relative level | [Fts4Compaction](../../src/PumaDB/Extensions/Fts4Compaction.cs) chooses one relative level, ≤16 oldest siblings and an encoded-input estimate; keeps unrelated languages/prefixes/levels | At least two inputs ensure progress. Oversized terms/segments may exceed the estimate. Tombstones are preserved until older inputs are gone; output publication and input deletion share statement undo. Step latency alone is not completion evidence. Automatic compaction retains the complete write cache after the rereading prototype regressed commits. |
| Pending postings | [fts5_hash.c](../../vendor/sqlite/source/ext/fts5/fts5_hash.c) appends encoded postings; alternative still retains object graphs | Test-only append/delta/offset-map/rollback prototype measured against current graph and materialization boundary | Not integrated: current tokenization owns lists and existing consumers need a graph. Reused IDs grow dead encoded bytes. A span producer, direct packed consumers and full nested savepoint/flush proof are prerequisites. |
| Pager/WAL | [pager.c](../../vendor/sqlite/source/src/pager.c), [wal.c](../../vendor/sqlite/source/src/wal.c), [os_unix.c](../../vendor/sqlite/source/src/os_unix.c) snapshot/readmarks, identity and durability | Existing private editable pages/undo, compact page validation, positioned mutation, conditional page-one publication, retained WAL access and 64 KiB writes already implement the major alternative ideas | No lock/identity removal, extra cache allowance, durability reduction or new platform. Deserialize now transfers options to its actual live pager. Further bookkeeping work requires an attributed duplicated cost. |

The [original alternative review](performance-m16-alternative-review.md#11-dml-fk-and-trigger-binding--incremental-extension)
links its `BoundMutations`, `ForeignKeyProbes`, lazy `SqlToken`, `JsonUtf8Reads`,
`BoundFtsReads`, posting/merge cursors and WAL implementations. Their historical
numbers are not attributed to these changes. In particular, its packed pending
and resumable merge proposals were also unfinished.

## Additional root causes found while measuring

SQLite `fts5SegIterNextFrom` tries resident leaf data before consulting a sparse
doclist index. Our [SegmentCursor.Seek](../../src/PumaDB/Extensions/Fts5SegmentSeek.cs)
previously walked that index even to align the next row of a phrase. It now takes
one forward step only when the remaining position list and next row are on the
current term's leaf. Large gaps, reverse traversal, overflow position lists and
page/term boundaries retain the indexed path. This changes access work, not cache
capacity or runtime warmup. Separate counters record index probes and local
advances; sparse/extreme rowids and 64/512-byte FTS pages have differential tests.

SQLite prepares an uncorrelated scalar aggregate before using its result as a
`SeekRowid` key. The new plain/indexed DELETE controls exposed repeated aggregate
evaluation for every candidate. [PrepareQueryOperands](../../src/PumaDB/Api/Database.QueryPreparation.cs)
now binds eligible aggregate operands, and [Delete](../../src/PumaDB/Api/Database.Dml.cs)
uses a single point target only for a proven built-in shortcut. Correlated,
callback, filtered and unsupported operands retain general replay. A fresh
scalar scope for each trigger invocation avoids reusing the caller's cached
result after a prior delete. The full endpoint and correlated fallback tests
exercise reset, empty tables, RETURNING, triggers and savepoints.

The FTS4 completion measurement found a second avoidable rewrite after bounded
compaction. Native `fts3SegmentMerge(FTS3_SEGCURSOR_ALL)` returns `SQLITE_DONE`
when one persisted segment remains. Managed `optimize` now checks the same
condition across levels of each language/prefix index after synchronizing pending
postings. This does not claim that all tombstones have been purged: SQLite's
single-segment no-work case also retains its encoded contents. Completion tests
verify native integrity and continued matching after pending writes.

The schema-frame review also corrected UTF-16 comparison order: immutable pure
programs retain schema encoding, rather than implicitly using UTF-8 without a
connection object. Literal text is encoded at preparation. Numeric comparisons
retain the existing direct fast path, and callback/collation programs continue
to use the connection-owned evaluator.

Default-runtime code-generation attribution found instrumented Tier0 loops in
phrase Match/Locate and segment ReadRow/LoadPositions/DecodePositions. The C11
pilot requested optimized compilation for these five methods without production
warmup. Its focused three-case pilot improved complete scans by 6–15%, but the
unchanged full 52-case family measured −19.0/+6.7% complete-phrase time and
+68.7/+73.0% native-written seek time. Allocation was unchanged. This is not
sufficient evidence to accept the compilation change: C11 is rejected and C10's
ordinary tiering restored. The trace and both paired populations remain in the
checkpoint record. The large default-runtime gap remains an optimization target.

## FTS5 continuation inside a large term

Current [MergeLevel/Trim](../../src/PumaDB/Extensions/Fts5Merge.cs) has a native-readable
persisted state, and [MergeWriter](../../src/PumaDB/Extensions/Fts5Merge.cs) packs
multiple terms and doclists into leaves. Its budget check is at a term boundary.
One large term can exceed a one-page request; this is an explicit remaining limit,
not evidence that the requested page budget was honored.

A correct finer continuation needs all of the following together:

- Persist the last output rowid and enough position-list state to resume a term,
  including rowless continuation pages. Reopening cannot retain an in-memory span.
- Rewrite each remaining input's first rowid as a literal, adjust position headers,
  leaf footer offsets and the term split key, and preserve deletion/origin ordering.
- Extend the current output doclist and its doclist index without introducing a
  duplicate term boundary or leaving an index pointing at a removed first leaf.
- Preserve native-started unfinished merges, contentless tombstones, secure-delete
  files, reverse seeks, rollback/reopen and atomic publication of all shadow writes.

Simply stopping after the output byte counter crosses a budget violates Trim's
complete-term header assumption. The existing native-resume, rowless doclist,
rollback/late-failure and signed-rowid tests remain the prerequisite controls. The
retained six-case merge diagnostics measure requests of 1/16 pages, completion,
optimize and native-started completion, including per-step page/byte growth,
allocations, GC and I/O. The no-geometry-probe control remains separate because
between-step SQL probes change cache/GC history. This review does not claim an
implementation of rowid-level persisted continuation.

## Metadata admission and pager ownership

Shared schema expression/index/FK programs retain schema definitions and immutable
instructions only. They do not retain bound parameter values, live cursors, result
arrays or application callbacks. Each connection's catalog replacement invalidates
the layouts. Existing statement registration/schema invalidation remains responsible
for recompiling execution bindings. JSON retention ends with the statement scope;
FTS read cache retention ends with image/revision invalidation.

Deserialize originally constructed a default pager after the database options had
already been applied to a discarded pager. It now constructs one actual image pager
with the requested storage policy, then installs the connection-owned busy wrapper.
The image determines page size; read-only/immutable policies and maximum image size
are validated. The existing performance harness continues setting and checking the
same live cache on both frozen engines, so this API correction does not silently
increase a benchmark's cache budget.

Identity checks at write entry and publication protect different external-change
windows. Existing gather writes, conditional page-one updates, private undo,
validated resident-page reuse and targeted cache invalidation are retained. The
fresh phase/I/O profile reports VFS calls and requested bytes separately from
native timing; those counters are not claimed as kernel syscall counts. Shared
owners, cache churn, spill, savepoints and checkpoint/readmark/fault behavior remain
covered by full engine/parity suites and the original pager populations.

Native `databaseIsUnmoved` and `SQLITE_FCNTL_HAS_MOVED` establish a useful source
comparison, but their call placement is not identical to our WAL write-entry and
publication checks. Managed `MacFile.HasMoved` compares the cached encoded path
with the open inode through a native identity call. The existing moved-file and
publication-failure contract makes those checks distinct obligations, even when
two calls appear in a short autocommit profile. No check is removed merely because
a microbenchmark repeats the same pathname; no synthetic stable-path hint or
weaker failure contract is added to the production API.
