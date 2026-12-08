# Round 27: record codecs, text conversion and ownership costs

Updated 2026-10-15. Local macOS arm64, .NET 10 Release, untiered JIT.
**1,341 tests pass. The overall 1.2× target remains open.**

Dense and alternating 143-column record decoding now approach or beat native
SQLite. Their encoding improves substantially but still takes about twice native
time. Opposite-endian UTF-16 conversion improves, especially for longer inputs.
String preparation avoids a redundant whole-input byte count. No M4 production
change or long UTF-8 tail shortcut survived the regression checks.

All slowdown ratios are **managed median / pinned SQLite 3.54.0 native median**;
lower is better. Ratios from different layers must not be added. The tables below
include all **179 primary scenarios**, their available repeats, and fresh R26
controls. The [current status](performance-status.md) is the shorter overview.

## Results and retained changes

The percentages here compare managed medians against the R26 engine using the
same expanded harness, in the matched repeat. They are not calculated by dividing
ratios from different native samples.

| Scenario | R27 slowdown, primary / repeat | Managed time change vs fresh R26 control |
| --- | --- | --- |
| Dense 143-column encode | 1.94× / 2.03× | −19.1% |
| Alternating NULL/numeric 143-column encode | 2.08× / 2.18× | −16.7% |
| Dense 143-column decode | 0.99× / 0.98× | −42.9% |
| Alternating NULL/numeric 143-column decode | 0.84× / 0.85× | −37.0% |
| Mixed-width 143-column encode / decode | 1.82–1.94× / 1.01× | −10.1% / −37.6% |
| Original NULL-heavy 143-column encode / decode | 0.79–0.83× / 0.92–0.95× | Original fixture retained; small decode variation remains |
| Opposite-endian mixed / ASCII / dense UTF-16 | 1.16–1.20× / 0.77–0.79× / 1.31–1.33× | −19.4% / −28.8% / −26.7% |
| Long opposite-endian UTF-16 | 0.98× | −64.2% |
| Short native-endian UTF-16 | 1.48–1.55× | −5.8% |
| Long tail, string preparation | 1.24–1.30× | −13.8% held read / −17.5% autocommit |
| Long tail, UTF-8 preparation | 2.31–2.48× | No established improvement; full eager ownership retained |

### M1 source comparison

SQLite's [`OP_MakeRecord`](../../vendor/sqlite/source/src/vdbe.c) stores each serial
type in mutable `Mem.uTemp`, then writes the header and payload. PumaDB keeps
immutable values and a separate serial-type scratch array. Both retain sizing
and output passes. The retained changes in
[`RecordCodec`](../../src/PumaDB/Core/RecordCodec.cs) remove repeated numeric type
checks after the serial type proves the value kind, calculate validated 32-bit
serial lengths inline, and select a wide-record writer when every serial type
fits one byte. Public numeric getters remain checked. Output spans remain
bounded; no speculative overrun stores were retained.

SQLite can reserve seven extra output bytes and perform a wide store for narrow
integer fields. PumaDB's public buffers have exact logical lengths, and reused
buffer tails must stay unchanged. A trial restricted wide stores to the remaining
logical record did not improve performance. Residual dense encoding work includes
scratch writes/reads, immutable value and ordinal access, NULL-run decisions,
payload dispatch and bounds checks. A smaller scratch representation and unchecked
field access each made dense controls slower. Those are measured rejected trials,
not available improvements being withheld.

Native [`sqlite3VdbeRecordUnpack`](../../vendor/sqlite/source/src/vdbeaux.c) receives
the field count and writes native cells directly. The managed owned decoder must
discover the count and reject malformed bounded records. It now counts one-byte
serial headers with a bounded scan, walks complete varints for other headers, and
decodes from the original header without staging a serial array. Integer payloads
use an eight-byte big-endian load and arithmetic shift only when eight record
bytes remain. Exact-width reads handle the end. Reserved serials, ninth-byte
varint data, limits, truncation and unclaimed payload bytes remain checked.
VM `DecodeInto` is unchanged; these gains describe the public owned decoder.

[`SqliteText`](../../src/PumaDB/Values/SqliteText.cs) is compared with
[`sqlite3VdbeMemTranslate`](../../vendor/sqlite/source/src/utf.c). Short UTF-16 inputs
avoid runtime converter setup. Longer opposite-endian inputs swap complete code
units into native-endian scratch and reuse the vectorized runtime converter for
valid prefixes. Malformed input resumes SQLite's permissive surrogate rules;
odd trailing bytes retain the upstream behavior. Scratch is at most 512 stack
bytes, otherwise a pooled buffer proportional to the full input length. All units
are initialized before use, allowing stack clearing to be omitted. The additional
temporary memory is a tradeoff; bounded chunking is a future memory improvement
that must preserve surrogate pairs across chunk boundaries.

Generic bounded varints still cost about 1.4–2.6× native for decoding. Native
pointer helpers rely on their caller's readable-memory contract; the public
managed API accepts an exact bounded span and reports malformed/truncated input.
Moving two-byte dispatch earlier regressed packed-header decoding, so
[`SqliteVarint`](../../src/PumaDB/Core/SqliteVarint.cs) is unchanged in this round.
Record-specific proofs do not justify removing its general bounds checks.

### M4 source comparison and ownership controls

[`SeekIndexCore`](../../src/PumaDB/Storage/BtreeDatabase.cs) retains public first-prefix
semantics, exact page-image checks and an independently owned result. Native
[`sqlite3BtreeIndexMoveto`](../../vendor/sqlite/source/src/btree.c) retains a cursor
and `KeyInfo`, and may stop at any matching prefix. The original integer fixture
has unique prefixes, but the general managed API must also support duplicates.
The managed lower-bound search may retain an interior candidate and descend
further. Cursor results allocate about 96 bytes per row in this fixture; index
results allocate 32 bytes. General traversal, result construction, validation and
copy/GC costs remain candidates; no timing here isolates their individual shares.

The original native scan/seek helpers reuse a caller buffer. New, separately named
controls allocate, copy, consume and free each native payload, with a compiler
barrier preventing copy elimination. Managed work is identical in both controls.
The added native ownership costs change scan ratios to **0.64–0.70×**, random seeks
to **0.93–0.99×**, and integer-prefix seeks to **1.13×**. These are diagnostic
denominators, **not an engine speedup or a replacement for the original gate**.
`malloc/free` and managed GC lifetimes still differ, as do prefix-match semantics.

All M4 production trials were reverted: single-integer generic dispatch, altered
cursor result construction, and extra inlining failed to establish a gain. Original
scan timing in the final reports is 0.388–0.393 ms per 30,000 rows, with ratios
1.53–1.69×; earlier runs of the same final engine were 1.73–1.85×. Native medians
also moved, and fresh R26 controls overlapped. Do not interpret the lower final
ratio as a retained M4 code improvement. Original prefix seeks remain 1.36–1.42×.
The earlier scans (`benchmarks/results/target12-round27-earlier-m4-btree.json`)
and earlier repeat (`benchmarks/results/target12-round27-earlier-repeat-m4-btree.json`)
are preserved alongside their controls.

### M5 source comparison and full-tail contracts

Native [`sqlite3Prepare`](../../vendor/sqlite/source/src/prepare.c) parses UTF-8 and
passes only the consumed prefix to `sqlite3VdbeSetSql`; its tail is a pointer into
caller input. PumaDB's [`PrepareCore`](../../src/PumaDB/Api/Database.cs) accepts UTF-8
or a .NET string and retains the complete normalized SQL string, including unused
tail bytes and text after NUL. The UTF-8 path therefore owns and decodes much more
text than the native first-statement path. The original long-tail UTF-8 fixture
allocates 21,336 managed bytes per operation. That contract difference is a major
remaining cost, not evidence that the parser itself is 2.5× slower.

String preparation now proves that three bytes per UTF-16 code unit fit the SQL
limit before calling `GetByteCount`. This bound includes replacement characters;
near a lowered limit, exact whole-input counting still runs. The ordinary parser,
limit validation, normalization and full `Statement.Sql` ownership remain intact.

A lazy UTF-8 trial decoded the statement prefix and owned the remaining raw bytes.
It improved prepare-only timing but made complete `Statement.Sql` access **32–41%
slower**, increasing allocation from 21,336 to 31,680 bytes per operation. It was
reverted. An eager ASCII precheck saved roughly 4–8% on ASCII tails but scanned the
whole input twice when Unicode appeared late, costing **7–9%** in the full-matrix
control. It was also reverted. Final UTF-8 preparation uses the original eager
runtime decoder. Evidence: lazy control (`benchmarks/results/target12-round27-trial-prepare-full-control.json`),
lazy trial (`benchmarks/results/target12-round27-trial-prepare-full.json`),
ASCII checkpoint (`benchmarks/results/target12-round27-ascii-m5-prepare.json`),
R26 control (`benchmarks/results/target12-round27-control-m5-prepare.json`).

The harness retains the original long-tail fixture and adds late Unicode, quoted
semicolons, and timed full-SQL access. Native `sqlite3_sql` does not expose the
complete unused tail, so the full-SQL diagnostic keeps native prepare/finalize as
its denominator and adds the getter only to managed timing. It is a contract-cost
diagnostic. Old/new managed medians, not an ownership-equivalence claim, decide
whether a lazy implementation merely moves work out of `Prepare`.

## Regression checks and rejected trials

No repeatable regression was established for the retained engine in these checks.
This is measured evidence for the covered fixtures, not a guarantee for unmeasured
SQL or platform workloads. No common-path exception is claimed.

The complete matrix was run serially, with builds and tests idle, against both the
retained engine and the preserved R26 DLL using identical harnesses. Thirteen
report groups received matched repeats. Single-process medians use seven samples
with alternating native/managed order. Original sparse, dense and alternating
records all remain; mixed widths, all NULLs, constants and additional conversion
shapes broaden coverage. The detailed tables retain every primary result, including
slower samples, instead of selecting the best run.

Some microbenchmarks and real I/O varied materially. Exact-end bounded decoding
was initially 6–10% slower than its fresh R26 control despite unchanged source.
Three additional alternating-order checks found managed medians 0.9–7.2% lower
than their controls; the apparent regression did not persist. Other varint timings
also varied in both directions. All six reports are in the evidence manifest.
FULL growing-300 timing was 23.6% higher in one repeat; the primary managed median
was 3.5% lower than its control, and no storage production code changed. FULL I/O remains
variable rather than being declared a code regression or a new improvement.

Long-tail UTF-8 autocommit samples rose to 2.92× for full-SQL access and 3.70× for
the quoted-semicolon diagnostic in the primary run; repeats returned to 2.49× and
3.18×, respectively, with old/new managed differences around −1% and +2%. The
original tail repeated at 2.43–2.48×. Short opposite-endian conversion and some
affinity/preparation/CREATE INDEX samples also moved by 6–10% in one run without
the same direction in the other. These fluctuations are retained in the tables.

| Trial | Decision and evidence |
| --- | --- |
| Split record sizing/output; outline small payload cases | No repeatable wide gain; small numeric or sparse cases worsened. Reverted. |
| Speculative wide numeric output within logical bounds | No gain; native's extra output padding is unavailable under the public buffer contract. Reverted. |
| Unchecked input-field access | Dense and alternating encoding worsened. Reverted. |
| 32-bit serial scratch | Sparse case improved, but dense/mixed encoding worsened about 8%. Retained 64-bit scratch. |
| Global varint-length inlining | Some record gains but packed varint pair worsened about 8%. Reverted; retained only local validated serial-length arithmetic. |
| Earlier two-byte varint dispatch | Packed decode rose to about 3.35×. Reverted. |
| M4 comparator dispatch, cursor result changes and more inlining | No reproducible improvement; original production storage files restored byte-for-byte. |
| Lazy UTF-8 SQL ownership | Shifted work into full-SQL access and increased total allocation. Reverted. |
| ASCII-only eager SQL shortcut | Small ASCII gain accompanied by a late-Unicode regression. Reverted. |

Component and rejected-trial reports use the `target12-round27-trial-` prefix.
They are **not final-build results**. The
manifest (`benchmarks/results/target12-round27-manifest.json`) classifies every
published report and records its checksum and engine hash. Intermediate source
snapshots and binaries remain in the local ignored `artifacts/performance` archive.

## Remaining work, by layer

1. **M1:** reduce dense/alternating encoding around 2× while keeping all record
   shapes; target repeated scratch/input loads and dispatch only with bounded
   proofs. Generic bounded varints, short text conversion and dense opposite-endian
   text remain above 1.2×. Investigate chunked endian conversion for memory use.
   Tiny eight-byte checksum calls remain around 1.34×; page-sized checksums are
   around native speed. No short-input exemption has been granted.
2. **M2:** real I/O stays around 1.00–1.10×. Database lock ownership/held-lock calls
   remain around 2×; generic range-owner churn remains around 55×. The latter is
   distinct from the specialized database lock path. Preserve concurrent close,
   same-process owner and cross-process lock behavior.
3. **M3:** hot public owned leases remain around 2×, while caller-buffer hot reads
   are 0.96–0.98×. Raw growing NORMAL commits remain 1.30–1.34×. Existing phase
   evidence identifies extra moved-file identity work; neither required identity
   boundary can simply be deleted. Preserve FULL and conservative PSOW controls.
4. **M4:** original scan and general prefix-search gaps remain open. A separate
   existence-only internal search may help uniqueness/FK users without changing
   public first-match behavior. Add duplicate-prefix, collation and overflow
   controls before claiming general index parity. Borrowed internal results require
   explicit lifetime proofs; public results must remain owned.
5. **M5:** long UTF-8 tails remain around 2.4–2.5×; quoted-semicolon tails are about
   3.18× in the repeat. Future fused UTF-8 ownership/parsing work must reduce the
   total cost, including `Statement.Sql`, malformed replacement and complete-input
   limits. Lazy ownership and a separate ASCII precheck do not meet that bar.
6. **M6:** preserve current 0.61–1.08× execution controls and parameter metadata
   lookup around 0.33–0.36×. M8 planning/joins and unsupported SQL shapes are outside
   this checkpoint, so these ratios do not establish their performance.
7. **M7:** measured original/sustained DML remains roughly 0.87–1.15×; ordered
   CREATE INDEX repeats at 1.19×. SQL single NORMAL commits remain at 1.20×.
   Continue broader balancing/collation/nonmonotonic controls and preserve slower
   I/O samples. Do not infer all-feature parity from the current fixture set.

## Reproduction and correctness

Pinned native source ID:
`2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`.
Native builds use `-O3 -DNDEBUG` with FTS4, FTS5 and RTREE; production query execution
remains managed. New native code is confined to benchmark ownership controls.

Retained engine SHA-256:
`af4f7d865bcf4c1a4a1c8cf4301a72ed0f17b4fefc8b4a78a1a1601cf1093fea`.
Fresh R26 controls use
`8f4afefb9e6f376ab3155f9c76726f7040b040f5b00a8e0832d42fdfaea1f669`
from baseline `d410eeb`. All five final benchmark directories and the tested DLL
have the retained engine hash. Final binaries/source snapshots live under
`artifacts/performance/round27-checkpoint`; the same harnesses with the R26 engine
live under `round27-control`. B-tree reports were refreshed after a metadata-only
correction describing native ownership; earlier timings are also published.

Release build succeeds without warnings or errors. **1,341/1,341 tests pass with
`DOTNET_TieredCompilation=0`**, including 14 added cases: native byte-exact numeric
records across widths and exact ends; noncanonical nine-byte serial headers;
full SQL ownership after caller mutation/disposal; and full-input byte-limit
boundaries including NUL, Unicode and malformed surrogates. Existing malformed
UTF conversion, rollback, pin, page-image, cross-process locking, crash/I/O and
SQL compatibility tests remain passing. Generated parser verification reports
8 tables, 412 productions and 147 keywords matching Lemon. The native build script
passes Python syntax validation; `git diff --check` passes.

For measurement, set `DOTNET_TieredCompilation=0` and run Release benchmark DLLs
serially. Primitive reports support `PUMADB_RECORD_ONLY`, `PUMADB_VARINT_ONLY`
and `PUMADB_VALUE_ONLY`. B-tree supports `--indexes` and the added diagnostic
`--indexes-owned`; SQL supports `--prepare`, `--execution`, `--dml`, `--dml-long`
and `--maintenance`. Reports record warmups, samples, input sizes, ownership,
allocations and native/managed boundaries. Durability and transaction profiles
must match before comparing ratios.

## Complete scenario tables

Primary and repeat columns are slowdown ratios versus native SQLite. The managed
time comparison uses the **matched repeat when available**, otherwise the primary
matrix; times are milliseconds per report's batch, not per individual operation.
Negative changes mean less managed time. A dash means no second complete report
for that group. Different native medians can change a ratio even when managed time
is stable; the raw reports retain both sides. Large isolated percentages on tiny
or I/O timings are not independently established regressions or improvements.

### M1 original codec pair

Primary (`benchmarks/results/target12-round27-m1-codecs.json`), R26 control (`benchmarks/results/target12-round27-control-m1-codecs.json`).

| Scenario | Ops/batch | Primary | Repeat | Managed R26 → R27 ms | Change |
| --- | ---: | ---: | ---: | ---: | ---: |
| varint encode decode | 1,000,000 | 0.540× | — | 2.7233 → 2.6795 | -1.6% |

### M1 bounded varints

Primary (`benchmarks/results/target12-round27-m1-codecs-representative.json`), R26 control (`benchmarks/results/target12-round27-control-m1-codecs-representative.json`), Repeat (`benchmarks/results/target12-round27-repeat-m1-representative.json`), R26 repeat control (`benchmarks/results/target12-round27-control-repeat-m1-representative.json`).

| Scenario | Ops/batch | Primary | Repeat | Managed R26 → R27 ms | Change |
| --- | ---: | ---: | ---: | ---: | ---: |
| original 6 7 byte encode | 2,000,000 | 0.496× | 0.498× | 4.0036 → 4.0145 | +0.3% |
| original 6 7 byte decode | 2,000,000 | 1.419× | 1.455× | 3.1562 → 3.2944 | +4.4% |
| original 6 7 byte encode decode | 2,000,000 | 0.485× | 0.487× | 5.0014 → 5.0255 | +0.5% |
| mixed 1 9 byte encode | 2,000,000 | 0.757× | 0.718× | 3.9263 → 3.9715 | +1.2% |
| mixed 1 9 byte decode | 2,000,000 | 1.537× | 1.433× | 2.6362 → 2.3833 | -9.6% |
| mixed 1 9 byte encode decode | 2,000,000 | 0.602× | 0.582× | 3.8426 → 3.8409 | -0.0% |
| packed record header encode | 2,000,000 | 1.584× | 1.514× | 1.6920 → 1.6903 | -0.1% |
| packed record header decode | 2,000,000 | 2.621× | 2.402× | 1.5988 → 1.6088 | +0.6% |
| packed record header encode decode | 2,000,000 | 1.776× | 1.627× | 1.6990 → 1.6894 | -0.6% |
| exact span page edge encode | 2,000,000 | 0.664× | 0.733× | 4.0741 → 4.1057 | +0.8% |
| exact span page edge decode | 2,000,000 | 2.153× | 1.952× | 2.7992 → 2.9720 | +6.2% |
| exact span page edge encode decode | 2,000,000 | 0.584× | 0.587× | 3.6826 → 3.7135 | +0.8% |

### M1 owned records

Primary (`benchmarks/results/target12-round27-m1-codecs-records.json`), R26 control (`benchmarks/results/target12-round27-control-m1-codecs-records.json`), Repeat (`benchmarks/results/target12-round27-repeat-m1-records.json`), R26 repeat control (`benchmarks/results/target12-round27-control-repeat-m1-records.json`).

| Scenario | Ops/batch | Primary | Repeat | Managed R26 → R27 ms | Change |
| --- | ---: | ---: | ---: | ---: | ---: |
| record numeric row encode owned | 100,000 | 0.558× | 0.551× | 2.3695 → 2.1030 | -11.2% |
| record numeric row decode owned | 100,000 | 0.720× | 0.725× | 2.6425 → 2.0706 | -21.6% |
| record text blob row encode owned | 100,000 | 0.528× | 0.531× | 2.3670 → 2.2532 | -4.8% |
| record text blob row decode owned | 100,000 | 0.486× | 0.456× | 3.7722 → 3.4471 | -8.6% |
| record wide header encode owned | 100,000 | 0.830× | 0.793× | 12.0598 → 11.3765 | -5.7% |
| record wide header decode owned | 100,000 | 0.954× | 0.923× | 36.0558 → 36.8595 | +2.2% |
| record wide numeric encode owned | 100,000 | 1.939× | 2.034× | 45.7209 → 36.9737 | -19.1% |
| record wide numeric decode owned | 100,000 | 0.987× | 0.978× | 57.5540 → 32.8652 | -42.9% |
| record wide alternating nulls encode owned | 100,000 | 2.081× | 2.183× | 41.2385 → 34.3615 | -16.7% |
| record wide alternating nulls decode owned | 100,000 | 0.841× | 0.847× | 44.7101 → 28.1893 | -37.0% |
| record wide mixed numeric encode owned | 100,000 | 1.817× | 1.939× | 44.9997 → 40.4703 | -10.1% |
| record wide mixed numeric decode owned | 100,000 | 1.014× | 1.010× | 55.3218 → 34.5174 | -37.6% |
| record wide all nulls encode owned | 100,000 | 0.802× | 0.786× | 9.7038 → 9.1802 | -5.4% |
| record wide all nulls decode owned | 100,000 | 0.668× | 0.705× | 33.9204 → 24.1243 | -28.9% |
| record wide constants encode owned | 100,000 | 1.778× | 1.783× | 40.7743 → 33.8227 | -17.0% |
| record wide constants decode owned | 100,000 | 0.839× | 0.845× | 34.8989 → 27.9778 | -19.8% |

### M1 values and text

Primary (`benchmarks/results/target12-round27-m1-codecs-values.json`), R26 control (`benchmarks/results/target12-round27-control-m1-codecs-values.json`), Repeat (`benchmarks/results/target12-round27-repeat-m1-values.json`), R26 repeat control (`benchmarks/results/target12-round27-control-repeat-m1-values.json`).

| Scenario | Ops/batch | Primary | Repeat | Managed R26 → R27 ms | Change |
| --- | ---: | ---: | ---: | ---: | ---: |
| decimal affinity utf8 | 200,000 | 0.963× | 0.975× | 2.1334 → 2.0562 | -3.6% |
| decimal affinity utf16le | 200,000 | 1.125× | 1.096× | 3.2055 → 3.0282 | -5.5% |
| integer affinity utf8 | 200,000 | 0.714× | 0.736× | 1.4655 → 1.4655 | +0.0% |
| integer affinity utf16le | 200,000 | 1.093× | 1.032× | 2.4773 → 2.4007 | -3.1% |
| text utf8 to utf16le | 200,000 | 1.017× | 1.003× | 4.8908 → 4.9943 | +2.1% |
| text utf16le to utf8 | 200,000 | 0.890× | 0.907× | 4.5252 → 4.2963 | -5.1% |
| text utf16le ascii to utf8 | 200,000 | 0.544× | 0.611× | 2.9279 → 3.1010 | +5.9% |
| text utf16le short to utf8 | 200,000 | 1.479× | 1.551× | 1.9777 → 1.8640 | -5.8% |
| text utf16le dense to utf8 | 200,000 | 1.066× | 1.082× | 3.9340 → 3.9969 | +1.6% |
| text utf16be to utf8 | 200,000 | 1.156× | 1.203× | 7.1109 → 5.7330 | -19.4% |
| text utf16be short to utf8 | 200,000 | 1.536× | 1.461× | 1.7612 → 1.8797 | +6.7% |
| text utf16be ascii to utf8 | 200,000 | 0.787× | 0.767× | 5.5241 → 3.9319 | -28.8% |
| text utf16be dense to utf8 | 200,000 | 1.311× | 1.332× | 6.7390 → 4.9411 | -26.7% |
| text utf16be long to utf8 | 200,000 | 0.981× | 0.979× | 304.6515 → 108.9609 | -64.2% |
| declared affinity | 200,000 | 0.451× | 0.451× | 2.6061 → 2.6039 | -0.1% |
| declared affinity integer | 200,000 | 0.694× | 0.700× | 0.3103 → 0.3103 | +0.0% |
| declared affinity text | 200,000 | 0.915× | 1.138× | 0.4878 → 0.4877 | -0.0% |
| declared affinity varchar | 200,000 | 0.700× | 1.069× | 1.4265 → 1.4290 | +0.2% |
| declared affinity blob | 200,000 | 0.765× | 0.787× | 0.4435 → 0.4535 | +2.3% |
| declared affinity real | 200,000 | 0.783× | 0.838× | 0.4876 → 0.5320 | +9.1% |
| declared affinity numeric | 200,000 | 0.983× | 0.971× | 2.1933 → 2.1822 | -0.5% |
| declared affinity late int | 200,000 | 0.451× | 0.458× | 1.5393 → 1.5559 | +1.1% |
| decimal signed utf8 | 200,000 | 1.123× | 1.138× | 2.5737 → 2.4645 | -4.2% |
| decimal whitespace utf8 | 200,000 | 1.206× | 1.173× | 2.5394 → 2.6643 | +4.9% |
| decimal exponent utf8 | 200,000 | 1.139× | 1.217× | 2.1869 → 2.4100 | +10.2% |
| integer boundary utf8 | 200,000 | 0.974× | 0.951× | 4.9545 → 4.8435 | -2.2% |
| decimal long utf8 | 200,000 | 0.715× | 0.731× | 4.9285 → 5.0883 | +3.2% |

### M1 comparisons

Primary (`benchmarks/results/target12-round27-m1-codecs-comparisons.json`), R26 control (`benchmarks/results/target12-round27-control-m1-codecs-comparisons.json`).

| Scenario | Ops/batch | Primary | Repeat | Managed R26 → R27 ms | Change |
| --- | ---: | ---: | ---: | ---: | ---: |
| mixed storage class compare | 980,000 | 1.135× | — | 1.9351 → 1.8896 | -2.4% |

### M1 WAL checksums

Primary (`benchmarks/results/target12-round27-m1-codecs-checksums.json`), R26 control (`benchmarks/results/target12-round27-control-m1-codecs-checksums.json`).

| Scenario | Ops/batch | Primary | Repeat | Managed R26 → R27 ms | Change |
| --- | ---: | ---: | ---: | ---: | ---: |
| wal checksum 8 little endian | 1,000,000 | 1.341× | — | 2.6820 → 2.6858 | +0.1% |
| wal checksum 8 big endian | 1,000,000 | 1.349× | — | 2.6817 → 2.6938 | +0.5% |
| wal checksum 24 little endian | 1,000,000 | 1.110× | — | 3.7058 → 3.7323 | +0.7% |
| wal checksum 24 big endian | 1,000,000 | 1.127× | — | 3.7073 → 3.7689 | +1.7% |
| wal checksum 40 little endian | 1,000,000 | 1.001× | — | 4.7000 → 4.6933 | -0.1% |
| wal checksum 40 big endian | 1,000,000 | 0.998× | — | 4.6845 → 4.6815 | -0.1% |
| wal checksum 512 little endian | 262,144 | 1.047× | — | 8.8833 → 8.9084 | +0.3% |
| wal checksum 512 big endian | 262,144 | 0.768× | — | 8.9005 → 8.9312 | +0.3% |
| wal checksum 4096 little endian | 32,768 | 1.007× | — | 8.3512 → 8.3453 | -0.1% |
| wal checksum 4096 big endian | 32,768 | 0.745× | — | 8.4428 → 8.4321 | -0.1% |
| wal checksum 65536 little endian | 2,048 | 1.005× | — | 8.3074 → 8.2679 | -0.5% |
| wal checksum 65536 big endian | 2,048 | 0.737× | — | 8.3197 → 8.3139 | -0.1% |

### M2 VFS and locking

Primary (`benchmarks/results/target12-round27-m2-vfs.json`), R26 control (`benchmarks/results/target12-round27-control-m2-vfs.json`), Repeat (`benchmarks/results/target12-round27-repeat-m2-vfs.json`), R26 repeat control (`benchmarks/results/target12-round27-control-repeat-m2-vfs.json`).

| Scenario | Ops/batch | Primary | Repeat | Managed R26 → R27 ms | Change |
| --- | ---: | ---: | ---: | ---: | ---: |
| warm pread 4096 | 20,000 | 1.033× | 1.015× | 5.9160 → 5.6606 | -4.3% |
| warm pwrite 4096 | 20,000 | 1.017× | 1.023× | 10.8635 → 10.5065 | -3.3% |
| file length | 20,000 | 1.051× | 1.066× | 4.4407 → 4.3717 | -1.6% |
| shared lock unlock | 20,000 | 1.093× | 1.093× | 18.8482 → 19.0666 | +1.2% |
| already held shared lock | 2,000,000 | 2.230× | 2.256× | 3.9993 → 4.0116 | +0.3% |
| shared owner churn | 20,000 | 55.924× | 55.203× | 10.0422 → 10.0446 | +0.0% |
| canonical path has moved | 20,000 | 1.018× | 1.000× | 15.6066 → 15.5476 | -0.4% |
| database already held shared lock | 2,000,000 | 1.997× | 2.005× | 3.5583 → 3.5660 | +0.2% |
| database shared owner churn | 20,000 | 2.186× | 2.301× | 0.3905 → 0.4147 | +6.2% |
| database shared lock unlock | 20,000 | 1.095× | 1.072× | 18.7122 → 18.6410 | -0.4% |

### M3 pager and WAL

Primary (`benchmarks/results/target12-round27-m3-pager.json`), R26 control (`benchmarks/results/target12-round27-control-m3-pager.json`), Repeat (`benchmarks/results/target12-round27-repeat-m3-pager.json`), R26 repeat control (`benchmarks/results/target12-round27-control-repeat-m3-pager.json`).

| Scenario | Ops/batch | Primary | Repeat | Managed R26 → R27 ms | Change |
| --- | ---: | ---: | ---: | ---: | ---: |
| hot 16 pages | 200,000 | 1.977× | 2.006× | 1.7013 → 1.6928 | -0.5% |
| cyclic 64 pages cache 8 | 8,192 | 1.075× | 1.106× | 2.7850 → 2.7273 | -2.1% |
| hot 16 pages copy range | 200,000 | 0.975× | 0.962× | 0.8118 → 0.8156 | +0.5% |
| cyclic 64 pages cache 8 copy range | 8,192 | 1.045× | 1.083× | 2.7434 → 2.6704 | -2.7% |
| batch 16 pages · NORMAL | 64 | 0.932× | 0.946× | 3.4948 → 3.4055 | -2.6% |
| growing wal 300 commits · NORMAL | 300 | 1.333× | 1.326× | 2.1495 → 2.1175 | -1.5% |
| growing wal 3000 commits · NORMAL | 3,000 | 1.301× | 1.338× | 23.1266 → 23.2782 | +0.7% |
| batch 16 pages · FULL | 64 | 0.992× | 0.987× | 6.3594 → 6.6388 | +4.4% |
| growing wal 300 commits · FULL | 300 | 1.050× | 1.169× | 10.7521 → 13.2940 | +23.6% |
| growing wal 3000 commits · FULL | 3,000 | 1.124× | 1.194× | 121.7872 → 120.4494 | -1.1% |
| batch 16 pages · FULL, conservative-psow-0 | 64 | 0.972× | 0.970× | 6.5969 → 6.5522 | -0.7% |
| growing wal 300 commits · FULL, conservative-psow-0 | 300 | 1.052× | 1.024× | 12.0615 → 11.8022 | -2.1% |
| growing wal 3000 commits · FULL, conservative-psow-0 | 3,000 | 1.069× | 0.988× | 120.5443 → 116.6342 | -3.2% |

### M4 B-tree, original and ownership controls

Primary (`benchmarks/results/target12-round27-m4-btree.json`), R26 control (`benchmarks/results/target12-round27-control-m4-btree.json`), Repeat (`benchmarks/results/target12-round27-repeat-m4-btree.json`), R26 repeat control (`benchmarks/results/target12-round27-control-repeat-m4-btree.json`).

| Scenario | Ops/batch | Primary | Repeat | Managed R26 → R27 ms | Change |
| --- | ---: | ---: | ---: | ---: | ---: |
| insert 3000 single transaction · NORMAL | 3,000 | 0.980× | 0.996× | 0.3318 → 0.3662 | +10.4% |
| insert 3000 single transaction · FULL | 3,000 | 0.968× | 1.007× | 0.3784 → 0.4013 | +6.1% |
| rowid random seek copy payload | 30,000 | 1.212× | 1.207× | 2.7823 → 2.9414 | +5.7% |
| cursor scan copy payload | 30,000 | 1.535× | 1.691× | 0.3845 → 0.3929 | +2.2% |
| rowid random seek owned native control | 30,000 | 0.933× | 0.986× | 2.8056 → 2.9116 | +3.8% |
| cursor scan owned native control | 30,000 | 0.698× | 0.640× | 0.3990 → 0.3962 | -0.7% |

### M4 original integer-prefix search

Primary (`benchmarks/results/target12-round27-m4-indexes.json`), R26 control (`benchmarks/results/target12-round27-control-m4-indexes.json`), Repeat (`benchmarks/results/target12-round27-repeat-m4-indexes.json`), R26 repeat control (`benchmarks/results/target12-round27-control-repeat-m4-indexes.json`).

| Scenario | Ops/batch | Primary | Repeat | Managed R26 → R27 ms | Change |
| --- | ---: | ---: | ---: | ---: | ---: |
| integer index random prefix seek copy record | 3,000 | 1.358× | 1.418× | 0.3617 → 0.3601 | -0.4% |

### M4 additional native ownership control

Primary (`benchmarks/results/target12-round27-m4-indexes-owned.json`), R26 control (`benchmarks/results/target12-round27-control-m4-indexes-owned.json`), Repeat (`benchmarks/results/target12-round27-repeat-m4-indexes-owned.json`), R26 repeat control (`benchmarks/results/target12-round27-control-repeat-m4-indexes-owned.json`).

| Scenario | Ops/batch | Primary | Repeat | Managed R26 → R27 ms | Change |
| --- | ---: | ---: | ---: | ---: | ---: |
| integer index owned native control | 3,000 | 1.130× | 1.129× | 0.3604 → 0.3575 | -0.8% |

### M5 preparation and full-tail controls

Primary (`benchmarks/results/target12-round27-m5-prepare.json`), R26 control (`benchmarks/results/target12-round27-control-m5-prepare.json`), Repeat (`benchmarks/results/target12-round27-repeat-m5-prepare.json`), R26 repeat control (`benchmarks/results/target12-round27-control-repeat-m5-prepare.json`).

| Scenario | Ops/batch | Primary | Repeat | Managed R26 → R27 ms | Change |
| --- | ---: | ---: | ---: | ---: | ---: |
| aliased expression · held read, string | 1,000 | 1.004× | 1.046× | 0.4387 → 0.4604 | +4.9% |
| aliased expression · held read, UTF-8 | 1,000 | 1.030× | 1.001× | 0.4482 → 0.4433 | -1.1% |
| aliased expression · autocommit, string | 1,000 | 1.008× | 0.989× | 0.4542 → 0.4387 | -3.4% |
| aliased expression · autocommit, UTF-8 | 1,000 | 1.090× | 1.085× | 0.4482 → 0.4803 | +7.2% |
| unaliased expression · held read, string | 1,000 | 0.952× | 0.927× | 0.3902 → 0.3910 | +0.2% |
| unaliased expression · held read, UTF-8 | 1,000 | 0.987× | 0.938× | 0.4303 → 0.3979 | -7.5% |
| unaliased expression · autocommit, string | 1,000 | 0.991× | 1.052× | 0.4027 → 0.4447 | +10.4% |
| unaliased expression · autocommit, UTF-8 | 1,000 | 0.984× | 0.900× | 0.4369 → 0.4049 | -7.3% |
| table point query · held read, string | 1,000 | 1.144× | 1.155× | 0.5471 → 0.5469 | -0.0% |
| table point query · held read, UTF-8 | 1,000 | 1.197× | 1.204× | 0.5519 → 0.5586 | +1.2% |
| table point query · autocommit, string | 1,000 | 1.207× | 1.161× | 0.5442 → 0.5323 | -2.2% |
| table point query · autocommit, UTF-8 | 1,000 | 1.199× | 1.187× | 0.5670 → 0.5479 | -3.4% |
| wide projection 16 · held read, string | 1,000 | 1.054× | 1.040× | 3.5835 → 3.5750 | -0.2% |
| wide projection 16 · held read, UTF-8 | 1,000 | 1.019× | 1.052× | 3.6116 → 3.5850 | -0.7% |
| wide projection 16 · autocommit, string | 1,000 | 1.034× | 1.024× | 3.5873 → 3.4836 | -2.9% |
| wide projection 16 · autocommit, UTF-8 | 1,000 | 1.046× | 1.027× | 3.5794 → 3.4470 | -3.7% |
| named projection 16 · held read, string | 1,000 | 0.999× | 0.944× | 3.6770 → 3.7519 | +2.0% |
| named projection 16 · held read, UTF-8 | 1,000 | 0.960× | 0.978× | 3.7816 → 3.6935 | -2.3% |
| named projection 16 · autocommit, string | 1,000 | 0.997× | 0.964× | 3.6867 → 3.6331 | -1.5% |
| named projection 16 · autocommit, UTF-8 | 1,000 | 0.981× | 0.997× | 3.6051 → 3.6935 | +2.5% |
| named projection 64 · held read, string | 250 | 0.487× | 0.465× | 3.8062 → 3.6436 | -4.3% |
| named projection 64 · held read, UTF-8 | 250 | 0.488× | 0.472× | 3.8517 → 3.7335 | -3.1% |
| named projection 64 · autocommit, string | 250 | 0.478× | 0.470× | 3.7701 → 3.6980 | -1.9% |
| named projection 64 · autocommit, UTF-8 | 250 | 0.493× | 0.473× | 3.8389 → 3.6723 | -4.3% |
| table query 24 indexes · held read, string | 250 | 0.239× | 0.235× | 0.2162 → 0.2128 | -1.6% |
| table query 24 indexes · held read, UTF-8 | 250 | 0.240× | 0.238× | 0.2200 → 0.2167 | -1.5% |
| table query 24 indexes · autocommit, string | 250 | 0.241× | 0.246× | 0.2155 → 0.2174 | +0.9% |
| table query 24 indexes · autocommit, UTF-8 | 250 | 0.241× | 0.249× | 0.2180 → 0.2185 | +0.2% |
| first statement long tail · held read, string | 250 | 1.235× | 1.296× | 0.2218 → 0.1913 | -13.8% |
| first statement long tail · held read, UTF-8 | 250 | 2.317× | 2.478× | 0.3554 → 0.3641 | +2.5% |
| first statement long tail · autocommit, string | 250 | 1.265× | 1.302× | 0.2309 → 0.1905 | -17.5% |
| first statement long tail · autocommit, UTF-8 | 250 | 2.306× | 2.429× | 0.3480 → 0.3541 | +1.7% |
| first statement late unicode tail · held read, string | 250 | 1.226× | 1.293× | 0.2270 → 0.1891 | -16.7% |
| first statement late unicode tail · held read, UTF-8 | 250 | 2.302× | 2.425× | 0.3865 → 0.3563 | -7.8% |
| first statement late unicode tail · autocommit, string | 250 | 1.152× | 1.299× | 0.2310 → 0.1903 | -17.7% |
| first statement late unicode tail · autocommit, UTF-8 | 250 | 2.462× | 2.468× | 0.3614 → 0.3620 | +0.2% |
| first statement long tail read sql · held read, string | 250 | 1.322× | 1.275× | 0.2225 → 0.1878 | -15.6% |
| first statement long tail read sql · held read, UTF-8 | 250 | 2.410× | 2.406× | 0.3598 → 0.3517 | -2.2% |
| first statement long tail read sql · autocommit, string | 250 | 1.237× | 1.300× | 0.2279 → 0.1925 | -15.5% |
| first statement long tail read sql · autocommit, UTF-8 | 250 | 2.919× | 2.487× | 0.3687 → 0.3650 | -1.0% |
| first statement quoted semicolon tail · held read, string | 250 | 1.592× | 1.574× | 0.1973 → 0.1615 | -18.1% |
| first statement quoted semicolon tail · held read, UTF-8 | 250 | 3.207× | 3.183× | 0.3405 → 0.3285 | -3.5% |
| first statement quoted semicolon tail · autocommit, string | 250 | 1.446× | 1.622× | 0.2028 → 0.1656 | -18.3% |
| first statement quoted semicolon tail · autocommit, UTF-8 | 250 | 3.703× | 3.184× | 0.3214 → 0.3278 | +2.0% |

### M6 prepared execution

Primary (`benchmarks/results/target12-round27-m6-execution.json`), R26 control (`benchmarks/results/target12-round27-control-m6-execution.json`), Repeat (`benchmarks/results/target12-round27-repeat-m6-execution.json`), R26 repeat control (`benchmarks/results/target12-round27-control-repeat-m6-execution.json`).

| Scenario | Ops/batch | Primary | Repeat | Managed R26 → R27 ms | Change |
| --- | ---: | ---: | ---: | ---: | ---: |
| prepared expression held read | 10,000 | 0.944× | 0.963× | 0.8560 → 0.8424 | -1.6% |
| prepared expression autocommit | 10,000 | 1.016× | 0.974× | 0.9191 → 0.8805 | -4.2% |
| prepared primary key lookup | 10,000 | 1.014× | 1.010× | 1.4971 → 1.5352 | +2.5% |
| prepared narrow scan ordered | 10,000 | 1.075× | 0.993× | 0.2736 → 0.2789 | +1.9% |
| prepared narrow scan unordered | 10,000 | 1.075× | 0.988× | 0.2683 → 0.2775 | +3.4% |
| prepared wide projection scan unordered | 5,000 | 0.615× | 0.627× | 0.6179 → 0.6390 | +3.4% |
| sparse parameter name and index | 20,000 | 0.360× | 0.331× | 0.0499 → 0.0499 | -0.0% |

### M7 original DML

Primary (`benchmarks/results/target12-round27-m7-dml.json`), R26 control (`benchmarks/results/target12-round27-control-m7-dml.json`), Repeat (`benchmarks/results/target12-round27-repeat-m7-dml.json`), R26 repeat control (`benchmarks/results/target12-round27-control-repeat-m7-dml.json`).

| Scenario | Ops/batch | Primary | Repeat | Managed R26 → R27 ms | Change |
| --- | ---: | ---: | ---: | ---: | ---: |
| strict checked generated unique insert · NORMAL | 1,024 | 1.053× | 1.082× | 0.2777 → 0.2722 | -2.0% |
| after insert trigger audit · NORMAL | 1,024 | 1.037× | 1.006× | 0.5406 → 0.5396 | -0.2% |
| indexed update same rowid · NORMAL | 1,024 | 0.947× | 0.919× | 0.2610 → 0.2574 | -1.4% |
| indexed update changed rowid · NORMAL | 1,024 | 1.098× | 1.103× | 0.3743 → 0.3753 | +0.3% |
| foreign key parent lookup insert · NORMAL | 512 | 0.912× | 0.900× | 0.0858 → 0.0850 | -0.9% |
| indexed update interior pages · NORMAL | 16,384 | 0.866× | 0.883× | 5.6619 → 5.6108 | -0.9% |
| indexed update moving rowids · NORMAL | 16,384 | 1.064× | 1.114× | 9.1473 → 9.1063 | -0.4% |
| indexed update all values changed · NORMAL | 1,024 | 1.052× | 1.010× | 0.2724 → 0.3183 | +16.9% |
| indexed update interior all values changed · NORMAL | 16,384 | 1.149× | 1.134× | 7.4874 → 7.3090 | -2.4% |
| update with unaffected index · NORMAL | 1,024 | 1.097× | 1.120× | 0.1846 → 0.1825 | -1.1% |

### M7 sustained DML

Primary (`benchmarks/results/target12-round27-m7-dml-long.json`), R26 control (`benchmarks/results/target12-round27-control-m7-dml-long.json`).

| Scenario | Ops/batch | Primary | Repeat | Managed R26 → R27 ms | Change |
| --- | ---: | ---: | ---: | ---: | ---: |
| indexed update same rowid · NORMAL | 131,072 | 0.990× | — | 33.3770 → 33.3462 | -0.1% |
| indexed update changed rowid · NORMAL | 131,072 | 1.116× | — | 45.5938 → 45.1151 | -1.0% |
| indexed update interior pages · NORMAL | 131,072 | 1.004× | — | 46.7751 → 46.7457 | -0.1% |
| indexed update moving rowids · NORMAL | 131,072 | 0.971× | — | 62.4904 → 62.1425 | -0.6% |
| indexed update all values changed · NORMAL | 131,072 | 0.974× | — | 33.6138 → 33.2765 | -1.0% |
| indexed update interior all values changed · NORMAL | 131,072 | 1.034× | — | 48.5157 → 49.2458 | +1.5% |
| update with unaffected index · NORMAL | 131,072 | 1.067× | — | 22.2168 → 21.9936 | -1.0% |

### M7 maintenance

Primary (`benchmarks/results/target12-round27-m7-maintenance.json`), R26 control (`benchmarks/results/target12-round27-control-m7-maintenance.json`), Repeat (`benchmarks/results/target12-round27-repeat-m7-maintenance.json`), R26 repeat control (`benchmarks/results/target12-round27-control-repeat-m7-maintenance.json`).

| Scenario | Ops/batch | Primary | Repeat | Managed R26 → R27 ms | Change |
| --- | ---: | ---: | ---: | ---: | ---: |
| blob write 32 bytes in 64k · NORMAL | 256 | 0.620× | 0.596× | 0.0480 → 0.0462 | -3.6% |
| add nullable column 128 rows · NORMAL | 8 | 0.950× | 0.968× | 0.1035 → 0.1034 | -0.1% |
| add nullable column 1000 rows · NORMAL | 8 | 0.821× | 0.827× | 0.0841 → 0.0866 | +2.9% |
| create index with two existing indexes · NORMAL | 1 | 1.114× | 1.187× | 0.0962 → 0.1060 | +10.2% |
| create index shuffled keys · NORMAL | 1 | 1.019× | 1.091× | 0.1275 → 0.1185 | -7.1% |

### SQL end-to-end controls

Primary (`benchmarks/results/target12-round27-sql.json`), R26 control (`benchmarks/results/target12-round27-control-sql.json`), Repeat (`benchmarks/results/target12-round27-repeat-sql.json`), R26 repeat control (`benchmarks/results/target12-round27-control-repeat-sql.json`).

| Scenario | Ops/batch | Primary | Repeat | Managed R26 → R27 ms | Change |
| --- | ---: | ---: | ---: | ---: | ---: |
| prepare finalize · NORMAL | 2,500 | 0.962× | 0.961× | 1.0053 → 0.9735 | -3.2% |
| prepared primary key lookup · NORMAL | 10,000 | 0.927× | 0.976× | 1.5546 → 1.5512 | -0.2% |
| batched insert · NORMAL | 1,000 | 1.037× | 1.102× | 0.2000 → 0.2001 | +0.0% |
| batched insert · FULL | 1,000 | 1.074× | 1.131× | 0.2408 → 0.2410 | +0.1% |
| single insert commits · NORMAL | 100 | 1.198× | 1.200× | 0.7134 → 0.6796 | -4.7% |
| single insert commits · FULL | 100 | 1.127× | 1.106× | 4.0901 → 3.6348 | -11.1% |
