# M21 combined implementation review

This review reconciles the [experiment contracts](performance-m21-experiments.md)
with the shipping source at `33d64bd8`, including the subsequent SQLite-compatible
powersafe-overwrite change. Final measurements and qualification receipts belong
to the [three-platform report](performance-m21-final.md). Earlier slice results
remain evidence for their individual changes, not measurements of this final build.

## Decisions and ownership

| Experiment | Final decision and removed work | State, ownership and invalidation |
| --- | --- | --- |
| Preparation facts | Retain existing bound-expression reuse and per-table index membership. Stop enumerating unrelated catalog indexes repeatedly. | Extend the existing schema-owned planner metadata instead of adding a cache owner. At most 2,048 catalog indexes enter the membership optimization; larger catalogs use the previous enumeration. Unindexed tables allocate no membership owner. Schema/ANALYZE replacement retires the descriptor; it stores no bindings, authorization result or execution plan. |
| Semantic construction | Reject the measured direct-switch semantic bridge; defer a full rewrite. All 107 preparation fixtures regressed in the corrected pilot. | No second semantic stack, map, grammar or parser enters production. The research driver and failed evidence remain outside `src/`. |
| Execution layout | Retain concrete `RowPart[]` vectors in the existing `SqlRow`; remove interface dispatch and boxed enumeration. | Same execution/scratch owner and owned public results. Correlated prefixes are copied once. The single-source array costs 8 B more than the former generated collection; this is an explicit tradeoff, not an allocation-free claim. |
| Sort working set | Retain the existing compact top-K representation and 2 MiB query allowance. Reject a larger default. | Existing per-operator budget and spill lifecycle. A larger allowance helps a boundary fixture but the original wide fixture still spills, and concurrent sorts retain more memory. |
| JSON reuse | Retain validated next offsets, label header/payload reuse and root conversion reuse. | Existing document/execution owners; no new document graph or cross-statement result cache. Four-entry retention remains count-bounded, not byte-bounded. Malformed data, duplicate labels, UTF-16 and retained output contracts remain. |
| FTS reads | Feed packed exact terms to the existing expression cursor; reuse the last query-local prefix expansion and avoid exact-term expansion lists. | Three private cursor fields track the packed entry, row ordinal and lazy position state. Each phrase owns its advancing cursor. Prefix expansion remains at most 16 terms and total expression expansion at most 64. Small decoded entries and mixed warm alternatives keep the existing evaluator. Stop/reset releases borrowed entries and scratch. |
| FTS pending writes | Reject compact append-store integration and both span-token comparer pilots. | The model cannot reclaim pinned dead arena bytes within its proposed ceiling and does not implement native segment flush integration. No alternate pending graph or arena is shipped. Existing 1 MiB estimated flush charge remains. |
| FTS merges | Retain the caller's term-boundary decision and a two-byte header reservation in the existing writer. | One local `termWritten` flag replaces repeated term comparison. Suppressed rows do not publish a header. No larger buffer, persisted continuation or recovery state; intra-term continuation is deferred. |
| RTREE nodes | Replace `LinkedListNode<CachedNode>` with links in the cache entry; hoist point-search spans and remove duplicate rowid refresh. | One cache entry replaces two objects; two existing leaf/branch queues remain. Cache charge, leaf-first eviction and mutation invalidation are unchanged. Independently held packed/decoded snapshots remain valid. No extra coordinate graph, larger default or JIT-policy attributes. |
| Callback boundaries | Keep current dispatch, argument/result ownership and execution-scoped contexts. | Instrumentation found no per-call allocation in the sampled context phases; row/window ownership dominates. No new borrowing mode or second callback path. |
| Storage/maintenance | Retain BLOB row lookup through the resident page's existing full layout proof; avoid page copies and full cell arrays on each open. | At most 64 ancestor page numbers use stack storage. Overflow opens still validate the full chain before writes and retain their existing page-number owner. Image changes refresh the bookmark. Ordinary SQL cursors acquire no new state. Backup, undo and spill representations are unchanged. |
| Codec consumers | Retain the existing primitives and specializations. | No additional SIMD/parser path, record representation, permanent metadata or memory budget; all dense, alternating, NULL-heavy, short/endian and ownership controls remain. |

The native-disk **PSOW follow-up is an explicit policy change**, separate from
the original storage experiment. macOS, Windows and Linux files now make SQLite's
default powersafe-overwrite assumption. The main database file supplies this
capability; FULL WAL commits omit redundant sector padding but retain the FULL
sync before publication. `PagerOptions.PowerSafeOverwrite=false` or an enabled
URI's `psow=0` restores conservative protection. Custom VFS files remain
conservative unless they opt in. No physical hardware detection is claimed.
The conservative benchmark controls explicitly select the old protection policy.

Generic byte-range locks retain their contract. The production database SHARED
lock path already reuses a process's existing database lock, as SQLite does.
Substituting that shortcut for generic pending-byte acquisition would stop
observing a real conflicting process lock and would not speed up normal SQL.

## Combined complexity and memory review

Against M21's starting revision `84fd3b0997c075264b443a1db39d2c835fcb53ce`,
the integrated production diff is **33 files, 293 added and 120 removed lines**
(net 173). This is a source-size check, not a cyclomatic-complexity measurement.
The frozen macOS untrimmed Release assembly grows from 2,424,832 to 2,425,344 B
(512 B); assembly size is not a measure of generated machine-code size or JIT cost.
The meaningful added decisions are the bounded schema-membership fallback,
packed-versus-streaming FTS input, short merge header, intrusive queue links,
resident BLOB proof and explicit PSOW policy. Each uses its existing owner and
fallback. Superseded enumeration, wrappers, repeated headers and page/cell copies
are removed from those paths. There is no general caching/allocation framework,
second parser/executor, extra pending-posting representation or production M21
experiment switch. Core coverage grows by 91 cases from the starting engine.

Existing instrumentation remains conditional/diagnostic; it is not enabled in
the shipping timed paths. Rejected pilots and raw histories are preserved under
tests/tools/artifacts rather than silently discarded or left selectable in the
production API. The provider and async libraries require no new engine-specific
branch; they remain wrappers over the managed API.

All memory defaults are unchanged: 128 pages in low-level `PagerOptions`, 483 in
the `DatabaseOptions.Storage` initializer for SQL connections, the existing 2 MiB query
allowance, 1 MiB undo/FTS pending charges, 8 MiB/128-entry completed FTS retention,
the RTREE formula derived from the former 256 decoded nodes, and four JSON
entries. These limits apply to their owners/operators and omit some object,
pool and active-borrower overhead. They are not an aggregate connection/RSS cap.
The explicit 483-page memory companion and 1-page pressure companion remain
separate from low-level pager defaults and the original 448 fixture budgets.
No larger-cache experiment contributes to default-policy threshold counts.

The separate final diagnostics repeat 1/8/64-connection ownership/pressure,
RTREE/BLOB locality and FTS read/pending histories. They record forced-GC retained
heap, sampled peaks, charged owners and disposal. These are lifetime evidence,
not throughput measurements or an excuse to pool unlike managed/native budgets.

## Qualification and preserved limitations

The final comparison uses the frozen M21 starting engine and the combined current
engine with identical drivers, native libraries, work counts and sample policies
within each host. The pager driver resolves the new PSOW option only during setup,
so the old engine can participate without a missing-member failure. It labels the
old default's conservative padding correctly. No reflection enters timed loops.

Correctness qualification covers Release and Debug engine, provider, fast parity,
samples and async suites; complete abandoned-writer and WAL crash-encoding checks;
49 selected whole M19 source files with their original generated owner identities,
plus 430 supplemental managed-equivalent owners for those sources;
the additional complete RTREE allocator/owned-resource fault source;
and package-based JIT, trimming, single-file and NativeAOT consumers. The selection
is a relevant public-corpus rerun, not a claim that every original SQLite test was
rerun. Final receipts enumerate each selected identity and every host/profile or
explicit-measurement exclusion. Performance runs are serial per host, outside
build/test activity, with disk guards preserving at least 20% free space.

The final public-corpus rerun exposed stale physical WAL geometry in the frozen
`wal.test`, `wal3.test` and `walro.test` managed schedules. Those three historical
controls now explicitly select PSOW off, preserving their old padding/frame
goldens and every source assertion. Native originals and production defaults
are unchanged. A separate native-backed adapter control compares managed
default/on/off behavior with SQLite's open-time `psow` URI policy. All 2,200
affected schedule owners and the three new controls pass the focused macOS run;
the final complete-source receipts retain both configurations and platforms.

The isolated remote checkout also needs 601 immutable historical audit inputs
(25.63 GiB, compressed to about 477 MiB). Their hashes are verified against the
existing M19 ledgers, including two transitive FTS expression-capture inputs.
These files support source/admission integrity checks;
copying them does not count as current-engine execution. The first failed remote
audit receipts remain available. Successful current-engine Release abandoned-
writer campaigns from those runs retain their four complete 1,023-cut results;
the failed audit identities are all required to pass after restoring the inputs.

A worker-provenance audit found that the RTREE supervisor's fresh Debug captures
used a Release worker. The launcher now passes its configuration explicitly;
fresh captures assert and record the frozen engine hash, and a small regression
control verifies selection in both builds. Superseded captures receive no Debug
credit. This correction changes the test harness only; the final report and
correctness inventory require the replacement Debug source runs.

First-use costs remain visible: BLOB overflow lookup's additional helper has an
approximately 1 ms cold JIT cost in the earlier slice. Default tier transitions,
short native denominators and FULL sync latency also vary substantially. Original
flags and lost threshold passes stay in the primary reports even when matched
follow-ups or identical-binary controls do not reproduce them. A causal basic
read/write regression remains a rejection condition; aggregate gains do not
cancel it. Numerical goal attainment is evaluated separately from completion.

## Remaining directions

- Improve planning and semantic work inside the existing pipeline; the rejected
  second semantic bridge is not a shortcut to a faster parser.
- Revisit pending FTS representation only with bounded reclamation under pinned
  undo, native-format flush integration and complete-consumer measurements.
- An explicit RTREE budget may help demonstrated large working sets; larger
  defaults are unjustified for the original no-eviction fixtures.
- BLOB pre-validation and managed undo still cause extra complete-transfer I/O.
  Any reduction must retain failure, corruption and pre-write validation contracts.
- Intra-term FTS merge continuation requires native-compatible rowid, position,
  footer and index repair with atomic publication; small requested work alone is
  not a completion gain.
- Keep first-use/runtime-history and FULL sync tails separate from warm throughput.
  Primitive or callback changes need a measured complete consumer benefit before
  adding another specialization.

Detailed rejected and retained measurements remain in the [preparation](performance-m21-preparation.md),
[semantic feasibility](performance-m21-semantic-feasibility.md),
[execution/JSON](performance-m21-execution-json.md), [FTS](performance-m21-fts.md)
and [locality/PSOW](performance-m21-locality.md) reports. Final counts, residual
slowdowns, regression decisions and exact reproducible inputs are published in
the [final report](performance-m21-final.md).
