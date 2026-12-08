#!/usr/bin/env python3
"""Render the second M9 performance pass without changing historical evidence."""
import hashlib
import json
from pathlib import Path
from statistics import median

ROOT = Path(__file__).resolve().parents[1]
RESULTS = ROOT / 'benchmarks/results'
PREFIX = 'm9-opt2-final'


def read(name):
    return json.loads((RESULTS / (name + '.json')).read_text())


def indexed(name):
    return {(r['workload'], r['phase']): r for r in read(name)['measurements']}


def ratio(n):
    return f'{n:.2f}×'


def delta(current, baseline):
    return current['managed']['elapsedMs'] / baseline['managed']['elapsedMs'] - 1


def pct(n):
    return f'{n:+.1%}'


def allocation(row):
    return median(row['managed']['allocatedBytesPerRepeat']) / row['operationsPerRepeat'] / 1024


def scenario(row):
    return ' / '.join(str(row[k]) for k in ['workload', 'phase', 'transactionProfile', 'managedInput', 'durability', 'reference'] if row.get(k) is not None)


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def pair(kind):
    return [indexed(f'{PREFIX}-{role}-{kind}-{repeat}') for role, repeat in
            [('baseline', 'primary'), ('current', 'primary'), ('baseline', 'repeat'), ('current', 'repeat')]]


archive = ROOT / 'artifacts/performance/m9-opt2-final'
baseline_archive = ROOT / 'artifacts/performance/m9-opt1-verified'
engine_hash = digest(archive / 'PumaDB.SqlBench/PumaDB.dll')
baseline_hash = digest(baseline_archive / 'PumaDB.SqlBench/PumaDB.dll')
assert all(digest(p) == engine_hash for p in archive.rglob('PumaDB.dll'))
assert digest(ROOT / 'tests/PumaDB.Tests/bin/Release/net10.0/PumaDB.dll') == engine_hash
assert 'Passed:  3089' in (ROOT / 'artifacts/performance/m9-opt2-full-tests.log').read_text()
assert '0 Warning(s)' in (ROOT / 'artifacts/performance/m9-opt2-build.log').read_text()
for entry in json.loads((archive / 'archive.json').read_text()):
    name = entry['project']
    assert entry['engineSha256'] == engine_hash
    assert entry['harnessSha256'] == digest(baseline_archive / name / (name + '.dll'))

manifest = dict(schemaVersion=1, kind='m9-optimization-2-evidence', date='2026-10-16',
    baselineCommit='33fd3ff', baselineEngineSha256=baseline_hash, finalEngineSha256=engine_hash,
    finalArchive=str(archive.relative_to(ROOT)),
    sqlHarnessSha256=digest(archive / 'PumaDB.SqlBench/PumaDB.SqlBench.dll'),
    nativeBuiltinsSha256=digest(ROOT / 'artifacts/native/builtins/libpumadb_builtins_bench.dylib'),
    tests=dict(passed=3089, failed=0, skipped=0),
    evidence=[dict(path=p, sha256=digest(ROOT / p)) for p in [
        'artifacts/performance/m9-opt2-build.log', 'artifacts/performance/m9-opt2-full-tests.log',
        'tests/PumaDB.Tests/TestResults/m9-opt2-full.trx', 'artifacts/performance/m9-opt2-final/archive.json',
        'artifacts/performance/m9-opt2-in-baseline-tests.log',
        'artifacts/performance/m9-opt2-format-baseline-tests.log']], reports=[])
for path in sorted(RESULTS.glob('m9-opt2-*.json')):
    report = json.loads(path.read_text())
    manifest['reports'].append(dict(path=str(path.relative_to(ROOT)), sha256=digest(path),
        engineSha256=report.get('managedAssemblySha256'), kind=report.get('kind')))
(RESULTS / 'm9-optimization-2-manifest.json').write_text(json.dumps(manifest, indent=2) + '\n')

text = ['''# M9 performance optimization, pass 2

Updated 2026-10-16. Local macOS arm64 / Apple M4 Max / .NET 10 Release,
untiered JIT, pinned SQLite 3.54.0. **3,089 tests pass, zero failures/skips;
Release builds with zero warnings/errors.** Grammar/Lemon and both function/runtime
catalog checks pass. The baseline is the previous verified optimization pass,
commit `33fd3ff`, with all original fixtures retained. The overall 1.2× objective
remains open; common JSON, formatting and advanced-query gaps are not exceptions.

Each slowdown is **managed median / native median**. Time changes compare managed
elapsed times directly. Both engine orders are measured; each SQL process alternates
native/managed samples with three warmups and seven recorded pairs. Setup, verification
and plan reporting are outside timing. Every SQL case validates row counts and typed
multiset checksums; differential tests also check ordering and raw bytes. Allocation
includes owned managed results; native allocation is not measured.

## Implemented changes and SQLite comparison

| Area | Root cause and change | Source and correctness evidence |
| --- | --- | --- |
| JSON construction/rendering | Quoted strings used a temporary writer and byte array before copying to the JSON builder. Copy ordinary UTF-8 runs and escapes directly into the private output builder; write integer arguments from stack storage. Pretty-print indentation stays in UTF-8. | `json.c:jsonAppendString/jsonAppendSqlValue/jsonTranslateBlobToPrettyText`; `JsonBinary.Builder.Quoted`, `AppendSql`, `Render`. Tests cover all controls, invalid UTF-8, UTF-16 databases, embedded NUL, growth and retained output. JSONB construction retains SQLite's text-then-parse wire representation. |
| Correlated JSON cursors | Each outer row allocated a cursor, argument wrappers and private row. Reuse built-in cursor/argument/row frames within one execution, with a stack per plan for nested use. Direct scalar argument spans avoid public wrapper allocations. | `vdbe.c:OP_VOpen/OP_VFilter`, `json.c:jsonEachOpen/jsonEachFilter/jsonEachCursorReset`; `Database.VirtualCursorFrame`, `ReusableVirtualIterator`. SQLite frees its parent array on filter; C# safely retains capacity after clearing references. Tests cover nested cursors, subqueries, CTEs, retaining consumers, partial reset and filter-error recovery. Application virtual-table callback behavior is preserved. |
| Integer formatting and SQL quoting | Integer fields built strings, precision padding, comma insertions and UTF-8 intermediates. Write digits, flags, padding and separators directly to the output writer. SQL quoting sizes its output once and fills the final buffer, or writes directly into printf output. | `printf.c:etDECIMAL/etRADIX/etORDINAL`; `SqlitePrintf.AppendInteger/QuoteSize/WriteQuote`. Native comparisons cover signed boundaries, unsigned/radix/ordinal formats, large precision, Unicode, malformed UTF-8 and all three database encodings. Exact floating decoding/rounding is unchanged. |
| JSON edits | Primitive replacement nodes used 128-byte builders and temporary numeric text. Each changed ancestor used another builder and compacted its header. Allocate final node/ancestor extents directly, copy each segment once and preserve headers when size is unchanged. | `json.c:jsonFunctionArgToBlob/jsonBlobEdit/jsonAfterEditSizeAdjust`; `JsonBinary.FromSql/EditNode/PadReplacement`. Tests cross 11/12, 255/256 and 65,535/65,536 boundaries, retain nonminimal headers, duplicate-label/left-to-right edit behavior and borrowed-input ownership. This still rebuilds ancestors for each edit; a single private edit buffer remains future work. |

The expanded tests found two pre-existing correctness defects, reproduced by running
the new tests against the immutable baseline engine: JSON `IN` scans discarded rows
when distinct documents reused a row position; and printf byte precision could return
unconverted truncated UTF-8 in a UTF-16 database. JSON rowids now have explicit filter-local
identity, and printf applies SQLite's connection-encoding conversion before publication
(`vdbeapi.c:setResultStrOrError/sqlite3_result_str`). All current tests pass. The baseline
failure logs are preserved as evidence, not current failures.

## Evidence and reproduction

''', f'Final engine SHA-256: `{engine_hash}`.\n\nBaseline engine SHA-256: `{baseline_hash}`.\n\n',
f'The [evidence manifest](../../benchmarks/results/m9-optimization-2-manifest.json) hashes {len(manifest["reports"])} reports plus build/test evidence. ',
'''The [SQL comparison manifest](../../benchmarks/results/m9-opt2-final-comparison-manifest.json),
[earlier controls manifest](../../benchmarks/results/m9-opt2-controls-manifest.json),
[regression repeats](../../benchmarks/results/m9-opt2-followup-manifest.json) and
[short maintenance diagnostics](../../benchmarks/results/m9-opt2-maintenance-check-manifest.json)
record commands and binary hashes. All five benchmark harnesses are byte-identical
to the baseline. Engine DLL/PDB files were replaced before timing; builds, tests,
edits and benchmarks did not overlap timing runs. Production native imports remain
OS/VFS services only.

```sh
python3 tools/run-m9-comparison.py --baseline artifacts/performance/m9-opt1-verified --current artifacts/performance/m9-opt2-final --prefix m9-opt2-final
python3 tools/run-m8-controls.py --prefix m9-opt2-controls --current artifacts/performance/m9-opt2-final --baseline artifacts/performance/m9-opt1-verified
python3 tools/render-m9-optimization-2.py
```

## Implementation checkpoints

These individual checkpoints compare with the fresh baseline run. The final paired
tables below provide the repeated result; checkpoint timings are not substituted for it.

| Checkpoint / scenario | Baseline slowdown → checkpoint | Managed time | KiB/execution baseline → checkpoint |
| --- | ---: | ---: | ---: |
''']
initial = indexed('m9-opt2-baseline-builtins')
for stage, cases in [('buffer', ['json_construct', 'jsonb_construct', 'json_pretty', 'json_aggregate']),
                     ('cursor', ['json_each', 'json_tree', 'jsonb_each', 'jsonb_tree']),
                     ('format', ['format_integer', 'unicode']),
                     ('edit', ['json_mutate', 'jsonb_mutate', 'json_insert_array'])]:
    checkpoint = indexed(f'm9-opt2-{stage}-builtins')
    for name in cases:
        b, c = initial[name, 'execute'], checkpoint[name, 'execute']
        text.append(f'| {stage} / {name} | {ratio(b["slowdown"])} → {ratio(c["slowdown"])} | {pct(delta(c,b))} | {allocation(b):.1f} → {allocation(c):.1f} |\n')

for kind, phases in [('builtins', ['execute', 'prepare']), ('queries', ['prepare', 'execute'])]:
    b, c, br, cr = pair(kind)
    assert len(c) == (60 if kind == 'builtins' else 38)
    assert all(r['status'] == 'measured' for r in [*b.values(), *c.values(), *br.values(), *cr.values()])
    for phase in phases:
        text.append(f'\n## All {"M9 built-in" if kind == "builtins" else "M8 query control"} {phase} scenarios\n\n')
        if kind == 'builtins' and phase == 'execute':
            text.append('Correlated TEXT `json_each`, correlated JSONB `json_tree`, and tiny constant TEXT-input `jsonb_each/tree` have different inputs and columns. Their ratios do not establish a controlled text-versus-binary speedup. Original short batches remain timing-sensitive.\n\n')
        text.append('| Scenario | Baseline slowdown primary / repeat | Final slowdown primary / repeat | Managed-time change primary / repeat | KiB/operation baseline → final |\n| --- | ---: | ---: | ---: | ---: |\n')
        for k, row in c.items():
            if k[1] == phase:
                text.append(f'| {k[0]} | {ratio(b[k]["slowdown"])} / {ratio(br[k]["slowdown"])} | {ratio(row["slowdown"])} / {ratio(cr[k]["slowdown"])} | {pct(delta(row,b[k]))} / {pct(delta(cr[k],br[k]))} | {allocation(b[k]):.2f} → {allocation(row):.2f} |\n')

text += ['''
## Regression investigations

No M8/M9 prepare or execute case increases above 10% in either final pair. All M8
preparation allocation matches baseline. Built-in preparation allocation is unchanged
except a 1.6-byte/prepare sample difference for index metadata. Execution-local frame
bookkeeping adds eight bytes to QueryExecution; ordinary workloads retain that small
fixed cost. The tables report actual changes, including small timing increases.

| Original flag | Follow-up evidence and conclusion |
| --- | --- |
| Hot owned pager read +14.7% | Native time also rose; slowdown 2.01× → 1.99×. Reversed/repeated managed changes +0.5%/+0.0%, ratios 2.02×/2.04×. No storage code changed. |
| Original index-prefix seek +18.7% | Native time also rose; slowdown 1.44× → 1.42×. Repeats +0.9%/−0.2%, ratios 1.41×/1.40×. Original native/managed ownership contracts retained. |
| Short shuffled CREATE INDEX +56.0% | Native +63.9%; slowdown 1.067× → 1.015×. First repeats +15.8%/+8.3%, at 1.17×/1.18×. Three additional paired processes gave −2.3%, −9.5%, +86.7%; their native changes were −2.7%, −7.2%, +96.3%, and ratios 1.02×/1.06×/1.06×. Allocation is identical. Absolute sub-millisecond timings remain variable; no stable engine-specific >10% regression is established. |
| Additional first-follow-up flags | NORMAL pager batch +25.5%, BLOB range write +11.6%, CREATE INDEX with existing indexes +14.6%. Reversed repeats are +1.0%, −1.1%, −1.1%. Both reports remain available. |

These finite warm runs support the changes without a persistent >10% regression in
the retained controls. They do not prove zero variation or universal non-regression.
In particular, do not interpret favorable I/O slowdown ratios as engine improvements.

## All original M1–M7 controls

The 179 original rows retain native-owned diagnostics separately from original
ownership contracts, and FULL native-default separately from conservative PSOW.

| Report / scenario | Baseline native slowdown | Final native slowdown | Managed-time change |
| --- | ---: | ---: | ---: |
''']
count = 0
for path in sorted(RESULTS.glob('m9-opt2-controls-current-*.json')):
    current = json.loads(path.read_text())['measurements']
    baseline = {scenario(r): r for r in json.loads(path.with_name(path.name.replace('-current-', '-baseline-')).read_text())['measurements']}
    name = path.stem.removeprefix('m9-opt2-controls-current-')
    assert len(current) == len(baseline)
    for row in current:
        before = baseline[scenario(row)]
        text.append(f'| [{name}](../../benchmarks/results/{path.name}) / {scenario(row)} | {ratio(before["slowdown"])} | {ratio(row["slowdown"])} | {pct(delta(row,before))} |\n')
        count += 1
assert count == 179
text += ['''
## Remaining targets, in order

1. **JSON execution and paths.** Correlated cursor/wrapper/private-row allocations are
   removed, but each scan still parses its TEXT document and enters the generic query
   iterator pipeline. `JsonTableModule` constructs UTF-16 path strings and converts them
   for publication. Compare a private UTF-8 path stack and cursor-local parse capacity
   against SQLite's `JsonString`/`JsonParse`, proving retained columns never observe reuse.
2. **JSON mutation and merge patch.** Exact-sized copies improve simple edits, but multiple
   paths rebuild ancestors repeatedly. `Patch` also allocates member lists, node wrappers
   and decoded labels. SQLite's `jsonBlobEdit/jsonMergePatch` edits one private binary
   buffer. Explore that design with duplicate keys, header padding, errors and mutation
   order preserved; never mutate cached or caller-owned JSONB.
3. **JSONB construction.** Quoted intermediates are gone. Nested JSONB functions still
   render containers to text and parse back, as the current SQLite constructors do.
   Consider direct canonical emission only with byte-for-byte native wire checks,
   including JSON5, floating lexemes and nonminimal incoming headers.
4. **Formatting.** Integer and SQL-quote intermediates are removed. Printf still allocates
   its output writer and final copy; real formatting still produces exact decimal text
   plus UTF-8 conversion. A bounded stack/private output buffer is the next experiment.
   Do not substitute .NET floating formatting for SQLite's exact algorithm.
5. **Aggregates/windows and preparation.** JSON output is cheaper, but general aggregate
   operand dispatch, ordered-sort payload ownership and immutable window publication
   remain. Reuse private operand frames and capacity while preserving spill subtypes.
   Virtual-table AST/semantic planning still costs several native times; preparation
   and execution remain separate metrics.
6. **Date and earlier layers.** Date parsing remains about 1.6×; SQL modifier concatenation
   and numeric/scalar dispatch remain candidates. Wide records, short/opposite-endian
   conversion, owned B-tree scans, lock ownership and M8 complex queries retain their
   documented gaps. This pass does not relabel common cases as exceptions.

M10 API completion and M11 FTS4/FTS5/RTREE remain pending. No native SQLite production
fallback was introduced. These results cover the local warm macOS workload, not other
platforms, cold caches, concurrent throughput or power-loss durability certification.
''']
(ROOT / 'docs/performance/performance-m9-optimization-2.md').write_text(''.join(text))

def interval(values):
    return ratio(min(values)) if min(values) == max(values) else f'{min(values):.2f}–{max(values):.2f}×'


status = ['''# Current M1–M9 performance status

Updated 2026-10-16, local macOS arm64 / Apple M4 Max / .NET 10 Release, untiered JIT.
**M9 is functionally complete. All 3,089 tests pass with no failures or skips;
Release builds with zero warnings/errors. The overall 1.2× objective remains open.**
Production execution remains managed; native calls supply OS/VFS services only.

The current [second M9 optimization report](performance-m9-optimization-2.md) covers
all 30 built-in scenarios in both phases, all 19 M8 queries and 179 M1–M7 controls.
The [evidence manifest](../../benchmarks/results/m9-optimization-2-manifest.json) hashes
69 reports and identifies the exact tested engine. The [first optimization pass](performance-m9-optimization-1.md),
[M9 completion report](performance-m9.md) and [coverage matrix](../milestones/milestones-m9.md)
remain available. M10 API completion and M11 FTS4/FTS5/RTREE remain pending.

Every slowdown is managed median / native median. Ranges below cover the final
primary/repeat runs; managed changes use elapsed times directly. Allocation is per
whole SQL execution, including owned result rows. Native allocation is not measured.

This pass makes JSON construction 27–29% faster, integer formatting 23–26% faster,
Unicode quoting 14% faster, JSONB mutation 16–17% faster and correlated JSON traversal
11–15%/10–12% faster versus the previous verified pass. No M8/M9 scenario increases
above 10% in either final pair. The maximum increases are 6.5% for M9 preparation
and 4.6% for M8 preparation; M8/M9 execution increases stay below 4.4%.

## Earlier layers

| Layer/scenario | Current native slowdown | Assessment |
| --- | --- | --- |
| M1 dense / alternating 143-column records | Encode 2.21× / 2.04×; decode 0.99× / 0.83× | Wide encoding remains open; NULL-heavy header 0.84× / 0.93×. Original fixtures retained. |
| M1 numeric/text conversion | Decimal affinity UTF-8 1.04× / UTF-16LE 1.06×; short UTF-16LE/BE→UTF-8 1.50× / 1.45× | Source unchanged. Short/opposite-endian conversion remains open. |
| M2 VFS | File I/O/path/transitions 1.02–1.10× | Held database lock 2.00×, database owner churn 2.30×; generic owner churn 53.05×. |
| M3 reads | Caller-buffer hot/range 1.07× / 1.08×; owned hot lease 1.99× | Owned hot repeats 2.02–2.04×; cyclic owned read 1.12×. Ownership contracts remain separate. |
| M3 NORMAL | Batch 0.94×; growing WAL 1.34–1.37× | Growing transactions remain above target. |
| M3 FULL | Native-default batch 0.98×; 300 commits 1.16×; 3,000 commits 1.26× | I/O-sensitive. Conservative PSOW: 0.96× / 1.05× / 1.03×. All repeats retained in raw reports. |
| M4 original B-tree controls | Owned seek 1.26×, scan 1.57×, index-prefix seek 1.42× | Prefix repeats 1.40–1.41×. Native-owned diagnostics are separate: seek 0.98×, scan 0.63×, index 1.13×. |
| M5 preparation | Point query 1.59–1.63×; wide-16 1.39–1.41×; named-64 0.62–0.64× | String/UTF-8 and held-read/autocommit controls retained. |
| M5 original owned UTF-8 tails | Long tail up to 2.71×; full-SQL diagnostic 2.75×; quoted tail 3.45× | Complete SQL and tail bytes/offsets retained. Short batches remain GC-sensitive. |
| M6 execution | Expression/lookup/narrow scan 1.00–1.08× | Wide projection 0.61×; sparse parameter metadata 0.37×. |
| M7 sustained DML | 1.01–1.15× | All DML, maintenance, NORMAL and FULL controls retained. |

Hot pager reads and index-prefix seeks initially rose 14.7%/18.7% in managed time,
alongside native increases; their repeat changes were +0.5%/+0.0% and +0.9%/−0.2%.
Short shuffled index creation varied substantially in both engines. Additional pairs
gave −2.3%, −9.5%, +86.7% managed changes against −2.7%, −7.2%, +96.3% native changes;
their native slowdown ratios were 1.02–1.06×. The report retains every flagged run,
the earlier +15.8%/+8.3% follow-ups and other transient flags. No stable engine-specific
>10% regression is established; this is not a claim of zero variation.

## M8 query scenarios

| Query | Execute slowdown | Prepare slowdown | Managed execute change primary / repeat |
| --- | ---: | ---: | ---: |
''']
b, c, br, cr = pair('queries')
for k, row in c.items():
    if k[1] == 'execute':
        prep = (k[0], 'prepare')
        status.append(f'| {k[0]} | {interval([row["slowdown"], cr[k]["slowdown"]])} | {interval([c[prep]["slowdown"], cr[prep]["slowdown"]])} | {pct(delta(row,b[k]))} / {pct(delta(cr[k],br[k]))} |\n')
status += ['''
All M8 preparation allocations match the previous verified build. Complex query
execution and planning remain open targets; this M9 pass does not claim to resolve them.

## M9 built-in scenarios

| Scenario | Execute slowdown | Prepare slowdown | Managed execute change primary / repeat | KiB/execution before → after |
| --- | ---: | ---: | ---: | ---: |
''']
b, c, br, cr = pair('builtins')
for k, row in c.items():
    if k[1] == 'execute':
        prep = (k[0], 'prepare')
        status.append(f'| {k[0]} | {interval([row["slowdown"], cr[k]["slowdown"]])} | {interval([c[prep]["slowdown"], cr[prep]["slowdown"]])} | {pct(delta(row,b[k]))} / {pct(delta(cr[k],br[k]))} | {allocation(b[k]):.1f} → {allocation(row):.1f} |\n')
status += ['''
Correlated `json_each` uses 64 TEXT documents; `json_tree` uses 32 JSONB documents.
The small `jsonb_each/tree` fixtures take constant TEXT input and select different
columns. They do not form a controlled input-format comparison. Tiny constant cases
retain their original short timing batches.

Remaining priorities are JSON path bytes and TEXT parsing/cursor pipeline costs,
single private JSON edit buffers and merge-patch member traversal, canonical JSONB
construction, bounded printf output storage, and aggregate operand frames. Integer
formatting still costs 1.67–1.71× and real formatting 2.37–2.40×; the exact floating
algorithm was preserved. Earlier priorities remain wide records, owned B-tree scans,
lock ownership and advanced-query planning/execution. Full source comparisons and
the next experiment for each target are in the optimization report. These warm local
measurements do not certify other platforms, cold caches or concurrent workloads.
''']
(ROOT / 'docs/performance/performance-status.md').write_text(''.join(status))
print(f'Rendered 60 M9 rows, 38 M8 rows, {count} earlier controls; {len(manifest["reports"])} reports hashed.')
