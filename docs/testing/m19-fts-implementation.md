# M19.7–M19.8 FTS implementation evidence

**M19.7 and M19.8 are complete after the
[corrected expression ports](m19-feature-corrections.md).** The later
[coverage verification](m19-feature-verification.md) found overly broad
optional-grammar exclusions. The correction adds 1,218 retained expression
occurrences under both WAL policies, with full original generators and explicit
per-occurrence profile decisions.
The historical execution reconciliation below remains valid for its registered
population; the correction has separate current receipts. The final reconciliation below
contains 111,930 unique parity passes, 21 existing skips and zero unresolved
failures, plus 4,759 passing engine unit tests. See
[the final performance overview](../performance/performance-m19-fts-final.md)
for the fresh 448-scenario counts, common controls and residual targets.
Earlier checkpoints below are historical records, including their failed runs
and then-open items. The initial checkout is
`6860742f68386deb312e6a3a84ab07bf3f024876`. Numbered, immutable receipts are
under `artifacts/m19-fts/`; `initial-state-001.json` records the starting source
population and hashes. Failed, interrupted, budget-limited and zero-case runs
receive no source-completion credit.

## Later cross-platform qualification

M19.14 retains the original FTS population and adds strict host contracts for
Tcl representations, native compiler rounding, corruption diagnostics and mixed
writer lock geometry. In v72, both complete `fts4merge3` WAL schedules pass
independent native/managed trace comparison with the existing 19,996 exact
physical counter owners unchanged. The modern page-count window shifts down by
one reserved page without widening; the independent original native golden
remains unchanged. Native `fts3expr3` allocator positions are checked as complete
contiguous sequences, retaining all 329 ordinary identities and every original
fault golden instead of requiring the historical host's allocation count.
The fresh full FTS audit accounts for all 245 sources: 241 reviewed sources,
three explicit profile exclusions and one driver. See the
[cross-platform record](m19-tcl-cross-platform.md) for current execution status.

The later v104 harness correction moves the unchanged `fts3rnd` source to the
existing 3,600-second stress lane after its former 600-second budget interrupted
both Ubuntu WAL policies. Every event in those partial traces was checked;
there were no failed assertions, but neither run completed and neither receives
passing credit. All original random trials, SQL, 104 retained fault blocks,
source hashes and exclusions are preserved. Complete macOS and Windows
Release/Debug source replays pass; Ubuntu's retained source replays and complete
Release execution join also pass in the
[final qualification record](m19-three-platform-qualification.md).

## Source accounting

The review covers 71 FTS3-named files (including the `fts3.test` driver),
24 FTS4-named scripts, `e_fts3.test`, `fts-9fd058691.test`, and all 148 FTS5
scripts. Shared behavior in FTS3
sources needs explicit retained FTS4 owners; the unsupported FTS3 module or
optional enhanced grammar is not a reason to drop shared assertions. FTS
fault/corruption and native-file schedules remain in these milestones.

Discovery 057 executed another 179 sources after the earlier focused probes.
Its fast-lane budgets identify missing adapters and engine defects; passing
prefixes and successful Tcl goldens alone do not imply full qualification.
Admissions through 119 register **18 original sources / 24,365 assertions**.
Four exact schedule ports add **457 retained assertions under both NORMAL and
FULL**: fts3matchinfo (137), fts4langid (308), fts4rename (4) and
fts5tokenizer3 (8). Receipt 127 passes all **25,292** registered FTS originals,
schedule parameters and adapter controls. This does not close unregistered
sources or guarded branches; the 245-source review remains open.

## Corrections retained so far

- Virtual parents precede shadow tables in the schema. Failed construction and
  virtual read/savepoint rollback preserve atomicity and reader lifetimes.
- FTS4 matchinfo validates only requested metadata, reports corrupt metadata,
  and defers suitable common AND terms using candidate content, following
  `ext/fts3`. Initial-token, prefix, OR/NOT/NEAR and external-content cases keep
  their conservative existing paths.
- FTS5 auxiliary functions expose scoped phrase queries and phrase-column
  iteration. Reduced-detail and contentless callbacks use their actual stored
  information; borrowed contexts and auxiliary destructors have lifetime tests.
- Synonym positions, Porter wrappers, malformed UTF-8, counted NUL in callbacks,
  MATCH NUL termination, query token length, empty phrases, rank constraints,
  locale errors and auxiliary column bounds follow the original implementations.
- External-content deletion consumes the supplied document instead of scanning
  the complete index. Updates confined to contentless unindexed columns leave
  postings/statistics intact. Nonbinary vocabulary constraints stay residual.
- Oversized UTF-8/BLOB bindings fail before copying and clear the old binding.
- Secure-delete changes the stored format when deletions flush, including
  savepoint rollback. Deleting the final owned FTS4 document clears obsolete
  segments, with rollback restoring them. FTS5 rebuild can recover a missing
  structure and resets secure-delete format. Crisis-merge thresholds are capped
  at 1,999, as in SQLite, before exhausting its 2,000-segment format limit.
- FTS5 configuration uses its own bareword/quoted grammar and directive-prefix
  rules. Initial-token grammar, rowid MATCH rejection, recursive external
  content and missing-content diagnostics follow the native paths. Reduced-
  detail instance-token lookup verifies origin tokens against stored postings.
- Corrupt full tombstone hashes terminate bounded probing; empty tombstone
  headers remain readable. Integrity checking still detects invalid metadata.
  Remaining corruption/fault schedules are open.

## Harness fidelity

The Tcl worker invokes the owned tokenizer/auxiliary APIs, including colocated
flags, locale, query-phrase callbacks and actual matchinfo construction. Debug
helpers decode real managed structures/varints rather than obtain native SQL
results. Raw SQL and malformed text travel as bytes. The observer and evidence
hashes preserve supplementary Unicode and lone Tcl surrogates. Native Tcl
observation now preserves returned bytearrays, avoiding a later BLOB-to-TEXT
binding side effect. The Tcl 8.5 fixture supplies the valid hex-decoding
operation used by fts5contentless3's Tcl 8.6 helper on both engines.

Physical shadow-write differences have exact, source-bound counter profiles:
fts3matchinfo, fts4langid, fts5version and fts5corrupt8. Each profile pins the
individual SQL call, bindings, connection and both observed counter values.
Original assertions, typed results, errors, Changes(), callbacks and unlisted
counters remain strict. In particular, the FTS4 language fixture's managed
compaction performs different physical work; no native work parity is claimed.

The original `fts5bigtok2.test` executes its **1,080,000,000-byte** allocation
in receipt 049: both original assertions pass on both engines. Receipt 051
adds a direct API boundary owner at the same size: both return `SQLITE_TOOBIG`,
insert SQL NULL after rejection, and managed binding allocates **zero bytes**.
Peak RSS is 1,146,978,304 bytes, within the 6 GiB RSS / 3 GiB GC / 600-second
budget. The large schedule is not replaced by a small companion. After fixing
an unnecessary empty-structure write, qualification 080 admits both original
assertions. Receipt 086 also passes the direct large API boundary and adapters.

## Validation and performance checkpoints

Full core receipts 097 and 109 pass 4,457 tests with 12 platform skips.
Affected core receipt 138 passes 310 tests; receipt 130 passes 28 focused
regressions. Receipt 144 passes the complete original fts5content (69) and
fts5contentless3 (28) schedules on both engines; strict trace qualification is
still required. Receipt 136 also passes first-token, fuzz, configuration,
2,500-insert merge-limit, rebuild, origin-text and savepoint goldens.
These are intermediate confirmations, not the final full-suite result. Failed,
stale, interrupted and budget-limited selections remain preserved without
completion credit. Rejected freeze 141 explicitly disqualifies C166 because
its source snapshot included edits newer than its binaries.

Frozen C162 is the unchanged performance baseline. C163 is an intermediate
candidate. Paired
receipt 023 measures all 111 affected extension/FTS scenarios. Receipt 024
protects 15 ordinary SQL/indexed-write/query controls, with no repeated >8%
managed-time regression. Initial contentless write regressions did not recur
in isolated repeat 033 using the exact same binaries; all receipts are kept.
Paired C164 receipt 105 found repeated allocation increases from rebuilding
FTS5 metadata on content scans. C165 receipt 133 removes the detail-mode and
single-delete allocation increases, but exposes remaining batch-write and
cached-rowid regressions. Its 111-scenario cumulative counts are
**20 / 23 / 44 / 65 / 97**, versus matched baseline **20 / 22 / 44 / 60 / 99**.
Those default-runtime FTS counts are not the original 448 untiered population.
The ordinary 28-scenario watchlist in receipt 106 has no repeated >10% managed-
time or ratio flag. C167 receipt 145 measures the subsequent batch-validation
fix; results are pending. No benchmark acceptance run overlaps builds/tests.
Final evidence must include
paired FTS read/write/cold-LIMIT/total-merge/allocation measurements and the
original 448 cumulative groups below 1 / 1.2 / 1.6 / 2 / 5×.

## Outstanding work

### Checkpoint through receipt 277

The admission ledger now contains 93 original FTS sources and 43,125
assertions. There are also 43 registered schedule ports (2,513 retained
assertions, each parameterized for NORMAL/FULL) and 18 original FTS5 fault
sources. Registration is not completion: some ports still fail or await
strict trace qualification, and all 245 per-source branch reviews remain
open. No passing prefix earns completion credit.

Receipt 255 passes all 50 fault-owner/adapter tests: 18 fault sources in
both WAL modes plus 14 adapter controls. Their 407 named native fault-block
occurrences retain duplicate names, every managed injection position and
the final successful zero-hit execution. Native allocator counts and managed
resource-fault positions are separate contracts. Receipt 275 passes all 573
affected core tests with no skips. These are interim results, not final
whole-suite validation.

Additional retained corrections include FTS4 integer docid validation before
REPLACE, merge-hint corruption checks, automatic segment promotion/index
reuse, initial-token markers inside phrases, and fts4aux term bounds and
language residuals. FTS5 vocabulary readers invalidate when a new index
structure is published, allowing small pending writes but aborting the
original large INSERT-from-vocabulary fixtures. Trigram LIKE/GLOB planning
uses real index candidates and retains the SQL residual. Independent
INSERT SELECT now streams where the existing destination-dependency proof
allows it. Native plan assertions have source-bound ports that check actual
constraints, index use and sorting instead of private index-string spelling.
Valid FTS4 incremental-merge continuation is still open; validating malformed
hints does not implement continuation.

Frozen C173 (engine SHA-256
`b82deda8d1002c79f559035e0990019fea2d49292950f538c3ae9321efcc7e9b`)
is the retained candidate for paired receipts 276 and 277. The 111 affected
extension/FTS scenarios have cumulative counts **20 / 23 / 44 / 63 / 99**
below **1 / 1.2 / 1.6 / 2 / 5×**, versus matched C162 counts
**20 / 23 / 40 / 61 / 100**. Both unrounded paired ratios must qualify.
Receipt 276 flags RTREE operations, FTS4 term aggregation, and cached FTS5
rowid/column lookups; these are unresolved regressions, not accepted results.
The separate 28-scenario common watchlist (277) flags only RTREE changing
updates, at +15.1%/+11.9% managed time. Ordinary point/indexed read/write
controls have no repeated report-level regression flag. These smaller default-
runtime populations do not replace the original untiered 448-scenario report.
All raw reports, failed runs and interrupted runs are retained.

Complete the per-source review/owner ledger, remaining original FTS4 and FTS5
schedules and retained helper adapters, corruption/fault/native-file work,
strict comparison reviews, full NUnit validation and final performance gates.
Do not mark either milestone complete based on the progress above.


### Checkpoint through receipts 360–361

The source population remains **245** (including the `fts3.test` driver among
the 71 FTS3-named files). There are now 102 admitted original sources and 51
registered schedule ports, plus the 18 resource-fault owners. Registration is
still not completion. The strengthened source audit independently checks all
11 shared helpers and requires a reviewed source's qualification to match its
actual paired execution and original assertion population. `fts4incr.test`
is the first fully closed source review; other whole-source reviews remain open.
Audit negative controls pass 12 tests in receipt 350.

FTS4 explicit savepoints now flush pending terms and preserve native
`last_insert_rowid()` behavior. DROP of a pending FTS4 table exposes the native
zero rowid without writing an immediately discarded index. Deferred document
totals no longer replace the application `changes()` count at COMMIT. These
corrections supersede the earlier M19.5 intentional savepoint-rowid difference;
its old test was tightened rather than waived. The complete original
`fts4lastrowid`, `fts4docid`, `fts4noti`, `fts3defer3`, `fts3tok1`, and FTS5
multiclient schedules have been admitted. Counter profiles predating these
corrections must be revised against fresh full executions.

New schedule ports preserve all FTS5 rank/bm25 comparisons with explicit rowid
tie-breakers (`fts5ag`), all original 10,000-row/32-byte-page decoder workloads
(`fts5rowid`), and all optimize/incremental-merge loops (`fts5optimize`). Their
engine-specific physical page counts and debug segment IDs have explicit
property-based replacements, with independent unchanged native originals.
`fts3dropmod` retains both keep-lists, FTS4 creation, and removed-module errors
through the public DropModules API. Only successful FTS3 creation is excluded.
All six NORMAL/FULL strict NUnit cases pass in receipt 356.

FTS4 `maxpending` and `test-no-incr-doclist` test controls now affect actual
pending flushes and selective/deferred versus complete-index reading. Ordinary
connections continue rejecting these SQLITE_TEST-only commands. All 13
original `fts4incr` assertions, every Genesis document, the 100 timing repeats
per query/profile, and the 10,000-row descending control pass and qualify in
receipt 343. Exact physical total-change differences have their own source-
and-call-bound review; other observations remain strict.

The new FTS4 incremental writer follows `sqlite3Fts3Incrmerge`, its appendable
node hierarchy, reserved NULL end marker, input truncation, and stat-table
continuation hints. It stops after leaf work at a term boundary and retains
negative leaf-size metadata while incomplete. Both engines can start a merge
and alternate resuming the same file after reopening until completion. All
four NORMAL/FULL exchange cases and the actual pending-budget control pass
in receipt 355. The existing 601 affected tests pass in receipt 349. The
original small-node/small-pending-budget `fts4merge5` native and FTS4 port each
contain 3,141 assertions; managed NORMAL also passes every assertion in 358.
FULL completion, strict trace comparison, growth/promotion and the remaining
original continuation schedules are still required.

Corrupt-image helpers now install actual fixture bytes in an owned memory VFS
and defer reads to the original SQL; public Deserialize retains its eager
validation contract. Read and mutation B-tree proofs are separate, with
bounded cells/overlap checks retained on reads and full freeblock/order checks
required before mutation. Schema loading uses its ordinary read cursor.
Receipt 332 caught an overlap-protection regression; it was fixed, and all
977 storage/schema/FTS tests pass in 337. Corruption originals still have open
failures: early rejection, diagnostic distinctions, and missing test controls
are not counted as coverage. The new image-fixture test failed on native WAL
image setup in 360; its header conversion is corrected but not yet revalidated.

Frozen C175 receipt 326 measures 88 extension/lookup scenarios: cumulative
counts **20 / 23 / 36 / 51 / 79** below **1 / 1.2 / 1.6 / 2 / 5×**, versus
matched C162 **20 / 21 / 34 / 44 / 77**. Cached rowid reads improve 2–4%; the
earlier RTREE regression does not repeat. FTS4 unindexed prefix remains
3.162/3.299× and regresses 11.8/15.4% in managed time.

Frozen C176 (engine `3c579346cf72b905a9fbdc00ce55d25ce37a76c3a1151b28df7f92d6b0c68de9`)
receipt 347 measures 132 default-runtime scenarios, including all SQL/query
controls: counts **20 / 24 / 39 / 55 / 84**, versus **20 / 22 / 38 / 54 / 87**.
Both unrounded paired ratios must qualify. No ordinary SQL/indexed read/write
control has a repeated report-level regression flag. FTS4 prefix, FTS5 term
and indexed prefix, common/phrase cold reads and warm phrases remain flagged.
This is an intermediate checkpoint, not acceptance of those regressions. It
predates the new incremental writer. The original untiered 448 population and
final merge-completion/allocation controls still require fresh paired runs.
Receipt 346 was rejected by argument validation and contains no measurement.

### Checkpoint through receipts 417–418

The source audit now has **16 reviewed sources and 229 open sources**, with
106 admitted originals, 52 registered schedule ports and 18 fault owners.
The new manual-schedule qualifier requires the complete unchanged native
original, exact retained/excluded occurrence accounting, reconstructed source
hashes and complete independent NORMAL/FULL traces. Receipt 392 qualifies all
45 `fts4growth2` occurrences in both modes; neither large Genesis mutation
round nor any of the forty 100-by-four small-table rounds is reduced. Its two
large layout observations allow earlier promotion while bounding tree depth
and checking integrity; the small-table level-one assertions remain exact.
Fourteen source-accounting negative controls pass in 401. Registration still
does not close a whole-source review.

Full trace comparison found two FTS4 gaps after the original goldens passed:
`order=desc` must also govern full scans, and overloaded scalar functions must
publish nested-write rowids. Both are corrected against `fts3FilterMethod`
and `fts3OptimizeFunc`. Receipt 400 admits all **457 assertions** from
`fts3comp1`, `fts3prefix`, `fts3prefix2` and `fts3sort`. Compression now matches
every counter exactly, retiring its old exception. Scalar optimize publishes
its actual directory insertion rowid; source-bound physical identities remain
different where native and managed segment allocation differs. Receipt 398
corrects the unsuccessful review attempt 395, and 399 explicitly corrects the
inaccurate fixture description in 396. All receipts remain available.

FTS5 secure-delete now follows `fts5FlushSecureDelete` and
`fts5DoSecureDelete`: it finds the visible stored posting, erases its leaf and
overflow bytes, adjusts rowid deltas and compressed term/footer offsets, and
retains required older-segment suppression. It no longer rebuilds the entire
index for each secure write. Pending deletion intent survives repeated updates,
statement undo, explicit savepoints and flushes, and counts against the pending
memory budget. Fresh readers avoid stale sparse doclist bounds. Integrity
checking recognizes the native format-five empty first-leaf split exception.

All **9,913 original secure-delete assertions** pass in 409, including the full
3,000-random-rowid deletion permutations and all small-page/detail-mode loops.
Their physical counter contracts still need fresh strict qualification. The
562 affected core tests pass in 404. New combined controls expose overflow,
prefix, replacement, rollback and file-exchange behavior; all **11** pass in
417, including native/managed continuation under NORMAL and FULL. Receipt 408
started before build 407 completed and is not acceptance evidence; 412 reruns
the completed build. Receipt 414's remaining failure was in the native-defect
control, corrected by restoring the exact content-reading query before 417.

The separate defect control records a pinned SQLite bug: after ordinary
detail=none updates, secure deletion can write `0x01` while retaining a delete
marker, although that format requires `0x00`. Native content reads then report
corruption. PumaDB writes the valid marker and checks all expected surviving
rowids and integrity. This does not exclude or rebase an original assertion.

Frozen C177 receipt 380 covers 155 default-runtime scenarios: cumulative counts
**20 / 24 / 44 / 66 / 106** below **1 / 1.2 / 1.6 / 2 / 5×**, versus
**20 / 24 / 43 / 61 / 107** for matched C162. Partial-index execution, RTREE
batch insertion, one-step merge and optimize remain report-level alerts.
Frozen C178 (engine
`3cae954f9b350f19b40fa634da2e18c106c846d377dfa330a82895210bb11635`)
receipt 418 is measuring the same population after the secure-delete changes.
No acceptance benchmark overlaps builds or tests. A separate eight-scenario
secure-delete benchmark is being added without changing the established 448
scenario identities. Final full-core/parity validation, remaining source
reviews, retained corruption/fault work and the fresh 448 report remain open.

### Checkpoint through receipts 466–467

The source audit now has **46 reviewed sources and 199 open sources**, with
109 admitted originals, 54 registered schedule ports and 18 fault owners.
Receipt 465 validates the whole-source reviews against their exact qualified
owners. Twenty additional short sources were read completely, including the
65,535-codepoint tokenizer loop, 50,000-round index churn, all expression-depth
boundaries, 900-column documents, tokenizer categories, auxiliary callbacks and
nested savepoints. Registration still does not imply whole-source completion.

All **11,031 assertion occurrences across the eight secure-delete sources**
now have qualified owners. Receipts 464, 457 and 458 retain complete native
originals and both NORMAL/FULL executions where a port is needed. The two
explicit adaptations are a nonasserted raw-structure debug dump in `fts5secure`
(its cookie depends on physical writes) and `fts5secure6`'s private assertion
that secure deletion executes more than five times as many VM instructions.
The latter remains in the unchanged native original; the port requires real
progress callbacks in both modes and verifies every erased segment leaf has
the native four-byte empty encoding. The cache intentionally reduces shadow
VM work. No document population, logical result or SQL error is removed.

Secure erasure now uses a private eight-leaf/64-KiB write-through cache, reuses
structure/split metadata, invalidates split lookups after directory changes,
and copies leaf payloads directly into their final owned allocations. Sparse
doclist seeks skip leaves emptied by secure deletion, following
`fts5SegIterGotoPage`. Native padding behavior is reproduced with a bounded
nine-byte stack buffer only for a malformed final rowid during erasure;
ordinary decoding remains bounded. The original `fts5corrupt9` and
`fts5corruptB` now pass and qualify every assertion, including their exact
blob/table/structure diagnostics. A native-created-file companion gives both
engines identical damaged bytes and compares complete surviving content.

The new controls caught a detail=none regression in receipt 443: recomputing a
row's end could consume the next term's zero prefix as a deletion marker. The
fix reuses the validated iterator position for ordinary rows and bounds the
damaged-input fallback at the term boundary. All 13 secure regression cases
pass in 448, and **787 affected core tests**, **16 FTS adapters** and **14 audit
negative controls** pass in 453, 461 and 462. Diagnostic receipt 449 deliberately
emits exception stacks and is not qualification evidence; clean receipt 452
and qualification 464 replace it. Failed receipts remain retained.

The completed C178 default-runtime receipt 418 covers 155 scenarios, with
cumulative counts **21 / 25 / 44 / 70 / 108** below **1 / 1.2 / 1.6 / 2 / 5×**,
versus **20 / 23 / 39 / 61 / 107** for its matched baseline. RTREE writes and
cold/warm phrases retain regression alerts requiring investigation.

Supplemental receipt 420 compares the previous whole-index secure writer
(C177) with C178. Per-row committed writes improve 95–99%, but batch updates
regress. Receipt 425 measures bounded leaf reuse (C179): batch-update managed
time changes by **−2.6/−23.6%** against C177. Its allocation falls from C178's
**587,643 B/op** to about **223,720 B/op**. C177 used **115,942 B/op**, so
allocation still exceeds the old batch-rewrite path. WAL batch deletion improves **55–57%**
to **2.56–2.71× SQLite**; WAL committed updates improve **95–97%** to
**1.33–1.55×**. Memory batch deletion remains **7.70–9.41×** and is still a
target. These eight additional cases do not alter the established 448 suite.

Frozen C180 (engine
`1b7b2f650868de44d53d48dd99a338bd9767efa5c42845df94efeaf188590032`)
contains the subsequently validated corruption fixes. Receipt 467 is running
the complete unchanged **448-scenario, untiered** paired macOS population.
Builds, tests and heavy audits are paused during measurement. Final performance
acceptance and the remaining M19.7/M19.8 coverage work remain open.

### Checkpoint through receipts 534–542

Receipt 534 records **95 reviewed sources, 147 open sources and three excluded
compile profiles**, out of the unchanged 245-source population. There are 113
admitted original sources, 60 registered schedule ports and 18 registered fault
owners. These overlapping owner counts are not completion counts. The guard
inventory now also records word-size, byte-order and maximum-length conditions.
`fts5corruptbig` specifically requires `SQLITE_MAX_LENGTH=0x7FFFFFFF`; its entire
2,147,483,640-byte structure fixture is outside the default one-billion-byte
profile. This does not exclude the applicable large `fts5bigpl` workload or the
already retained `fts5bigtok2` boundary work.

The complete `fts5ag` ranking schedule now qualifies all 54 assertions in both
WAL modes (495). Native arm64 code inspection identified fused multiply/add in
BM25 accumulation and its denominator. Matching that operation order fixes the
previous rank-order differences, including negative weights. A blanket change
to preserve `changes()` around every FTS4 sync was rejected: native sync exposes
real flush writes in some cases. The retained fix preserves only deferred stat
writes and puts schema/batch savepoint flushing before the new statement's
physical undo image, following `OP_Transaction` and `sqlite3VtabSavepoint`.
Failed schema preparation does not flush. The 84 retained FTS4 conflict
assertions now qualify with exact application change counts, errors and rowids
(515). DDL success/failure, rollback and actual close/reopen have direct controls.

The later three-platform qualification found that the Windows native build
evaluates BM25 accumulation separately, while the managed engine retains the
explicit fused evaluation. The `fts5ag` host contract therefore checks complete
result ordering against both evaluations of SQLite's formula for its fixed
50-document corpus, including phrase positions and rowid tie-breakers. Every
callback value remains exact, and the original within-engine rank-versus-BM25
assertions execute unchanged. This portability correction affects the test
validator only; the arm64 finding above is specific to that native build.

All **872 affected core tests** passed in 508, with one Windows-only skip on
macOS. Receipt 533 subsequently ran all 60 registered schedule ports in both
WAL modes: every original golden passes. Strict trace qualification is still
separate and still has open sources. The two one-pass sources and `fts5delete`
qualify in 528. Their full native originals remain independent; only private
statement-journal flags are excluded. The deletion port enables native extended
return codes to match the C# API. Exact physical flush counters and the native
structure-rowid side effect during decreasing-rowid deletion have explicit
contracts; application insertion rowids, changes, errors and content are strict.

Strict comparison caught a premature row in `fts5corrupt`: the managed reader
loaded a doclist-index root only when seeking, while native loads its root chain
before publishing the first row. The corrected reader preserves lazy branch
descent but initializes that root chain at the native boundary. All 19 original
assertions now qualify (526); the 31-level valid and 32-level corrupt fixtures
also have direct first-step controls. FTS rowid allocation after Int64.MaxValue
now uses the selected VFS, SQLite's positive 62-bit range and its 100-attempt
collision limit. Both modules have collision/exhaustion/recovery controls.
Receipt 522 passes all 146 original-regression unit tests at that checkpoint.

The `fts5aa` port retains all 1,426 assertions across three detail modes and two
tokenizer profiles. Only an unasserted physical segment dump is replaced by an
ordered document dump; the unchanged native dump remains captured. Independent
random rowids are compared by their source-bound range, uniqueness implied by
the unchanged 259-row fixture, preserved extrema and subsequent read stability.
Audit negative controls reject changed SQL, missing variants, collisions,
invalid ranges, lost rows and changed errors/counters (17 controls pass in 532).

The next basic-grammar ports retain nine offset assertions and six snippet
assertions. Optional enhanced-grammar expressions are individually identified;
native default-parser runs demonstrate their different semantics. The snippet
port exposed loss of invalid UTF-8 bytes and incorrect treatment of unquoted
tokenizer splits as a phrase. The candidate preserves original malformed bytes
and separates those terms at the existing parser boundary. Receipts 541–542
are validating this work; it is not yet accepted or a milestone completion.

The completed C180 **448-scenario untiered** receipt 467 has cumulative counts
**76 / 169 / 264 / 337 / 440** below **1 / 1.2 / 1.6 / 2 / 5×**, versus matched
C162 **76 / 165 / 259 / 329 / 440**. Both independent unrounded ratios must pass.
Representative six/seven-byte codecs and checkpoint-inclusive page-one NORMAL
commits retain report-level alerts. These measurements precede subsequent fixes.

C181's separate default-runtime receipt 518 covers **160 scenarios**, with
counts **20 / 23 / 52 / 72 / 114**, versus **19 / 21 / 48 / 66 / 115**. It flags
RTREE memory updates (**+18.5/+64.3%** managed time), changing RTREE updates
(**+59.2/+58.5%**), FTS4 batch deletion (**+18.1/+16.8%**), rotating FTS terms
(**+103.6/+29.5%**) and two descending FTS controls. These are unresolved
regressions, despite favorable untiered results; default-runtime tier transitions
need investigation. No benchmark overlaps builds, tests or heavy audits.

Supplemental secure-delete receipt 468 remains outside the 448 denominator.
WAL batch deletion is **2.37–2.58×** native, improving **54–59%** against the old
whole-index writer; WAL committed updates are **1.36–1.39×**, improving **96–97%**.
Memory batch deletion remains **8.47–8.61×** and regresses **18–24%** against that
older writer; allocation rises from about **109 KiB to 216 KiB** per operation.
This exception remains visible, along with incomplete source/fault reviews,
remaining original-size workloads and final full-suite/performance validation.


## Checkpoint 544–598: raw bytes, deferred queries and complete fault evidence

M19.7/M19.8 remain open. Source audit 579 reconciles all 245 sources as
**132 reviewed, 108 open and five profile exclusions**. Registration alone
never closes a source; original assertions, guards, helpers and complete
qualification are separate obligations.

FTS4 basic lexing now follows `getNextNode`/`getNextToken` one token at a time,
including punctuation that precedes an apparent operator, quoted empty phrases,
invalid UTF-8 and the native NUL-terminated query boundary. Document indexing
stops at its first NUL, while auxiliary tokenization receives counted text;
snippet publication and markers follow the native NUL boundary. FTS5 retains
counted document text. Receipts 557/558/561/569 retain the affected tests and
complete offset/snippet qualification. FTS5 doclist-root validation preserves
the distinction between a malformed root header and an unused damaged pair.

The full `fts5aa` review retains **1,426 assertions** in each WAL mode, three
detail modes and two tokenizer profiles (qualification 556). Eighteen original
FTS5 fault files qualify in 578: **407 block occurrences**, **138,338 native
checks** and **47,476 managed checks** across NORMAL/FULL. Native allocator
schedules execute without the observer, whose allocations would affect fault
positions. Managed VFS/tokenizer/progress boundaries are independent; they
are not reported as equivalent C allocation counts. Every block occurrence,
every consecutive reached position and the terminal no-fault iteration are
verified. Negative controls reject omissions, drift and missing terminal success.

The new `fts3auto` port preserves **693 of 921 original assertions**; 228
explicit enhanced-grammar assertions have individual exclusions. All original
documents and basic NEAR/phrase/prefix/OR/column schedules remain. The native
original separately executes its enhanced parser and one-byte incremental-blob
configuration. Managed FTS4 owns validated segment blocks and has no equivalent
native chunk-size switch. The first full managed run (577) failed **124**
assertions in each mode. Comparing `fts3EvalSelectDeferred`,
`sqlite3Fts3MsrOvfl` and `sqlite3Fts3EvalPhraseStats` identified missing NEAR/prefix
clusters, incomplete partial-phrase estimates and a full-index cache shortcut
that changed matchinfo statistics. The revised planner retains native query
order, overflow cost and loaded-token estimates, evaluates OR clusters
independently, and uses document text for deferred terms. Overflow costs live
with existing bounded posting entries and share their invalidation/budget.
Receipt 587 passes **693/693** against both engines in both modes; strict
qualification and cold/warm supplemental controls remain separate gates.

Five additional FTS4/shared-FTS3 fault sources now have complete native and
managed runs (583/585/590): all original data, duplicate block identities,
tokenizer errors and the 1,000-document incremental-merge workload remain.
The native allocator search starting at 803 is preserved independently; the
managed counterpart starts at one and checks every resource position.

The latest full **448-scenario untiered** sweep, C162 to C183 (572), reports
cumulative counts **72 / 170 / 267 / 335 / 441** below **1 / 1.2 / 1.6 / 2 / 5×**,
versus matched baseline **74 / 166 / 261 / 330 / 441**. Both unrounded paired
ratios must pass. The FULL single-insert control is **1.336/1.182×**, with
managed changes **+18.0/+1.6%**; FTS column-detail merge step is **1.792/1.514×**,
with managed changes **+13.7/+21.3%** and allocation **267,624→283,584 B**.
Both remain performance review targets. Affinity and backup flags are primarily
native-denominator movement; their original samples remain retained. This
sweep precedes the new deferred-planner candidate and cannot validate it.

Default-runtime receipts 565 (C162→C182,160 scenarios) and 571
(C182→C183,126 scenarios) preserve substantial tier/history dispersion.
RTREE flags from 518 did not repeat in 565 but changing-update timing varied
again in 571 despite identical RTREE sources. Some warm FTS timings differed
strongly between pair orderings. These histories are not pooled or erased;
identical-binary attribution and candidate/default controls remain required.

## Checkpoint 602–691: complete originals, sparse token-data reads and large positions

The working ledger now records **189 reviewed sources, 50 open sources, five
profile exclusions and one suite driver** out of 245. M19.7/M19.8 remain open.
Receipt 630 reran all 65 registered manual schedules in both WAL modes:
**47,976 native/managed golden executions passed**. This is distinct from strict
trace qualification; remaining counter contracts and unported sources still
require individual review. The `fts3.test` driver retains its explicit child
population, so its classification does not close any child.

Further complete qualifications include the 354-assertion prefix source,
FTS4 matchinfo and integrity, shared transaction/NEAR/rank sources, all six
`fts4min` assertions, the four `fts-9fd058691` assertions and all **453**
`fts5dlidx` assertions. The latter exposed a virtual-table lifetime defect:
DROP followed by CREATE under the same name in a transaction retained the old
binding. Dropped instances now leave the name map immediately while retaining
their transaction finalization ownership; rename releases the old name too.
New controls cover commit, rollback and rollback-to-savepoint on FTS4 and FTS5.

MIN/MAX of a virtual rowid now requests the appropriate rowid order and stops
early only when the module consumes that order. Residual predicates, bare
columns and empty results are retained; a module declining the order and
multiple/filter/group aggregates retain complete evaluation. FTS5 continuation
reads follow the declared position length and identify the actual malformed
blob, including overflow beyond the last rowid page. Secure-delete failures
also retain their table-specific corruption diagnostics.

`fts5corrupt7`'s original reverse/forward DELETE loops explicitly discard their
catch results and assert only completion. The port retains all 14 original
bodies and 28 calls, with exact source/body hashes. Only five identified,
unasserted outcomes have bounded native/managed contracts; negative controls
reject altered input, missing calls, asserted diagnostics or different errors.
Receipt 634 strictly qualifies all 51 assertions. `fts5corruptA` remains open:
its malformed sparse index exposes architecture-dependent partial row sets.
Failed and cold-probe receipts remain available; its goldens have not been
silently replaced.

The full `fts5origintext4` fixture initially failed its rare-phrase cache bound.
Token-data expressions were materializing all common postings. Comparing
`fts5SetupTokendataIter`, `fts5IsTokendataPrefix` and `fts5SegIterNextInit` led
to bounded variant streams, exact/NUL-delimited token matching, next-term
directory jumps and existing sparse rowid alignment. Ordinary non-token-data
paths retain their selection rules. The original requested 4096-byte page size
is set before WAL, when it can take effect. All **368 assertions** in the four
origin-text originals now strictly qualify in 677, including actual cache-use
inequalities over the unchanged 90,002-document fixture. Supplemental controls
cover both directions, cold/warm repeats and exclusion of longer ordinary words.

The complete `fts5bigpl` source now qualifies in 688: ten single-term and four
alternating 1.2-million-position documents, followed by the original
**150-million-position, 300 MB document** and every integrity check. Test
transport records the same input length/hash on both engines and validates the
managed file binding, avoiding a multi-gigabyte hex/JSON representation. Engine
changes reuse one-byte term keys, reduce growth of very large position arrays,
pre-count large decoded lists, and remove redundant integrity sorting of
already ordered positions. The exact integrity comparison is retained.

The original six-GiB process-group budget was still insufficient: Tcl alone
retained about 2.4 GiB. Receipt 683 explicitly uses a **12 GiB RSS / 8 GiB
managed-heap budget** on the 128 GiB host. Both engines pass 4/4 assertions;
end-to-end time is **14.026 s managed / 9.574 s native = 1.465×**, and peak
process-group RSS is **8.080 / 2.464 GiB**. These are single diagnostic runs
including harness/generator work, not additions to the 448 timing population.
Exact decoded integrity expectations remain a large-memory tradeoff relative
to native XOR checksums. Earlier budget failures, profiles and the unchanged
original input are retained in 650/662/665/669/678/680.

Validation 685 passes **520 affected FTS/virtual/B-tree tests**; 686 passes all
**22 harness negative controls**. Validation 675 separately passed 208 focused
tests, including both new bounded-read controls. Build 681 has no warnings or
errors. The C183→C184 paired 155-scenario control in 602 reports cumulative
**18 / 31 / 54 / 85 / 151** below **1 / 1.2 / 1.6 / 2 / 5×**, versus baseline
**18 / 30 / 56 / 82 / 151**, with no regression flags. Frozen C185 includes the
subsequent fixes; receipt 690 is its separate C184→C185 paired check. The old
448 sweep and default-runtime alerts above remain unresolved until fresh final
validation; neither is replaced by passing subsets.

## Checkpoint 692–733: sparse-index corruption, Unicode and remaining source reviews

The full `fts5corrupt2` run in 713 passes **5,736 native / 5,763 managed
assertions**. The generated populations differ because their physical leaf and
doclist-index layouts differ, so this passing run has **not** closed the source.
Earlier failures remain in 692/704/708. Native `fts5IndexIntegrityCheckSegment`
comparison exposed missing validation of sparse rowid-index nodes. Integrity
checking now walks their bounded height hierarchy, validates rowid order and
leaf references, checks intervening rowless pages, and verifies leaf rowids,
including secure-delete allowances. Ordinary queries retain their streaming
path. Malformed extents and seek offsets now retain SQLite's blob/table-specific
diagnostics. Build 710 and all **530 affected tests** pass in 712.

The exact content/index integrity comparison now works one document at a time
and releases compared postings. This avoids retaining a second complete expected
index while preserving exact positions and metadata/error precedence. The
unchanged **300 MB / 150-million-position** posting fixture passes again in 713:
**14.409 s managed / 9.973 s native = 1.445×**, including harness/generator work.
Peak process-group RSS is **8.634 / 2.462 GiB**, within its explicit 12 GiB RSS /
8 GiB managed-heap budget; these are diagnostic runs, outside the 448 population.

Strict receipts 711/721/733 close the full vocabulary, matchinfo, external
content, language-id, shared segment/rename and Genesis sources. Obsolete
last-insert-rowid exceptions for language-id and Genesis are removed. Receipt
722 separately runs every Genesis assertion while confirming that the requested
**65,536-byte page size is actually active** on both engines. Both pass 52/52.

Receipt 724 passes all **103 upstream FTS4 Unicode assertions**, including the
unchanged 65,536-document doubled fixture and two rare documents. Comparing
`unicodeAddExceptions` found that FTS4 retains inversions of the original Unicode
classification instead of letting later options undo them. Supplemental native
controls also exposed FTS5's distinct rule: ASCII options overwrite its table,
while non-ASCII exceptions use the inversion rule. The new test-only callback
uses the public managed tokenizer's actual token bytes and source offsets; Tcl
formats the resulting list. No native tokenizer produces managed results.

Performance receipts remain separate and visible. C184→C186 (700, 155 scenarios)
reports cumulative **18 / 31 / 57 / 86 / 152**, versus baseline
**18 / 33 / 53 / 87 / 152**, below **1 / 1.2 / 1.6 / 2 / 5×**. The earlier
merge-completion alerts did not recur, but contentless update commits flagged
**+44.8/+36.6%** managed time. Their physical work is identical and allocation
differs by only 128 bytes; samples show a different number of timed collections.
That observation is an attribution lead, not acceptance of the alert.

C184→C187 (715, 155 scenarios) reports **18 / 30 / 51 / 86 / 152**, versus
**18 / 30 / 55 / 85 / 152**. The update-commit alert did not recur. NORMAL batched
inserts flag **+16.6/+10.2%** managed time; `step-none` merge ratios worsen while
managed time improves **15.3/6.4%**, indicating native-denominator movement.
Identical-binary controls and fresh final/default measurements remain necessary.
These subsets do not replace the older full 448-scenario receipt.

## Continued original fault and tokenizer coverage (734–817)

The working ledger now records **215 reviewed / 24 open / 5 excluded-profile /
1 driver** sources. M19.7 and M19.8 remain open until every applicable source and
branch is reconciled. Registration and passing prefixes still do not close a
source.

Strict receipts 757 and 760 close `fts3defer2` (37 retained assertions, 40 native
original) and `fts3query` (1,255 retained, 1,257 original). The latter exposed
auxiliary-function arity diagnostics. The wrong-arity errors now name the actual
function, matching `fts3.c`; four native comparison regressions cover the fix.

The unchanged native legacy fault runs (758) pass in full. Managed equivalents
retain each original setup, restart, checksum, cleanup, duplicate identity and
non-fault assertion while exhausting independent VFS/tokenizer resource
positions. A legacy write may terminate on the original observed changed
checksum; the receipt requires both distinct checksums and a passed fault
position, without inventing a no-fault terminal. Negative controls reject
missing positions, blocks, ordinary assertions, duplicate occurrences, invalid
profiles and fake write terminals.

Receipt 794 qualifies all retained `fts3malloc`, `fts3cov` and `fts3expr`
schedules. Their managed NORMAL/FULL assertion counts are **12,963/12,994**,
**1,051/1,078**, and **116/116**. The complete original native counts are
9,778, 6,608 and 636. Optional enhanced grammar is excluded by exact identity;
all basic grammar and the full 200,000-term boundary remain. Native probe 795
records the precise basic/enhanced tree difference for the three punctuation
and OR examples. Expression test helpers now preserve allocation errors instead
of relabeling them as syntax errors.

The tests exposed and corrected a stale virtual-table binding after a failed
constructor and a private transaction left open by failed auxiliary optimize.
They also required bounded FTS4 interior nodes, exact prefix-compressed leaf
sizes and separator keys, and SQLite's old-sixteen-siblings crisis-merge timing.
The streaming writer follows `fts3NodeAddTerm`, `fts3TreeFinishNode` and
`fts3NodeWrite`; its interior blocks and root have native interoperability
checks, including missing/NULL child corruption. The surviving pending segment
receives index zero after the sibling merge. Existing native-file and affected
engine checks pass; broader growth/merge originals are still open, so this does
not claim every automatic-merge heuristic already matches SQLite.

Receipt 812 qualifies `fts3defer` (**1,918 per WAL mode**) and `fts3rnd`
(**90,304 per mode**). All five random node-size/order profiles, 100 trials each,
original data and random draws remain; optional AND/NOT assertions are skipped
only after their input draws. The independent original native counts are 1,701
and 168,651. All retained resource positions and ordinary assertion populations
are checked separately.

Tokenizer receipts 813/814 retain 10 and 7 applicable assertions from
`fts3atoken` and `fts3atoken2`, independently of all 24/12 native originals.
Actual C# factory registration replaces pointer registration; the original
CREATE/query and token-byte checks execute afterward. Nineteen individual
pointer ABI/permission/internal-C assertions are explicitly excluded. ICU
remains disabled. Empty `tokenize=` now reports SQLite's diagnostic.

FTS5 receipt 802 independently exhausts both original interval-one progress
interrupt blocks, including restore/reopen and explicit-interrupt rollback:
322 native tests and 66 managed assertions per WAL mode. The callback counts
are actual engine observations, not equated VM instruction totals.

The complete snippet fault run 788 exposed four failures at arguments beyond
32 bits. `fts3SnippetFunc` reads 64-bit values and bounds them before narrowing;
PumaDB now does the same. Six native comparison regressions include signed
64-bit extrema. The source remains open pending its complete rerun. `e_fts3`
also remains open: its first attempt stopped at a missing fixture aggregate,
which is recorded as a failure rather than a passing prefix.

Native trace 809 confirms the Unicode COMMIT counter explanation: SQLite's
final promotion updates two directory rows from temporary level -1. The earlier
complete Unicode fixture includes all 65,536 repeated rows and both rare rows.

C187→C188 receipt 752 measures the 155-scenario subset at cumulative
**18 / 30 / 56 / 84 / 152**, versus **18 / 31 / 54 / 87 / 152** below
**1 / 1.2 / 1.6 / 2 / 5×**. FULL update commits flag **+27.2/+29.7%** managed
time, and cold prefix ratios flag **+12.4/+13.5%**. These alerts remain under
investigation; this receipt predates the subsequent tree/merge/recovery fixes.

C188→C189 receipt 819 measures the same 155 identities after the tree, merge,
recovery, arity and wide-snippet fixes. Counts are **18 / 29 / 54 / 85 / 152**,
versus **19 / 30 / 55 / 86 / 151**, with **no repeated >10% managed-time or ratio
regression flags**. FTS4 snippets measure **2.353/2.358×** versus
**2.304/2.366×**; phrase reads **1.480/1.458×** versus **1.495/1.507×**. FTS4
NORMAL update commits rise **8.2/12.5%** in managed time (ratios
**1.863/1.940×**), below the two-pair alert rule but retained for follow-up.
The 554 affected engine tests pass. These are subset measurements, not a new
448-scenario result or closure of earlier default-runtime/GC follow-ups.

## Continued fault and corruption coverage (820–868)

The snippet resource schedule now qualifies in full (821): 10,437 managed
assertions per WAL mode, 118 retained fault blocks and all applicable ordinary
assertions. The independent native original contains 15,596 assertions and
120 fault blocks; the two enhanced-parser blocks remain explicitly excluded.

Receipts 830/838/842 close `fts5misc` (121 retained / 122 original),
`fts5rowid` (29) and `fts3misc` (50). The 512-byte deferred fixture now initializes
its actual pager before entering WAL and asserts that size after all 8,000
inserts. The rowid decoder visits every backing row and additionally verifies
that the destructive UPDATE changes exactly that entire population.

Corruption receipts 846/850/852 close `fts3corrupt2` (3,925), `fts3corrupt`
(31) and `fts3corrupt3` (6). Every byte mutation of the 163-node fixture remains.
The original catches and discards its SELECT outcomes: the source/body-bound
contract permits only success or CORRUPT_VTAB, verifies every invocation, and
retains all raw partial rows. Negative controls reject changed inputs, missing
queries and unrelated failures. Receipt 859 applies the same explicit-discard
principle to all 5,000 original `fts5corrupt4` iterations and 10,000 snippet
queries; its counters require no physical-write allowance.

The originals exposed fixes for FTS4 default-column overrides, ten-byte
little-endian varint truncation, empty incremental-merge roots, multiple MATCH
constraint selection, explicit USING of declared hidden columns, and residual
auxiliary diagnostics. Comparisons follow `getNextNode`, `sqlite3Fts3GetVarintU`,
`fts3IncrmergeLoad` and `fts3BestIndexMethod`. Persistent rename failures also
exposed a stale virtual-table alias: failed rename now removes the speculative
alias and defers schema reconciliation until faults have stopped.

The full `e_fts3` rerun (857) passes **65,639 NORMAL / 66,210 FULL** managed
assertions. Its complete large-document trace is retained, and qualification
streams it without holding repeated multi-gigabyte SQL in memory. The earlier
disk-budget termination and failed recovery runs remain failed evidence.
Affected engine validation 866 passes **614 tests**; adapter validation 860
passes **24**, and Python negative controls 854 pass **29**. These fixes still
require new paired performance measurements; 819 remains the latest measured
155-scenario subset. No new 448-scenario result is claimed here.

## Corruption contracts and merge corrections (869–907)

`e_fts3` now qualifies with all **378** retained fault-block occurrences per
mode (873). A repeated identity referred to both a required INSERT and an
optional enhanced-grammar SELECT; the accounting correction preserves the
INSERT occurrences. The full trace still contains 65,639 NORMAL / 66,210 FULL
assertions. Qualification rejects a missing occurrence rather than accepting
its passing neighbor.

`fts5corrupt2` qualifies all **5,736** original assertions in both modes (890).
Every original document and byte mutation remains. Complete native shadow
images give both readers the same page population, independently of writer
packing. Section 2 requires all 100 ordered rowids when a damaged query succeeds;
sections 3–5 explicitly discard partial query outcomes. Their complete call
populations, the three positive detection counters, and the original integrity
assertions remain checked. Ten exact diagnostic observations differ only in the
invalid blob pointer encountered first. Four exact physical/inherited Changes
observations are documented separately from TotalChanges. Negative controls
reject missing queries, altered bodies/bindings, unrelated errors and incomplete
successful rowsets. The source-disabled `if 0` branch remains disabled.

The invalid first-row offset on native leaf 1100 now reports that leaf and
segment, following `fts5IndexIntegrityCheckSegment`. Schema-loader errors also
retain the malformed-schema prefix and invalid-rootpage/orphan-index reason.
The two earlier failures of the new direct regression were fixture mistakes;
879 passes with the exact original native page. Their failed receipts remain.

`fts3fuzz001` qualifies all eight originals in both modes (902), including its
unchanged 24,576-byte image and full small-node merge workload. A test-only
connection module routes existing FTS3 image declarations through the shared
FTS4 reader with docsize disabled. Ordinary connections do not register FTS3.
The live CREATE uses retained FTS4. Its final merge omits one unchanged hint
write; the exact TotalChanges difference is retained.

The growth originals exposed obsolete tombstones in an oldest crisis merge,
and old incremental merges whose unknown-size INTEGER metadata became TEXT.
Both have direct regressions and native interoperability coverage. A separate
corruption source exposed a valid INSERT bug: an earlier duplicate rowid alias
was coerced before its replacement. Binding now keeps only the last rowid
source, matching `insert.c`'s `ipkColumn`; ordinary duplicate columns retain
their existing first-value rule. The expanded affected set passes **834** tests
(905), and the FTS adapter controls pass **25** (904). Python controls pass
**30** (892). Adapter run 894 failed during discovery: full source owners were
copied once per generated case, causing quadratic memory use. Sharing immutable
owners fixes discovery without dropping cases.

C189→C190 receipt 881 covers 155 identities. Cumulative counts below
**1 / 1.2 / 1.6 / 2 / 5×** are **19 / 31 / 51 / 84 / 151**, versus
**18 / 31 / 55 / 86 / 151**. No managed-time increase exceeds 10% in both pairs.
Ratio alerts remain for FTS4 FULL update commits (+10.9/+25.2%), step-tombstones
(+13.3/+52.2%) and resume-native (+43.3/+30.3%); paired managed-time changes
are −1.6/+18.0%, −1.6/−54.3% and −46.2/+12.5%, respectively. These noisy
ratio alerts remain follow-ups, not accepted claims of no regression.
C191 is frozen (906); receipt 907 measures the subsequent merge/rowid fixes.
No new complete 448-scenario claim is made here.

C191→C192 receipt 911 measures the corrected FTS4 automatic-merge cadence:
crisis compaction remains before a seventeenth sibling, while optional automatic
work is charged at transaction sync from actual leaf writes, matching
`fts3PendingTermsFlush`/`fts3SyncMethod`. Its 155-scenario cumulative counts below
**1 / 1.2 / 1.6 / 2 / 5×** are **17 / 30 / 55 / 87 / 152**, versus
**18 / 31 / 53 / 87 / 152**, with no repeated regression alert. The preceding
907 run has one repeated FTS4 FULL update-commit ratio alert, but paired managed
time changes are +6.285%/−0.696%; its native denominator varied considerably.
These subsets do not close the older full-suite/default-runtime follow-ups.

Five more complete original schedules qualify in both WAL modes:

- `fts3corrupt6`: eight retained assertions (928); three individually recorded
  optional enhanced-grammar exclusions retain their original independent
  native run. The full multi-megabyte inputs and 64-bit block IDs remain.
- `fts4opt`: all 26 assertions (932), all 1,533 Genesis documents and four
  prefix indexes. All real incremental work remains; a common 256-iteration
  loop verifies that every batch after the original completion condition is
  an exact one-change no-op. Physical layout checks retain complete counts,
  integrity, prefix groups and size-based promotion eligibility.
- `fts4growth`: all 47 original physical goldens (951), including block IDs,
  leaf sizes, unknown-size metadata, obsolete tombstone removal and interrupted
  merges. Explicit native leaf bounds and three larger test-only pending
  budgets preserve the original batch boundaries without changing ordinary
  connections' memory limit. The larger budget has direct controls.
- `fts4merge4`: all 17 assertions (952), retaining all generated documents and
  automatic-merge settings. Native 1024-byte testfixture pages imply a 989-byte
  node bound. Two automatic-merge layouts allow the documented promotion-level
  difference and additionally verify integrity and all 500 matching documents.
  One exact COMMIT Changes observation owns the physical shadow-write count;
  other Changes observations remain strict.
- `fts4merge`: all 820 assertions (956), including both original module-labelled
  populations through FTS4, all 1,004/1,000/30,040-row generators, every 20/100-step
  merge loop, long tokens, hints and crisis interruptions. The original helpers
  retain their full inputs with explicit 1024/512-byte pager and node bounds.

The FTS4 auxiliary reader now rejects an oversized column marker even when its
position list is empty, matching `fts3aux`. An exact native regression covers
that corruption. Worker-only random-input generation implements the pinned
SQLite test PRNG, including its short-request consumption order; native/managed
byte comparisons cover short, boundary-crossing and large requests. Additional
controls prove that the legacy-image reader neither enables ordinary FTS3
creation nor repairs the supplied bytes, and that the owned rootpage-check
switch does not weaken default schema or subsequent page-reader validation.
Runs 945/946 pass 845 affected engine tests and 32 adapter controls. Failed
fixture/build attempts 934/941 remain available rather than being overwritten.

`fts5ah` now qualifies all **128** originals in both WAL modes (968). Each of its
85 measurements reopens the real connection so a completed managed posting
cache cannot make the broad baseline zero. The full 10,002-document input in
each detail mode, all rare/range result sets and every original absolute and
relative work threshold remain. Only the read-count decoration is removed from
case names, with exact `originalId` mappings. All 170 typed counter observations
remain in raw receipts; a source-bound projection requires every exact call,
a zero cold counter, one positive completed measurement and successful SQL.
Missing calls, altered inputs, invalid typed results and invalid counters are
rejected by negative controls. Original threshold assertions still compare.

This source exposed an unnecessary exact-term lookup scan. Unlike
`fts5LeafSeek`, the managed iterator continued through another term's overflow
postings when the selected directory leaf lacked the requested term. Exact
lookup now stops on that leaf; prefix scans retain their traversal. Rare
`y AND x` reads in full detail fall from **178 to 40** ascending and **189 to
51** descending. The none-detail descending query falls from **47 to 41**,
passing the unchanged `<46` bound (native reads 43). The broad none-detail
baseline remains 92. AND/NOT iteration also avoids eagerly advancing the right
child before seeking to the left child's next candidate, matching
`fts5ExprNodeNext_AND`. The latter change alone did not pass the threshold;
failed complete receipt 961 records that distinction.

All **849** affected engine tests pass (963), including four native-backed
missing-term work-budget controls, and **33** adapter / **33** Python controls
pass (969/965). C193 is frozen (970); paired performance receipt 971 measures
these lookup changes. The ledger is now **232 reviewed / 7 open / 5 excluded
profiles / 1 driver**. Neither milestone is marked complete while the seven
remaining source schedules are unresolved.

## Further corruption and interconnection validation (971–1015)

`fts5vocab2` qualifies all 38 originals in both WAL modes (983). Both aborted
self-inserts now prove exact committed row populations and index integrity.
The complete 3,000-byte random input remains, using the source-owned native
PRNG fixture. Counter review 978 records abort-time physical flush differences.

`fts4merge3` qualifies all 34 activated assertions in both modes (1004). The
original historical-executable guard remains separately recorded as zero
coverage; no historical-version claim is made. A real independent current
native connection executes every `sql2` read and write against the managed
writer's file. All 20,000 generated documents, ten small merges, both 1,500-row
native insert batches, the large merge, optimize and exact segment-level
goldens remain. Managed B-tree packing uses 1,317 pages versus 1,284 native;
the retained bound allows at most 3% over the original upper bound. The
independent native original still checks 1,284–1,286 exactly. The ledger is
now **234 reviewed / 5 open / 5 excluded profiles / 1 driver**.

New native-backed engine corrections include trailing bytes in FTS5 averages,
reserved high bits in the database text-encoding field, comparison expressions
in BETWEEN's lower bound, schema-independent transaction controls, case-insensitive
schema object types, and writable-schema loading by the declared SQL table
name. Transaction controls still enforce failed-pager recovery: only full
ROLLBACK bypasses that state. Storage exceptions retain detailed messages while
SQL corruption diagnostics use SQLite's standard wording. Failed recovery run
988 remains; the corrected expanded affected set passes **1,163 tests** (1007).

FTS4 crisis allocation now checks the highest occupied slot, matching
`fts3AllocateSegdirIdx`, rather than assuming the directory is dense. Sparse
slots previously let malformed old segments evade the mandatory merge. The
newest pending sibling stays separate; a sparse older segment can promote
again after the merge. Healthy and damaged sparse-directory regressions both
pass. The first healthy promotion failure (999) is retained. Native diagnostic
transport now preserves malformed identifier bytes through lossless escapes;
strict JSON metadata still rejects malformed UTF-8. Run 1000 passes **35**
adapter controls, including that transport regression.

C192→C193 subset 971 reports **18 / 30 / 54 / 88 / 151** below
**1 / 1.2 / 1.6 / 2 / 5×** (baseline **17 / 31 / 53 / 88 / 152**).
Repeated alerts were rare cold lookup and NORMAL crisis inserts. Isolated
controls 975 retain the broad-run crisis alert: its extra Gen1 collection
raised pause time to about 4.5 ms versus 2.0 ms. Matched isolated histories
show no repeated >10% crisis regression; the separate pre-timing-GC diagnostic
is about **2.96–3.03×** on both candidates. This diagnostic does not replace
the ordinary benchmark or erase the earlier alert. Cold absent/rare setup
remains an optimization follow-up.

C193→C194 subset 1012 reports **18 / 31 / 53 / 80 / 150**, versus
**18 / 29 / 54 / 83 / 151**. Column-detail lookup managed time rises
**11.55% / 13.02%**; paired ratio changes are **5.35% / 0.46%**, requiring
an isolated repeat. FTS4 FULL update-commit ratios rise **128.60% / 11.00%**,
but managed times improve **12.52% / 2.89%**; this is a native-denominator
alert. No new full 448-scenario result or milestone completion is claimed.
The remaining five original corruption sources are still open until their
complete paired traces and source-specific contracts qualify.

## Final source reconciliation (1016–1094)

The complete source audit now passes with **245 sources: 239 reviewed,
5 excluded profiles and 1 driver** (`audit-1094.json`). Owners comprise 118
original-source registrations, 90 complete schedule ports and 31 fault
schedules. No source remains open. Historical failed or partial receipts above
remain historical evidence; they are superseded by the source ledger's exact
qualification receipts, not counted as passing coverage.

The final original schedules qualify in both WAL/NORMAL and WAL/FULL:

| Source | Original assertions | Retained per mode | Qualification |
| --- | ---: | ---: | --- |
| `fts5corruptA` | 55 | 55 | 1023 |
| `fts3corrupt7` | 17 | 17 | 1059 |
| `fts3corrupt4` | 158 | 154 | 1098 |
| `fts5corrupt3` | 2,021 | 2,021 | 1099 |
| `fts5corrupt5` | 40 | 40 | 1100 |

All 34 `fts3corrupt4` images and all 14 `fts5corrupt5` images remain byte-for-byte
original. `fts5corrupt3` retains every generated deletion/truncation assertion,
including its 304- and 497-mutation sweeps. Reconstructing a database only from
live rows lost deleted segments and unfinished native merges; rejected
1036/1038 attempts are retained. Immutable native snapshots from the complete
original history (1040) now preserve those boundaries. Schema and every live
row must match before the unchanged native shadows are installed. Python
provenance controls verify the complete 2,021-assertion capture, all fixture
hashes and the three exact backup boundaries. Native and managed adapter tests
reject changed input documents and unowned snapshot phases.

The remaining differences on damaged bytes are explicit equivalents:

- Bounded position, record, schema and segment readers can reject malformed
  data before SQLite's lazy reader reaches it. The native result and the
  managed error are independently checked; this does not claim identical row
  semantics on corrupt bytes.
- 85 individually reviewed assertion occurrences own their exact SQL, bindings,
  typed results, codes and diagnostics in `fts-corruption-cases.json`.
  Another 140 SQL observations retain exact partial results or diagnostics
  that the original `catchsql`/regex assertion discards or accepts. Raw evidence
  is preserved before comparison. Missing calls, changed rows, arbitrary errors,
  duplicate occurrences and absent predecessors fail the negative controls.
- The five explicitly split compound batches submit every original statement
  after earlier rejection, including secure-delete and subsequent SELECTs.
  Successful managed optimize/COMMIT after a rejected write requires the
  corresponding earlier rejection owner. Section 5.2's original `catchsql`
  batches retain their original short-circuit behavior; submitting a batch does
  not claim its tail executes after an error.
- Native OOM from an impossible FTS structure count is a bounded corruption
  rejection in the managed reader. The port does not deliberately allocate an
  unbounded buffer to reproduce that failure.
- Physical shadow counters and changes following earlier rejected writes are
  pinned per SQL call and per backend. They are not globally ignored.

The whole-source exclusions are `fts5corruptbig` (nondefault
`SQLITE_MAX_LENGTH=0x7FFFFFFF`), `fts3expr2`, `fts3expr3`, `fts3matchinfo2`
(optional enhanced FTS3 query grammar), and `fts3shared` (omitted legacy
shared-cache behavior). `fts3.test` is the reviewed driver. Individual optional
branches remain listed with reasons in the source/guard ledgers; specifically,
`fts3corrupt4` omits enhanced-precedence cases 40.2, 46.2 and 53.1, and the
FTS3-only ignored initial-token marker in 50.1. The applicable default
1,080,000,000-byte binding boundary remains tested separately.

Additional engine corrections follow the original native paths:

- FTS5 leaf split keys use the shortest distinguishing prefix, retaining the
  previous term across leaf flushes as `fts5WriteAppendTerm` does. Save and
  resumable merge writers share the rule. Borrowed `ReadOnlyMemory<byte>` slices
  avoid an extra temporary key allocation.
- FTS4 position-list column/end markers are literal bytes, not overlong varints
  whose decoded value happens to be 0 or 1. Both materialized decoding and
  streaming merge retain bounds checks. Native-backed controls cover both
  malformed encodings.
- Damaged catalog type bytes can be bypassed by the declared CREATE type only
  under writable-schema/the owned corruption fixture, matching native schema
  initialization. Normal schema loads avoid the added tokenization.
- FTS5 rejects a final term whose first row lies beyond the declared final
  segment page. It still avoids validating unused damaged footer entries.
- FTS5 data reads use physical rowid, matching `sqlite3_blob_open`, including
  when damaged schema text removes the `id` primary-key alias. Writes keep
  their native column-based behavior. Shadow constraint failures preserve the
  public extended code and SQLite's generic constraint message.
- The owned legacy FTS3 image fixture creates its optional stat table only at
  the first valid merge command, as native FTS3 does. Invalid commands do not
  repair the image, and ordinary FTS3 creation remains outside the API.

Receipts 1069/1091 pass **1,171 affected tests** and **4,758 complete engine unit
tests** (12 platform-specific skips). Receipt 1092 passes **39 adapter controls**;
1089 passes **38 Python controls**. The cold/warm writable-schema probes
1096/1097 both match native without requiring an additional engine change.
The full registered FTS/fault/large-boundary and fast parity run is recorded
separately in 1095.

C195→C196 paired subset 1071 covers 155 scenarios. Cumulative counts below
**1 / 1.2 / 1.6 / 2 / 5×** are **17 / 32 / 51 / 85 / 151**, versus
**18 / 28 / 54 / 81 / 151**. Common prepared primary-key reads measure
**1.138 / 1.139×**, with managed time changing **+0.7% / +1.7%**. NORMAL batched
inserts measure **1.299 / 1.272×**, with managed time improving **1.5% / 2.9%**.
One repeated ratio alert remains for FTS5 FULL default inserts:
**2.732 / 2.729×**, managed **+12.6% / +8.4%** and ratio **+11.9% / +12.7%**.
The final full-population measurements and controlled repeat follow below;
this subset does not replace the 448-scenario denominator.

## Final regression reconciliation (1095–1121)

The broad macOS run includes the fast parity population, all registered FTS
originals, both WAL policies for manual/fault owners, and the original large
lanes. Its failures remain in receipt 1095; they are not discarded or counted
as passes. The final corrected-candidate validation is recorded below when
complete.

The complete manual schedules in 1108–1113 retain every original SQL golden.
Strict comparison exposed stale physical TotalChanges contracts in 15 sources.
Requalifications 1111/1114 preserve Changes, application rowids, bindings, typed
rows, diagnostics and original populations, revising only exact physical totals.
FTS4 differences follow the corrected crisis threshold and segment retirement,
renumbering and promotion. FTS5 secure-delete review 1120 separately identifies
the statement-savepoint flush before INSERT SELECT: the first affected batch
now reports 49 physical changes versus native 50, replacing the earlier managed
38. Its pure-erasure/statistics batching difference remains explicit. The FTS4
explanation initially attached to that FTS5 source in 1114 was incorrect and is
superseded by 1120.

Two adapter defects also surfaced. The C# comparison now applies the same
source-bound random-rowid proof as Python for all six `fts5aa` maximum-rowid
insertions and their following reads. Every original min/max/count row, valid
rowid range, mutation count and read-only rowid continuity is required; only
the independently allocated rowid is normalized. Original `fts3atoken2` case
1.4.1 embeds an ASLR-dependent native pointer in its Tcl assertion body. Both
original pointer lookups, blob/quoted-literal agreement, SQL bindings and
successful registration now establish provenance before that assertion's
metadata hash is canonicalized. Raw native execution and returned bytes stay
unchanged. Port 1115 and qualification 1119 retain all 12 independent native
originals and seven applicable assertions in each WAL mode. Python negative
controls pass all 39 tests in 1117; failed control receipt 1116 is preserved.

Broader validation also exposed two engine diagnostic regressions. Stored
CREATE tail rejection already contains `corruptSchema`'s object-only message;
`SchemaCatalog` now returns that corruption exception without duplicating the
prefix. `fts5FilterMethod` restores `pConfig->pzErrmsg` before later `xNext`
calls, so later index-read errors retain CORRUPT_VTAB with the generic message.
The managed cursor now follows that boundary while retaining detailed Filter,
integrity and content/SQL callback diagnostics. `fts5corrupt6` and
`fts5corruptB` retain their original goldens; a direct native-file regression
also checks a successful descending first row before the damaged middle leaf.
These changes require fresh candidate validation and measurements below.

Audit 1121 independently reconciles the same 245 sources: 239 reviewed,
five explicitly excluded build profiles and one driver, with no open source.

The completed 1095 run contains **111,948 NUnit cases: 91,722 passed, 20,205
failed and 21 skipped**. A failed cached source check fans out to every named
assertion in that source; these are 31 failure groups, not 20,205 independent
engine defects. Its exact failing identities and groups remain in
`artifacts/m19-fts/parity-1095/failure-groups.json`.

After inspecting all failures, reviews 1123/1129/1133/1135 and qualifications
1125/1129/1134/1136 update the nine remaining original-source physical counter
profiles. The complete original goldens already passed for each source. The
`fts3prefix` scalar optimize contract additionally retains its previously
reviewed physical directory rowid (native 96 versus managed 95). The first
1129 attempt accidentally omitted that field; strict qualification rejected
it, and 1133 restores its exact source-owned observation.

The existing RTREE aggregate-update regression now requires matching native
rowid history **1, 2, 1, 1**, verified independently in probe 1127. Physical
TotalChanges remains explicitly **7/10/15/19 native versus 6/9/13/16 managed**.
No RTREE production change was needed: the old test pinned an already
superseded callback restoration difference. The legacy `fts5detail-4.2`
managed-only syntax override is retired in 1130; its original native syntax
diagnostic is now required directly.

Focused receipt 1132 passes all 20 RTREE aggregate and `fts5corruptB` cases.
The latter required the explicit `fts5SegIterNextInit` bare-CORRUPT branch for
an out-of-leaf next-term offset. Receipt 1131 then caught three deferred
position-read diagnostic regressions from overly broad `Next` normalization.
The corrected path retains their detailed native blob errors: metadata is
attached only when the deferred overflow read throws, without per-row flags
or healthy-path metadata allocations. All failed receipts remain available.
Final build 1137 has zero warnings/errors; unit and parity reruns follow.

Final engine-unit receipt **1138 passes 4,759 tests**, with 12 platform skips
and zero failures. Freeze 1142 records candidate C197, SHA-256
`702beee9d81e805cc1ef38827e55b1f30093dc4f01d10df7f05d9047e5c20d98`.
Python adapter controls pass **39/39** in 1143. Coverage audit 1140 correctly
rejected qualification receipts that had not refreshed their admission records;
readmission 1141 now binds all nine requalified original populations to their
current execution receipts. This is a provenance correction, not permission
to omit failed or missing assertions.


## Final deterministic-input repair (1139–1158)

Broad receipt **1139 contains 111,925 cases: 107,861 passed, 4,043 failed,
and 21 skipped**. Its two failure groups are the stale admission audit already
corrected in 1141/1144 and all 4,042 named `fts5corrupt3` cases sharing one
physical-counter comparison. All 2,021 raw original goldens passed on both
engines in each WAL mode. Case 31.1 still used independently generated
`randomblob()` bytes, so managed shadow-write totals varied from 347/809 to
349/813 across its setup/deletion calls. Pinning exact physical counters while
leaving those inputs random was a fixture defect.

Native capture **1147** retains all 2,021 original assertions and adds only a
backup between 31.1 and 31.2. Its 82 content BLOBs provide all **233,688 original
bytes**, preserving 72 lengths of 2,829 and ten of 3,000. Both ports now replay
these bytes through an owned scalar callback without changing the original
SQL or goldens. Length/order/byte hashes, BLOB types and complete consumption
are checked. The capture source, image and complete assertion trace are bound
to the fixture manifest. Invalid ownership, changed lengths, extra requests,
truncated populations and changed provenance have negative controls.

Port 1148 correctly rejected the first binary hash check: Tcl's string MD5
converts bytes to text. The corrected file hash and hex-byte control preserve
all binary bytes. Port **1149 retains 2,021/2,021** original assertions;
manual **1151 passes all 8,084 backend/WAL assertion executions**. Counter
review 1152 preserves existing exact snapshot Changes and shadow-rowid
contracts. Qualification 1153 rejected an unregistered adaptation; **1154**
then independently verifies both complete WAL traces with the source-specific
adaptation and immutable blob-input provenance. No arbitrary counter range or
ignore rule was introduced. Python controls **1150 pass 40 tests**; final
build **1155 has zero warnings/errors**, with the production engine remaining
byte-identical to C197. The final named-case confirmation follows below.

Confirmation **1156 passes all 4,086 selected cases**, including all 4,042
`fts5corrupt3` NORMAL/FULL identities, the complete source audit, corruption
adapter controls, both native/Puma blob-input byte/type checks and entropy
negative controls. Python **1157 passes all 40 controls**. The immutable
`artifacts/m19-fts/final-validation-summary.json` reconciles every failed name
from 1095 and 1139 against a later pass: **zero unresolved failures**.

Across the reconciled parity receipts there are **111,930 unique passing
cases and 21 existing skips**; this is a union of named results, not a claim
that one command reran them all. Twenty-four unchanged legacy FTS3/FTS4 fault
parameters and the direct 1,080 MB binding control retain their passing 1095
results after the final FTS5/schema diagnostic-only changes. They are listed
individually in the summary. All 118 registered original schedules, all 90
manual ports and all 19 FTS5 fault owners were exercised again in 1139; the
repaired source and audit were then confirmed in 1156. Complete engine-unit
receipt 1138 remains **4,759 passed / 12 platform skips / zero failures**, and
the final rebuild confirms the same C197 engine bytes.

The final ledger has **239 reviewed sources: 118 original, 90 manual and
31 fault owners**. Five complete sources remain explicitly outside the chosen
build profile: `fts5corruptbig.test` (nondefault maximum length), `fts3expr2.test`,
`fts3expr3.test`, `fts3matchinfo2.test` (optional enhanced FTS3 grammar), and
`fts3shared.test` (legacy shared cache). `fts3.test` is the driver. Individual
C-pointer ABI, optional ICU, optional grammar and historical-binary branches
remain separately enumerated in their source owners; they earn no retained
assertion credit. The 90 manual owners retain **26,405 of 26,735** independently
executed original assertions, each retained assertion run under both WAL
durability policies. No applicable source was recorded open at that checkpoint;
the later verification above reopens two incorrectly excluded mixed sources.


## Final performance disposition (1101–1164)

The completed C162→C197 **448-scenario** receipt **1102** has cumulative counts
**71 / 163 / 263 / 332 / 441** below **1 / 1.2 / 1.6 / 2 / 5×**, versus matched
baseline **71 / 167 / 261 / 330 / 440**. Both unrounded ratios must qualify.
Seven flagged rows receive the affected-family repeat 1160 (124 scenarios),
late-reader/write controls 1101, and record/RTREE isolation controls 1162.
The full population and all failed or noisy measurements remain unchanged.

Prepared point reads measure **1.111 / 1.077×**, with managed changes
**+0.6% / +0.0%**. The seven indexed-update cases change **−4.4% to +3.6%**.
The earlier late FULL FTS5 insert regression does not repeat: 1101 reports
managed **+1.7% / −1.8%**; crisis insert time improves **20.7% / 22.1%**.
FTS4 physical write allocation remains a documented target. The owned
143-column alternating-NULL encoder retains a confirmed isolated slowdown
(**1.351 / 1.341×** native, unchanged 312 B/record). Code-generation review 1164
finds identical normalized numeric-writer and normal encoding instructions;
code-placement/cache effects are unproven, so no speculative workaround is
introduced. This remains a narrow optimization follow-up, not a correctness gap.

The separate default-runtime 28-case watchlist **1103** protects ordinary point
reads and indexed writes, but initially flags FTS4/FTS5 term aggregation.
Repeated exact frozen-method diagnostic **1161** preserves every pass and
shows the same baseline binary's first FTS4 measurement ranging from 11.6 to
52.8 ms. After background tiering settles, both candidates reach about
5.6–5.7 ms for FTS4 and 6.4–6.5 ms for FTS5. Initial runtime-history sensitivity
remains reported separately; these diagnostics do not replace the 448 or
promise equal startup latency. RTREE's full-family flag does not persist in
isolated ordinary or pre-timing-GC controls. Python controls **1163 pass 40/40**
after making immutable capture-path validation portable across checkouts.

[The final overview](../performance/performance-m19-fts-final.md) links all 448
individual rows, allocations, affected-family repeats and default-runtime
controls, and records residual work without claiming the overall <1.2× goal
has been met. Cross-platform confirmation is deferred to M19.14 as planned.
