# M16.11–M16.15: write plans, preparation, FTS and pager ownership

All 22 qualification populations are complete for C10 (`3dba8898`) against
committed M16.6–.10 C24 (`559b5a69`, commit `f8f318b5`). The final engine and parity suites pass:
**3,745 engine tests and 13,611 parity tests**, with 188 unchanged parity exclusions
and three explicit performance experiments outside the ordinary engine suite.
The Release solution build has zero warnings and errors. All qualification remains
local macOS arm64, .NET 10.0.12 and pinned SQLite 3.54.0.

The [comprehensive measured overview](performance-m16-tail-c10-overview.md)
retains all populations, all original families, all 44 new write scenarios,
preparation/first-row/full-consumption costs, FTS4 step and completion work,
allocations, dispersion and every repeated movement above 5%. The
[original 448 matrix](performance-m16-tail-c10-qualification-scenarios.md)
uses its frozen original harnesses and unchanged denominator.

| Cumulative threshold, both unrounded pairs | Final C10 | Fresh C24 control |
| --- | ---: | ---: |
| <1.2× | **154 / 448** | 153 / 448 |
| <1.6× | **230 / 448** | 227 / 448 |
| <2× | **283 / 448** | 285 / 448 |

Counts overlap and have no frequency weighting. At 1.2×, 280 cases are above in
both pairs and 14 cross the threshold. Supplemental counts remain separate:
the new 44 writes achieve **9 / 41 / 44**, 22 untiered preparation/JSON controls
**0 / 4 / 8**, their default-runtime equivalents **0 / 3 / 10**, and four FTS4
maintenance controls **0 / 1 / 1**. These results do not establish an overall
<1.2× engine or a universal no-regression result.

## Implemented behavior

| Milestone | Accepted implementation and boundaries |
| --- | --- |
| M16.11 | One private bounded scratch array for schema-pure CHECK/default/generated expressions; immutable schema/index templates; OLD/NEW key scratch reuse; prepared generated/partial/expression-index UPDATE; bounded FK adjacency, compatible composite/WR probes and covering parent existence; stable mutation identities and proven single-row DELETE targets. |
| M16.12 | Cheaper adjacent DISTINCT and UNION ALL preparation proofs; shared validated statement JSONB parse cache for scalar and json_each/tree consumers, with memory-identity lookup before byte comparison. SQL/tail ownership and native-style API remain intact. |
| M16.13 | Snapshot-owned ordered segment metadata and existing scalar/page caches; direct single-source/phrase iteration; guarded resident-leaf advancement before sparse FTS5 doclist lookup; bounded explicit FTS4 sibling compaction and native-style completed-optimize detection. |
| M16.14 | Deserialize transfers requested storage/cache/read-only policies into the actual image pager, with header-derived page size, one connection lifetime and the connection's busy wrapper. Existing WAL/cache/identity/durability mechanisms are retained. |
| M16.15 | Frozen-source paired qualification, unchanged original 448 population, separate supplemental populations, work and pager profiles, original regression receipts and follow-up histories. Numerical gates require their own evidence. |

The [source comparison](performance-m16-tail-source-review.md) maps these changes
to SQLite and the alternative project. The [checkpoint log](performance-m16-tail-transfers.md)
retains intermediate candidates, failed tests, rejected experiments and measured
tradeoffs. [Architecture](../design/architecture.md) and the
[Deserialize API contract](../reference/api-contract.md) describe ownership and
configuration behavior.

No callback identity, runtime parameter, live cursor or returned value is retained
in shared schema metadata. Unsupported expressions/collations retain general
evaluation. Multirow mutation still queues identities and reloads under the
existing Halloween/side-effect barrier. FTS caches retain their original byte
budgets and image invalidation; pending replacements and savepoint undo remain
production object graphs.

## Measured gains and tradeoffs

Paired ratios are managed elapsed / native SQLite elapsed. Time changes compare
C10 with the freshly measured frozen C24 control; negative means faster. NORMAL
and FULL remain separate with the same checkpoint, sync and cache policies.

| Scenario | Current slowdown × | Managed time change % | Allocation per operation |
| --- | ---: | ---: | ---: |
| Ordinary sixteen-CHECK affected update, NORMAL | 1.453 / 1.437 | −5.9 / −8.9 | 14,957 → 8,301 B |
| Prepared generated/expression/partial-index update, NORMAL | 1.291 / 1.323 | −16.5 / −12.6 | 2,439 → 663 B |
| Same prepared update, FULL | 1.208 / 1.226 | −5.8 / −7.2 | 2,439 → 663 B |
| Prepared indexed single-target DELETE, NORMAL | 1.269 / 1.257 | −99.97 / −99.97 | about 238.6 MB → 5,031 B |
| Same prepared DELETE, FULL | 1.158 / 1.175 | −99.9 / −99.9 | about 238.6 MB → 5,031 B |
| Ordinary FK cascade, NORMAL | 1.193 / 1.203 | −87.3 / −87.5 | 1,320,107 → 21,321 B |
| Ordinary FK cascade, FULL | 1.080 / 1.008 | −74.7 / −73.7 | 1,320,107 → 21,321 B |
| Ordinary empty FK child probe, NORMAL | 1.045 / 1.035 | −92.7 / −92.9 | 1,310,118 → 6,060 B |
| Ordinary empty FK child probe, FULL | 1.073 / 1.117 | −83.1 / −82.1 | 1,310,118 → 6,060 B |
| 10k constant json_each, untiered | 2.815 / 2.773 | −14.4 / −15.8 | 15,043,288 → 13,843,416 B |
| 10k mixed JSON consumers, untiered | 2.886 / 2.928 | −13.5 / −13.4 | 30,619,400 → 28,947,400 B |
| Complete FTS5 phrase, full untiered family | 2.231 / 2.201 | −41.4 / −35.7 | see full family samples |
| Complete FTS5 phrase, full default family | 8.205 / 10.442 | −37.3 / −32.7 | see full family samples |
| FTS4 request16 | 3.495 / 3.523 | −64.9 / −67.2 | 15,047,056 → 7,956,248 B |
| FTS4 complete16 | 12.956 / 12.576 | −7.6 / −11.2 | 28,500,856 → about 33,695,908 B |

The DELETE fixture is `DELETE ... WHERE id=(SELECT min(id) ...)`: C24 reevaluated
the aggregate while scanning candidate rows. C10 binds the proven uncorrelated
aggregate once and seeks the resulting rowid. These exceptional gains apply to
that former quadratic path, not every DELETE. The original DML controls remain
in the 448 matrix. Trigger invocations get a fresh scalar result context.

Prepared CHECK execution retains **61 B/update**. Ordinary generated/partial/
expression-index UPDATE trades **7,535 → 9,775 B** for immutable templates and
private frames; NORMAL time improves 4.4/6.9%, while FULL changes +3.0/−4.4%.
That allocation cost remains a target. At 1k rows, UNION pushdown preparation
falls 6.8–8.5% untiered and 3.8–3.9% with default tiering; allocation falls by
1,168 B (16,880 → 15,712 B untiered). Ordered-DISTINCT preparation removes 88 B
(4,760 → 4,672 B untiered), with nearly flat time. Neither closes its preparation
parity gate.

FTS4 complete16 needs seven managed commands versus four native commands,
including the no-progress check and final optimize; final encoded segment bytes
are 124,790 versus 122,991. Whole optimize is **10.660/10.437×** and increases
10.3/6.0% in this qualification. Bounded request speedups do not erase higher
completion allocation or the remaining optimize cost.

## Work and pager attribution

The [13 process work profiles](performance-m16-tail-c10-work.md) are instrumented
attribution, separate from all acceptance timings. The phrase profile records
**203,419 resident-leaf advances and only 10 doclist-index probes**, supporting
the leaf-alignment change. The CHECK controls record zero unaffected evaluations
versus 501 affected evaluations. The mixed-consumer JSON profile records
23,439,829 parsed bytes and 1,002,001 cache hits; the constant json_each profile
parses only 6,526 bytes with 500,499 hits across its complete process history.
The write family records 9,216 matching child-index entries, rather than charging
all child-table rows to each parent action. These are cumulative fixture/warmup/
execution totals, not per-query native VM equivalents.

Preparation attribution separates input ownership, parsing, schema work, binding,
planning and final ownership. FTS maintenance uses a second build with only work
counters: preparation aggregation would otherwise retain very large setup SQL
suffixes and distort GC history. Both instrumented engines are built from the
same final source and are excluded from timing acceptance.

The [eight pager profiles](performance-m16-tail-c10-pager-phases.md) have identical
foreground/checkpoint VFS call counts, requested bytes and phase allocations to
C24. A 3,000-commit NORMAL run records 3,000 gathered WAL writes and one sync;
FULL records 6,000 writes and 3,001 syncs, with its existing padding policy.
Both retain 6,000 identity checks, protecting entry and publication windows.
These are VFS calls, not asserted kernel syscall counts. No lock, file-identity,
readmark or durability check is removed, and Deserialize does not increase the
matched benchmark cache budget.

Original NORMAL 3,000-commit batch ratios are **1.631/1.657×**, with separate
p95 transaction ratios **1.571/1.614×**. The native-default FULL batch is
**1.088/1.061×**, with p95 **1.124/1.225×**. FULL/conservative-PSOW=0 and fullfsync
remain distinct controls. Instrumented clocks are not substituted for these
paired clean timings. The profile does not justify an ownership or syscall
shortcut; remaining fixed commit costs require narrower evidence.

## Regression dispositions

The [regression and history review](performance-m16-tail-regressions.md) preserves
the 49 repeated >5% movements, all 16 >10% flags, complete-family repeats and
the new flags those repeats introduce. Original 448 counts always use the first
complete qualification. The original foundation preparation/lookup flags mostly
do not repeat; the FULL WAL ratio moves with native time. The exact startup and
default JSON repeats have no repeated >10% flags. Managed-written reverse FTS
does repeat a 21–24% managed-time increase and remains unresolved; cold FTS and
default-runtime histories still prevent a universal no-regression conclusion.

The five inherited-history populations also remain separate. The original
contentless family no longer repeats the M15 time regression: **3.367/3.309×**,
time −23.7/−5.1% versus its older control, allocation **10,786 B/delete**, median
timed GC pause zero. It still misses parity. The original three-warmup query
history, longer history and control-only history retain clustered lookup and
short materialization costs; default complete phrase remains **9.701/9.432×**
against the older M15 control. The full tables and GC histories are linked from
the regression review, with no original row replaced by these follow-ups.

## Experiments and correctness findings

- The smaller single-source SELECT iterator regressed default-runtime
  materialization and was removed. Physical-source restriction alone did not
  fix it; both failed candidates and the restored generic path are measured.
- Automatic bounded FTS4 compaction reread postings already owned by the write
  cache and regressed individual NORMAL commits by 23–29%. Automatic compaction
  keeps its cached full-view path. Bounded sibling work applies to explicit merge
  requests, whose step and completion costs are reported separately.
- The append/delta pending-posting prototype reduces internal append/undo latency
  but adds materialization and retained dead bytes under current consumers. It is
  test-only; a span producer, packed query/flush consumers and nested savepoint/
  flush proof are prerequisites for integration. Its internal timings are not
  SQLite slowdown ratios.
- The five-method optimized-compilation pilot passes correctness tests but does
  not establish a whole-family gain. Its complete-phrase improvement fails to
  repeat in the full default family and native-written seek/reverse controls
  deteriorate. All five attributes are removed; C10 source and eight maintained
  benchmark/test engine copies are restored byte for byte before qualification.
- A later single-physical-row UPDATE and JSON cache-lookup pilot passes both
  complete suites but does not produce a repeatable startup or changing-document
  gain. Both changes are rejected. Its native differential trigger/RETURNING/
  late-failure test is retained, bringing the final suite to 3,745 tests. The
  reversible prototype (`benchmarks/results/m16-tail-c12-prototype.patch`)
  and all pilot results remain available. The final forced rebuild and hash
  checks restore the already qualified C10 engine before the final test suites.
- Large FTS5 terms still finish at a term boundary and can exceed a requested page
  budget. Rowid-level persisted continuation needs coordinated input trimming,
  output doclist/index continuation and origin/tombstone publication. The existing
  native-readable format is preserved; this assessment is not an implementation
  claim for finer continuation.
- Tiny-cache tests caught an encoding-header read after borrowing a recyclable
  record; the header is now read before the borrow. FK cascade comparison now
  applies the native two-column affinity rules rather than parent-insert coercion.
  Pure expression templates also retain UTF-16 schema ordering.

## Validation coverage

The 44 additional ordinary engine tests cover independent active write frames,
CHECK declaration/error order, generated dependencies, partial membership and
expression keys; composite reordered/WR FK actions, tiny-cache reads, mismatched
affinities, self/deferred repair and nested cascades; wide replay/UPDATE FROM/
RETURNING and trigger targets; Deserialize cache/undo/durability/read-only/image
limits; JSON full validation and caller mutation; FTS4 ASC/DESC/languages/prefixes,
tombstones, native exchange and late command rollback; FTS5 sparse signed rowids,
overflow positions, tiny leaves/caches, phrase/AND/NEAR/prefix/reverse bounds;
and pending prototype replacement/rollback charge.

Existing REPLACE/UPSERT, custom callback/collation, schema/registration invalidation,
simultaneous readers/BLOBs, savepoint/spill/checkpoint, native coexistence, corruption
and injected publication/I/O-failure suites remain in the full run. No parity
feature exclusion is added or removed.

The final restoration receipt (`benchmarks/results/m16-tail-c10-final-restoration.json`)
verifies all 233 frozen production source files and eight maintained benchmark/
test engine copies. The evidence inventory (`benchmarks/results/m16-tail-c10-evidence.json`)
ties final tests, the exact 188 excluded parity names, all 22 qualification
populations, separate instrumented builds and retained historical/pilot receipts
to their hashes. The serial follow-up receipt (`benchmarks/results/m16-tail-c10-postqualification-jobs.json`)
records all 22 post-qualification commands and their successful exits.

## Remaining numerical and structural targets

The <1.2× goal is not a claim of this implementation review. Remaining preparation
and default-runtime histories, JSON traversal/ownership, general generated-index
preparation, FTS allocation/GC history, cold setup, complete phrase consumption,
merge throughput and pager/native boundary costs retain individual measured gates.
No less-common exception is silently granted. M15 and milestones M12–M14,
including async feasibility, are not closed by completing an M16 assessment.

| Next target | Root cause / required proof | Controls that must accompany it |
| --- | --- | --- |
| Short/default preparation and long UTF-8 tails | Fixed binding/dispatch costs remain; byte-input preparation still decodes the owned full tail. Large Execute batches repeat suffix ownership and can change later GC history. A shared immutable source window with lazy exposed SQL needs a separate ownership/error-offset design. | Original three-warmup reads, exact eight startup cases, inherited long/control histories, short prepare, malformed SQL, trace callbacks, retained SQL/tail and caller mutation. |
| Ordinary generated/partial/expression UPDATE | Immutable templates remove repeated compilation, but each ordinary prepare still creates private evaluation/key owners. Measure a bounded frame representation across the complete operation before adding pooling. | Prepared/ordinary, membership changes, uniqueness/error order, UTF-16, callback fallback, active statements and savepoints. |
| General mutation replay | Initial candidate enumeration still materializes rows. Compact identity replay reduces later retention; it is not an identity-only initial scan or a multirow one-pass algorithm. | UPDATE FROM, views, RETURNING, key changes, trigger deletion of later targets, callback order and late failure. |
| JSON table traversal | Shared parsing removes duplicate JSONB work; per-entry cursor/projection/value ownership still dominates changing and constant documents. A projection-demanded virtual row can avoid unused field work after full validation. | each/tree, duplicate and escaped labels, malformed unused tails, JSON5, scalar/table consumers, changing documents and public value ownership. |
| Default-runtime complete FTS phrase | Resident-leaf alignment removes repeated doclist-index walking. Posting wrappers, position/hit representation and short-lived iterator tiering remain; broad compilation attributes are rejected. | Full 52-case history, cold LIMIT, full consumption, warm history, reverse, offsets, sparse/overflow/tiny leaves and cancellation. |
| Cold and managed-written reverse FTS | The complete-family repeat confirms a 21–24% managed-time increase with unchanged geometry and no timed GC. The forward-only leaf optimization cannot by itself explain reverse setup. Attribute same-image reads, shadow preparation and code shape before accepting another change. | Native/managed writers, indexed/no-index, reverse/seek, full family ordering, exact startup population and native timing recorded beside managed timing. |
| Packed pending postings | Append alone is faster, but existing list producers and graph consumers make unique-row allocation worse. Reused IDs retain dead encoded bytes. | Span producer plus direct packed consumers, byte-budget reclamation, nested savepoint/flush undo, replacement/tombstones and all detail/content/prefix modes. |
| FTS4 completion and FTS5 continuation | Bounded FTS4 batches still materialize selected posting graphs and issue shadow SQL. FTS5 can stop only at complete-term boundaries. Native row-level continuation requires coordinated input trimming and output doclist/origin state. | Step and complete cost, remaining segments/bytes, native unfinished merges, reopen, tombstones, secure-delete, fault publication and rollback. |
| Shared-owner/WAL costs | Existing retained descriptors, private undo, gather writes and two distinct identity windows are already present. Optimize only work proved redundant by the phase/I/O profile. | NORMAL/FULL separately, unchanged budgets/fullfsync/checkpoint policies, native read marks, retained readers, file moves, spill and injected I/O failure. |
