# M21 final integration and qualification

M21.11–M21.13 engineering qualification is complete on all three hosts. The
numerical performance gate remains open. Correctness, all original performance
populations, regression investigations and package consumers are verified,
including supplemental RTREE fault and FTS source confirmations. The shipping
engine remains `33d64bd8`; final-qualification fixes affect test profiles, worker
selection, bounded test deadlines and tooling, with no production code change.

## Performance outcome and numerical gates

The final macOS candidate reaches **166/448 below 1.2× and 271/448 below 1.6×**,
against a matched starting engine at **159 and 263**. The goals remain open:
**75 additional <1.2× passes and 90 additional <1.6× passes** are required to
reach 241 and 361. Engineering qualification and numerical success are separate.
No memory default was increased to obtain these counts.

| Same-host comparison | Measured / population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| macOS starting engine | 448 / 448 | 71 | 159 | 263 | 333 | 441 |
| macOS final engine | 448 / 448 | 76 | 166 | 271 | 340 | 441 |
| Windows starting engine | 447 / 448 | 72 | 112 | 221 | 307 | 442 |
| Windows final engine | 447 / 448 | 74 | 113 | 223 | 308 | 443 |
| Ubuntu starting engine | 448 / 448 | 50 | 103 | 195 | 239 | 427 |
| Ubuntu final engine | 448 / 448 | 54 | 114 | 194 | 237 | 428 |

All five counts are **cumulative**. Both unrounded independent managed/native
ratios must be strictly below each threshold. Each observation retains its
original workload, fixture, warmups, samples, result consumption and explicit
memory settings. Measurements use the established untiered runtime policy;
default-runtime, first-use, provider, async and memory diagnostics are separate.
Windows' unavailable native `HAS_MOVED` identity remains in its denominator,
without being treated as a pass or a slowdown. The [complete three-platform
inventory](performance-m21-final-inventory.md) and CSV (`benchmarks/results/m21-final-inventory.csv`)
retain all 1,344 host/identity slots, both absolute managed/native timings,
allocations, changes, unavailable status and every gained/lost pass.

The macOS disjoint bands are **76 / 90 / 105 / 69 / 101 / 7** for
<1, 1–<1.2, 1.2–<1.6, 1.6–<2, 2–<5 and ≥5×. Compared with the simultaneous
baseline, gained/lost passes are **8/3, 13/6, 11/3, 7/0 and 0/0** at the five
thresholds. All losses remain; follow-ups never substitute more favorable
observations. Historical M20 or intermediate M21 counts are not this baseline.

The following family counts use the same cumulative order, **<1 / <1.2 / <1.6 /
<2 / <5×**. They describe the final combined candidate, not attributed savings
from individual changes. Windows' storage population includes its unavailable
native capability.

| Family | Population | macOS | Windows | Ubuntu |
| --- | ---: | ---: | ---: | ---: |
| Primitive controls | 69 | 36/57/67/68/69 | 42/50/61/62/69 | 22/42/62/67/69 |
| Storage controls | 37 | 7/22/29/34/36 | 2/17/27/28/36 | 1/15/29/31/35 |
| Shared SQL preparation | 107 | 4/18/43/64/104 | 4/8/40/66/107 | 4/18/35/42/101 |
| Ordinary SQL and DML | 35 | 4/20/35/35/35 | 2/5/15/32/35 | 3/7/15/18/35 |
| Query and aggregate execution | 30 | 7/11/16/25/30 | 6/9/15/17/30 | 9/12/14/18/30 |
| JSON and scalar execution | 33 | 0/5/19/30/33 | 0/0/9/18/33 | 0/0/4/11/33 |
| Managed callbacks and API | 14 | 1/4/9/12/14 | 1/3/6/8/14 | 1/2/5/8/14 |
| RTREE | 10 | 2/3/5/9/10 | 1/1/2/6/10 | 0/1/2/2/10 |
| FTS reads | 62 | 14/14/19/31/62 | 14/14/25/40/61 | 14/14/15/22/60 |
| FTS writes and merge | 39 | 0/9/19/20/36 | 0/0/16/19/36 | 0/1/8/10/29 |
| Transfer and maintenance | 12 | 1/3/10/12/12 | 2/6/7/12/12 | 0/2/5/8/12 |

## What ships

The [combined implementation review](performance-m21-integration.md) reconciles
all 12 experiments, including rejected pilots and explicit ownership limits.
Against M21's starting source, the engine changes 33 files, adding 293 lines and
removing 120. There is no second parser/executor, generalized caching framework,
production experiment switch or provider/async implementation change.

Retained work reuses schema index membership and existing bound expressions,
uses concrete row-part vectors, removes repeated JSON traversal/conversion,
feeds packed FTS terms into the existing expression cursor, reuses bounded
prefix expansion, removes repeated merge-header work, embeds RTREE cache links,
and reuses the resident B-tree page proof when opening incremental BLOBs.
The semantic bridge, compact pending-posting model, extra reverse rowid array,
larger default sort/cache budgets and callback borrowing pilots were rejected
or deferred with their unfavorable evidence intact.

The subsequent **powersafe-overwrite policy change** matches SQLite's default
assumption on the native macOS/Windows/Linux disk VFS. It removes redundant FULL
WAL sector padding while retaining the FULL sync before publication. It does
not detect hardware behavior. Explicit `PowerSafeOverwrite=false` or an enabled
URI's `psow=0` retains conservative protection; custom VFS files must opt in.
Generic shared-owner byte-range locking retains its stronger contract. Normal
database SHARED locking already reuses the process's existing lock as SQLite does.

Some large macOS changes are consistent with those mechanisms: the 300-commit
FULL pager case improves **21.6/24.2%** to **1.089/1.039×**, ranked-window execution
improves **12.0/11.8%** to **1.299/1.292×**, and the JSON/RTREE families show smaller
shared-path savings. Other measured gains, such as unchanged primitive
conversion or same-size backup paths, cannot be attributed to new code merely
because their timings improved. Earlier component experiments supply the
causal evidence; the final inventory reports the combined observations.

## macOS regression review

The [loss-preserving review](performance-m21-final-macos-regression-review.md)
records every primary flag, later flag, identical-binary control, isolated
lifecycle and diagnostic build comparison. The [companion report](performance-m21-final-macos-companions.md)
contains all common engine/provider controls and memory histories.
The source identity check (`artifacts/m21-final/source-comparison-review.json`)
verifies all 303 frozen production inputs and the 18 unchanged Core/Values files.
The final source audit (`benchmarks/results/m21-final-source-audit.json`)
joins all 342 production inputs across the core engine, provider and async
library, and enumerates the eight previously frozen test/tool files changed after that freeze.

| Original repeated >5% flag | Primary managed-time change | Follow-up and source assessment |
| --- | ---: | --- |
| Alternating wide-record encode | +16.23/−0.87% | Ratio flags in the primary pair; complete-family repeat is +25.31/−8.81%. Primitive source and driver are unchanged. |
| Constant wide-record encode | +23.79/+21.99% | Complete-family repeat is +23.24/−17.19%. Core/Values source is unchanged; no modified execution/JSON/FTS path runs here. |
| Decimal UTF-8 affinity | +8.06/+17.79% | Repeat is −18.89/+11.75%; identical-current binaries themselves show +13.7/+8.3%. No affinity implementation changed. |
| Owned B-tree scan | +12.60/+2.50% | Repeat is −1.01/+6.87%, with a persistent native-ratio flag. Identical-current scans show +15.0/+6.3%. The scan implementation is unchanged; the BLOB bookmark and open-time PSOW changes do not add work to its timed scan. |
| Small rare FTS lookup | +1.27/0.00% | Primary ratio-only increase comes from a shorter native denominator. Repeat is +1.49/+54.19%, not a repeated loss. |
| Resume native FTS merge, NORMAL | +25.73/+17.77% | Complete-family repeat improves 13.89/12.58%; raw seven-sample I/O/merge histories remain. |
| Resident generated transfer | +44.80/+7.78% | Complete-family repeat is +2.79/+5.42%; isolated repeat is +1.8/−3.0%. Later stored/no-index transfer flags also lose their repeated flag in unchanged-workload isolation. |

The family repeat introduced additional short codec, scan and FTS flags; these
are listed, not discarded. Identical binaries reproduce several of them.
`common-desc-column` and `phrase-cold` initially retained short-case increases
after narrowing the family. Diagnostic-only FTS-read and row-layout ablations,
a rebuilt-current control, and fresh processes containing one original SQL
separated source effects from family/build history. The single reverse lookup
is −14.85/+3.30% for final versus starting source; its row-layout ablation is
−12.82/+9.38%. The single cold phrase is +2.35/−0.19%. Neither shows a repeated
time/ratio flag in those final controls. The rebuilt-identical-source control
itself flags the phrase at +8.4/+8.4%. These observations do not establish a
causal loss, and none replaces the primary inventory. All diagnostic source
trees, including failed ablation-build attempts, remain outside production.

Both runtime policies include **28 common engine controls and 13 common provider
controls**. The untiered sets have no repeated >5% flag. Default controls flag
FTS4 changing updates (+10.14/+84.02%) and provider indexed-read native ratios
(managed +2.33/−0.22%). The unchanged FTS repeat is −20.67/+0.06%; the provider
repeat has no repeated flag. Identical provider binaries also flag different
write/commit cases. No established causal ordinary point/indexed read/write
regression was found; this is not a claim that every timing stayed unchanged.

All nine lost macOS <1.2/<1.6 threshold passes remain visible. Besides the wide
record, they include a one-sided 3,000-commit FULL outlier, the conservative
300-commit FULL control, primary-key lookup, FULL batch insert, window callback,
FTS snippet, VACUUM and overflow transfer. The primary-key and callback managed
times are stable or lower while a short native denominator crosses the boundary.
VACUUM improves managed time by 14.1/13.6% but still loses its <1.6 pass because
native time improves more. The FULL tails do not repeat in both observations;
the conservative policy control retains the original I/O behavior. A ratio
crossing alone is not proof of added C# work.

## Windows confirmation and regression review

The [Windows primary inventory](performance-m21-final-windows-v2-full-scenarios.md)
retains 447 measurements plus the unavailable capability. Its disjoint bands are
**74 / 39 / 110 / 85 / 135 / 4**, plus one unavailable identity. Gained/lost
passes are **4/2, 3/2, 8/6, 6/5 and 1/0** at the five thresholds. All fifteen
lost passes remain; changes are measured against this Windows baseline only.

The [Windows regression evidence](performance-m21-final-windows-regression-review.md)
and [companions](performance-m21-final-windows-companions.md) retain three primary
repeated ratio flags: UTF-8 point-query preparation, NORMAL batch insert and the
request-1 NORMAL FTS merge. None has a repeated >5% managed-time increase. Every
lost threshold and the one-sided pager, scan, index-build and FTS outliers remain
in the review. All three primary flags clear in the matched affected-family
repeat. That repeat covers 207 original identities; identical-current controls
retain their own unfavorable observations.

Untiered common engine controls have no repeated >5% flags. Two untiered provider
commit ratio flags accompany stable managed times and do not repeat in either
the matched or identical-provider confirmation. Default-runtime NORMAL/FULL
batch inserts do retain time flags in the matched repeat; identical-current
binaries also flag both workloads. Allocations remain 27,720 bytes per NORMAL
batch with no timed GC, while default managed samples are roughly 2–3 ms versus
about 1 ms untiered and include a repeated roughly 13 ms transition tail.
Eight original-workload isolation series cover matched and identical engines,
both durability modes and both runtime policies. Default NORMAL changes
−5.48/+10.15% and FULL +1.90/−17.73%; untiered NORMAL changes −6.82/+1.33%
and FULL +21.07/+2.07%. No matched isolation has a repeated time/ratio flag.
Identical-current NORMAL still flags +22.00/+13.95% under the default runtime
and +6.26/+10.02% untiered. These are timing-history limits, not removed samples.
The insert source review (`artifacts/m21-final/windows-insert-source-review.json`)
verifies unchanged registered-insert, record-codec and B-tree append bodies.
The NORMAL append/commit path adds no per-row work; the changed open-time PSOW
sector choice happens outside the timed region. A tier-transition explanation
for the default tails is an inference, not a trace-proven attribution.

The later FTS default-insert flag (+10.12/+8.84%) improves −1.96/−11.59% in
the original-workload isolation; identical-current changes −7.87/+1.22%.
Allocation rises about 0.12%, and all raw GC pauses, WAL bytes, merge steps,
segment counts and result checks remain. Mixed lifecycle histories introduce
additional first-use/warm flags, including sliding percentile execution. Its
isolated repeat is −53.60/+29.19%; identical-current is +1.43/−22.76%.
Nineteen runtime/SQL combinations (18 distinct SQL workloads) cover those histories
without extra warmups or forced GC. Default DISTINCT median initially changes
+5.38/+16.52%, then +2.59/+15.15% in the matched repeat. Its identical-current
control is +7.44/−5.84%. The existing diagnostic row-layout ablation versus the
rebuilt candidate gives +5.18/−1.12%; rebuilt-current versus the host candidate
gives −0.72/−1.48%. The source check verifies unchanged aggregate/DISTINCT/percentile
implementations, while acknowledging the changed common row representation.
The observations do not establish a repeated causal row-layout loss. The
remaining default-runtime direction and large one-sided JSON/percentile tails
stay visible as future attribution targets, not claimed improvements. Original
untiered DISTINCT-median execution improves 0.37/2.70% to 0.839/0.865×.

No established causal ordinary point/indexed read/write regression was found.
This conclusion combines original, repeated, isolated and identical controls;
it does not declare every default-runtime history stable or discard lost passes.

## Ubuntu confirmation and regression review

The [Ubuntu primary inventory](performance-m21-final-linux-v1-full-scenarios.md)
contains all 448 identities. Its disjoint bands are **54 / 60 / 80 / 43 / 191 /
20**. Gained/lost passes are **5/1, 12/1, 6/7, 3/5 and 4/3** at the five
thresholds. The net gains below 1×, 1.2× and 5× coexist with net losses of one
below 1.6× and two below 2×. These results use the dedicated Ubuntu VM's matched
baseline; macOS observations are not substituted.

The [regression evidence](performance-m21-final-linux-regression-review.md)
retains 25 primary repeated >5% time-or-ratio flags, seven >10% flags and one
>30% flag. The latter is the column-detail NORMAL FTS merge: managed time changes
**+2.47/−17.27%**, while native time falls **29.22/38.05%**, producing a
**44.78/33.55%** ratio increase. The source and raw-sample review (`artifacts/m21-final/linux-merge-source-review.json`)
verifies unchanged native-created fixtures, native helper and pinned SQLite,
matching result checksums and unchanged within-engine steps, segments, index
bytes and WAL bytes. The C# change removes repeated term/header work, analogous
to SQLite's existing `bTermWritten` state. This explains which work changed and
the ratio's arithmetic; it does not establish the cause of native I/O variability.

The sustained unaffected-index update initially changes **+16.18/+14.56%** in
managed time, with unchanged 2,952-byte allocation per 131,072-update batch and
no timed GC. The common untiered control changes **−7.50/+14.38%**. The
update source review (`artifacts/m21-final/linux-update-source-review.json`)
verifies unchanged registered-update, index-dependency, record and overwrite
paths. Like SQLite's `aToOpen`/`aRegIdx` logic, preparation already omits the
unaffected index; this timed registered path does not construct the changed
`SqlRow` representation. Source identity alone cannot rule out JIT/build-history
effects, so the investigation also captures generated code and preserves fresh
original-workload controls.

The 27-case matched family repeat clears the NORMAL pager-commit and trigger
flags but retains short/sustained unaffected-index updates and nullable-column
DDL, and introduces a 32-byte BLOB-write flag. Identical-current families vary
by as much as +24.75% for BLOB writes and −13.89% for sustained updates. A
nonshipping driver then selects each original case before fixture creation,
preserving every operation, four warmups, seven samples, BEGIN/COMMIT boundary,
result check and native integrity check. No primary driver or engine is replaced.

| Protected Linux control | First matched isolation, managed-time change | Further evidence |
| --- | ---: | --- |
| Unaffected-index update, 1,024 operations | +7.55/−29.99% | Identical-current isolation itself flags +23.50/+11.43%. |
| Unaffected-index update, 131,072 operations | +8.24/+7.76% | Fresh matched repeat is −8.77/+0.33%; identical repeat is −3.98/+11.95%. The original increases remain. |
| 32-byte writes in a 64 KiB BLOB | −4.46/−1.62% | Identical-current isolation flags +42.34/+15.86%. The write/refresh source bodies (`artifacts/m21-final/linux-maintenance-source-review.json`) are unchanged; the changed open-time lookup is outside this timer. |
| Add nullable columns, 128-row table | +2.06/−0.39% | No repeated time/ratio flag in matched isolation; identical time is +7.52/+0.66%. |

The x64 listing comparison (`benchmarks/results/m21-final-linux-write-codegen-comparison.json`)
retains 39 complete FullOpts bodies. After replacing canonical process addresses,
28 listings match exactly, including the 4,906-byte registered-update body,
132-byte register evaluator, 241-byte stored-record encoder and 307-byte table
upsert. Other differences include the explicit PSOW constructor/setup work,
WAL boolean-field offsets, exception-string tokens and process stack cookies.
Field offsets and constants remain in the comparison. This is a bounded listing
review, not proof of whole-program machine-code equivalence or a CPU profile.
Together with the unchanged allocations, native-checked results, mixed
matched/identical timings and fresh repeat, it does not establish an added
per-row work regression. Runtime/build/VM history remains a performance target;
the unfavorable original and isolated observations are not erased.

All seven filtered FTS lookup cases, including every primary >10% lookup flag,
have no repeated >5% flag in either matched or identical-current confirmation.
The column-detail merge flag also clears. A later merge control introduces
managed-time increases of +60.89/+37.48% for request-1 and +13.13/+17.60% for
request-16; its identical-current controls have no repeated flag. The
[separate VFS attribution](performance-m21-final-linux-merge-io.md) preserves
the original work and all samples with instrumentation enabled: before/after
read/write byte and call medians match, including one WAL-header sync and one
directory sync per request. SQLite's `walFrames` likewise synchronizes a new
header in NORMAL mode; removing that sync would change durability.

One later instrumented request-16 observation takes 24.51 ms, with 20.39 ms in
measured VFS operations and a 2.60 ms median paired residual; its baseline
residual is also 2.61 ms. Other histories retain smaller residual increases and
decreases. The counters identify substantial I/O latency variation without
establishing a production speedup or exact CPU cost. No instrumented ratio or
elapsed-minus-I/O result replaces the uninstrumented measurements. The primary
FTS4 NORMAL batch ratio flag similarly accompanies flat managed time
(+0.00/+0.36%) and a shorter native denominator.

The lost passes include nullable-column DDL, the column-detail merge, scalar/JSON
execution, two callback controls, resumed merge, median table scan, owned record
decoding, NORMAL commits, resident pager access, date parsing, VACUUM, owned
B-tree scanning and two FTS write controls. Several have stable or improving
managed times with a shorter native denominator; the scalar family also contains
one-sided 25–31% tails. Every identity and both observations remain in the review.

Untiered common engine and provider populations have no repeated >5% flags.
Default controls flag aggregate preparation and two provider native ratios.
Neither runtime has a repeated >30% first-prepare, first-completion or warm
lifecycle flag, and no memory history has a >30% maximum-live-heap increase.
The [companion report](performance-m21-final-linux-companions.md) preserves lower
threshold flags and large one-sided tails as well.

The default aggregate-preparation flag and the two original provider flags do
not repeat. A later provider indexed-update ratio flag accompanies +8.52/+2.99%
managed time; identical provider binaries independently flag first-point
preparation (+11.91/+17.85%) and FULL batches (+25.48/+25.26%). Eight original
runtime/SQL combinations run as matched and identical isolated lifecycles.
Matched first preparation/completion has no repeated >5% managed-time flag.
Default warm numeric execution (+29.78/+17.37%) and DISTINCT median
(+7.93/+5.17%) retain directions below Linux's >30% investigation floor and
remain explicit future attribution targets. Their observations are not relabelled
as improvements or proof of stable timing in every default-runtime history.
No established causal ordinary point/indexed read/write loss was found in the
completed source, generated-code and protected-control investigation.

## Common operations across platforms

These are the separate common-control observations under the established untiered
policy. They preserve both ratios and do not replace the corresponding primary
448 rows. Both runtime policies and every before/after timing remain in each
host's companion report. Different processors, filesystems and VM scheduling
mean these columns are not a controlled comparison of operating systems.

| Common untiered scenario | macOS ratios | Windows ratios | Ubuntu ratios |
| --- | ---: | ---: | ---: |
| prepare_finalize / NORMAL | 1.162 / 1.143× | 1.219 / 1.287× | 1.035 / 1.019× |
| prepared_primary_key_lookup / NORMAL | 1.120 / 1.144× | 1.373 / 1.337× | 1.537 / 1.900× |
| batched_insert / NORMAL | 1.228 / 1.265× | 1.243 / 1.238× | 1.368 / 1.299× |
| batched_insert / FULL | 1.262 / 1.246× | 1.197 / 1.114× | 1.151 / 1.340× |
| single_insert_commits / NORMAL | 1.217 / 1.215× | 1.799 / 1.909× | 1.391 / 1.579× |
| single_insert_commits / FULL | 1.077 / 1.092× | 1.170 / 1.193× | 1.068 / 1.112× |
| indexed_update_same_rowid / NORMAL | 1.119 / 1.126× | 1.867 / 1.873× | 2.689 / 2.636× |
| indexed_update_changed_rowid / NORMAL | 1.222 / 1.242× | 1.820 / 1.814× | 2.280 / 2.319× |
| update_with_unaffected_index / NORMAL | 1.309 / 1.288× | 2.676 / 2.685× | 2.546 / 2.821× |
| scan / execute | 0.742 / 0.778× | 1.164 / 1.167× | 0.999 / 1.000× |

## Runtime history and first use

The established 448 protocol disables tiered compilation. That is a measurement
policy, not a promise that short default-runtime applications see those ratios.
For example, the separate macOS point-read control is **1.120/1.144×** untiered
but **4.989/4.773×** with the default runtime and its original short warmup.
Default prepare/finalize is **6.956/6.684×**. Startup, tier promotion and OSR are
material remaining costs, even when final-source before/after changes are small.

The same common controls under the default runtime illustrate that this effect
varies by workload; tiering can also improve sustained indexed writes. These
are the original companion histories, including their unfavorable observations.

| Default-runtime control | macOS ratios | Windows ratios | Ubuntu ratios |
| --- | ---: | ---: | ---: |
| prepare_finalize / NORMAL | 6.956 / 6.684× | 7.635 / 7.619× | 5.942 / 5.215× |
| prepared_primary_key_lookup / NORMAL | 4.989 / 4.773× | 6.368 / 6.278× | 5.097 / 4.888× |
| indexed_update_same_rowid / NORMAL | 1.005 / 0.977× | 1.283 / 1.243× | 1.332 / 1.328× |
| scan / execute | 2.612 / 2.591× | 3.484 / 3.464× | 2.627 / 2.600× |
| aggregate / prepare | 13.444 / 13.359× | 13.153 / 13.891× | 14.789 / 15.251× |

Each runtime repeats 63 SQL lifecycle workloads: first preparation, first full
execution, and 126 warm prepare/execute phases. The mixed default-family series
has large formatting/JSON/window changes; identical binaries also produce large
default-history flags. Twenty-six isolated original SQL controls retain the same
SQL, operation count, warmups, seven samples and GC policy, with no added warmup
or discarded pause. None has a repeated >5% managed-time increase in first
prepare, first completion or either warm phase. Native-ratio-only flags remain
recorded separately; isolation does not make cold JIT costs disappear.

The isolated default window-frame execution improves 10.4/9.0%; sliding median
improves 2.2/3.2%; formatting-real changes +1.4/+1.8%. JSON text extraction still
has a one-sided +33.8% observation and JSONB mutation +26.4%; those observations
remain. The final tests establish behavior and rule out a repeatable source
regression in these controls, not deterministic timing under arbitrary histories.

## Memory and ownership

Defaults remain 128 pages for low-level `PagerOptions`, 483 pages for the SQL
connection initializer, 2 MiB per query operator, 1 MiB undo/estimated FTS pending
charges, 8 MiB/128 entries for completed FTS reads, the existing RTREE charge
formula and four JSON cache entries. Charges omit some object/pool/active-borrower
costs; they are not a total connection or RSS cap. JSON retention is entry-bounded,
not byte-bounded. A concrete single-source row vector adds 8 B while removing
interface iteration and boxing; that cost is retained in the allocation results.

The 54-process macOS diagnostic repeats 18 ownership/pressure histories with
1/8/64 connections, concurrent statements, FTS borrowing/rotation/pending work,
RTREE/BLOB locality, rollback/error paths and disposal. At 64 normal-budget
connections, maximum observed live managed heap rises from **442.57 to 462.26 MiB**
(about 4.45%); pager charges remain identical. Disposed heap is **36.502/36.501 MiB**,
with all measured engine owner charges released. Native allocator high-water is
103.24 MiB for its corresponding history, which is not directly comparable to
whole-process managed heap or RSS. Pressure reduces live heap but causes more
allocation over the complete history. The per-profile table retains increases,
sampled peaks and residual pooled/runtime memory; no claim of zero memory cost
or an exact high-water mark is made.

Each host repeats all 18 histories. The 64-owner comparison below uses the same
normal-budget history; all 54 processes per host release their measured engine
charges after disposal. Sampled peaks can miss short-lived allocations, and the
managed and native columns measure different memory scopes.

| Host | 64-owner live heap, starting / current MiB | Disposed heap MiB | Sampled current RSS MiB | Native allocator peak MiB |
| --- | ---: | ---: | ---: | ---: |
| macos | 442.567 / 462.264 | 36.502 / 36.501 | 342.469 | 103.241 |
| windows | 226.459 / 226.401 | 36.683 / 36.682 | 329.359 | 94.657 |
| linux | 226.263 / 226.216 | 19.487 / 19.487 | 339.402 | 94.642 |

## Provider and async populations

The separate 42-case macOS provider population has cumulative counts
**16/21/26/31/38** against Microsoft's stock bundle and **15/19/25/31/38** against
the matched native build. These are current-provider/native ratios, not added
engine passes or before/after optimization claims. Direct PumaDB comparisons
exist for 32 cases; ten provider-only contracts remain explicitly unavailable
for that direct comparison. Unpooled file open, schema-table construction,
small random overflow-BLOB writes and small-page backup remain >5× in both
provider reference profiles. First provider open+SELECT takes about **98 ms**,
against **18–23 ms** for Microsoft and **83 ms** for direct PumaDB.

The eight async checks compare PumaDB.Async with synchronous PumaDB, not SQLite.
One tiny prepared read costs **14.28–15.06×**, roughly 4–5 µs per dispatched call;
a 128-row prepared read costs **1.27–1.36×**, a 1,024-row materialized scan
**1.13–1.17×**, and the CPU-heavy aggregate **0.93–1.04×**. Streaming one row at a
time remains **2.87–2.99×**. These expected ownership/queueing costs stay outside
the synchronous performance goals. Raw latency/allocation samples and all eight
ratios are in the companion report.

Windows' separate provider counts are **12/17/25/30/38** against the stock
bundle and **10/14/24/30/38** against matched native SQLite. Pooled file open
remains **36.16/37.01×** stock and **28.89/29.64×** matched: about 11.4 µs versus
0.3–0.4 µs. This predates M21 and retains file-identity validation; Windows opens,
queries and closes a metadata handle for that check, unlike the reference pool
fast path. It is a separate provider contract/performance target, not a new
engine regression or cold-open result. The [M20 source assessment](performance-m20-provider-completion.md)
records that distinction. Windows first provider open+SELECT is about 163–165 ms
versus 28–32 ms for Microsoft and 138–140 ms for direct PumaDB. Its tiny async
prepared read is 13.93–14.46× synchronous (about 7.4–7.5 µs), the 128-row check
1.56–1.63×, streaming 2.55–2.76×, and commit/checkpoint 1.05–1.10×.

Ubuntu's separate provider counts are **13/19/24/27/36** against stock and
**13/17/21/25/36** against matched native SQLite. First provider open+SELECT
takes **443–457 ms** versus **102–109 ms** for Microsoft. The
[Ubuntu companion report](performance-m21-final-linux-companions.md) retains all
42 contracts, direct-layer comparisons, allocations and cold-open observations.
The following eight ratios compare async with synchronous PumaDB only. VM
latency varies noticeably between observations; neither observation is discarded.

| Async / sync case | macOS | Windows | Ubuntu |
| --- | ---: | ---: | ---: |
| prepared-read-1 | 15.057 / 14.282× | 14.455 / 13.928× | 13.018 / 14.745× |
| prepared-read-128 | 1.357 / 1.272× | 1.630 / 1.559× | 0.933 / 1.412× |
| query-scan-1024 | 1.166 / 1.133× | 1.217 / 1.206× | 1.523 / 1.260× |
| stream-scan-1024 | 2.987 / 2.868× | 2.551 / 2.759× | 1.337 / 1.724× |
| cpu-aggregate-65536 | 1.039 / 0.927× | 1.002 / 0.993× | 0.923 / 0.975× |
| blob-read-1MiB | 1.424 / 1.496× | 1.724 / 1.652× | 1.728 / 1.754× |
| commit-checkpoint-normal | 1.373 / 1.371× | 1.074 / 1.051× | 1.552 / 1.098× |
| commit-checkpoint-full | 1.277 / 1.259× | 1.079 / 1.103× | 1.248 / 1.595× |

## Correctness, deployment and reproduction

The [correctness inventory](../testing/m21-final-correctness.md) joins public test
identities with the full selected source populations and enumerates exclusions.
All three hosts' Release and Debug builds pass the applicable engine, provider,
ordinary parity, samples and async suites, plus the corrected affected
public-corpus/fault population. The selection
contains **49 whole source files / 39,093 owners**, plus **430 supplemental
equivalent owners**, per configuration. These overlap ordinary suites and must
not be summed into a unique-corpus total. It is not a rerun of all SQLite tests.
Coverage review added the complete `rtree3.test` allocation/resource-fault source:
its one NUnit owner verifies the original native loops and all four managed
NORMAL/FULL original/auxiliary populations. All three hosts pass both builds;
Linux executes it after the original timing and package stages.
Full abandoned-writer campaigns retain 1,023 independent process cuts per engine
and durability mode, alongside unchanged crash-encoding assertions.

Qualification found a stale test-profile assumption: three historical WAL
schedules expected conservative physical frame padding after the shipping VFS
adopted SQLite's PSOW default. They now explicitly choose PSOW off while retaining
every original assertion. New native-backed default/on/off controls cover the
shipping policy. The remote checkouts also needed 601 hash-verified historical
audit inputs, including two transitive FTS expression captures. These are test
integrity inputs, not execution credit for the current engine. All failed receipts
are preserved; no engine correctness fix was required.

The final worker audit also found that the RTREE Python supervisor froze a
Release worker when invoked from Debug NUnit. It now uses the parent test's
explicit worker configuration, and fresh captures assert and record the actual
engine hash. A new fast regression test checks the frozen worker in both builds.
The original macOS/Windows captures remain as Release-worker evidence and
receive no Debug credit. All six Debug sources pass on all three hosts with
the correction; Linux installed the corrected launcher before its Debug RTREE
group. Selected query/FTS/storage/fault launchers already used
the correct configuration. This changes test execution, not the benchmark engine.

Linux Debug's FTS/BLOB group exposed a separate harness limit: the original
10,000-document `fts5rowid` insert makes 20,000 Tcl callbacks and reached the
10-second SQL watchdog. Its 58 owners inherited the two interrupted schedules.
The source-specific allowance is now 60 seconds, within its unchanged 600-second
full-source deadline. All input rows, callbacks and assertions remain. All three
hosts have confirmed all 58 owners in both configurations. Linux also passes the
entire repeated 4,326-owner Debug group, preserving the failed receipt without
final execution credit. No engine or timing policy changed.

Windows explicitly excludes 1,186 public storage owners per configuration:
1,016 `pager1`, 96 `wal2` and 74 `walro` owners from original non-Windows source
branches. Its other platform exclusions cover POSIX permissions/interop and a
Unix provider permission fixture. The 164 shared public query/JSON exclusions
retain their independent semantic owners and architecture/legacy reasons.
The correctness inventory records every identity; no excluded owner is counted
as passed. All 430 supplemental owners pass in both configurations.

The package checks use an isolated local feed with the existing preview version,
never a published replacement. All three hosts' package-based JIT, trimming,
single-file provider publishing, NativeAOT provider/core consumers and the async
package consumer pass. The deployment audit (`benchmarks/results/m21-final-deployment.json`)
verifies consumer logs, source/assembly/package hashes and all collected guards,
including failed attempts. Minimum recorded free space is 23.42% on macOS and
22.32% on Windows and 33.64% in the Ubuntu VM. The separately observed backing
volume remains above 40%; final performance confirmations use the same guard.

The [reproduction guide](../testing/m21-final-reproduction.md) records source,
engine/native/package hashes, commands, source selections, retries and receipt
paths. Performance runs are serial on each host and separated from tests/builds.
Disk guards enforce a 21% stop threshold with a 5 GiB margin to protect the
required 20% reserve. The Ubuntu VM backing volume is monitored separately.

## Remaining optimization targets

The largest default-policy opportunities remain shared SQL preparation, cold
FTS iteration/positioning and pending FTS writes. The measured pending-store
prototype cannot yet reclaim pinned undo state within its budget or produce
complete native-compatible segments; shipping a second partial representation
would add complexity without establishing a complete-consumer gain. A coherent
replacement must solve that ownership/flush problem first.

Reduce remaining preparation walks inside the existing semantic/planning path.
The rejected bridge does not justify a second parser. Keep JSON virtual setup
separate from traversal: macOS `json_each`, `json_tree` and filtered-key prepare
still exceed 5×. FTS5 insert/delete/update batches remain roughly 6–7×. Generic
shared-owner churn remains about 56× because it exercises a stronger generic
lock contract; that is not the production point-read lock path.

Further BLOB/backup work should reduce prevalidation, private undo and full-copy
I/O while retaining corruption and pre-write failure contracts. Large RTREE
working sets may justify an explicit budget, but increasing the default does
not help the original no-eviction cases. Continue measuring first use and
default-runtime transitions alongside warm throughput. The remaining numerical
gap is substantial and cannot be closed by relabelling microbenchmark controls,
rounding ratios or substituting larger-memory companion results.

In the final macOS inventory, preparation contributes **64** remaining ≥1.6×
cases, FTS reads **43**, and FTS writes/merge **20**. Ordinary SQL/DML contributes
none: all 35 of those original controls are below 1.6× in both observations.
As arithmetic sensitivity only, a uniform 20% managed-time reduction with native
times fixed would give **251 below 1.2× / 340 below 1.6×**; 25% would give
**271/357**. This is not a predicted optimization. It shows why isolated
micro-optimizations or cache-budget changes cannot credibly promise the remaining
goal without broader measured work reduction.
