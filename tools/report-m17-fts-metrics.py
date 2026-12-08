#!/usr/bin/env python3
"""Keep FTS latency, completion, allocation, GC and ownership scopes distinct."""
import argparse
import hashlib
import json
import math
import statistics
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
RESULTS = ROOT / 'benchmarks/results'


def read(name):
    return json.loads((RESULTS / name).read_text())


def pair(values, digits=3):
    return ' / '.join('—' if x is None else f'{x:,.{digits}f}' for x in values)


def quantile(values, q):
    values = sorted(values)
    return values[max(0, math.ceil(len(values) * q) - 1)]


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--prefix', required=True)
    a = p.parse_args()
    lines = ['# M17 FTS latency, ownership and completion', '',
             'Paired values keep the two reversed process histories. Slowdown is managed/native',
             'median elapsed time. Original controls, default runtime, supplemental completion,',
             'forced-GC ownership samples and instrumented work have separate scopes.', '',
             '## Original contentless maintenance', '',
             'Setup is excluded; original setup/collection history is retained without forced GC.',
             'Batch latency quantiles exclude the final COMMIT; total elapsed includes it.', '',
             '| Workload / mode | Before → current × | Current total ms | B/op before → current | Timed Gen0 / pause ms | Managed p95 / maximum operation ms |',
             '| --- | ---: | ---: | ---: | ---: | ---: |']
    raw = {role: [read(f'{a.prefix}-qualification-fts-maintenance-{role}-{i}.json')['measurements']
                  for i in (1, 2)] for role in ('baseline', 'current')}
    for index, row in enumerate(raw['current'][0]):
        old, current = [[raw[role][i][index] for i in range(2)] for role in ('baseline', 'current')]
        lines.append('| ' + row['workload'] + ' / ' + row['durability'] + ' | '
                     + pair([r['slowdown'] for r in old]) + ' → ' + pair([r['slowdown'] for r in current])
                     + ' | ' + pair([r['managed']['elapsedMs'] for r in current])
                     + ' | ' + pair([r['allocatedBytesPerOperation'] for r in old], 0) + ' → '
                     + pair([r['allocatedBytesPerOperation'] for r in current], 0)
                     + ' | ' + pair([r['managedGc']['collections'][0] for r in current], 0) + ' / '
                     + pair([r['managedGc']['pauseMs'] for r in current])
                     + ' | ' + pair([r['managed']['p95Ms'] for r in current]) + ' / '
                     + pair([r['managed']['maxMs'] for r in current]) + ' |')
    lines += ['', '## Supplemental FTS read and mutation histories', '',
              'First-row values average per-operation first-row latency in repeated cases; cold',
              'cases reopen. Completion and allocation include the first query in warm histories.',
              'The full 52-case extension families retain their non-FTS controls separately.', '']
    ownership = []
    for suffix in ('retained', 'default-retained'):
        summary = read(a.prefix + '-' + suffix + '-summary.json')
        lines += ['### ' + suffix, '',
                  '| FTS scenario | Current × | First row ms | Completion ms | Allocation B | Timed GC pause ms | Operation p95 / p99 × |',
                  '| --- | ---: | ---: | ---: | ---: | ---: | ---: |']
        for row in summary['measurements']:
            if row['family'] != 'extensions':
                continue
            current = row['current']
            tables = (current[0].get('cacheState') or {}).get('tables', [])
            if not any(t['module'] == 'FtsTable' for t in tables):
                continue
            pauses = [statistics.median(s['gcPauseMs'] for s in r['samples']) for r in current]
            lines.append('| ' + row['scenario'] + ' | ' + pair(row['slowdown']) + ' | '
                         + pair([r['managed']['firstRowMs'] for r in current], 4) + ' | '
                         + pair([r['managed']['elapsedMs'] for r in current]) + ' | '
                         + pair(row['allocatedBytes'], 0) + ' | ' + pair(pauses) + ' | '
                         + pair([r['managed']['p95Ms']/r['native']['p95Ms'] if r['native']['p95Ms'] else None for r in current])
                         + ' / ' + pair([r['managed']['p99Ms']/r['native']['p99Ms'] if r['native']['p99Ms'] else None for r in current]) + ' |')
            if suffix == 'retained':
                ownership.append(row)
    lines += ['', '## Ownership after execution and during active reads', '',
              'Decoded/encoded values are diagnostic cache charges. Active heap is a sampled',
              'retained-heap increase after untimed forced GC, a lower bound on peak. Native',
              'allocator peak includes all native connection state and is not directly comparable.',
              'Decoded charges cover FTS5 packed entries and FTS4 postings; the separate FTS4',
              'simple-row cache and pending/write-view charges remain in the raw records.',
              'Rented-buffer high-water sums and untracked pool memory remain in the raw records.', '',
              '| Scenario | Retained heap delta B | Decoded cache / encoded pages B | Sampled active heap B | Native allocator peak B | Active borrowers after reset |',
              '| --- | ---: | ---: | ---: | ---: | ---: |']
    for row in ownership:
        current = row['current']
        def cache(r, key):
            return sum(t.get(key) or 0 for t in (r.get('cacheState') or {}).get('tables', []))
        lines.append('| ' + row['scenario'] + ' | '
                     + pair([r['managed']['retainedHeapDeltaBytes'] for r in current], 0) + ' | '
                     + pair([cache(r, 'decodedEstimatedBytes') + cache(r, 'fts4DecodedEstimatedBytes') for r in current], 0)
                     + ' / ' + pair([cache(r, 'encodedBytes') for r in current], 0) + ' | '
                     + pair([(r.get('activeMemory') or {}).get('sampledRetainedHeapIncreaseBytes') for r in current], 0) + ' | '
                     + pair([statistics.median(s['nativeAllocatorPeakBytes'] for s in r['samples']) for r in current], 0) + ' | '
                     + pair([(r.get('activeMemory') or {}).get('afterReset', {}).get('activeBorrowingTables') for r in current], 0) + ' |')
    lines += ['', '## FTS5 requested work and full completion', '',
              'This supplemental harness collects GC before timing and records VFS work and',
              'between-step geometry probes. It cannot replace the original unforced histories.',
              'Output fields below use the first sample in each process; all samples and step',
              'arrays remain in the raw report. Whole-term overshoot remains explicit.', '',
              '| Scenario / requested pages | Current × | Total ms / allocated B | Step p95 / p99 ms | Commands native / managed | Output leaves / encoded B, native → managed |',
              '| --- | ---: | ---: | ---: | ---: | ---: |']
    summary = read(a.prefix + '-retained-summary.json')
    for row in summary['measurements']:
        if row['family'] != 'merge':
            continue
        current = row['current']; samples = [r['samples'][0] for r in current]
        commands = ' / '.join(f'{len(s["native"]["Steps"])} / {len(s["managed"]["Steps"])}' for s in samples)
        geometry = ' / '.join(f'{s["native"]["OutputLeaves"]}/{s["native"]["OutputBytes"]:,} → '
                              f'{s["managed"]["OutputLeaves"]}/{s["managed"]["OutputBytes"]:,}' for s in samples)
        lines.append('| ' + row['scenario'] + ' / ' + str(current[0]['requestedPages']) + ' | '
                     + pair(row['slowdown']) + ' | ' + pair([r['managed']['elapsedMs'] for r in current])
                     + ' / ' + pair(row['allocatedBytes'], 0) + ' | '
                     + pair([r['managed']['p95StepMs'] for r in current]) + ' / '
                     + pair([r['managed']['p99StepMs'] for r in current]) + ' | ' + commands + ' | ' + geometry + ' |')
    lines += ['', '## FTS4 complete endpoint, including final optimize', '',
              'The complete16 endpoint includes every requested merge plus its final optimize.',
              'Step quantiles below pool recorded step durations within each process; they are',
              'not quantiles of total-operation means. This harness records no timed GC counter.', '',
              '| Scenario | Before → current × | Total ms / allocated B | Step p95 / p99 ms | Commands native / managed | Final bytes native / managed |',
              '| --- | ---: | ---: | ---: | ---: | ---: |']
    for row in read(a.prefix + '-fts4-summary.json')['measurements']:
        current = row['current']; samples = [r['samples'][0] for r in current]
        steps = [[v['Ms'] for s in r['samples'] for v in s['managed']['Steps']] for r in current]
        lines.append('| ' + row['scenario'] + ' | ' + pair(row['baselineSlowdown']) + ' → ' + pair(row['slowdown'])
                     + ' | ' + pair([r['managed']['elapsedMs'] for r in current]) + ' / ' + pair(row['allocatedBytes'], 0)
                     + ' | ' + pair([quantile(s, .95) for s in steps]) + ' / ' + pair([quantile(s, .99) for s in steps])
                     + ' | ' + ' / '.join(f'{len(s["native"]["Steps"])} / {len(s["managed"]["Steps"])}' for s in samples)
                     + ' | ' + ' / '.join(f'{s["native"]["Steps"][-1]["Bytes"]:,} / {s["managed"]["Steps"][-1]["Bytes"]:,}' for s in samples) + ' |')
    io_manifest = RESULTS / (a.prefix + '-merge-io-manifest.json')
    if io_manifest.exists():
        manifest = json.loads(io_manifest.read_text())
        assert manifest.get('completedUtc') and len(manifest['runs']) == 4
        runs = {}
        for run in manifest['runs']:
            assert run['family'] == 'merge-io-diagnostic'
            report, = run['reports']
            path = ROOT / report['path']
            assert hashlib.sha256(path.read_bytes()).hexdigest() == report['sha256']
            data = json.loads(path.read_text())
            assert data['managedAssemblySha256'] == manifest['provenance'][run['role']]['engineSha256']
            assert data['method']['diagnosticIo'] and not data['method']['diagnosticGcBeforeTiming']
            assert len(data['measurements']) == 2
            runs[run['role'], run['repeat']] = {row['workload']: row for row in data['measurements']}
        lines += ['', '## Managed merge VFS attribution', '',
                  'These two instrumented step cases retain their original setup and GC history.',
                  'VFS counts are requested calls/bytes, not physical I/O or kernel syscalls.',
                  'The elapsed clock covers Read/Write/Sync/Truncate/DirectorySync, excludes',
                  'locks/mappings/open/close, and is not exclusive CPU time. Instrumented elapsed',
                  'time does not replace the clean original or complete-operation controls.', '',
                  'Parenthesized tuples group one process; semicolons separate the two processes.', '',
                  '| Case | Read calls / bytes, before → current | Write calls / bytes, before → current | Current sync / full sync / directory sync | VFS elapsed ms, before → current |',
                  '| --- | ---: | ---: | ---: | ---: |']
        for name in runs['current', 1]:
            values = {role: [runs[role, n][name] for n in (1, 2)] for role in ('baseline', 'current')}
            def counter(role, index):
                return [statistics.median(s['managedIo']['counts'][index] for s in r['samples']) for r in values[role]]
            def io_ms(role):
                return [statistics.median(s['managedIo']['ioMs'] for s in r['samples']) for r in values[role]]
            tuples = lambda *columns: '; '.join('(' + ' / '.join(f'{v:,.0f}' for v in values) + ')' for values in zip(*columns))
            reads = lambda role: tuples(counter(role, 0), counter(role, 1))
            writes = lambda role: tuples(counter(role, 2), counter(role, 3))
            directory = [statistics.median(s['managedIo']['directorySyncs'] for s in r['samples']) for r in values['current']]
            lines.append('| ' + name + ' | ' + reads('baseline') + ' → ' + reads('current')
                         + ' | ' + writes('baseline') + ' → ' + writes('current')
                         + ' | ' + tuples(counter('current', 4), counter('current', 5), directory)
                         + ' | ' + pair(io_ms('baseline')) + ' → ' + pair(io_ms('current')) + ' |')
        lines += ['', '[Raw merge VFS histories and hashes](../../benchmarks/results/' + io_manifest.name + ').', '']
    lines += ['', f'[All cohorts](performance-{a.prefix}-overview.md) · '
              f'[Original 448](performance-{a.prefix}-fixed-scenarios.md) · '
              f'[Work counters](performance-{a.prefix}-work.md)', '']
    path = ROOT / 'docs/performance' / ('performance-' + a.prefix + '-metrics.md')
    path.write_text('\n'.join(lines)); print(path.relative_to(ROOT))


if __name__ == '__main__':
    main()
