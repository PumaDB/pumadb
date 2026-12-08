# M21.3 semantic-construction feasibility

The experiment stays outside `src/`: its source and generator live under
`tools/experiments/m21-semantic` and `tools/m21-semantic-pilot.py`. It generates
an artifact engine from the pinned SQLite grammar. No shipping project includes
the generated semantic stack or its expression map.

## Scope and source review

The production review (`benchmarks/results/m21-semantic-v7-production-review.json`)
enumerates all **412** pinned productions, their existing semantic owner, native
amalgamation action location where separately emitted, and pilot disposition.
A missing native case location means a shared/default reduction, not a missing
grammar rule. The review distinguishes grammar recognition from semantic
construction: the pilot recognizes all 412 rules but supplies only **32**
generated expression/list actions. The other 380 retain their existing builder.

The source review covers these families:

| Productions | Review and replacement obligation |
| --- | --- |
| 0–12, 348–358 | EXPLAIN, transaction commands, statement framing and optional transaction words. Preserve token/parameter versus grammar error priority. |
| 13–83, 239–248, 359–379 | Table/view/index definitions, constraints, types, defaults, generated columns and shared names/options. Schema declarations cannot be replaced by an expression-only pilot. |
| 84–151, 380–384 | SELECT, compounds, VALUES, aliases, source lists, joins, grouping, ordering and LIMIT. Preserve source spans and resolver order. |
| 152–178, 385 | DELETE/UPDATE/INSERT, row assignments, UPSERT and RETURNING. Construction must preserve later authorization, trigger and binding semantics. |
| 179–238, 347, 386–389 | Expressions, lists, parameters, operators, literals, subqueries and functions. The pilot covers a subset of these plus DISTINCT rule 98. |
| 249–259, 390–395 | VACUUM, PRAGMA and numeric/options helpers. Public API and statement-execution boundaries remain separate. |
| 260–283, 396–398 | Trigger declarations, bodies and RAISE. Shared DML reductions must preserve trigger-specific diagnostics and OLD/NEW scope. |
| 284–308, 399–408 | ATTACH/DETACH, REINDEX/ANALYZE, ALTER and virtual-table arguments. Arbitrary module argument tokens still need their lossless spelling. |
| 309–346, 409–411 | CTEs, materialization hints, named windows, frames and filters. Window token lookahead, recursive scope and nesting limits remain contractual. |

SQLite's `parse.y` builds `Expr`, `ExprList`, `Select` and schema objects while
Lemon reduces the grammar. PumaDB's execution parser already feeds its compact
state-only Lemon automaton directly from tokenization; it does not allocate the
public syntax tree. The owned token vector subsequently feeds `SqlProgram`,
`ExpressionParser`, `SchemaParser` and window construction. Public `SqlParser.Parse`
independently retains a lossless syntax view. Eliminating the second semantic
walk therefore requires replacing the builders, not simply removing a second
tokenization or turning off the public syntax tree.

The [107-scenario phase attribution](performance-m21-p3-preparation-attribution.md)
puts command-AST construction at 3.6–25.6% of summed instrumented warm phases.
For join, json_each, json_tree, CTE and correlated examples the shares are about
6.1%, 6.8%, 7.5%, 10.3% and 4.5%. These diagnostic totals include instrumentation
and nested work; they are neither native CPU percentages nor a predicted saving.
Planning and resolution dominate the largest preparation slowdowns.

## Isolated prototype

The artifact replaces only the execution automaton's state stack with a pooled
semantic stack. Generated production-ID cases construct the existing expression
types for literals/names, qualification, parentheses, common binary/unary
operators, COLLATE, lists and ordinary function calls. Leaf conversion reuses
the existing single-token literal/name builder. No resolver, planner, authorizer
or virtual-table callback runs inside a reduction.

A per-parse token-position map lets the existing command builder consume the
widest completely generated expression. Unsupported parents suppress partial
child reuse; errors and depth-sensitive unary numeric boundaries fall back to
the existing builder. CTE/window/subquery outer construction remains existing
code. This bridge makes a representative total-prepare experiment possible; it
is explicitly not a candidate shipping architecture.

The earlier versions are retained. V2 used string action dispatch and regressed every
one of the 107 preparation cases, including scan by 52–59%, join by 15–17% and
JSON table functions by roughly 15–17%. V5 emits a direct integer switch, avoiding
that prototype-specific dispatch cost. Coverage subsequently exposed Lemon's
elision of the transparent `expr ::= term` rule: V7 also publishes a completed
term for reuse, instead of unnecessarily rebuilding root literals. Both V5 and
the corrected V7 regress all 107 preparations. The comparison uses the same frozen
native libraries and original harnesses, with the final preparation candidate
as its baseline. Diagnostic reduction/reuse counting is a separate build and
must not supply acceptance timing.

## Feasibility criteria

A successful replacement would have to remove the expression map and fallback,
retire the superseded Pratt/command/schema/window construction, use one coherent
set of semantic actions and preserve the independently useful lossless view.
It must also retain parameter numbering, error precedence/offsets, SQL/UTF-8/tail
ownership, limits, callback order and failed-prepare cleanup. Completing the
remaining productions merely to keep two semantic paths would fail M21's
complexity gate even if an isolated expression were faster.

## Measurements and decision

**Reject this replacement and defer a full semantic-generation rewrite.** The
corrected direct-switch V7 pilot regresses all **107/107 preparations in both observations**.
All 170 original preparation/execution identities retain their result, metadata
and query-plan checks. The rejection is based on total preparation and ownership,
not an isolated reduction microbenchmark.

| Preparation | P3 slowdown × | V7 slowdown × | Managed time change |
| --- | ---: | ---: | ---: |
| Scan | 1.516 / 1.614 | 2.408 / 2.413 | +52.5% / +54.4% |
| Join | 4.437 / 4.415 | 5.152 / 5.209 | +12.6% / +14.7% |
| Materialized CTE | 2.484 / 2.460 | 3.065 / 3.034 | +21.9% / +22.6% |
| Recursive CTE | 3.059 / 2.893 | 3.539 / 3.744 | +18.9% / +29.8% |
| Window rank | 1.280 / 1.277 | 1.628 / 1.685 | +32.1% / +32.7% |
| Window frame | 1.428 / 1.424 | 1.903 / 1.937 | +33.9% / +31.8% |
| json_each | 5.486 / 5.368 | 5.978 / 5.938 | +13.7% / +15.6% |
| json_tree | 5.129 / 5.085 | 5.839 / 5.765 | +13.8% / +14.5% |

The paired summary (`benchmarks/results/m21-semantic-v7-summary.json`) keeps
every ratio, time, allocation and unfavorable execution observation. Scan
preparation grows from 2,432 to 2,728 B/op, join from 12,848 to 13,328 B/op and
json_each from 13,288 to 13,856 B/op. The reference-bearing semantic stack,
token-position dictionary, per-reduction bookkeeping and remaining partial trees
cost more than the second walk they remove in this slice. Direct integer
dispatch and correct term reuse do not change that conclusion. The DLL grows
by 6,656 B, from 2,423,808 to 2,430,464 B; this
small size change is not the reason for rejection.

The separate CRUD/startup/ownership companion (`benchmarks/results/m21-semantic-v7-distinct-manifest.json`)
also rejects the tradeoff. Seven-sample median prepare time per 1,000 operations
changes from 0.738/0.724 to 1.215/1.188 ms for point SELECT, 1.375/1.413 to
1.872/1.907 ms for INSERT, 1.023/0.969 to 1.354/1.400 ms for UPDATE and
0.450/0.439 to 0.734/0.750 ms for DELETE. These companion operations do not
replace any original 448 identity. First indexed prepare including first-use
JIT is 58.43/57.38 versus 57.03/56.90 ms. The first complete 256-statement
execution is 19.87/19.81 versus 19.55/19.76 ms. These small favorable cold changes
do not compensate for the recurring preparation cost. Holding 256 distinct
statements adds roughly 214–713 KiB more live managed heap
than P3 at the prepared/reset snapshots. Disposal releases those statement
graphs; pool/runtime residue remains separately visible in the snapshots.

This rejects the **measured partial bridge**, not every possible generated
parser. A future coherent rewrite must eliminate the map, unsupported-expression
fallback and duplicated builders together. Revisit only with evidence that
semantic construction is a larger end-to-end bottleneck and that one generated
path can reduce both maintenance and total cost. Planner/dependency work remains
the more promising current preparation target.

The conditional full-grammar implementation, shipping JIT/AOT qualification and
builder retirement task is **not applicable after this rejection**. The shipping
parser and public lossless view are unchanged.

## Validation and reproduction

The public parser/prepare, extended DML, planner, scope and cleanup selection
passes **383/383** against both uninstrumented V5 and V7 and against their
separate diagnostic builds. It includes CTEs, windows, malformed input, limits,
parameter/error priority, UTF-8/tails, schema changes and independent statements.
The V7 coverage counters (`benchmarks/results/m21-semantic-v7-coverage.json`)
record **17,928 generated-expression reuses and 155 fallbacks**: generated nodes
are actually consumed, not just built and discarded. They reach 303 distinct LR
productions and 29 of the 32 action-labelled rules. Rules 182 and 195 are not
reached by this selected corpus; transparent rule 386 is optimized away by
Lemon and handled through term reuse. These observations are not a claim of
complete grammar-test coverage. All 412 rules were source-reviewed separately.

`tools/parser/generate.py --check --verify-lemon` verifies all eight LR tables,
412 productions and 147 keywords against freshly built pinned Lemon. No vendor
source or generated shipping table changed. The final pilot engine is
`415e58296378a9a9c823e41d81242e31455aa1324b22bad13733f487846c908d`;
its source snapshot and build log are in
`artifacts/performance/m21-semantic-pilot-v7`. The coverage engine has its own
hash and must never supply timing evidence. Validation receipts (`benchmarks/results/m21-preparation-validation.json`)
retain commands/artifact identities and test outcomes.

Build a fresh artifact with `python3 tools/m21-semantic-pilot.py --output NEW`;
add `--diagnostics` only for a separate coverage build. Every timing manifest
retains the original harness/native hashes and its exact artifact engine.
