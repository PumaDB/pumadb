# M21.2–M21.3: preparation facts and semantic-generation feasibility

This work retains two small preparation changes and rejects generated expression
construction after a separate artifact-engine experiment. Routine qualification is macOS only;
the Windows/Linux confirmation remains an end-of-M21 task. The original 448
identities, native SQLite build, workloads, memory settings and runtime policy
are preserved. Companion results never replace the original scenarios.

## SQLite comparison and retained changes

SQLite resolves an expression to its table/column identity in `resolve.c`, then
reuses that identity in result metadata and planning. `sqlite3SelectPrep` in
`select.c:6578` also marks completed expansion/resolution/type work. PumaDB already
has `NameExpression.BoundColumn`, schema-owned column symbols, one bounded alias
symbol set, source-identity-checked `QueryMetadata`, bound expressions, pure scalar
proofs, selected access paths, index layouts and covering-scan descriptors. Those
are existing optimizations, not new M21 results.

1. `SqlSemanticValidator.DeclaredColumnName` now uses the declaration already
   resolved on a name expression. Previously it repeated lexical scope lookup to
   produce the result-column label. The fallback still resolves rewritten or
   unbound names. This adds no expression field, global cache or ownership mode;
   authorization and expression binding still happen before metadata is reused.
2. `Database.Planner` now enumerates an immutable, table-specific index membership
   array in its optional schema planner metadata. SQLite links indexes from `Table.pIndex`;
   PumaDB previously scanned every index in the schema for every general access
   candidate. The snapshot contains only `IndexDefinition` references, preserves
   catalog order and expires with the existing schema/ANALYZE/registration owner.
   It contains no query costs, parameter values, callbacks or result rows.

The descriptor is lazy. Catalogs above 2,048 indexes retain the old enumeration;
at or below that limit, cached membership references total at most 16 KiB per
resolved catalog generation. An indexed table adds at most one array header
and optional owner; 2,048 one-index owners/arrays total about 144 KiB on this
64-bit runtime, including the references. Existing covering-scan owners grow
by one reference. This is not a hard total connection/process-memory limit:
attachments, existing schema state, covering descriptors and old generations
held by active programs must also be counted.

Revision P3 extends/replaces the existing covering-scan descriptor, keeping the
original `ResolvedTable` size; P1's unconditional eight-byte field was removed
after cold FTS regression flags. P3 allocates **no cache owner for an unindexed
table**. Old active programs may keep their old schema generation alive until
their ordinary disposal, as before.
Point-query binding still bypasses general index planning. Covering-scan and
index-layout decisions remain unchanged; this does not cache `xBestIndex` or alter
the availability of virtual-table inputs.

## Attribution and remaining work

[All 107 preparation identities](performance-m21-p3-preparation-attribution.md)
map to tokenization/grammar/parameter assignment, command AST construction,
resolution, loop planning, binding, ownership and actual traversal/callback
counts. M5 identities sharing SQL/input also share an instrumented observation
across transaction/full-SQL-access variants; their 44 ordinary timing observations
remain independent. Diagnostic builds are separate from acceptance binaries.
The timers include instrumentation and nested preparation; they are not native
CPU percentages or a decomposition of the ordinary benchmark's elapsed time.

The starting join profile spends 11.50 ms in loop planning, 4.06 ms in resolution,
1.87 ms in lexing/grammar and 1.25 ms constructing the command AST across 2,500
warm prepares. `json_each` spends 10.34/7.98/2.23/1.65 ms in those phases. Its
counts are 14 semantic-expression visits, 34 source-expression visits, 24 virtual
demand visits, five bound-expression visits and one best-index call per prepare.
The retained changes remove specific repeated lookup and catalog enumeration;
they do not claim to remove all those expression walks.

`where.c` builds clause/dependency information once and uses cursor masks while
enumerating loops. PumaDB still rebuilds candidate source/metadata arrays and
rechecks some expression dependencies and column demand across join candidates.
A future replacement should pass a preparation-owned availability context into
the existing planner and retire reordered metadata, rather than adding another
long-lived plan cache. Coverage masks cannot simply be shared: rowid aliases,
generated-column dependencies, correlated subqueries and virtual omitted terms
have different requirements. `xBestIndex`, authorization, function/collation
registration, LIKE bindings and reprepare must retain their present boundaries.

## Measurements and acceptance

The first pilot is preserved in `m21-prepare-p1-*`: 170 paired observations cover
all 107 preparations and 63 execution controls. JSON table-function preparation
fell about 5–8%; most already optimized preparation cases moved much less. The
24-index fixture contains indexes on one table, so it does not expose the main
benefit of removing unrelated catalog entries.

The final many-table companion (`benchmarks/results/m21-p3-distinct-manifest.json`)
keeps default memory settings and prepares the
same indexed query 1,000 times per sample, seven samples, with two reversed-order
before/after observations:

| Schema tables/indexes | Before managed ms | Candidate managed ms | Change | Before slowdown | Candidate slowdown |
| --- | ---: | ---: | ---: | ---: | ---: |
| 1 | 1.903 / 1.742 | 1.774 / 1.718 | −6.8% / −1.4% | 2.590 / 2.198 | 2.312 / 2.294 |
| 32 | 2.032 / 1.928 | 1.752 / 1.722 | −13.8% / −10.7% | 2.863 / 2.427 | 2.338 / 2.341 |
| 128 | 2.551 / 2.447 | 1.731 / 1.714 | −32.1% / −30.0% | 3.456 / 3.073 | 2.327 / 2.352 |

These ratios use a native prepare/finalize P/Invoke companion, not the native
batched helper in the 448. Both absolute times and unfavorable observations are
retained. Allocation falls from 4,520 to 4,512 bytes per prepare. Holding 256
different statements adds about 1.6–2.1 MB of managed live heap; after disposal,
P3 retains 18,104 B more at 128 tables, 4,576 B at 32 and 112 B at one table.
That includes all observed heap differences, not just the membership arrays.
Failed prepares do not add to the before/after difference. Full collections
occur only in memory snapshots, outside timing.

Cache construction has a small one-time preparation cost in the many-table
companion: the 128-table first prepare is 18.6/20.4 → 26.5/26.3 µs, while
preparing 256 distinct statements falls from 0.811/0.777 to 0.636/0.653 ms.
This is an explicit bounded setup tradeoff, not work deferred to execution.
First complete consumption of those 256 statements is 0.212/0.209 →
0.210/0.212 ms. The one-table first prepare including first-use JIT is
56.82/57.08 → 58.50/57.15 ms. Short point SELECT/INSERT/UPDATE/DELETE preparation
has no repeated time regression; first execution remains separately recorded.

The connection/statement topology companion (`benchmarks/results/m21-p3-topology-manifest.json`)
adds all nine combinations of 1/8/64 connections and 1/4/32 distinct active
statements per connection, with 32 tables/indexes each. At 64×32, the first
managed history retains about 414 KiB more across all connections, about
6.5 KiB per connection, after statement disposal; connection disposal returns
the before/after difference to −32 B. Sampled RSS stays below 192 MiB in that
history, well below the 2 GiB stop condition. These are GC snapshots, not an
exact allocator charge or peak-RSS measurement; both repetitions and native
companions are retained. No existing pager/query/undo budget is changed.

The [complete original 448-case sweep](performance-m21-p3-full-scenarios.md)
preserves both independent ratios and every threshold loss:

| Cumulative threshold | Matched baseline | P3 |
| --- | ---: | ---: |
| <1× | 74 | 71 |
| <1.2× | 159 | 163 |
| <1.6× | 260 | 260 |
| <2× | 335 | 334 |
| <5× | 441 | 441 |

Both unrounded ratios must be strictly below the threshold; the groups overlap.
These matched baseline counts differ from the original foundation's
74/152/255/328/441 because measurements vary. Counts from follow-ups are never
substituted into this sweep. M21's 241/361 goals remain open: P3 is 78 and 101
passes short, respectively.

In this full sweep, scan preparation improves 5.6–6.7% (1.657/1.708 →
1.594/1.563×), join 2.3–4.5% (4.710/4.634 → 4.571/4.388×), json_each
1.9–5.0% (5.426/5.454 → 5.361/5.255×) and json_tree 7.2–7.7%
(5.563/5.522 → 5.059/5.054×). The earlier 225-case matched P3 target run
also records the less favorable observations and larger json_each saving of
7.6–9.6%; it does not replace the full sweep. Most residual slowdowns need
larger planning/dependency improvements, not this small metadata change.

All **28 common engine controls** have no repeated >5% time/ratio flags in
either runtime policy, as do all **13 synchronous provider controls** in both
policies. The provider and driver bytes are unchanged. The 63-workload lifecycle
runs keep first prepare, first complete execution and repeated work separate;
all 12 flagged first-use cases were rerun individually in new processes with
the original fixture and work, and none retained a repeated >5% first-prepare
or first-execution time flag. Original unfavorable lifecycle observations remain.

## Regression review and validation

The regression receipt (`benchmarks/results/m21-preparation-regression-review.json`)
keeps all **11 repeated >5% primary flags**, **19 threshold-loss events**, six
new follow-up flags, twelve cold follow-ups and six FTS isolation/ablation
histories. A threshold-loss event can concern a scenario at more than one
threshold. No primary flag recurs at the repeated 5% time/ratio gate in the
original-workload, reversed-order **290-case follow-up**. The original 448
counts above remain unchanged by that result.

The late codec flags are largely native-denominator movement: for example,
`declared_affinity_varchar` managed time changes +0.07/+0.12% while its ratios
change +33.4/+13.6%. Codec and VFS code are unchanged. Other late flags retain
their full absolute times and allocations in the receipt; none is evidence
of a repeatable slowdown in the protected common controls.

Cold FTS needs particular care. P1 added an eight-byte field to every resolved
table and increased timed shadow-table allocations; that representation was
removed. P3 restores the original table size and timed FTS allocations. Its
initial `rare-cold`, `absent-cold` and `common-limit-desc` timing flags prompted
isolated, identical-binary, rebuilt-baseline, binding-only, catalog-only and
binding-removal controls. They do not consistently track either change:
removing binding reuse makes descending LIMIT 1 **26.2/13.2% slower** in one
direct comparison; identical P3 descending observations vary by −5.6/−16.6%.
All three initial flags disappear at the repeated gate in the final full-family
follow-up. Its new detail-none/rowid flags and native movements are retained,
not silently discarded. This supports process-history/timing variability as
the explanation for these particular flags; it does not establish the precise
OS/runtime cause or claim that cold FTS is now fast.

Acceptance: retain P3's existing-binding reuse and bounded per-table membership.
The many-table gain is repeatable, JSON/scan preparation improves modestly,
and no causal protected-operation regression was established. Keep first-use,
memory and raw unfavorable observations for later milestones. No SQL cache,
callback-result cache, alternate planner or changed durability policy was added.

Validation receipts (`benchmarks/results/m21-preparation-validation.json`)
record the exact engine/test hashes and individual outcomes:

- Final P3 Release engine suite: **5,217 passed, 12 existing skips, zero failures**.
- Affected P3 Debug parser/preparation/planner/DML/cleanup selection: **383 passed**.
- Final P3 affected M19 prepare/resolution/schema/planning parity: **122 passed**.
- The broader P2 `SqliteFast` run passed 14,227 cases with 21 existing skips and
  one stale historical-receipt audit failure. Revalidating the unchanged historical
  traces and rerunning that audit passed the remaining case: **14,228 unique
  passes**. P3 then removes empty-membership allocation and receives the final
  engine and affected parity checks above; this is not labelled a full P3 parity run.
- Nine new cases in `M21PreparationTests` compare native labels/rows across
  schema changes, aliases/rowids, FULL/USING, CTE/outer scopes and windows, plus
  independent bindings/reprepare, ATTACH/DETACH, authorizer replacement and triggers.
  Existing tests cover registration/collation changes, virtual callbacks and
  failure cleanup. The prototype's tests are reported separately.

The historical M19 repair changes only the qualification reference in
`fts-reviews.json`. The owner had previously moved from a 600-second schedule
to a 3,600-second stress lane without refreshing its receipt hash. The
repair record (`benchmarks/results/m21-historical-receipt-repair.json`)
preserves the old receipt and proves the owner difference is lane/timeout only.
Requalification checked the original trace evidence: 180,608 assertions,
136 native blocks and 104 managed blocks per mode, with no pending blocks.
It is not a new engine fault-run claim. No SQLite engine defect was uncovered.

Builds, tests and timing processes ran serially. The parser generator's eight
tables were independently checked against pinned Lemon. The disk retained
about 25% free space. Routine validation stayed on macOS; final M21
three-platform confirmation remains pending.

## Semantic-generation decision

See [the M21.3 feasibility review](performance-m21-semantic-feasibility.md) for
the production-by-production audit, isolated generated slice, measurements,
errors and admission decision. No partial generated semantic parser is included
in the shipping library.

## Reproduction

The baseline engine is `06b81f475e3112e4a29c8b3e1b322af45836094bec2d4a7fbe6ca653d5365ea0`;
the P1 pilot is `acc8a45266dec860def1304edffdb89d3b154c6eede6596a0c7adf7e90b3439f`;
revision P2 is `9245c57f4fa738ab69d6da494091073c8a489316789d6ba5686d60bb1b8d123c`.
The final P3 engine is `10b81ccff9ce7cf192d64f839500e6225c2b1a0b4dac48ee0e75fa1823fc04f8`.
Original harnesses and native binaries are hash-verified for every pair. The
production source snapshots are `artifacts/performance/m21-prepare-p1-source`
and `artifacts/performance/m21-prepare-p2-source`; the accepted source snapshot is
`artifacts/performance/m21-prepare-p3-source`. P1's `m21-prepare-final-*` filename
records an earlier qualification attempt, **not** the final accepted engine.

```sh
python3 tools/run-m15-foundations.py --baseline artifacts/performance/m21-start --current artifacts/performance/m21-prepare-p3 --prefix NEW
python3 tools/run-m21-preparation-companions.py --prefix NEW --stage lifecycle
python3 tools/run-m21-preparation-companions.py --prefix NEW --stage memory
python3 tools/run-m21-preparation-companions.py --prefix NEW --stage topology
python3 tools/run-m21-preparation-companions.py --prefix NEW --stage provider
python3 tools/run-m21-preparation-companions.py --prefix NEW --stage diagnostics
```

Each prefix must be fresh; existing evidence is never overwritten. The source
artifact, benchmark receipts and report generators distinguish shipping timing,
conditional instrumentation, isolated pilots and companion histories.
