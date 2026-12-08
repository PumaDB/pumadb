# M17 regression and runtime-history review

The production checkpoint under review is C12 `1a723f97`, compared with fixed
M16 C10 `3dba8898`. Inherited comparisons also retain their original C24,
pre-M16 and M15 controls. These are separate questions; an improvement against
an older engine does not establish a pass against the current control.

## Original 448 flags

The original C12 matrix (`docs/performance/performance-m17-c12-qualification-scenarios.md`)
retains seven repeated ratio flags and three repeated managed-time flags at the
existing >10% rule. Both pairs must flag; one-sided changes remain in raw data.

| Scenario | C12 slowdown × | Managed change % | Initial interpretation |
| --- | ---: | ---: | --- |
| Decimal affinity, UTF-8 | 1.075 / 1.171 | +10.8 / +7.7 | Ratio flag; full codec family follow-up required. |
| 3,000 B-tree inserts, FULL | 1.148 / 0.979 | +23.8 / −4.0 | Ratio flag; mixed managed direction, retain durability control. |
| Late Unicode tail, UTF-8/autocommit | 2.617 / 2.625 | +12.2 / +24.5 | Repeats earlier checkpoint behavior; GC/sample history and plan allocation need attribution. |
| Sparse parameter name/index | 0.382 / 0.357 | +4.7 / −2.2 | Ratio flag; native changes contribute. |
| Rare small FTS lookup | 3.313 / 3.480 | +28.1 / +24.6 | Managed increase; needs complete 49-case lookup repeat. |
| FTS merge step-16, NORMAL | 2.011 / 1.538 | +20.3 / −32.1 | Ratio flag; mixed managed direction, unequal completed-work endpoint remains labelled. |
| FTS merge step-none, NORMAL | 2.033 / 1.973 | +13.3 / +11.5 | Managed increase; complete merge family and sample-level work/GC review required. |

The prior C11 owned-cursor and long-tail/full-SQL flags do not recur in this
original C12 run. This is not permission to discard their earlier measurements.
The C12 source adds eight bytes per simple preparation. In both C12
late-Unicode pairs, three of seven control samples collect generation zero,
versus four of seven candidate samples. This moves the median from a sample
without a collection to one with a collection. The no-collection ranges overlap:
roughly 0.292–0.323 ms before and 0.287–0.311 ms after per 250 preparations.
Those subsets explain a mechanism; **the published medians and regression flags
remain unchanged**. A plan-layout ablation, not forced GC or filtering samples,
is the appropriate way to test the allocation contribution. C15's three-flag
SELECT-layout ablation does not save any bytes: SELECT objects remain 208 B.
The object-layout probe instead identifies the lexical scope's growth from
56 to 64 B. The first probe includes a 32 B reporting-object overhead per
10,000 instances; the corrected probe separates that reporting allocation.

The 187-case complete affected-family repeat (`docs/performance/performance-m17-c12-regression-repeat-scenarios.md`)
confirms the late-Unicode flag at **2.554/2.655×**, **+18.0/+28.6%** managed time.
The original rare-small and merge step-none flags do not repeat. New flags in
declared integer affinity and descending/deleted FTS remain in this follow-up;
neither is silently substituted for the original qualification. The full
126-case preparation/execution families also ran again in both runtimes.
The untiered repeat flags correlated-subquery execution at **2.731/2.784×**,
**+23.4/+24.0%** managed time. Its seven-sample batches cluster around either
0.65 or 0.82 ms; this is not the tail fixture's GC median crossover. The same
frozen C10 and C12 engines have each produced both regimes in complete-family
histories. Allocation stays 249,600 B/query. A causal attribution is still open;
neither unchanged allocations nor runtime-history variation waives the flag.

## Identical-image FTS investigation

All twelve C24-built and C10-built database images have identical SHA-256
digests. The corrected harness always executes the original fixture builder,
then substitutes the verified checkpointed image. This preserves writer,
allocation and compilation history. The earlier cache-hit pilot that skipped
fixture construction is excluded from acceptance and remains archived.

The valid full 52-case C12-versus-C24 shared-image families measure:

| Case | Untiered × | Default × | Managed change %, untiered / default |
| --- | ---: | ---: | ---: |
| Managed-written reverse LIMIT 1 | 0.830 / 0.797 | 0.826 / 0.830 | +3.4 / −0.3; +3.1 / +5.3 |
| Native-written reverse LIMIT 1 | 1.286 / 1.264 | 1.226 / 1.094 | +1.8 / −4.9; −8.0 / −13.4 |
| No-doclist-index reverse LIMIT 1 | 2.304 / 2.329 | 2.125 / 2.235 | −0.1 / +2.4; −3.7 / +1.1 |
| Complete phrase | 2.145 / 2.082 | 9.731 / 10.666 | −39.4 / −40.3; −32.7 / −39.8 |

The inherited +21–24% managed-written reverse increase is not reproduced here.
Five untiered and three default native-ratio flags remain in the full families,
including cold NEAR/AND/OR controls; no repeated >10% managed-time increase occurs
in either shared-image family. Both the
untiered (`docs/performance/performance-m17-c12-inherited-fts-images.md`) and
default (`docs/performance/performance-m17-c12-inherited-fts-images-default.md`) reports retain
all cases. File identity and zero timed GC alone do not prove the runtime cause.

The source diff's resident-leaf seek is explicitly forward-only. Reverse LIMIT 1
instead uses `Reverse`/`StartReversePage`, single-source stream selection and
shadow lookup setup. The completed 52-case I/O diagnostic (`docs/performance/performance-m17-c12-fts-io-io.md`)
finds unchanged reverse read counts: native-written 11 calls/41,060 B,
managed-written 26/102,500 B, and no-index 30/118,884 B. The corresponding native
counts are 9/36,864 B, 24/98,304 B and 28/114,688 B. Managed-written reverse
preparation is 19.7/18.8 µs versus C24's 18.7/21.9 µs. No preparation read/write
I/O is recorded in those cases; execution read/write I/O is 1.478/1.478 ms.
These clocks exclude locks, mappings, metadata and open/close. They do not
establish CPU percentages or explain all elapsed-time variation.

Complete phrase, NEAR and phrase-offset each read one fewer 4,096-byte page
than C24. Other recorded counters match. The byte-identical images and complete
family remain controls; diagnostic timing never replaces clean acceptance.
The earlier broad FTS compilation pilot remains rejected.

## Inherited query histories

The original 74-case default family, 20-case short control, 26-case long history
and separate JIT-counter family retain their original populations and warmups.
The long-history report (`docs/performance/performance-m17-c12-inherited-long-history.md`)
still shows clustered 10k at 5.425/5.562×, +36.8/+36.0% versus pre-M16 C6.
Materialization at 1k is 1.796/1.874× under that history, but
3.281/3.541× (+28.6/+30.5%) in the
original default family (`docs/performance/performance-m17-c12-inherited-original-default.md`).
Default clustered 10k is 6.644/13.067×. The full reports also retain derived,
indexed-join, top-K, composite and aggregate flags, not just these examples.

JIT counters show different previously compiled method populations even when
no compilation is observed inside a short timed execution. They do not measure
time spent executing Tier0 code. The single-file pipeline reversion is now
complete in both runtimes, with all 74 cases. It improves untiered materialization
at 1k by 4–5%, but clustered 10k is mixed (−1.1/+4.4%); composite and derived
10k regress 17–23%. Default clustered 10k is also mixed (−21.8/+2.4%). The
reversion is rejected and does not resolve the inherited regressions.
Increasing production warmups or selecting only the long-history observations
does not close the original default gates.

## Rejected pilots and attribution limits

C13 replaces the SELECT expression iterator with a stack enumerator, preserving
the same visit order. It saves 160–400 B per affected prepare but gives small,
inconsistent clean gains and default-family regressions. C14 optimizes just that
new enumerator at first compilation: generated `MoveNext` shrinks from 1,480 B
InstrumentedTier0 to 504 B FullOpts, but complete-family results still fail to
justify acceptance. Both are rejected; final correctness ran on restored C12.
Code size alone is not a measure of saved CPU time. The
validated disassembly inventory (`docs/performance/performance-m17-c12-codegen-validation.md`)
supersedes earlier parsed sizes and normalized-hash claims. Background JIT can
interleave headers, bodies and footers; incomplete listings are inconclusive.
The 1,480/504 B walker measurements pass the strict ARM64 check. Captured default
query histories contain multiple Tier0/Tier1/OSR versions. The pre-M16 stream
body is 7,496 B untiered versus 8,252 B in C12, and its instrumented Tier0 body
is 12,640 versus 14,420 B. These observations support further investigation;
they do not isolate the entire performance difference.

The numeric-cell removal ablation isolates roughly 4% untiered and 6–8% default
improvement for the numeric math fixture. It does not attribute the entire
larger checkpoint gain to this one change. Whole-family median/history flags
remain recorded. Untiered and default histories, first execution and repeated
execution are separate throughout the qualification.

C15 packs three SELECT facts into a byte but does not reduce object or complete
prepare allocation. It is rejected after the 362-case untiered and 170-case
default comparisons. C16 instead removes one reference slot from the lexical
scope while preserving copy-on-write columns. The corrected layout probe (`benchmarks/results/m17-object-layout-v2.json`)
confirms 64→56 B scopes and unchanged 208 B SELECT plans. The complete operation
saves 8 B for scalar prepares, 16 B for joins and 24 B for `json_each`.

C16 passes 3,783 engine and 13,611 parity tests, but is rejected on performance:
its full 170-case untiered comparison has no repeated >10% flags, while default
histories regress in preparation, query execution and concat. Untiered late-Unicode
autocommit remains **2.625/2.648×**, −3.1/+2.0% versus C12. Removing those eight
bytes does not restore the historical GC median. Exact pilot source, frozen
engines, both full-family comparisons and test receipts are retained; production
source and all eight maintained benchmark/test engines are restored to C12.

The original 448, all 22 integration populations, both lifecycle families,
39 work profiles, eight pager cases, inherited histories and follow-ups are
complete. Pager foreground/checkpoint counts and bytes match the fixed C10
control under unchanged NORMAL/FULL policies. Unexplained repeated increases
and numerical misses stay open in
[todo.md](../archive/todo-m0-m17-2026-10-21.md#m171--attribute-shared-costs-and-resolve-inherited-regression-risks).
