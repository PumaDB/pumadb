#!/usr/bin/env python3
"""Render the completed first M9 optimization pass and hash its evidence."""
import hashlib
import json
from pathlib import Path
from statistics import median

ROOT = Path(__file__).resolve().parents[1]
RESULTS = ROOT / 'benchmarks/results'
PREFIX = 'm9-opt1-verified'


def read(name):
    return json.loads((RESULTS / (name + '.json')).read_text())


def rows(name):
    return read(name)['measurements']


def indexed(name):
    return {(r['workload'], r['phase']): r for r in rows(name)}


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


def link(name):
    return f'[{name}](../../benchmarks/results/{name}.json)'


archive = ROOT / 'artifacts/performance/m9-opt1-verified'
engine_hash = digest(archive / 'PumaDB.SqlBench/PumaDB.dll')
assert all(digest(p) == engine_hash for p in archive.rglob('PumaDB.dll'))
assert digest(ROOT / 'tests/PumaDB.Tests/bin/Release/net10.0/PumaDB.dll') == engine_hash
assert 'Passed:  3078' in (ROOT / 'artifacts/performance/m9-opt1-full-tests.log').read_text()
assert '0 Warning(s)' in (ROOT / 'artifacts/performance/m9-opt1-build.log').read_text()

manifest = {
    'schemaVersion': 1, 'kind': 'm9-optimization-1-evidence', 'date': '2026-10-16',
    'baselineCommit': '07ff913',
    'baselineEngineSha256': digest(ROOT / 'artifacts/performance/m9-final/PumaDB.SqlBench/PumaDB.dll'),
    'finalEngineSha256': engine_hash,
    'finalArchive': str(archive.relative_to(ROOT)),
    'sqlHarnessSha256': digest(archive / 'PumaDB.SqlBench/PumaDB.SqlBench.dll'),
    'nativeBuiltinsSha256': digest(ROOT / 'artifacts/native/builtins/libpumadb_builtins_bench.dylib'),
    'tests': {'passed': 3078, 'failed': 0, 'skipped': 0},
    'evidence': [dict(path=p, sha256=digest(ROOT / p)) for p in [
        'artifacts/performance/m9-opt1-build.log',
        'artifacts/performance/m9-opt1-full-tests.log',
        'tests/PumaDB.Tests/TestResults/m9-opt1-full.trx']],
    'reports': []
}
for path in sorted(RESULTS.glob('m9-opt1-*.json')):
    report = json.loads(path.read_text())
    manifest['reports'].append(dict(path=str(path.relative_to(ROOT)), sha256=digest(path),
        engineSha256=report.get('managedAssemblySha256'), kind=report.get('kind')))
(RESULTS / 'm9-optimization-1-manifest.json').write_text(json.dumps(manifest, indent=2) + '\n')

text = ['''# M9 performance optimization, pass 1

Updated 2026-10-16. Local macOS arm64 / Apple M4 Max / .NET 10 Release,
`DOTNET_TieredCompilation=0`, pinned SQLite 3.54.0. **3,078 tests pass, with no
failures or skips; Release builds with zero warnings/errors.** Grammar/Lemon,
function-catalog and runtime-catalog generation checks pass. Production native
imports remain OS/VFS services only.

The baseline is the completed M9 engine (`07ff913`), not an incomplete implementation
checkpoint. All original fixtures and ownership contracts are retained. This pass
reduces the largest date/traversal costs and scalar JSON conversion overhead;
the overall 1.2× objective remains open.

Every slowdown is **managed median / native median**. Managed-time changes compare
elapsed times directly, never divide slowdown ratios. Primary and repeat runs reverse
engine order. Native and managed samples alternate within each process (three warmups,
seven recorded pairs). Setup, validation and plan reporting are outside timing;
typed checksums and row counts are verified across resets. Managed allocation includes
owned output rows; native heap allocation is not measured.

## What changed and why

| Area | SQLite comparison and implemented change | Correctness coverage |
| --- | --- | --- |
| JSON table traversal | `json.c:jsonEachNext/jsonEachColumn` walk offsets and parent frames. Replaced recursive C# `yield` traversals with a bounded parent stack and delayed object-key decoding until KEY is requested. | Each/tree, text/binary, depth 1,000, empty containers, nested siblings, root paths, partial reset and retained outputs. |
| Virtual query execution | `wherecode.c` and `vdbe.c` bind cursor columns and consume private registers. Internal built-in queries now bind pure expressions once, remove enforced residual conjuncts and reuse private rows only for proven non-retaining consumers. | Correlated/outer joins, filters, DISTINCT, sorting with a 1 KiB budget, aggregates, windows, materialized CTEs and INSERT/CREATE-AS consumers. Application virtual-table guards remain in place. |
| Omission and ownership rules | Expressions still containing omitted predicates use the interpreter; outer-join omission semantics remain per-row. Retaining consumers keep owned arrays. | Complete virtual-table suite plus newly added join differential tests. |
| Date parsing/output | `date.c:parseDateOrTime/parseModifier/dateFunc/timeFunc/datetimeFunc` scan bytes and emit fixed fields. Parse SQL UTF-8 spans directly; use ASCII case comparison; emit fixed date/time fields into the final owned buffer. | Julian boundaries, negative years, normalization, modifier ordering, timezone/clock behavior, UTF-8/UTF-16, malformed input, long modifiers and embedded NUL. |
| strftime | `date.c:strftimeFunc` appends literal byte runs and fields to one buffer. A 128-byte stack buffer grows into checked private storage; integers write directly to UTF-8. | All specifiers, negative-year padding, long/grown output, malformed literal bytes, NULL/errors and length-limit recovery. Exact SQLite floating formatting remains for fractional/Julian/epoch fields. |
| Scalar JSON paths/dispatch | `json.c:jsonLookupStep` consumes UTF-8 paths. Removed function-name substrings and the path byte→string→substring→byte round trip from extraction, type/count and mutation. | Quoted/escaped/Unicode labels, UTF-16, embedded NUL, raw malformed UTF-8 key bytes, missing/invalid paths, mutation error ordering and nonminimal JSONB headers. |
| Preparation cleanup | A recursive delegate in the first binding implementation forced a captured frame onto the heap, even without virtual tables. A static traversal removes the extra 32 bytes per ordinary prepared query. | Final M8 preparation allocation matches baseline. Final paired timing and all previous control suites retained below. |
| Correctness repair found by new tests | `QueryRowLayout.Unpack` unconditionally accessed `Integer` on a NULL-extended rowid. Restore rowid zero with its NULL-extension flag before accessing payload columns. | Forced-sort outer-join GROUP BY differential tests for all four JSON modules. The faulty line predates this pass. |

## Evidence and reproduction

''', f'Final engine SHA-256: `{engine_hash}`.\n\n',
f'Baseline engine SHA-256: `{manifest["baselineEngineSha256"]}`.\n\n',
f'The {link("m9-optimization-1-manifest")} hashes {len(manifest["reports"])} reports, archived binaries and build/test evidence. ',
f'{link(PREFIX + "-comparison-manifest")}, {link(PREFIX + "-controls-manifest")} and ',
f'{link("m9-opt1-followups-manifest")} record the commands and binary hashes. ',
'''All final benchmark harness binaries are byte-identical to the completed M9 archive;
only `PumaDB.dll`/PDB were replaced. Binaries were frozen before timing. Tests, builds
and benchmarks ran serially; benchmark runs did not overlap edits or other benchmarks.

```sh
DOTNET_CLI_HOME=/tmp/pumadb-dotnet DOTNET_TieredCompilation=0 dotnet test tests/PumaDB.Tests -c Release --no-restore
python3 tools/run-m9-comparison.py
python3 tools/run-m8-controls.py --prefix m9-opt1-verified-controls --current artifacts/performance/m9-opt1-verified --baseline artifacts/performance/m9-final
python3 tools/render-m9-optimization.py
```

Archive the baseline before rebuilding, then copy its five harness directories to
the current archive and replace each engine DLL/PDB with the tested Release build.
The comparison script checks that SQL harness hashes match. Follow-up manifests
include the exact environment selectors for targeted repeats. Baseline and earlier
checkpoints are preserved, including initially flagged results.

## Implementation checkpoints

These first-pass changes are compared with the fresh completed-M9 baseline. They
are individual checkpoints, not the final repeat ranges in the next section.

| Checkpoint | Observation |
| --- | --- |
| Offset cursor | Small constant JSONB-each/tree SQL cases used 25–31% less managed time; correlated each/tree barely changed (−3%/−2%). Cursor traversal alone did not explain the large correlated gap. |
| Bound expressions/private rows | Correlated each/tree fell to 3.53×/2.21× native, with 56%/62% less managed time than the initial baseline. |
| Byte date parsing/direct date output | Parsing fell from 3.63× to 1.54×, with 58% less managed time; allocation fell from 2,923 to 384 KiB per execution. |
| strftime output buffer | Formatting fell to 1.09×, with 30% less managed time and allocation falling from 2,342 to 648.5 KiB. |
| JSON path spans | Final scalar text/binary extraction and JSONB mutation improved further; all final results and allocation figures are below. |
| Preparation review | Preserved the initial join flags and isolated builds; removed the unnecessary captured frame before the verified final runs. |

## All M9 execution scenarios

The correlated TEXT `json_each`, correlated JSONB `json_tree`, and tiny constant
TEXT-input `jsonb_each/tree` queries have different documents, row counts and selected
columns. Their ratios do not establish a controlled text-versus-binary speedup.
Small constant cases retain the original eight-execution batches and are timing-sensitive.

| Scenario | Baseline slowdown primary / repeat | Final slowdown primary / repeat | Managed-time change primary / repeat | KiB/execution baseline → final |
| --- | ---: | ---: | ---: | ---: |
''']
b = indexed(PREFIX + '-baseline-builtins-primary')
c = indexed(PREFIX + '-current-builtins-primary')
br = indexed(PREFIX + '-baseline-builtins-repeat')
cr = indexed(PREFIX + '-current-builtins-repeat')
assert len(c) == len(cr) == 60 and all(r['status'] == 'measured' for r in [*c.values(), *cr.values()])
for k, row in c.items():
    if k[1] != 'execute':
        continue
    text.append(f'| {k[0]} | {ratio(b[k]["slowdown"])} / {ratio(br[k]["slowdown"])} | {ratio(row["slowdown"])} / {ratio(cr[k]["slowdown"])} | {pct(delta(row,b[k]))} / {pct(delta(cr[k],br[k]))} | {allocation(b[k]):.1f} → {allocation(row):.1f} |\n')
text += ['''
## All M9 preparation scenarios

Binding internal virtual-query operands adds a small preparation cost to reduce
execution work. Correlated each/tree preparation is +3.0–3.6%/+5.7–5.8%; those
workloads allocate an extra 648/960 bytes per prepare. This tradeoff is explicit,
not a claim that every metric improved. No final M8/M9 preparation or execution
case increased above 10% in either paired run.

| Scenario | Baseline slowdown primary / repeat | Final slowdown primary / repeat | Managed-time change primary / repeat | KiB/prepare baseline → final |
| --- | ---: | ---: | ---: | ---: |
''']
for k, row in c.items():
    if k[1] != 'prepare':
        continue
    text.append(f'| {k[0]} | {ratio(b[k]["slowdown"])} / {ratio(br[k]["slowdown"])} | {ratio(row["slowdown"])} / {ratio(cr[k]["slowdown"])} | {pct(delta(row,b[k]))} / {pct(delta(cr[k],br[k]))} | {allocation(b[k]):.2f} → {allocation(row):.2f} |\n')

text += ['''
## All M8 query controls

| Scenario / phase | Baseline slowdown primary / repeat | Final slowdown primary / repeat | Managed-time change primary / repeat |
| --- | ---: | ---: | ---: |
''']
b = indexed(PREFIX + '-baseline-queries-primary')
c = indexed(PREFIX + '-current-queries-primary')
br = indexed(PREFIX + '-baseline-queries-repeat')
cr = indexed(PREFIX + '-current-queries-repeat')
assert len(c) == len(cr) == 38
for k, row in c.items():
    text.append(f'| {k[0]} / {k[1]} | {ratio(b[k]["slowdown"])} / {ratio(br[k]["slowdown"])} | {ratio(row["slowdown"])} / {ratio(cr[k]["slowdown"])} | {pct(delta(row,b[k]))} / {pct(delta(cr[k],br[k]))} |\n')

text += ['''
## Regression investigations

The initial review archive is `m9-opt1-final`; the final checked archive is
`m9-opt1-verified`. Do not confuse their hashes or discard the initial flags.

| Flag | Follow-up and disposition |
| --- | --- |
| Initial M8 join preparation +12.4%/+10.2% | Isolated baseline/cursor/query/final comparison measured +1.5% for the same final archive. The captured frame still added 32 bytes; remove it independently of timing noise. Verified final join preparation is +2.0%/−0.7%, with identical allocation. Do not attribute the full timing fluctuation to 32 bytes. |
| Initial left-join/distinct preparation and UNION ALL execution | Initially +11.3%/+7.1%, +15.3%/+0.2%, and −3.7%/+23.4%. No verified final M8 case exceeds +10%. Complete primary/repeat rows above retain the actual changes. |
| Initial JSONB aggregate / json_tree / PRAGMA-table preparation | Initially +12.5%/+3.0%, +10.7%/+7.9%, +11.6%/+6.3%. The final binding traversal removes delegate allocations. Final complete preparation table above shows the remaining costs. |
| Initial control BLOB affinity / quoted SQL tail | Initially +10.0%/+11.1% respectively. Neither increases above 10% in the verified full control run; SQL/tail ownership and all original bytes remain unchanged. |
| Final packed-header encoding +11.7% | Focused original representative-varint fixture repeats at −4.4%/−7.2% managed time; ratios 1.54×/1.51×. No codec implementation changed. |
| Follow-up original 6/7-byte decoding +13.1% | Reverse-order repeat is −2.8%; retain both reports. |
| Final FULL 3,000 commits +10.4% | Native time rises +10.6% in the same comparison; slowdown is effectively unchanged (1.135× → 1.133×). Reversed-order follow-up is +2.4% managed time; current ratio 1.22×. This is I/O variation, not evidence of a storage improvement. |

All flagged scenarios have follow-up evidence; no increase above 10% persists in
the final paired/focused checks. This is a finite warm benchmark assessment, not a
claim of zero variation, equal preparation cost, or universal non-regression.

## All original M1–M7 controls

Native-owned diagnostics remain separate from original ownership contracts.
FULL native-default and conservative PSOW references remain separate. These 179
rows use the verified final engine, including the flags discussed above.

| Report / scenario | Baseline native slowdown | Final native slowdown | Managed-time change |
| --- | ---: | ---: | ---: |
''']
count = 0
for path in sorted(RESULTS.glob(PREFIX + '-controls-current-*.json')):
    current = json.loads(path.read_text())['measurements']
    baseline = {scenario(r): r for r in json.loads(path.with_name(path.name.replace('-current-', '-baseline-')).read_text())['measurements']}
    name = path.stem.removeprefix(PREFIX + '-controls-current-')
    assert len(baseline) == len(current)
    for row in current:
        before = baseline[scenario(row)]
        text.append(f'| [{name}](../../benchmarks/results/{path.name}) / {scenario(row)} | {ratio(before["slowdown"])} | {ratio(row["slowdown"])} | {pct(delta(row,before))} |\n')
        count += 1
assert count == 179
text += ['''
## Remaining targets

| Priority | Current source-based assessment | Next experiment |
| --- | --- | --- |
| JSON correlated cursor lifetime | Recursive iterators and repeated bound-column resolution are removed. Each outer row still opens a cursor, constructs argument wrappers/private rows, and parses TEXT input; path output still allocates strings. | Reuse internal cursors/argument frames within one query execution; retain reentrant plan stacks, reset/error cleanup and owned publication. Build UTF-8 paths only when requested. |
| Date parsing | Direct byte parsing/output removed most allocation. The fixture still produces modifier text through SQL concatenation and generic scalar dispatch; numeric modifiers use the exact numeric parser. | Profile those remaining stages separately before changing Julian/date algorithms. Keep date_parse at ~1.5–1.6× as an open target; strftime is ~1.1×. |
| JSON construction and mutation | Scalar path conversions are gone. Builders, quoted intermediates, text→JSONB construction and rebuilding affected containers remain; compound edits still copy repeatedly. | Append directly into private builders; batch edits into a single private buffer while preserving duplicate labels, nonminimal headers, mutation order, and immutable cached documents. |
| Formatting/Unicode | No formatter algorithm shortcut was taken. General printf and Unicode quoting still create temporary strings/builders. | Direct integer fields and shared bounded output storage; preserve SQLite floating decoding and flags/rounding. |
| JSON aggregate/window | Scalar changes do not remove general aggregate operand dispatch, ordered sorter payload ownership or builder publication. | Reuse aggregate operands/capacity without publishing mutable state; preserve ordered spill subtype envelopes and window behavior. |
| Preparation | The accidental captured frame is removed. AST/semantic binding and generic virtual-table planning still cost several native times; internal bound operands add a small intentional preparation cost. | Bind descriptors/dependencies more cheaply and avoid repeated immutable planning work. Keep preparation and execution metrics separate. |
| Earlier layers | Wide record encoding, opposite-endian conversion, owned B-tree scans, generic lock ownership and several M8 query plans remain above 1.2×. | Continue the recorded layer-specific investigations. Their gaps are not relabeled as uncommon exceptions by this pass. |

M10 API completion and M11 FTS4/FTS5/RTREE remain pending. No native SQLite execution
fallback was added. These warm local measurements do not certify cold caches,
concurrent-query performance, other platforms or power-loss behavior.
''']
(ROOT / 'docs/performance/performance-m9-optimization-1.md').write_text(''.join(text))
print(f'Rendered 60 M9 measurements, 38 M8 measurements, {count} earlier controls; {len(manifest["reports"])} evidence reports.')
