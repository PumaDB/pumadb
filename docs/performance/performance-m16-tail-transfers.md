# M16.11–M16.15 implementation checkpoints

This log retains intermediate measurements, including rejected paths and regressions.
The frozen control is committed M16.6–.10 C24, engine SHA256
`559b5a6989ae4a162536e11826a4e0679428fd96e345f59a743d7dca134c092d`.
Local macOS arm64/.NET 10.0.12 and pinned SQLite 3.54.0 remain the qualification
platform. Final timing jobs run serially; the excluded C8 overlap is recorded below. Ratios are managed/native elapsed;
pairs reverse process order. Intermediate cohorts are supplemental, not the 448.

| Checkpoint | Engine SHA256 | Change and measured disposition |
| --- | --- | --- |
| C1 | `3c553223a598cb3d6e8c1e22d5b8025de328b2d84207569145ced2e246c02f5c` | Shared statement-private CHECK scratch; 12 WAL cases (`docs/performance/performance-m16-tail-c1-wal.md`). Affected ordinary preparation falls 14,957→8,445 B/update. NORMAL elapsed −9.6/−6.8%, 1.513/1.411×; prepared remains 61 B/update. No repeated >10% flag. |
| C4 | `c041d77b8c7f3fac88d33d3633a9326ec9e604c1cac17f0902353fcf4ba307d5` | Bound FK adjacency/compatible child index and covering parent existence; generated/partial/expression prepared UPDATE. 36 writes (`docs/performance/performance-m16-tail-c4-writes.md`): FK cascade −87.8/−87.5%, empty −92.9/−92.7% NORMAL ordinary. Per-prepare expression compilation raised ordinary generated/partial allocation and produced six flags; not accepted unchanged. |
| C5 | `4b782135213fa187b38db8b339d99021ebbef2e8a1ddebc9340db24e38e1e07f` | Schema-owned pure expression templates with private execution frames remove duplicate compilation. 36 writes (`docs/performance/performance-m16-tail-c5-writes.md`) have no repeated >10% flag; NORMAL prepared generated −14.3/−16.1%, partial membership −12.4/−12.7%. Ordinary generated/partial still trade more private frame allocation for prepared reuse. |
| C7 | `6a610de67a03edc3b9983da3e164be3e203e6e1cb9875217f3a31540060724e7` | Physical-table-only linear query path, stable mutation identities/point DELETE, actual Deserialize option transfer, FTS5 reader metadata reuse and bounded FTS4 sibling compaction. 3,732 engine and 13,611 parity tests pass; 188 unchanged parity skips. Qualification results follow separately. |

C5 also shares the existing validated JSONB statement cache with json_each/tree,
removes redundant DISTINCT order-array allocation and UNION demand/rewrite walks,
and uses a smaller one-source streaming iterator. 22 front-end cases (`docs/performance/performance-m16-tail-c5-front.md`)
show constant json_each −15.4/−14.8% (2.753/2.787×), and combined table/scalar
consumers −11.9/−14.0% (2.877/2.867×) at 10k. Changing documents remain controls;
json_each/tree changing rise 2–5%, so parse caching is not a blanket speedup.
The default cohort (`docs/performance/performance-m16-tail-c5-front-default.md`) remains separate.

The C5 74-case default population (`docs/performance/performance-m16-tail-c5-default.md`) exposed
1k materialization +24.4/+28.4%; C7 restricts the smaller iterator to physical
tables. Preparation flags (top-K and miss-heavy join), and the inherited BETWEEN
history sensitivity, remain visible. Untiered C5 (`docs/performance/performance-m16-tail-c5-reads.md`)
retains its separate BETWEEN preparation flag. No isolated result replaces these
full-population receipts. C4/C5 tail write metadata incorrectly labeled all rows
as sixteen CHECKs; SQL was identical in each pair. The later harness records the
actual CHECK count and includes the plain-table endpoint in its hash.

Correctness investigations found two defects before acceptance: reading pager
encoding after obtaining a borrowed index record could evict that record with a
one-page cache; and child cascade scans incorrectly used insertion-style parent
coercion for TEXT-parent/BLOB-child comparison. C4 reads encoding before the
borrow and applies the two-column comparison rules from SQLite fkey.c. The
initial failing test receipt remains alongside the passing follow-up.

## Compact pending-posting feasibility

[Test-only prototype](../../tests/PumaDB.Tests/M16PendingExperiment.cs) compares
the current sorted row/position graph with an append/delta byte buffer, latest-row
offsets, incremental logical charge and rollback truncation. Ascending, permuted
and reused IDs include empty-position tombstones, replacements, signed extremes
and savepoint rollback. The existing flush boundary consumes the graph directly;
the prototype must materialize it. Both cases include this asymmetry rather than
claiming append-only throughput as an engine improvement.

Raw experiment (`benchmarks/results/m16-tail-pending-prototype.json`) has one
warmup and three reversed pairs. With current owned-list inputs, packed total
latency is 5.82 versus 8.86 ms ascending, 5.41 versus 8.56 ms permuted and 2.03
versus 4.24 ms reused. Allocation, however, rises 1.67→3.09 MB for distinct IDs
and 1.27→1.73 MB for reused IDs. Reused logical charge rises 55,616→103,047 bytes because dead appended entries
remain until flush. These are internal managed comparisons, **not SQLite slowdown
ratios**. The aspirational span-input variant is separately labeled. Integration
is deferred: first replace graph-dependent query/flush consumers, remove tokenizer
list allocation and prove nested-savepoint snapshot/flush ownership under the
production byte budget. Current graph/undo handling remains in production.

The first explicit experiment invocation completed measurements but failed to
write a relative path under testhost's working directory. Its failed TRX is
retained; the absolute-path rerun passes. This adds a third explicitly selected
performance experiment, not a new parity exclusion.

The [final direct-input experiment](performance-m16-tail-pending.md) runs after
restoring C10, with no concurrent CPU job. Owned-list totals are 8.558→5.423 ms
ascending, 8.073→5.156 ms permuted and 3.875→1.961 ms reused. Removing the redundant
input array reduces both models' allocation: distinct IDs still grow
1,213,072→2,631,512 B and reused IDs 811,664→1,271,280 B. The final result confirms
the integration barrier; it does not turn the prototype into a production gain.

## C7 full-population findings and C8 adjustments

The original 448 C7 pair counts are **156 / 229 / 282** below 1.2/1.6/2×.
These are intermediate results, not the final qualification. FTS4 individual
NORMAL updates regress +28.5/+22.6%, to 2.634/2.565×. The sibling compactor was
rereading postings even though the automatic write path already owned a complete
live index. C8 restores automatic cached compaction and retains the bounded
sibling algorithm for explicit merge requests. The full C7 matrix (`docs/performance/performance-m16-tail-c7-qualification-scenarios.md`)
remains unchanged.

Restricting the smaller SELECT iterator to physical sources reduced but did not
remove the default materialization regression (+12.7/+12.8%). C8 removes this
prototype entirely; its C5/C7 results remain receipts rather than accepted gains.
The retained generic iterator keeps the existing execution/tiering history.

C8 also shares private index-expression scratch between sequential OLD/NEW key
evaluations, while retaining separate key arrays and independent active statement
frames. FTS phrase row alignment combines EOF/max-rowid selection in one direct
pass, with single-source term dispatch. Ordered FTS5 metadata is initialized only
when a read needs it; merge-only readers avoid that allocation. All of these
changes require the subsequent full tests and reversed performance pairs.

The pending-posting experiment is repeated with a direct owned-list constructor
instead of an unnecessary intermediate input array. The original experimental
receipt remains; revised results will be reported separately. No production
pending representation is changed.

C8 passes **3,736 engine tests and 13,611 parity tests**, with the same 188 parity
exclusions and three explicit experiments. Engine SHA256:
`d8c52fc6b1c4ebb5cae9903259abc73e5f34c93c6610581b4c9006733cfa0a42`.
The first C8 read diagnostic and the direct-input pending experiment were launched
before the parity test process was confirmed exited. Their receipts are retained
but excluded from clean final acceptance; the pending experiment is repeated after
all other CPU jobs finish. Later C8 cohorts are diagnostic checkpoints too; final
qualification uses a new prefix and serial schedule.

Inspection of complete-phrase seek work identified a missing native mechanism:
SegmentCursor.Seek walked the sparse doclist index for every aligned second-term
row, including the next posting on the current leaf. C9 tries one guarded local
advance before indexed seek, only when the remaining positions and next row fit
within the current term/leaf. Page/term boundaries, overflow positions, reverse
traversal and larger gaps keep indexed lookup. New counters distinguish sparse
index probes from successful same-leaf advances. Differential tests add tiny
pages/caches, sparse signed rowids, overflow position lists and complete/repeated
phrase/AND/NEAR/prefix queries. No production warmup or extra cache was added.

The added plain/indexed DELETE controls exposed another root cause: a scalar
`SELECT min(id)` predicate was neither prepared for ordered extremum access nor
used as a single-row seek key. The engine scanned candidates and reevaluated the
aggregate for each row. The first C8 control receipt records roughly 54–60 ms per
delete versus native microseconds (about 1,400–7,800× across the different WAL/API
contracts). This discovery explains the long diagnostic duration; it is retained
rather than removing the new scenarios.

C9 binds the aggregate operand and admits a direct DELETE key only for a proven
uncorrelated built-in COUNT/min/max shortcut without WHERE/ON, ordering or limits.
Other scalar/correlated/callback expressions keep their prior path. Each trigger
invocation uses a fresh scalar-result scope, so INSERT SELECT triggers and repeated
prepared execution observe the current image. Differential tests cover reset,
empty tables, triggers, RETURNING, savepoints and correlated fallback.

The expression-frame audit also found that connection-free pure programs compared
TEXT using UTF-8 even on UTF-16 databases. C9 captures schema encoding in the
immutable program, copies it into private frames, and pre-encodes its literals.
Tests use UTF-16le/be code points with different byte ordering, generated stored
values, CHECK failures, partial/expression indexes and trigger-input comparisons.
The ordinary numeric comparison fast path is unchanged.

C8's new FTS4 completion control exposes the cost hidden by shorter merge steps:
`merge=1,2` improves 90%, but complete16 regresses 32.8/36.1% to 18.402/18.454×.
The last `optimize` rewrites all postings after compaction already reached one
persisted segment per language/prefix index. SQLite's `fts3SegmentMerge` returns
`SQLITE_DONE` in that situation. C9 applies the same no-work decision after pending
postings are synchronized, grouping across levels within each language/index.
The new test preserves completed segment bytes and then verifies that pending
inserts still participate in optimization. The initial step/completion/optimize
rows remain in the four-case C8 report (`docs/performance/performance-m16-tail-c8-fts4.md`).

C9 freezes engine `b9dde7e15ebb435a93462ea6d202bfe4241faf992a3d6a2a5e8f28029eb4db9f`.
The complete engine suite passes 3,742 tests, with three explicitly selected
performance experiments outside the ordinary suite. Its checkpoint qualification
starts fresh reversed pairs against C24 and is later superseded as described below.

C9's original 448 counts are **161 / 229 / 280**, compared with a fresh C24
**155 / 230 / 284**. It passes the 70-case execution/default schedules, both
spill budgets, overflow and encoding/cache cohorts without a repeated >10% flag.
The 74-case default reads retain a partial-index preparation flag; the original
FTS5 merge family flags step/resume/crisis work. Crisis allocation grows roughly
15.02→15.24 MB and median timed GC pause grows 3.44–3.63→5.35–5.40 ms. These are
retained regressions, even though the complete-phrase untiered scan improves
33–35% to 2.229/2.239× in the retained population.

The next candidate specializes stable mutation queues by table kind. A rowid-only
queue no longer carries two unused references per entry; composite keys and view
rows keep their required owners in separate lists, and UPDATE FROM keeps a parallel
assignment list only when needed. Empty target sets avoid creating a replay queue.
This follows native RowSet versus ephemeral-primary-key storage and targets the
extra shadow-range-delete allocation without removing the mutation/reload barrier.
New differential tests combine composite-key changes, view triggers, UPDATE FROM,
RETURNING and a trigger deleting a later queued target.

The C9 coordinator was deliberately stopped after the original/retained runs to
avoid completing every cohort for a superseded candidate. Its default-retained
child was intended to finish, but process cleanup also ended that runner: the
manifest retains four completed runs and the partial coverage log. That incomplete
cohort is excluded from acceptance. The coordinator's SIGTERM receipt is intentional,
not a correctness failure. Final qualification uses a new candidate prefix and
all twenty-two cohorts.

The new view/UPDATE FROM regression test exposed another inherited lifetime
mistake: a trigger's OLD row retained the joined source parts, so `old.a` became
ambiguous when both target and source had an `a` column. Assignments have already
been captured before replay. The view queue now retains only its target row part,
preserving its owned values while dropping unrelated joined fields. The first
C10 engine-test receipt (3,743 pass, one failure) is retained before the fix.

C10's corrected full engine run passes 3,744 tests; parity remains 13,611 pass
and 188 unchanged exclusions. Engine SHA256 is
`3dba8898db052c9189762298284520779568f2afd32a5485b8168bdbf8259fd7`.
The direct queue comparison uses C9 as its frozen control and preserves all 23
original merge/maintenance cases, separate from final C24 qualification.

Default-runtime generated-code attribution shows that phrase Match/Locate and
segment row/position readers initially execute instrumented Tier0 versions.
Match is 2,088 bytes there versus 896 bytes after Tier1 promotion; Locate grows
from 1,304 to 2,856 bytes with optimized inlining. The diagnostic still measures
about 20 ms complete consumption versus roughly 4 ms in the clean untiered
population. These diagnostic clocks are not acceptance. A separate candidate
requests optimized compilation for these five hot methods, with full cold LIMIT,
warm, reverse, merge and startup controls before admission. No synthetic API
warmup or dynamic compilation cache is introduced.

### C11 optimized-compilation pilot — rejected

C11 (`8bc54ae6`) passes all 3,744 engine tests. Its
focused default-runtime pilot (`docs/performance/performance-m16-tail-c11-phrase-pilot.md`) improves
cold LIMIT by 16–27%, complete scans by 6–15%, and warm-history queries by 7–14%.
Allocation is unchanged. The
unchanged 52-case default family (`docs/performance/performance-m16-tail-c11-default-extensions.md`)
does not repeat the complete-scan gain (−19.0/+6.7%), while native-written seek
increases 68.7/73.0% and reverse increases 62.5/16.6%. Other ratio flags and a
clustered RTREE time flag remain in the full report; unchanged paths also exhibit
history/native-time variation. The pilot therefore does not establish a safe
whole-family improvement. All five compilation attributes are removed, restoring
C10 source and binaries before final qualification. This rejected experiment
does not replace any final cohort or close the default phrase gate.

## C10 complete checkpoint and C12 targeted follow-up

[C10's twenty-two-cohort overview](performance-m16-tail-c10-overview.md) retains
**154 / 230 / 283 of 448** below 1.2/1.6/2×, against fresh C24 **153 / 227 / 285**.
The 44 writes count 9/41/44 with no repeated >10% flag. NORMAL scalar-target
deletes fall from quadratic scans to 1.588/1.587× ordinary plain, 1.385/1.362×
prepared plain and 1.269/1.257× prepared indexed. Ordinary FK cascades improve
87%, empty probes 93%; prepared generated/partial/expression updates retain
663 B/commit and improve 13–17%. FTS4 completion is 12.956/12.576×, improving
7.6/11.2%; its allocation grows to 33.70 MB and optimize retains +10.3/+6.0%
time movement, so bounded step gains do not erase the completion tradeoff.

The original 448 has four repeated native-ratio flags and no repeated >10%
managed-time flag. Full retained families also flag managed-written
seek histories, rebuild and shared ownership. Identical no-index FTS geometry
(929,931 bytes, 1,826 leaves) accompanies native time rising 0.557→0.989 and
0.566→1.225 ms, alongside managed time 0.728→1.319 and 0.702→1.575 ms. Those
original rows are preserved and require whole-family follow-ups.

The exact startup population flags shared-owner NORMAL time +58.2/+25.2%.
Writer-operation medians rise 27.2/30.1→43.0/43.7 µs; the full default coverage
family has near-flat 15 µs writer medians. C12 tests a narrower runtime proof:
after an entire ordinary physical scan returns one row, an UPDATE without FROM,
predicate, progress callback or row expressions can use that owned OLD row
without allocating an identity queue and decoding it again. Triggers still run
through the existing ApplyUpdate path. A native differential test covers empty,
one and multiple rows, key changes, trigger-created rows, RETURNING and late
trigger failure/rollback.

C10's 1k changing-JSON default control also increases 14.4/13.0%. C12 restores
the prior scalar cache's byte-comparison loop, removing the extra memory-identity
preflight and repeated value lookup. json_each/tree still reuse that validated,
four-entry owned parse cache. Both changes require fresh paired pilots against
C10 before acceptance; no C10 measurement is silently replaced.

C12 (`443a493c`) passes 3,745 engine and 13,611 parity tests, with unchanged
188 exclusions. Its startup pilot (`docs/performance/performance-m16-tail-c12-pilot-startup8.md`)
has shared-owner time +12.7/−19.6%, and writer medians switch between approximately
29 and 39 µs in both engines. That is not a repeatable complete-operation gain.
The untiered front-end pilot (`docs/performance/performance-m16-tail-c12-pilot-front.md`) has
changing-JSON time +4.1/+2.3% at 1k, while the
default-runtime pilot (`docs/performance/performance-m16-tail-c12-pilot-front-default.md`) is flat
(+0.3/+0.9%). Removing the identity preflight did not explain or fix C10's original
default flag. Both production changes are rejected; the
exact prototype patch (`benchmarks/results/m16-tail-c12-prototype.patch`)
and receipts remain, and the native differential contract test is retained.

C10 source is restored and a non-incremental Release solution build reproduces
its exact engine hash in all eight maintained benchmark/test copies. The first
incremental restore build skipped compilation because copied source timestamps
were older; a hash check caught this before any restored-candidate test or timing
job ran. The subsequent forced rebuild has zero warnings and errors. Final
validation uses `m16-tail-c10-restored-final`, including the retained new test.

## Final C10 qualification and follow-ups

Final suites pass **3,745 engine / 13,611 parity** tests, with 188 unchanged
parity exclusions and three explicit experiments outside the ordinary suite.
All 22 C10 timing populations are complete. The original 448 counts are
**154 / 230 / 283** below 1.2× / 1.6× / 2×; fresh C24 is **153 / 227 / 285**.
The [final overview](performance-m16-tail-c10-overview.md) preserves all 49
repeated >5% movements, including 16 >10% flags, and every population denominator.

The serial follow-up driver completes all 22 commands successfully: full
foundation and preparation repeats; retained/default/startup/front-end repeats;
two separate instrumented builds and 13 work profiles; eight pager profiles;
and five inherited-history populations. No new production code is admitted after
C10. All live maintained engines and 233 production source files match its
frozen provenance. The final restoration receipt supersedes the earlier test
stamp while preserving that earlier receipt as history.

The [regression review](performance-m16-tail-regressions.md) records both repeated
and non-repeated concerns. Startup and changing-JSON flags do not repeat, while
managed-written reverse FTS does; cold FTS follow-ups introduce further flags.
Original contentless threshold deletion no longer repeats the M15 regression
under its original full-family history, but remains about 3.3× native. Default
complete phrase improves substantially and still costs about 9–10×. Inherited
clustered/materialization histories remain open. The roadmap marks 24 completed
tasks and retains four resolution/numerical tasks, with no silent exceptions or
claim that M15 or M12–M14 is complete.
