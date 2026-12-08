#!/usr/bin/env python3
"""Render the checked M9 evidence; benchmarks must finish before running this."""
from pathlib import Path
import json
from statistics import median

ROOT = Path(__file__).resolve().parents[1]
RESULTS = ROOT / 'benchmarks/results'

def read(name):
    return json.loads((RESULTS / (name + '.json')).read_text())

def measurements(name):
    return read(name)['measurements']

def indexed(name):
    return {(r['workload'], r['phase']): r for r in measurements(name)}

def ratio(value):
    return '—' if value is None else f'{value:.2f}×'

def change(current, old):
    return current['managed']['elapsedMs'] / old['managed']['elapsedMs'] - 1

def pct(value):
    return f'{value:+.1%}'

def scenario(row):
    return ' / '.join(str(row[k]) for k in ['workload', 'phase', 'transactionProfile', 'managedInput', 'durability', 'reference'] if row.get(k) is not None)

def link(name):
    return f'[{name}](../../benchmarks/results/{name}.json)'

manifest = read('m9-performance-manifest')
current = indexed('m9-final-builtins-primary')
repeat = indexed('m9-final-builtins-repeat')
stage3 = indexed('m9-stage3-builtins')
assert len(current) == 60 and all(r['status'] == 'measured' for r in current.values())
assert len(repeat) == 60 and all(r['status'] == 'measured' for r in repeat.values())

text = ['''# M9 implementation and performance evidence

Updated 2026-10-16. Local macOS arm64 / Apple M4 Max / .NET 10 Release with
`DOTNET_TieredCompilation=0`. **All six M9 tasks are complete; 3,062 tests pass,
with no failures or skips. The solution builds with zero warnings/errors.**
The generated grammar (including Lemon verification), function catalog and runtime
catalog checks pass. Production native imports remain confined to OS/VFS services.
The [coverage and adaptation matrix](../milestones/milestones-m9.md) explains the implemented
surface. M10 API completion and M11 FTS4/FTS5/RTREE remain separate milestones.

The broad 1.2× objective is still open. Values below 1× mean managed code is faster.
Every slowdown below is **managed median / native median**; managed changes compare
managed elapsed times directly. Do not divide two slowdown ratios to infer a gain.

## Reproduction and provenance
''', f"Final engine SHA-256: `{manifest['finalEngineSha256']}`.\n\n",
f"M8 comparison engine SHA-256: `{manifest['baselineEngineSha256']}`.\n\n",
f"The {link('m9-performance-manifest')} records report hashes, build/test evidence\n",
f"and archived binaries. {link('m9-final-query-manifest')} and\n{link('m9-final-controls-manifest')} record each invocation and engine/harness hash;\n{link('m9-final-regression-manifest')} identifies the focused repeats.\n\n",
'''All binaries were built and archived before timing. Native/managed pairs ran
serially, without overlapping builds, tests or other benchmark processes. The M9
harness checks typed multiset checksums and row counts before and during timing;
independent differential tests check ordered results. Preparation/finalization
and prepared step/consume/reset are measured separately, using three warmups and
seven recorded alternating pairs. Fixture creation, open, validation and plan
extraction are outside timing. The fixture has 2,048 primary rows, 64 secondary
rows, 4 KiB pages, 128 cache pages, mmap off, NORMAL durability and a held read
transaction. JSON text and JSONB columns contain the same native-created documents.
Native loops stay in C; managed allocation counts exclude native heap allocations.

Run `DOTNET_TieredCompilation=0 dotnet <archive>/PumaDB.SqlBench/PumaDB.SqlBench.dll
--builtins <report.json>` after building with `tools/native/build.py` and a Release
solution build. Use `tools/run-m8-controls.py` for the original M1–M7 controls and
`--queries` for M8. `tools/verify-local.sh` now includes runtime-catalog validation
and the built-ins benchmark. Regenerate this document with `python3 tools/render-m9.py`.

## Implementation checkpoints

| Checkpoint | Work and evidence |
| --- | --- |
| Start | M8 engine; missing M9 cases have null timings and explicit failure status. No fallback to native execution. |
| Stage 1 | Core/Unicode/printf and date algorithms compared with func.c, printf.c, util.c and date.c; 2,552 tests. Core/date execution initially 2.57–9.77×. |
| Stage 2 | JSON/JSONB/JSON5, aggregates/cursors and statement-local constant calls; 2,923 tests. Constant timediff drops from 9.77× to 2.25×; cursor allocation remains high. |
| Stage 3 | Complete runtime/PRAGMA surface, JSON mutation and aggregate-spill subtype fixes; 3,034 tests. All 30 v2 cases validate. |
| Stage 4 | Reused scalar argument registers, bound collations/virtual arguments, internal JSON callback bypass, unused-path avoidance and UTF-16 values; 3,037 tests. Core text/numeric/concat approach native execution time. |
| Stage 5 | Length limits, storage-setting behavior, nonminimal JSONB headers/subtypes, deferred RESTRICT, schema repair, inheritance and UTF-16 collations; 3,060 tests. Earlier-layer controls identify ranking and short-batch preparation flags. |
| Stage 6 | Integer sort-key comparison, internal PRAGMA cursor bypass, smaller cold preparation checks and schema aliases; 3,061 tests. Ranking remains ~13% slower than M8, proving integer comparison alone did not resolve the regression. |
| Stage 7 | Read computed window registers directly, bypassing scalar invocation/name normalization/cache checks. Ranking returns to 1.01× the previous managed build / 1.83× native in the targeted pair. Bound predicates also retain database encoding. |
| Final | UTF-16 IN comparisons and differential module/PRAGMA registration checks; 3,062 tests. Repeated M9/M8 benchmarks, all original 179 controls and focused follow-ups below. |

Stage 1/2 use the v1 query fixture. Unordered aggregates and a LIMIT without final
ORDER BY produced invalid checksums in those checkpoints; v2 adds deterministic
aggregate ordering and final window ordering. Those old invalid cases cannot be
used for numerical improvement claims. All timing/status records are preserved.

## All M9 scenarios

Execution changes compare with stage 3, the first complete v2 checkpoint. Allocation
is the median managed bytes per prepared execution, including returned row ownership.
These are whole SQL workloads, not isolated C function timings.

Most scalar scans visit all 2,048 rows. Pretty-printing visits 256 rows; grouped
aggregates consume 2,048 rows in 32 groups; the framed JSON window returns 64 rows.
`json_each` is a correlated traversal of the array in 64 **TEXT** documents, while
`json_tree` traverses 32 **JSONB** documents and requests paths/type/atom. The
`jsonb_each`/`jsonb_tree` cases traverse small constant **TEXT** inputs and return
binary containers. These four traversal cases deliberately cover different
contracts; their ratios are not a controlled text-versus-binary speed comparison.

| Scenario | Prepare | Prepare repeat | Execute | Execute repeat | Managed execute change vs stage 3 | KiB/execution |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
''']

for name, phase in current:
    if phase != 'execute':
        continue
    row, again, old = current[name, phase], repeat[name, phase], stage3[name, phase]
    allocation = median(row['managed']['allocatedBytesPerRepeat']) / row['operationsPerRepeat'] / 1024
    text.append(f"| {name} | {ratio(current[name,'prepare']['slowdown'])} | {ratio(repeat[name,'prepare']['slowdown'])} | {ratio(row['slowdown'])} | {ratio(again['slowdown'])} | {pct(change(row,old))} | {allocation:.1f} |\n")

text += [f"\nRaw current runs: {link('m9-final-builtins-primary')}, {link('m9-final-builtins-repeat')}.\n\n", '''
SQLite's VDBE passes reusable argument-register pointers to scalar functions.
The initial port repeatedly evaluated argument expressions and created arrays;
strict scalar register programs now reuse those arguments and bind collation once.
SQLite's OP_Once similarly motivates owned constant-function slots cleared on reset.
These changes explain the large core/date/JSON improvements, rather than changes
to the native denominator or result contracts.

Native JSON cursors walk offsets and request only needed columns. Managed internal
cursors now avoid application callback guards, repeated virtual argument binding,
and unused path strings. Actual application modules retain their callback guards.
PRAGMA modules use the same internal path. JSON table traversal still allocates
owned generic SQL rows and recursive iterator state, and text input must be parsed.

## Earlier query regression controls

Both comparisons use the same native query helper and the archived pre-M9 engine.
An increase above 10% in one pair is retained below, even if it does not repeat.

| M8 scenario | Execute | Repeat | Prepare | Prepare repeat | Managed execute change / repeat | Managed prepare change / repeat |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
''']
m8 = indexed('m9-final-current-queries')
m8b = indexed('m9-final-baseline-queries')
m8r = indexed('m9-final-current-queries-repeat')
m8br = indexed('m9-final-baseline-queries-repeat')
for name, phase in m8:
    if phase != 'execute': continue
    e, p = (name,'execute'), (name,'prepare')
    text.append(f"| {name} | {ratio(m8[e]['slowdown'])} | {ratio(m8r[e]['slowdown'])} | {ratio(m8[p]['slowdown'])} | {ratio(m8r[p]['slowdown'])} | {pct(change(m8[e],m8b[e]))} / {pct(change(m8r[e],m8br[e]))} | {pct(change(m8[p],m8b[p]))} / {pct(change(m8r[p],m8br[p]))} |\n")

text += ['''
The first final pair flags covering-range, OR/IN and UNION ALL execution; none
exceeds +10% in the reversed-order repeat. Window ranking is −1.2% / +5.4%
against M8 after fixing the genuine dispatch regression. Its earlier +13% samples
remain in the stage 5/6 reports. A direct integer-key trial alone did not fix it;
avoiding scalar dispatch for computed window results did. Do not interpret the
isolated timing variation as a guaranteed improvement or claim zero variation.

## Preparation and numeric follow-ups

The original short controls remain unchanged. Their 250-operation owned UTF-8 tail
batches allocate about 5.36–5.39 MB. Seven medians can switch between batches with
and without a Gen0 collection. Stage 5 quoted-tail samples, for example, show about
0.26 ms without a collection and 0.36 ms with one, at identical bytes/operation.
The final short sweep also flags aliased/unaliased expression preparation.

The additional diagnostic uses the **identical final harness binary** for both
engines, selecting six affected scenarios and scaling each operation count by 32.
The production code, SQL/tail ownership and original reports are unchanged. This
amortizes collection boundaries rather than suppressing GC or dropping allocations.
The earlier tail-only diagnostics used separately compiled harnesses with the same
PrepareBench source; the common-harness reports below are the controlling check.

| Scenario/profile | Native slowdown | Repeat | Managed change | Repeat change |
| --- | ---: | ---: | ---: | ---: |
''']
pa=measurements('m9-final-prepare-common-current-primary')
pb=measurements('m9-final-prepare-common-baseline-primary')
pr=measurements('m9-final-prepare-common-current-repeat')
pbr=measurements('m9-final-prepare-common-baseline-repeat')
for a,b,r,br in zip(pa,pb,pr,pbr):
    text.append(f"| {scenario(a)} | {ratio(a['slowdown'])} | {ratio(r['slowdown'])} | {pct(change(a,b))} | {pct(change(r,br))} |\n")
text += ['''
Across these longer preparation controls, changes range from −0.9% to +6.8% in
the first pair and −1.7% to +3.4% in the repeat. No +10% flag persists.

Decimal affinity's original +14.5% UTF-8 / +19.7% UTF-16LE flags do not persist:
the isolated repeats are −6.8% / −9.9% and −7.2% / +4.4%, respectively. Exponent
conversion flags +11.1% in one focused pair and +0.2% in the other. Numeric parsing
code was not changed. Raw repeats are recorded in the regression manifest.

## Complete M1–M7 control matrix

Original fixtures, ownership contracts and operation counts are retained. Native-owned
diagnostics remain separate from original borrowed-native comparisons. The change
column compares managed medians with the archived M8 engine. One-pair flags are
shown without filtering; the follow-ups above distinguish the reproducible effects.
Durable I/O samples remain sensitive to OS/filesystem variance.

| Control report / scenario | Baseline slowdown | Current slowdown | Managed time change |
| --- | ---: | ---: | ---: |
''']
count=0
for path in sorted(RESULTS.glob('m9-final-controls-current-*.json')):
    old=Path(str(path).replace('-current-','-baseline-'))
    a=json.loads(path.read_text())['measurements'];b=json.loads(old.read_text())['measurements']
    assert len(a)==len(b)
    label=path.stem.removeprefix('m9-final-controls-current-')
    for row, before in zip(a,b):
        count+=1
        text.append(f"| [{label}](../../benchmarks/results/{path.name}) / {scenario(row)} | {ratio(before.get('slowdown'))} | {ratio(row.get('slowdown'))} | {pct(change(row,before))} |\n")
assert count==179, count
text += ['''
## Remaining optimization targets

| Priority / area | Source comparison and remaining cost | Next measurable experiment |
| --- | --- | --- |
| JSON each/tree | Native cursors advance byte offsets; the managed generic virtual join path still creates value arrays, row/part objects and recursive iterators. Text variants additionally parse each document. | Reuse internal cursor/row frames only where consumers cannot retain them; replace recursive enumerators with a bounded cursor stack. Keep text and binary, root paths, ownership and application-module controls. |
| Date parsing | date.c scans bytes directly. The managed port converts SQL text to .NET strings, and some numeric modifiers convert substrings back to UTF-8. | Parse date/modifier spans directly while retaining Julian millisecond arithmetic, year mapping, timezones and exact malformed-input behavior. |
| JSON mutation/JSONB construction | Native json.c can edit a private buffer in place; managed mutation rebuilds changed containers and uses several temporary builders. | Copy once into a private edit buffer; batch path edits and retain native nonminimal-header/duplicate-label semantics. |
| Formatting/Unicode | Exact printf float decoding is ported, but small temporary strings/byte arrays and owned result creation remain. | Reuse bounded output builders and write numeric fields directly; preserve flags, exponent rounding, malformed UTF-8 and NUL controls. |
| JSON aggregate/window | M8 aggregate dispatch and owned output/builder publication remain visible; scalar register changes do not remove this cost. | Bind aggregate operands once and reuse builder capacity without publishing mutable storage; retain ordered spill subtype metadata. |
| Preparation | Many M9 queries still spend several native times in AST/semantic binding and function/virtual-table setup. | Bind function descriptors/normalized names once, avoid unnecessary clones, and reuse immutable planning dependencies. Preserve complete registration/arity/error checks. |
| Earlier layers | Dense wide record encoding, short/opposite-endian conversion, owned cursor scans and general advanced queries remain above 1.2×. | Continue their recorded targeted investigations; this milestone does not relabel them as exceptions or claim the target is met. |

These are warm, local, single-connection fixtures. They do not establish cold-cache,
concurrent-query, cross-platform or power-loss performance. The current metrics
retain both WAL/NORMAL and WAL/FULL controls and report native slowdown ratios;
no overall geometric mean hides the slow scenarios.
''']
(ROOT/'docs/performance/performance-m9.md').write_text(''.join(text))
print(f'Rendered 30 M9 scenarios, 19 M8 scenarios, {count} earlier controls and preparation follow-ups.')
