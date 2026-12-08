# M21.4–M21.5: execution frames and JSON work

This macOS experiment retains the existing executor and JSON parser. The
candidate uses a concrete array for each existing `SqlRow` frame, reuses decoded
JSON header information, and converts an explicit JSON virtual-table root to
UTF-8 once. Public results remain independently owned. Larger query budgets and
JSON working sets are measured separately; they do not change the original 448
workloads or their default settings.

The starting engine is M21.2/P3, SHA-256
`10b81ccff9ce7cf192d64f839500e6225c2b1a0b4dac48ee0e75fa1823fc04f8`.
The final candidate is
`705d8ee3e8226dd371bb8a04bebad74739298f04c66d83df2bbc858cbea56de8`.
Both use the same six frozen benchmark drivers, native binaries and pinned
SQLite 3.54.0 source. Source snapshots, rejected engines and logs are under
`artifacts/performance/m21-*`; checked-in receipts are under `benchmarks/results/`.
Archive copies inherit the original environment metadata; the run manifests
record the actual measurement times and executable hashes.

## Original 448-scenario sweep

| Matched macOS observations | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: |
| P3 baseline, this session | 75 | 153 | 258 | 330 | 441 |
| Final execution/JSON candidate | 75 | 162 | 261 | 337 | 441 |

Counts are cumulative and require **both unrounded ratios** strictly below the
threshold. All 448 identities are measured. The [complete inventory](performance-m21-ej-full-scenarios.md)
and raw comparison (`benchmarks/results/m21-ej-full-summary.json`) retain
absolute native/managed times, allocations, both ratios and unfavorable rows.
The goals still require **79 more <1.2× passes and 100 more <1.6× passes**.
Historical P3 counts came from a different session and are not the matched
denominator for these gains.

| Representative original workload | Baseline slowdown, two observations | Candidate slowdown | Managed time change |
| --- | --- | --- | --- |
| Top-100 sort | 1.992 / 2.048× | 1.881 / 1.808× | −6.7 / −9.0% |
| Full join | 1.483 / 1.487× | 1.339 / 1.381× | −8.8 / −9.9% |
| Sliding median | 0.680 / 0.741× | 0.629 / 0.619× | −7.4 / −18.9% |
| JSON mutation | 1.897 / 1.878× | 1.829 / 1.836× | −4.4 / −3.5% |
| JSON tree execution | 1.458 / 1.442× | 1.433 / 1.383× | −3.6 / −3.8% |
| Filtered JSON key | 2.727 / 2.689× | 2.616 / 2.565× | −4.1 / −4.6% |

Native denominator movement and unrelated timing variation contribute to some
threshold changes. The counts are observations, not an attribution of every
gain to these source edits. Regression review retains all lost passes.
The [review](performance-m21-execution-json-review.md) lists all 13 original
repeated flags, every gained/lost threshold and follow-up dispositions. The
verified qualification receipt (`benchmarks/results/m21-execution-json-qualification.json`)
checks frozen source/native hashes, raw full/repeat/codec reports, test results
and the unchanged primitive sources. It retains later codec/native-denominator
flags as well; this is not a claim that every raw timing flag disappeared.

## Attribution and design comparison

SQLite's [`OP_Column`, `OP_ResultRow` and aggregate instructions](../../vendor/sqlite/source/src/vdbe.c)
address registers and cursor state directly. PumaDB already has prepared
operands, private reusable scan/join frames, projection registers, covering
aggregate inputs and streaming numeric windows. The remaining row-part interface
adds dispatch and, for enumeration, boxed enumerators. It also allows the C#
compiler to use a small single-element collection rather than an array.

The replacement is a single `RowPart[]` in
[`SqlRow`](../../src/PumaDB/Vm/SqlRow.cs). Existing consumers use array length and
indexing. Correlated preparation copies its short prefix vector once; execution
does not make a new prefix on each row. Trigger OLD/NEW metadata uses an exact
array instead of a list. This retires the interface representation rather than
adding another frame cache or executor.

The single-element array costs **8 B more** than the compiler's former small
collection. The ordinary join's private reused frames add only 16 B/execution;
the full outer join's retained rows add 16,400 B/execution. The rank window adds
16,384 B. These costs are explicit in the allocation receipts. No result-array
reuse, broader borrowed lifetime or internal batch is introduced. The earlier
root-array and separate-join counterexamples remain protected tests.

[`select.c::pushOntoSorter`](../../vendor/sqlite/source/src/select.c) rejects
losing LIMIT records before publishing them; `sqlite3VdbeSorterReset` retains
working allocation while cleaning up PMA workers/readers. PumaDB's
[`RecordSorter`](../../src/PumaDB/Storage/RecordSorter.cs) already reuses admitted
top-K survivor arrays, addresses projected keys through result cells, retains
its list capacity across block sorts, and uses stable sequence tie-breaking.
Full-sort direct keys remain appropriate: earlier full projected-key pilots
added comparison work. This pass measures those existing compact/top-K paths
and the 2/4/8 MiB budgets independently. It does not add a second retained heap
or repeat the rejected full-sort key mapping.

Grouped and correlated queries still pay for accumulator setup, bound expression
evaluation and required record decoding. DISTINCT/OR/IN still perform their
membership operations. General windows retain rows and perform ordering; the
numeric streaming path already avoids that store. A frame representation change
does not remove this algorithmic work.

The instrumented attribution (`benchmarks/results/m21-pipeline-attribution.json`)
contains 24 isolated workloads for each engine. These totals include validation,
warmups and timed iterations; they are **not** per-query timings or native VM
instruction equivalents. Before and after perform identical row admission,
decoding and sorting work:

| Workload | Owned output rows | Decoded fields | Sort comparisons |
| --- | ---: | ---: | ---: |
| Join | 20,992 | 114,830 | 0 |
| Full join | 85,444 | 342,298 | 0 |
| Group aggregate | 2,592 | 497,694 | 0 |
| Top-100 sort | 0 through the general owned-row counter; private survivors used | 497,694 | 601,425 |
| Correlated aggregate | 5,248 | 519,336 | 0 |
| Derived aggregate | 5,184 | 497,694 | 0 |
| DISTINCT | 165,888 | 165,918 | 0 |
| OR/IN | 15,633 | 47,496 | 0 |
| Rank window | 0 through that counter | 251,934 | 220,908 |
| Streaming frame window | 0 through that counter | 2,736 | 0 |
| Median expression | 321 | 1,972,254 | 0 |

Zero in an instrumented counter does not mean zero allocations or rows: fused
consumers and retained window inputs do not call the general output counter.
Actual allocations are measured separately in the uninstrumented harness.

## JSON ownership and traversal

SQLite's [`json.c`](../../vendor/sqlite/source/src/json.c) keeps four immutable
parse entries in statement auxiliary data, searches by pointer/content, and
walks JSONB byte offsets. PumaDB likewise keeps four entries in its existing
statement scope. Binary arguments remain views of their current immutable
input; text is fully parsed before lookup. The mutable editor owns its changes.

The candidate removes three repeated operations:

1. Object lookup and editing decode a label header once, then use its type,
   payload and next offset for comparison.
2. `JsonBinary.Render` returns the already validated next offset, like native
   `jsonTranslateBlobToText`. The parent no longer decodes a child header again
   after rendering it.
3. `JsonTableModule.FilterValues` shares the converted root bytes between path
   text and lookup. UTF-16 roots previously paid for two UTF-8 conversions.

There is no cached lookup result, alternative document graph or validation
deferral. Duplicate labels still choose the first matching member; escaped
labels, lazy JSONB error boundaries and text JSON validation keep their paths.

| Instrumented workload | Header reads before | Header reads after | Change |
| --- | ---: | ---: | ---: |
| Text extraction | 2,985,984 | 2,322,432 | −22.2% |
| Mutation | 10,616,832 | 6,801,408 | −35.9% |
| Patch | 6,967,296 | 5,806,080 | −16.7% |
| `json_each` | 88,128 | 72,576 | −17.6% |

Parsed bytes, cache hits and rendered node counts are identical. Header-read
reductions are attribution, not claimed elapsed-time reductions. Long changing
documents still spend substantial time in the existing scalar parser and output
ownership. The rejected vector parser has not been restored.

## Candidate history and explicit memory experiments

All pilot timings use two reversed before/after pairs. Original budgets and
full result checks remain intact. Failed build/test-fixture launches are retained
in `artifacts/`; they are not counted as successful qualification.

| Candidate | Disposition / evidence |
| --- | --- |
| E1: concrete `ArraySegment<RowPart>` | Superseded. Removes interface dispatch but grows each frame more than a direct array. 126-case receipt (`benchmarks/results/m21-e1-pipeline-summary.json`). |
| E2: direct arrays | Final layout candidate. Untiered top-100 −7.7/−11.2%, left join −7.9/−8.3%, full join −7.6/−9.1%, OR/IN −7.3/−7.1%. Receipt (`benchmarks/results/m21-e2-pipeline-summary.json`). |
| J1: header/offset/root reuse | Final JSON candidate. Mutation −4.0/−3.2%; array insertion −2.3/−2.8%, with smaller shared-path savings elsewhere. 88-case receipt (`benchmarks/results/m21-j1-json-summary.json`). |
| Parser initial buffer 4 KiB → 64 KiB | Rejected. Some long-root gains and fewer allocations for 16 KiB inputs, but no repeatable broad parse gain; 256 KiB inputs allocate about 7.9 MB more per 128-row execution. Companion receipt (`benchmarks/results/m21-json-capacity-pilot-manifest.json`). |
| Four/eight/sixteen parse entries × 2/4/8 MiB | Nonshipping experiment in the existing scope list. Strong rotating-document wins, but short unique inputs and budget-boundary churn regress. Initial complete matrix (`benchmarks/results/m21-json-cache-pilot-manifest.json`). |

The cache experiment separately charges entry/list capacity, owned input buffers,
parsed backing arrays and object overhead. Oversize entries bypass optional
retention. Four entries with a byte cap is a distinct policy from the original
four-entry uncapped-byte policy. The first matrix observes memory after the
first row; the follow-up pressure probe observes up to 32 rows and includes
live heap/RSS and reset cleanup. These are not added to the 448 population.

The initial eight-entry/2 MiB policy improves 16 KiB rotating-eight extraction
by **77–78%**, but short unique input slows **6–13%**. Sixteen entries/8 MiB
slows short unique input **23–33%**. Four 256 KiB documents exceed the 2 MiB
charged budget: extraction becomes approximately **six times the baseline
managed time**. This rejects a default change. A future opt-in policy would
need a demonstrated consumer and stronger admission economics before adding
public API settings and their maintenance burden.

The final budget companion keeps both the original 8,192-row wide fixture and
a separately named 2,048-row boundary fixture. It consumes every column, with
the same API loop on native and managed engines. These companion ratios include
native P/Invoke consumption and must not replace the C-batched primary ratios.

| Candidate companion, first observation | Budget | Complete time | SQLite slowdown | Spill bytes | Allocation/execution |
| --- | ---: | ---: | ---: | ---: | ---: |
| 2,048 wide rows, full sort | 2 MiB | 7.37 ms | 5.50× | 2,170,494 | 10,541,968 B |
| Same rows/order/output | 4 MiB | 1.48 ms | 1.11× | 0 | 1,592,992 B |
| Same rows/order/output | 8 MiB | 1.48 ms | 1.10× | 0 | 1,592,992 B |
| 8,192 wide rows, full sort | 2 MiB | 33.52 ms | 3.60× | 8,683,134 | 42,050,368 B |
| Same rows/order/output | 4 MiB | 26.34 ms | 2.52× | 8,683,134 | 42,081,696 B |
| Same rows/order/output | 8 MiB | 27.51 ms | 2.92× | 8,683,134 | 42,150,872 B |

The paired budget receipt (`benchmarks/results/m21-ej-sort-untiered-manifest.json`)
also retains LIMIT 3/100 at every budget. They never spill and their allocation
does not grow with the allowance. Existing survivor recycling therefore remains
the appropriate small-sort representation. Larger budgets are already explicitly
configurable; there is no justification here for a new default. SQLite has no
equivalent per-operator budget, so this is not an equal-budget native comparison.

The ownership histories (`benchmarks/results/m21-ej-owners-untiered-manifest.json`)
cover 1/8/64 connections × 1/4/32 active statements, plus four simultaneous
sorts at each allowance. In one candidate observation, 64 connections with 32
active statements each retain a 67.3 MB managed heap; reset reduces it to
44.4 MB and disposal to 5.1 MB. Every observed JSON cache releases its entries
on reset; native allocator use is zero after closing native owners. Four
simultaneous resident boundary sorts use a 22.4 MB live managed heap at 4 MiB
per operator, versus 9.8 MB with spilling at 2 MiB. Heap totals include unrelated
runtime/connection state, not just sorter payload. Sampled RSS stays below
110 MiB in that candidate process, well below the 2 GiB stop threshold.

The pressure replay (`benchmarks/results/m21-ej-cache-pressure-manifest.json`)
walks up to 32 rows outside timing to observe rotating cache residency rather
than only the first entry. Array capacity and shared backing ownership are
included. Fixed object/list overhead is an accounting estimate; heap/RSS are
separate observations, and no policy charge is presented as a hard process cap.

## Default-runtime variability

The initial E2 whole-family default-runtime run flagged rank/frame windows and
JSON mutation. Repetition did not reproduce a stable before/after direction.
An **identical E2/E2 binary** comparison itself reports rank +22.9/+10.8% and
frame +18.8/+8.6%. The short original family crosses tiering/OSR transitions;
native timing alone cannot explain these managed changes.

Keep the initial flags (`benchmarks/results/m21-e2-pipeline-default-summary.json`),
original-order repeat (`benchmarks/results/m21-e2-default-repeat-summary.json`)
and identical-binary control (`benchmarks/results/m21-e2-identical-default-summary.json`).
Isolated unchanged-workload default controls improve rank −12.0/−13.8% and
frame −9.3/−9.1%; they explain sensitivity and do not replace the original
population or restore lost threshold passes. Final common and lifecycle gates
remain separately recorded.

The final default common-control run also flags FTS4/5 writes. The
same-workload follow-up (`benchmarks/results/m21-ej-fts-default-repeat-review.json`)
has no repeated 5% time/ratio flags; the
identical-binary control (`benchmarks/results/m21-ej-fts-default-identical-review.json`)
shows up to a 25.9% managed-time change in the same write workload. Retain the
initial write flags and the one-sided 338% term outlier in the follow-up.

Long changing JSON is another default-runtime timing-sensitive case. The
original companion flags +25.8/+15.9%; an identical-binary companion moves
−44.4/−0.8%. A 16-execution history still has median flags +49.9/+8.0%, but
its raw samples expose two timing plateaus: the baseline's first three batches
take 54–72 ms, versus 29–33 ms later; the candidate takes 49–52 ms initially
and 28–32 ms later. Each batch allocates exactly 176,831,232 B and has 21–22
Gen0 collections. The medians straddle the default runtime's warmup/tiering
transition. **All seven samples remain included**; later samples are not used
to manufacture a replacement median or primary pass. Under the original
untiered policy, long changing extraction is effectively flat (+1.1/+0.8%),
at 4.50/4.09× native in this companion. This remains a performance target.
A separate 64-execution history (`benchmarks/results/m21-ej-json-unique-default-steady-manifest.json`)
lets both engines reach the later plateau before the measured medians: completed
managed time is **+0.02/+0.29%**, with identical allocation and native result
checks. This explains the transitional medians; it does not replace them. Its
3.54/4.12× native ratios still leave substantial long-document work to improve.

Final long-root companions improve completed UTF-8 root execution 14–16% and
UTF-16 big-endian roots 12–17% under the original runtime. Short controls have
no repeated time flag. Default big-endian long roots improve 15–18%; other
root timings and cold/first-row data remain in the
JSON receipts (`benchmarks/results/m21-ej-json-untiered-manifest.json`).

## Correctness and remaining targets

[`M21ExecutionJsonTests`](../../tests/PumaDB.Tests/M21ExecutionJsonTests.cs) adds
twelve cases covering correlated three-way/full/left joins, independent active
frames and retained outputs, first rows and late failure, mixed NULL/numeric/
text/BLOB keys and NOCASE order, grouped median, windows, DISTINCT/OR/IN and
INTERSECT, UTF-8/UTF-16 roots, duplicate/escaped labels, JSON5, deep paths,
subtypes, mutable input and malformed trailing text. Existing M17/M18 ownership
and callback tests and `QuerySpillTests` retain worker failure, true forced
spilling, top-K, subtype, custom-collation and root-array counterexamples.
The initial focused run passes **101 tests**. The final complete Release engine
suite passes **5,229 tests with 12 existing skips**; selected Debug coverage
passes **857 tests**. The full `SqliteFast` corpus passes **14,228 tests with
21 existing skips** on this same Release engine. The complete provider suite
passes **1,893 tests with 24 existing skips**. Its initial run found that the
reviewed-source ledger lacked both earlier M21.2 changes and this pass's changes;
all provider behavior tests already passed. The immutable M20 freeze remains
unchanged. The [review ledger](../../tests/PumaDB.Data.Sqlite.Tests/Reference/engine-changes-m20-features.json)
now records each changed source's before/after hash, reason and relevant tests;
the final provider rerun and static pinned-input verification pass.
A fixture-only failure used a BLOB as a
JSON array element; the corrected scratch query encodes it as text. No engine
error has been found by those new tests.

The final 28 common engine and 13 provider controls cover both original and
default runtime policies. Untiered engine and both provider sets have no
repeated 5% flag; the default FTS follow-up above resolves its initial flags.
Complete 63-workload lifecycle observations retain first prepare/row/completion
separately. Ten isolated original-workload cold follow-ups have no repeated
5% first-prepare or cold-completion flag. These companions explain the original
observations without replacing their counts. No established causal regression
in protected basic reading/writing was found.

Testing and measurement stayed on macOS. Recorded companion free-space samples
bottom at **24.7949%**; periodic samples do not establish an exact continuous
minimum. The end-of-M21 three-platform confirmation is still pending. M21.4
and M21.5 are complete; the overall 241/361 numerical goals remain open.

Remaining opportunities require attribution before implementation: reduce
general full-window row materialization, shorten correlated accumulator setup,
reduce scalar long-changing JSON parse/render cost, and revisit sorter PMA
record decode/encode copying. Existing top-K recycling and streaming windows
already solve their respective allocation problems. A larger working set is
useful only when its hit pattern and actual retained bytes justify it.
