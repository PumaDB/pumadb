#!/usr/bin/env python3
"""Summarize final controls and memory diagnostics separately from the original 448."""
import argparse
import hashlib
import json
from pathlib import Path
from statistics import median

ROOT = Path(__file__).resolve().parents[1]
THRESHOLDS = (1, 1.2, 1.6, 2, 5)


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def changes(before, after):
    return [100 * (a / b - 1) for b, a in zip(before, after)]


def flagged(row, threshold=5):
    return min(row['managedChangePercent']) > threshold or min(row['slowdownChangePercent']) > threshold


def pair(values, suffix=''):
    if values is None:
        return 'N/A'
    return ' / '.join(f'{v:.3f}{suffix}' for v in values)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--host', choices=('macos', 'windows', 'linux'), required=True)
    args = parser.parse_args()
    prefix = 'm21-final-' + args.host + '-v1'
    inputs = {}

    def read(name, digest=None):
        path = ROOT / name.replace('\\', '/')
        actual = sha(path)
        if digest is not None:
            assert actual == digest, name
        inputs[path.relative_to(ROOT).as_posix()] = actual
        return json.loads(path.read_text())

    def report(suffix):
        return read('benchmarks/results/' + prefix + '-' + suffix + '.json')

    def verify_runs(manifest):
        assert manifest.get('complete') or manifest.get('completedUtc')
        for run in manifest['runs']:
            for output in run.get('reports', [run] if 'path' in run else []):
                read(output['path'], output['sha256'])

    def summary(suffix, count):
        data = report(suffix)
        verify_runs(read(data['manifest'], data['manifestSha256']))
        assert len(data['measurements']) == count
        return data

    result = dict(host=args.host, population='Companions only; never added to or substituted for the 448.',
                  common={}, lifecycle={}, provider42={}, asyncChecks=[], memory=[])
    lines = [f'# M21 final {args.host} controls and memory', '',
        'These populations remain separate from the original 448. Both observations, unfavorable '
        'flags and raw samples are retained. A screening flag requires investigation; this report '
        'does not automatically waive or attribute it. See the [final assessment](performance-m21-final.md).', '']

    lines += ['## Common controls', '',
        '| Runtime | Engine cases / repeated >5% flags | Provider cases / repeated >5% flags |',
        '| --- | ---: | ---: |']
    for runtime in ('untiered', 'default'):
        engine = summary('common-' + runtime + '-summary', 28)
        provider = report('provider-controls-' + runtime + '-manifest')
        verify_runs(provider)
        assert len(provider['rows']) == 13
        eflags = [r for r in engine['measurements'] if flagged(r)]
        pflags = [r for r in provider['rows'] if r['repeated5PercentFlag']]
        result['common'][runtime] = dict(engineRows=engine['measurements'], providerRows=provider['rows'],
            engineFlags=eflags, providerFlags=pflags)
        lines.append(f'| {runtime} | 28 / {len(eflags)} | 13 / {len(pflags)} |')
    lines += ['', '| Runtime / control | Managed-time change | Ratio change |', '| --- | ---: | ---: |']
    for runtime, data in result['common'].items():
        for r in data['engineFlags']:
            lines.append(f"| {runtime} / {r['scenario']} | {pair(r['managedChangePercent'], '%')} | {pair(r['slowdownChangePercent'], '%')} |")
        for r in data['providerFlags']:
            lines.append(f"| {runtime} provider / {r['scenario']} | {pair([100*v for v in r['timeChange']], '%')} | {pair([100*v for v in r['ratioChange']], '%')} |")

    lines += ['', '## First prepare, first execution and warm lifecycle', '',
        'Each runtime has 63 SQL workloads, with first prepare and first complete execution '
        'separate from 126 repeated prepare/execute phases. Family order and original warmups '
        'are retained. Default-runtime tier transitions are included; these are not extra '
        'threshold passes. The receipt preserves every phase, allocation and ratio.', '',
        '| Runtime | First-prepare time >5 / >10% | First-complete time >5 / >10% | Warm time-or-ratio >5 / >10% |',
        '| --- | ---: | ---: | ---: |']
    for runtime in ('untiered', 'default'):
        warm = summary('lifecycle-' + runtime + '-summary', 126)
        cold = report('lifecycle-' + runtime + '-cold-summary')
        assert len(cold['measurements']) == 63
        verify_runs(read(cold['manifest'], cold['manifestSha256']))
        counts = {}
        for threshold in (5, 10, 30):
            counts[str(threshold)] = dict(
                firstPrepare=sum(min(r['firstPrepareManagedChangePercent']) > threshold for r in cold['measurements']),
                cold=sum(min(r['coldManagedChangePercent']) > threshold for r in cold['measurements']),
                warm=sum(flagged(r, threshold) for r in warm['measurements']))
        result['lifecycle'][runtime] = dict(counts=counts, cold=cold['measurements'], warm=warm['measurements'])
        count = lambda field: str(counts['5'][field]) + ' / ' + str(counts['10'][field])
        lines.append(f"| {runtime} | {count('firstPrepare')} | {count('cold')} | {count('warm')} |")

    lines += ['', '## Separate synchronous provider population', '',
        'The same 42 ADO.NET fixtures compare the current provider with Microsoft.Data.Sqlite '
        'and direct PumaDB. Stock and matched native builds have different purposes and are '
        'reported separately. Counts below are cumulative and require both ratios strictly '
        'below the threshold; they are not before/after engine improvements.', '',
        '| Native reference | <1× | <1.2× | <1.6× | <2× | <5× | Provider first open+SELECT ms | Reference ms |',
        '| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |']
    for label, suffix in (('stock', 'provider42-comparison'), ('matched', 'provider42-matched-comparison')):
        data = report(suffix)
        for name, digest in data['inputs'].items():
            read(name, digest)
        assert len(data['rows']) == 42
        counts = {str(t): sum(max(r['providerVsMicrosoft']) < t for r in data['rows']) for t in THRESHOLDS}
        result['provider42'][label] = dict(counts=counts, **data)
        opening = data['firstOpenAndSelectMilliseconds']
        lines.append('| ' + label + ' | ' + ' | '.join(str(counts[str(t)]) for t in THRESHOLDS) +
            f" | {pair(opening['provider'])} | {pair(opening['reference'])} |")
    lines += ['', '| Fixture | Provider / stock Microsoft ratios | Provider / matched Microsoft ratios | Matched provider / direct PumaDB |',
        '| --- | ---: | ---: | ---: |']
    for stock, matched in zip(result['provider42']['stock']['rows'], result['provider42']['matched']['rows']):
        assert stock['scenario'] == matched['scenario']
        lines.append(f"| {stock['scenario']} | {pair(stock['providerVsMicrosoft'])} | {pair(matched['providerVsMicrosoft'])} | {pair(matched['providerVsDirect'])} |")

    lines += ['', '## Basic async checks', '',
        'These eight checks compare PumaDB.Async with direct synchronous PumaDB, not SQLite. '
        'Queueing, ownership and dispatch are included. Large ratios for sub-microsecond '
        'synchronous calls are visible; batching amortizes that cost. Neither async timings '
        'nor these ownership contracts enter the 448 synchronous denominator. Ratios are '
        'medians of the seven paired async/sync samples; the time columns are independent '
        'medians, so dividing the displayed times need not reproduce the ratio.', '',
        '| Case | Async / sync | Sync µs/op | Async µs/op | Sync B/op | Async B/op |',
        '| --- | ---: | ---: | ---: | ---: | ---: |']
    observations = [report('async-' + str(n)) for n in (1, 2)]
    assert all(len(d['measurements']) == 8 for d in observations)
    for first, second in zip(*(d['measurements'] for d in observations)):
        assert first['name'] == second['name']
        row = dict(name=first['name'], asyncOverSync=[r['asyncOverSync'] for r in (first, second)])
        for label, field in (('sync', 'sync'), ('async', 'asyncSamples')):
            row[label + 'MicrosecondsPerOperation'] = [median(s['ElapsedMs'] for s in r[field]) * 1000 / r['operations'] for r in (first, second)]
            row[label + 'AllocatedBytesPerOperation'] = [median(s['AllocatedBytesPerOperation'] for s in r[field]) for r in (first, second)]
        row['observations'] = [first, second]
        result['asyncChecks'].append(row)
        lines.append(f"| {row['name']} | {pair(row['asyncOverSync'])} | {pair(row['syncMicrosecondsPerOperation'])} | {pair(row['asyncMicrosecondsPerOperation'])} | {pair(row['syncAllocatedBytesPerOperation'])} | {pair(row['asyncAllocatedBytesPerOperation'])} |")

    lines += ['', '## Ownership and pressure diagnostics', '',
        'Eighteen histories each run as baseline managed, current managed and native SQLite '
        '(54 fresh processes). Forced-GC live snapshots include runtime, fixtures, result '
        'owners and pools. Periodic peaks are lower bounds. Native allocator high-water '
        'is a different measurement from managed heap/RSS. These diagnostics cannot establish '
        'throughput or compare all budgets equally: SQLite has no equivalent query/undo knob. '
        'Defaults remain unchanged. Disposal must release charged cache, statement and VFS owners.', '',
        '| History | Baseline / current max live heap MiB | Baseline / current disposed heap MiB | Current sampled heap / RSS peak MiB | Native allocator peak MiB |',
        '| --- | ---: | ---: | ---: | ---: |']
    memory = report('memory-manifest')
    verify_runs(memory)
    assert len(memory['runs']) == 54
    labels = list(dict.fromkeys(r['label'] for r in memory['runs']))
    assert len(labels) == 18
    for label in labels:
        row = dict(label=label, observations={})
        for run in [r for r in memory['runs'] if r['label'] == label]:
            data = read(run['path'], run['sha256'])
            samples = data['samples']
            last = samples[-1]
            assert last['stage'] == 'disposed'
            ownership = data['kind'] == 'm21-memory-lifetime'
            charge_fields = ('pagerCacheChargeBytes', 'preparedStatements', 'activeStatements', 'managedVfsNativeReservedBytes',
                             'ftsPendingEstimatedBytes', 'ftsUndoEntries', 'ftsReadCacheEstimatedBytes', 'rtreeReadCacheEstimatedBytes') if ownership else ('cacheChargeBytes', 'nativeAllocatorBytes', 'pendingChargeBytes', 'undoEntries')
            for field in charge_fields:
                if last.get(field) is not None:
                    assert last[field] == 0, (label, field, last[field])
            if ownership and run['backend'] == 'native':
                assert last['sqliteAllocatorCurrentBytes'] == 0
            heap_field = 'retainedManagedHeapAfterGcBytes' if ownership else 'heapBytesAfterForcedGc'
            detail = dict(path=run['path'], sha256=run['sha256'],
                maxLiveHeapBytes=max(s[heap_field] for s in samples), disposedHeapBytes=last[heap_field],
                sampledHeapPeakBytes=data.get('observedManagedHeapPeakBytes', max(s.get('sampledHeapPeakBytes', 0) for s in samples)),
                sampledRssPeakBytes=data.get('observedRssPeakBytes', max(s.get('sampledRssPeakBytes', 0) for s in samples)),
                nativeAllocatorPeakBytes=max(s.get('sqliteAllocatorHighWaterBytes', s.get('nativeAllocatorPeakBytes', 0)) or 0 for s in samples),
                samples=samples, phases=data.get('phases'))
            row['observations'][run['role'] + '-' + run['backend']] = detail
        result['memory'].append(row)
        before, after, native = [row['observations'][k] for k in ('baseline-managed', 'current-managed', 'current-native')]
        mib = lambda values: pair([v / 1048576 for v in values])
        lines.append(f"| {label} | {mib([before['maxLiveHeapBytes'], after['maxLiveHeapBytes']])} | {mib([before['disposedHeapBytes'], after['disposedHeapBytes']])} | {mib([after['sampledHeapPeakBytes'], after['sampledRssPeakBytes']])} | {mib([native['nativeAllocatorPeakBytes']])} |")
    result['inputs'] = inputs
    destination = ROOT / 'benchmarks/results' / ('m21-final-' + args.host + '-companions.json')
    destination.write_text(json.dumps(result, indent=2) + '\n')
    lines += ['', f'[Verified input hashes, all measurements and memory stages](../../benchmarks/results/{destination.name}).', '']
    (ROOT / 'docs/performance' / ('performance-m21-final-' + args.host + '-companions.md')).write_text('\n'.join(lines))
    print(json.dumps(dict(host=args.host, commonFlags={k:dict(engine=len(v['engineFlags']), provider=len(v['providerFlags'])) for k,v in result['common'].items()}, providerCounts={k:v['counts'] for k,v in result['provider42'].items()}, asyncChecks=len(result['asyncChecks']), memoryHistories=len(result['memory'])), indent=2))


if __name__ == '__main__':
    main()
