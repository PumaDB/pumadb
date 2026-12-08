# M19.12: public fuzz inputs and sample databases

M19.12 adds complete local macOS execution of the acquired public fuzz inputs,
retained Tcl fuzz regressions and sample databases. It uses pinned SQLite
3.54.0 as the independent reference. Debug and Release, with WAL/NORMAL and
WAL/FULL, have separate receipts. M19.13 corpus-wide reconciliation and M19.14
three-platform qualification remain separate tasks.

## Coverage and denominators

| Population | Original identities per build/mode | Execution |
| --- | ---: | --- |
| Eight fuzzdata databases | 46,391 | Every original driver-selected DB/SQL combination |
| Six retained Tcl fuzz sources | 80,092 | 80,085 direct passes and seven reviewed counterparts |
| Acquired test-dbs | 449 records | 437 executable assertions/queries and 12 original memo controls |
| Seed/campaign companions | 576 | 445 optimizer comparisons, nine dbfuzz2 commands, one dbfuzz check, one strict gnomeshell companion, 120 original fuzzy inputs |
| Managed fuzzy resource faults | 380 assertions | All 240 transient/persistent schedules for the 120 original inputs |

The independent, unchanged native `fuzzcheck` also completes all **46,391**
combinations. Its log reports cumulative counts, not per-file counts. The
unchanged native `fuzz_malloc.test` reports **7,333** checks; these allocator
positions are not interchangeable with managed resource-failure positions.
The original 120 accepted SQL inputs are shared by the seed and resource-fault
lanes, so their populations must not be summed as distinct SQL inputs.

| Fuzzdata source | Actual combinations |
| --- | ---: |
| fuzzdata1.db | 9,917 |
| fuzzdata2.db | 9,959 |
| fuzzdata3.db | 2,316 |
| fuzzdata4.db | 2,575 |
| fuzzdata5.db | 8,834 |
| fuzzdata6.db | 3,896 |
| fuzzdata7.db | 8,145 |
| fuzzdata8.db | 749 |

The **35,932 SQL rows and 10,461 database rows are inventory counts**. Sources
3 and 7 apply one SQL input to every database image; sources without DB rows
use an empty image; combined inputs select their own decoded image. The
[combination ledger](../../tests/PumaDB.SqliteParityTests/UpstreamM19/fuzz-corpus.json.gz)
records each SQL ID, DB ID, driver, original SHA-256, decoded image/SQL hashes,
SQL offset and configuration/optimizer bits.

The [source review](../../tests/PumaDB.SqliteParityTests/UpstreamM19/public-review.json)
accounts for all **37 fuzz-named files**: 17 directly executed inputs, six
drivers, three existing FTS/RTREE owners, one generator helper, one image
recipe, one CLI driver and eight excluded optional-extension sources. Existing
FTS/RTREE cases retain their prior owners and are not counted as new tests.

The [sample ledger](../../tests/PumaDB.SqliteParityTests/UpstreamM19/sample-corpus.json)
accounts for all **28 acquired files**: 15 executed database images, six
companions and seven RBU-only files. It retains schema/module review, page
sizes, encodings, full selftest tables and all 13 SSB queries. Both original
endian WAL pairs are copied intact and read before any configuration or
checkpoint operation. UTF-16BE, UTF-8, embedded NULs, BLOBs, 512/4096-byte pages,
JSON, the 500,000-entry RTREE fixture and corruption checks all execute.

## Driver and oracle contracts

`FuzzCorpus` follows `fuzzcheck.c`, `ossfuzz.c` and `fuzzinvariants.c`:

- `runSql` continues using prepare tails after ordinary SQL errors. OSS-Fuzz
  stops at the first error, retains its selector byte, FK switch, text-column
  callbacks and output-row budget. Original embedded NUL termination is kept.
- Combined inputs use SQLite's complete-statement boundaries, including trigger
  bodies, debug parameter bindings and original invariant generation. Progress
  checks include every semicolon, even inside incomplete or quoted statements.
- All 749 combined payloads are decoded independently by the managed port and
  verbatim extracted C functions. Their lengths, bytes and offsets must match.
  Managed invariant SQL is also checked against the original C generator.
- Original default length, pattern, expression, instruction and progress limits
  are retained by driver. Private file ceilings are 10,000,000 bytes for
  `runSql` and 104,857,600 for combined/dbfuzz2. The original native run retains
  fuzzdata5's 10,000,000-byte MEMSYS5 configuration. Managed GC/RSS limits are
  explicitly separate from a native allocator arena.
- Supported configuration/optimizer bits are applied. The review names legacy
  DQS/ALTER and optional bytecode, scan-status and strict-aggregate controls
  outside the product profile. The broader unchanged native fuzzcheck build
  enables SQLite's extra fuzz modules; its success does not claim that those
  optional modules were implemented in PumaDB.
- Fuzz SQL/corruption errors are allowed by the original driver contract;
  crashes, leaked caller statements/connections and invariant failures fail.
  Valid samples, deterministic expressions and optimizer companions compare
  complete typed results. Corrupt pages need not produce identical diagnostic
  text or reach the same error at the same internal instruction.

Each engine gets its own private image. Original bytes remain immutable.
For managed writable corruption fixtures, only recognized rollback headers
are converted from 1/1 to 2/2 for the WAL pager. The original combined native
driver makes the inverse 2/2-to-1/1 conversion for deserialization. Read-only
samples and their WAL files are unchanged.

The native helper exposes fixed ABI calls for SQLite's variadic test controls;
direct fixed-argument calls are invalid on Apple ARM64. SQLite's internal FTS
statement cache is allowed to live until connection close. Caller statements
must be finalized, and `sqlite3_close` must succeed.

`optfuzz-db01.c` supplies its exact **17,920-byte** image with all **27** original
tables/views. Its random generation recipe is not rerun. The 445 additional
queries compare optimizer-on/off results on both engines using a fixed LCG
seed. The original Tcl generator supplies all 120 accepted fuzzy malloc inputs.
Original RANDOM/RANDOMBLOB calls still execute; separate deterministic controls
replace only those volatile calls for result equality. No random-output equality
or native/managed allocation-position equivalence is claimed.

## Retained Tcl cases and reviewed boundaries

| Original source | Expanded assertion identities |
| --- | ---: |
| test/dbfuzz001.test | 11 |
| test/fuzz-oss1.test | 3 |
| test/fuzz.test | 35,035 |
| test/fuzz2.test | 32 |
| test/fuzz3.test | 45,002 |
| test/fuzz4.test | 9 |

[public-tcl.json.gz](../../tests/PumaDB.SqliteParityTests/UpstreamM19/public-tcl.json.gz)
retains original IDs, occurrences, source lines and command/golden hashes.
Qualification verifies every native and managed assertion verdict, exact
population/order and clean source completion. The original generators execute
without sampling.

Seven original expectations have explicit entries in
[exclusions.json](../../tests/PumaDB.SqliteParityTests/UpstreamM19/exclusions.json):

| Original expectation | Retained managed coverage |
| --- | --- |
| dbfuzz001-101a | Same damaged page; exact managed fragmentation diagnostic |
| dbfuzz001-110 | Same DELETE; earlier CORRUPT rejection with no changes |
| dbfuzz001-200 | Same malformed schema; CORRUPT with the offending object named |
| dbfuzz001-320 | Same image; pointer-map corruption reported by integrity_check |
| dbfuzz001-420, dbfuzz001-440 | MEMORY/PERSIST transitions excluded; WAL companion preserves all three INSERTs, exclusive locking, rollback, integrity and reopen in both durabilities |
| fuzz-oss1-gnomeshell | Full schema/query companion replaces one legacy DQS literal and the native EXPLAIN opcode regex; original native assertion retained |

`fuzz3.test` deliberately reopens a file while a temporarily corrupted header
is still present, then restores the byte before SQL. SQLite opens lazily. The
narrow fixture adapter defers only that failed reopen until the original byte
restoration; it neither repairs the corrupt payload nor omits a SQL statement.
Its cache-stat hook reports actual managed cached pages.

Other excluded inputs are the optional `ext/misc/fuzzer.c` extension and its
three tests; the session/changeset drivers, test and data; optional dbstat's one
dbfuzz2 SELECT; CLI-only option/opcode/salvage behavior; and these RBU files:
`rbu/README.txt`, `rbu/kjvbible-u16be.sql`, `rbu/kjvbible-u8.sql`,
`rbu/manyblobs-4k.sql`, `rbu/manyblobs-512.sql`, `rbu/rbu_round_trip.tcl`,
`rbu/run_rbu_tests.tcl`. Their underlying sample databases are included.
There are no applicable original-input resource deferrals.

## Defects fixed

[public-regressions.json](../../tests/PumaDB.SqliteParityTests/UpstreamM19/public-regressions.json)
connects six defect families to immutable original payloads/assertions and the
14 parameterized/minimized tests in
[M19PublicCorpusRegressionTests.cs](../../tests/PumaDB.Tests/M19PublicCorpusRegressionTests.cs).

| Defect | Original trigger | Fix |
| --- | --- | --- |
| Missing trailing schema SQL | sqliterepo.db implicit index | Accept historical four-field records with trailing NULL; preserve integrity and VACUUM |
| Whole-database integrity retention | employee.db | Stream table rows/index keys; structural checks traverse overflow ownership without retaining payloads |
| Empty FK transaction crash | fuzzdata5 SQL 1094, 5380, 5437, 6810 | Skip unloaded catalogs with no pending FK work |
| Damaged stored index name | Four fuzz3 mutations | Validate stored named columns while loading schema and return CORRUPT |
| Pointer-map offset underflow | dbfuzz001-320 and three fuzz3 mutations | Validate page order before unsigned arithmetic |
| Debug stack overflow | fuzzdata5 SQL 7047 | Smaller binary binding frames and bounded scalar evaluation/validation recursion; explicit storage only for deep chains |

The deep-expression companions retain native errors at 900/999 terms with
constant and parameter operands. Existing shallow scalar evaluation still
allocates zero bytes. The BLOB ownership regression verifies that integrity
checking releases earlier row payloads and fails on the frozen pre-fix engine.
The original employee fixture formerly exceeded **2,408,398,848 bytes RSS** and
was terminated; the final Release runs complete at approximately **94 MB RSS**.

## Execution, reproducibility and evidence

`PublicCorpusPorts` supplies 56 file/mode NUnit owners, `PublicTclCorpusPorts`
another 14, and `PublicCorpusContractTests` 17 protocol/oracle tests. A passing
receipt requires the current engine/worker/native hashes, the exact record
identity/order and result digest, complete population, clean disposal, zero
exit status and no deadline/resource stop. Contract tests intentionally crash,
hang, omit summaries, truncate populations and simulate leaks/low disk/RSS
limits to verify that none can be counted as passes.

Processes have bounded deadlines and RSS. Disk supervision keeps at least 20%
free plus 2 GiB headroom. Completed large traces are losslessly gzip-compressed
only after verifying their decompressed SHA-256; archive receipts preserve
the original and compressed identities. Original corpora and failure inputs
are retained under `artifacts/m19-public/`.

`tools/m19/public_review.py --reproduce` independently rebuilds each inventory
twice, compares it to the retained manifest and verifies the unchanged native
fuzzcheck population. Sample memo records remain distinguishable from SQL.
Seed/query originals and deterministic inputs must reproduce byte-for-byte.

Local reproduction, after the existing M19 native/corpus acquisition setup:

```sh
python3 tools/m19/public_review.py --reproduce
python3 tools/m19/run_public_qualification.py --output artifacts/m19-public/new-run
```

Original native malloc evidence can be regenerated with:

```sh
python3 tools/m19/run_fts_native_faults.py test/fuzz_malloc.test \
  --seconds 3600 --output artifacts/m19-public/new-native-malloc
```

The original fuzzcheck build command and execution receipts are retained in
`artifacts/m19-public/native-original/`. `public_faults.py` verifies the pinned
unobserved allocator receipt at `artifacts/m19-public/fuzz-malloc-original/`;
changing that reference requires preserving and requalifying its source,
helper, native executable and log identities.

Final qualification is retained in
`artifacts/m19-public/qualification-final/completion.json`,
with current production hashes agreeing across every lane:

| Local macOS result | Release | Debug |
| --- | ---: | ---: |
| Full engine tests | 5,148 pass; 12 platform skips | 5,148 pass; 12 platform skips |
| Public corpus NUnit owners | 70 pass | 70 pass |
| Protocol/oracle contract tests | 17 pass | 17 pass |
| Fuzzdata input executions, both modes | 92,782 | 92,782 |
| Sample records, both modes | 898 | 898 |
| Seed/campaign records, both modes | 1,152 | 1,152 |
| Tcl direct assertions, both modes | 160,170 | 160,170 |
| Tcl reviewed counterparts, both modes | 14 | 14 |
| Managed resource-fault assertions, both modes | 760 | 760 |

The original failed qualification logs remain available. Final engine results
are the `Release-engine-verified.log` and `Debug-engine-verified.log` receipts:
the minimized memory assertion was changed from process-wide GC byte deltas to
per-row weak ownership, with no production change. The latter detects the
original defect on the frozen old engine and avoids counting unrelated NUnit
allocations. The final memory test retains one BLOB buffer, versus 16 before.

The minimum sampled free-disk fraction in the final binary-corpus processes
was **21.69%**. Trace compression retains every byte and original identity.
Native SQL/reference evidence, original failure payloads and the reproducibility
receipt remain alongside the final reports.

The [matched performance record](../performance/performance-m19-public-fuzz.md)
has no repeated >10% regression across 28 common controls. Its cumulative
<1× / <1.2× / <1.6× / <2× / <5× counts are **2 / 12 / 17 / 23 / 28**.
The original 448-scenario denominator is unchanged; this milestone does not
replace its three-platform performance run.
