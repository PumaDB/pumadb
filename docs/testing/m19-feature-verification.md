# M19.5–M19.9 verification

**Follow-up:** the omissions and deletion supplement below are now resolved by
the [corrected implementation](m19-feature-corrections.md). This document preserves
the audit findings and its historical evidence.

**The milestones were not all complete: at least 891 applicable assertion
occurrences lacked managed owners.** These comprise two standalone formatting
cases and 889 shared FTS4 parser cases. The affected M19.5, M19.6 and M19.7
tasks are reopened in [the roadmap](../archive/todo-m18-m19-2026-11-01.md). M19.8 remains verified. All
27 original RTREE sources remain qualified; an additional auxiliary-column
deletion fault supplement is now required for an ineffective upstream fixture.

This supersedes the blanket completion claims, not the existing engine fixes
or valid passing executions. The missing cases are coverage omissions, not
891 demonstrated engine defects. No production code, original SQLite source,
golden, admitted assertion or NUnit skip was changed by this verification.

## Task-by-task result

| Task | Verification result |
| --- | --- |
| M19.5 scalar/aggregate, text/encoding, numeric, formatting and JSON coverage | **Reopened:** the two `test/c/snprintf1.c` buffer cases were omitted. Existing scalar, encoding, math, median, date and JSON populations remain qualified. |
| M19.5 current-source and 3.54 additions | Existing source hashes, release-change mappings and current named owners remain valid; no additional release-drift omission found. |
| M19.5 complete deterministic generators | Verified registered populations, including 100,000 `round1` assertions, the full numeric/date/JSON schedules and explicitly owned conversion inputs. Generated occurrences remain distinct from unique inputs. |
| M19.5 fixes and performance checks | Prior corrections and C147→C162 measurements remain valid, including documented preparation, trace, startup and spill costs. This audit makes no new performance claim. |
| M19.6 public-API/C-helper source selection | **Reopened:** the script-only selection missed the standalone formatting regression. All three `test/c/*.c` programs now have explicit reviews. |
| M19.6 API lifetimes, callbacks, backup/BLOB and invalidation | Registered retained owners reconcile with their actual execution; no missing parameter execution found. The 48 previously explicit later fault/stress routes remain pending in their assigned milestones. |
| M19.6 virtual-table constraints and callbacks | Existing full-source ownership remains valid, including all three `bestindexG` assertions and the managed module schedules. |
| M19.6 dual contracts and performance | Native ABI boundaries and owned API behavior remain separate. Prior ownership, prepare, callback, BLOB and backup measurements remain qualified. |
| M19.7 all FTS3/shared FTS4 source and guard reviews | **Reopened:** `fts3expr2` and `fts3expr3` cannot be excluded wholesale based on the enhanced-grammar switch. |
| M19.7 MATCH/parser and auxiliary-function coverage | **Reopened:** at least 889 default-compatible original occurrences need managed owners and full remainder review. |
| M19.7 merge, rollback, faults and native interoperability | Existing registered schedules and fault positions revalidate; no missing admitted fault block found. This does not cover the newly reopened expression populations. |
| M19.7 fixes and performance controls | Prior implementation comparisons and C162→C197 controls remain valid; residual allocation and startup costs are still documented. |
| M19.8 all 148 sources and represented tails | Verified existing retained ownership, full manual source populations and the explicit nondefault-limit exclusion. No newly missing applicable source found. |
| M19.8 mutation, secure deletion, merge, corruption and faults | Registered owners, original goldens, both WAL policies and fault receipts revalidate. The exact corruption-image and error contracts remain required. |
| M19.8 original large-token boundary | The complete original `fts5bigtok2` owner and separate 1,080,000,000-byte binding control have actual passing execution. The default limit rejects binding and the Tcl wrapper subsequently inserts NULL; this is not a successful 1.08-GB token insertion claim. |
| M19.8 fixes and paired performance | Existing read/write/merge and total-completion evidence remains valid, with the recorded startup/short-process variability retained. |
| M19.9 all 27 source reviews and generators | Verified all sources, source hashes, original occurrences and both WAL populations, including 4,050 `rtree2` and 112,470 `rtree4` assertions. |
| M19.9 corruption, cursor, transaction, fault and native-file ports | Every original owner requalifies. **Additional follow-up:** the auxiliary insert/update supplement does not exercise actual auxiliary deletion under faults. |
| M19.9 fixes and performance checks | Original callback/traversal, corruption and planner regressions remain qualified. Prior C197→C201 timings and the analyzed cold-prepare cost remain reported accurately. |

## Missing standalone formatting cases

The initial inventory put `test/c/snprintf1.c` among supporting files, routed
to query work. `audit_builtins_api.py` selected only script records and explicit
script-family additions, so an all-green 421-source audit did not include it.

The original program checks both calls with the same golden:

| Buffer capacity | Format | Input | Expected C string |
| ---: | --- | ---: | --- |
| 17 | `%.3f` | 2023.0 | `2023.000` |
| 16 | `%.3f` | 2023.0 | `2023.000` |

Both calls pass when the unchanged C program is compiled against the pinned
native library: native receipt (`artifacts/m19-feature-verification/snprintf-native-015.json`).
`SqliteUtilities.Format(Span<byte>, ...)` is the applicable managed API, but
neither original case has a source owner. Port both exact calls, preserving the
golden and capacity boundary, with appropriate terminator/buffer checks.

Selection now includes all three standalone C programs, regardless of their
old route. `malloc1.c` only checks native allocation/free; `changeblob1.c`
places its changegroup/BLOB fault assertion inside disabled `ENABLE_SESSION`.
Those are explicit ABI/profile dispositions with no invented managed test
credit. The corrected accounting is **424 candidates, one open source, zero
unaccounted sources**. Existing 48 later-source routes are unchanged.

## Overly broad FTS4 exclusions

The unchanged `fts3expr2.test` runs 499 generator iterations, each producing
four expression variants: **1,996 original assertion occurrences**. Fresh
native execution (`artifacts/m19-feature-verification/fts-expression-original-007/report-0-of-1.json`)
passes all of them. Replaying the exact inputs with the native basic parser
establishes **885 default-compatible occurrences**, representing **126 distinct
query strings**, with exactly their original tree goldens. They contain no
explicit AND/NOT/grouping syntax and have no managed owners.

The full basic-parser replay (`artifacts/m19-feature-verification/fts-basic-probe-008.jsonl`)
retains all 1,996 observations; its
summary and required IDs (`artifacts/m19-feature-verification/fts-basic-probe-008-summary.json`)
identify the definite omission. Eight other apparently basic expressions have
different OR/implicit-AND precedence. Consequently, absence of parentheses or
explicit operators alone is not a valid admission rule. The future port must
preserve all original generation and review the entire remainder; the 885
matches are a confirmed lower bound, not permission to discard failing inputs.

`fts3expr3.test` also contains four plainly shared occurrences:
`fts3expr3-1.1`, `-2.1`, the first `-3.1`, and `-5.1.1`. They exercise a single
term, `1 OR 1`, and `1 OR 2 OR 3 OR 4`. All four preserve their original golden
under both native grammar settings in the
independent control (`artifacts/m19-feature-verification/fts-balancing-014.jsonl`).
Exact private tree shape may need a real managed parser/work equivalent, but
the optional grammar flag does not exclude the underlying behavior.

Other challenged exclusions were retained after checking their actual
contracts. For example, the adjacent parenthesized column expressions in
`fts3expr5` tokenize differently under the basic grammar; `fts3matchinfo2`'s
malformed expression produces no default-grammar row instead of its enhanced
matchinfo golden. These are not added to the missing count.

`fts-reviews.json` now records **239 reviewed sources, two open sources, three
whole-source profile exclusions and one driver**. It pins all 889 known
required identities. The audit rejects a subsequent whole-profile exclusion
or supposedly completed owner that omits any of them. This changes no admitted
population or skipped-test count and awards no managed passing credit to the
native-only probes.

## RTREE original execution versus intended deletion coverage

Fresh full requalification (`artifacts/m19-feature-verification/rtree-requalification-006.json`)
checks every raw source trace and compressed population against the approved
contracts: **117,833 original occurrences**, each retained under both WAL
policies, or **235,666 managed assertion executions**. The independent fault
audit also validates all **1,283** managed fault assertions and the original
native fault receipts. None of the 27 original source owners is missing.

The upstream `rtree3-3.prep` invocation supplies its script as an unrecognized
`do_malloc_test` option, so it never creates its intended auxiliary-column
table. Its five-value inserts would also be invalid for that seven-column
schema. The subsequent predicate `x1 < f*10.0 AND x1 > f*10.5` is unsatisfiable
for nonnegative `f`. Running this original therefore does not establish the
intended auxiliary deletion coverage.

Our existing supplement correctly creates auxiliary columns and tests inserts,
updates, faults, rollback and reopen, but contains no DELETE. The roadmap now
requires a separate native/managed deletion supplement with actual removed
rows, rollback, terminal success and reopen/integrity observations. Original
files and original passing counts remain unchanged.

## Execution reconciliation and audit validation

The named-owner reconciliation (`artifacts/m19-feature-verification/execution-022.json`)
checks current registered owners against the actual historical TRX results:

| Population | Registered owners reconciled | Passing | Explicit exclusions |
| --- | ---: | ---: | ---: |
| M19.5–M19.6 candidate-source owners | 280,468 | 280,466 | 2 |
| M19.7–M19.8 original/manual/fault owners and large binding control | 97,834 | 97,834 | 0 |
| M19.9 whole-source/fault NUnit owners | 27 | 27 | 0 |

These are scoped owner counts, not totals for the entire parity suite, and the
27 RTREE owners must not be confused with their expanded assertion population.
They have zero missing or mismatched executions after explicit name mapping.
They do not include the newly identified, still-unregistered cases.

Seventeen original FTS names contain `{a}`, `{c}` or `{2}`, which NUnit 4.3.2
interprets as name templates. Those tests actually passed under expanded
display names. The exact mapping (`artifacts/m19-feature-verification/execution-name-aliases-022.json`)
retains each original identity, actual display name and passing receipt; it
is collision-free and does not substitute one assertion for another. The
behavior follows NUnit's pinned
[test-case builder](https://github.com/nunit/nunit/blob/4.3.2/src/NUnitFramework/framework/Internal/Builders/NUnitTestCaseBuilder.cs)
and [name generator](https://github.com/nunit/nunit/blob/4.3.2/src/NUnitFramework/framework/Internal/TestNameGenerator.cs).
M19.13 now explicitly tracks stable literal names or a checked reversible
mapping. The initial strict-name audit remains preserved as receipt 019.

Additional verification:

- Immutable ownership audit (`artifacts/m19-feature-verification/ownership-004.json`):
  all 641 admitted sources / 372,368 owners match both original execution
  receipts, including 837 existing source exclusions.
- FTS manual requalification (`artifacts/m19-feature-verification/fts-requalification-012.json`):
  all 90 schedule ports pass full original/modern population and typed-trace
  checks. Receipt 011's comparison rejected the absent optional empty
  `contractFiles` field in older receipt schemas; 012 permits only that empty
  schema difference and retains every substantive approved field.
- Fresh macOS Release fast parity (`artifacts/m19-feature-verification/fast-018/results.trx`):
  **14,097 passed, 21 unchanged skips, zero failures**.
- Python audit controls (`artifacts/m19-feature-verification/controls-016.log`):
  **148 passed**, including new controls for omitted C programs and false
  optional-profile closure of confirmed shared FTS assertions.
- Corrected selection gates (`artifacts/m19-feature-verification/selection-017.json`):
  ordinary accounting passes; both `--require-complete` commands deliberately
  fail on the known open sources. An accounting pass is not milestone completion.

This audit uses the pinned SQLite revision and local macOS validation. It does
not claim a fresh full-suite or three-platform execution. Production code is
unchanged, so no new performance sweep was run; the previous performance
receipts and their documented limitations remain historical evidence. Final
platform qualification remains M19.14.
