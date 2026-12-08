#!/usr/bin/env python3
"""Validate and enumerate every scenario in the current M15 native comparison."""
import argparse
import collections
import hashlib
import json
import math
from pathlib import Path
import statistics

ROOT = Path(__file__).resolve().parents[1]
IDENTITY = ('module', 'workload', 'phase', 'durability', 'transactionProfile', 'managedInput',
            'materializesFullManagedSql', 'reference', 'checkpointInclusive', 'dataset', 'operation', 'byteOrder')
THRESHOLDS = (1.0, 1.2, 1.6, 2.0, 5.0)
THRESHOLD_COUNT_RULE = ('Cumulative counts: both unrounded paired slowdown ratios must be strictly below '
                        'the threshold. Includes labelled diagnostic/ownership controls; no frequency weighting.')


def threshold_counts(rows, key='slowdown'):
    return {f'below{threshold:.1f}x': sum(max(row[key]) < threshold for row in rows)
            for threshold in THRESHOLDS}


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def identity(row):
    return tuple(row.get(key) for key in IDENTITY)


def allocation(row):
    managed = row['managed']
    if 'allocatedBytesPerOperation' in managed:
        return managed['allocatedBytesPerOperation']
    if 'allocatedBytesPerOperation' in row:
        return row['allocatedBytesPerOperation']
    operations = row.get('operationsPerRepeat', row.get('operations', 1))
    samples = managed.get('allocatedBytesPerRepeat', row.get('managedBytesPerRepeat',
        row.get('allocations', {}).get('managedBytesPerRepeat')))
    if samples is not None:
        return (statistics.median(samples) if isinstance(samples, list) else samples) / operations
    if 'allocatedBytes' in managed or 'allocatedBytes' in row:
        return managed.get('allocatedBytes', row.get('allocatedBytes')) / operations
    return None


def label(row):
    fields = ('module', 'workload', 'phase', 'durability', 'transactionProfile', 'managedInput', 'reference')
    parts = [str(row[key]) for key in fields if row.get(key) is not None]
    if row.get('materializesFullManagedSql'):
        parts.append('full SQL materialized')
    if row.get('checkpointInclusive'):
        parts.append('checkpoint inclusive')
    return ' / '.join(parts).replace('|', '\\|')


def caveat(family, row):
    if family == 'm2-vfs' and row['workload'] in ('shared_owner_churn', 'already_held_shared_lock', 'shared_lock_unlock'):
        return 'generic range-lock diagnostic; database_* controls represent the production database-lock path'
    if family == 'm4-indexes':
        return 'managed owned result versus native borrowed cursor; owned-native control retained separately'
    if family == 'm4-indexes-owned' or family == 'm4-btree' and 'owned_native_control' in row['workload']:
        return 'both own payloads; native malloc/free and managed GC lifetimes still differ'
    if family == 'm4-btree' and 'copy_payload' in row['workload']:
        return 'managed owned payload versus reusable native caller buffer'
    if family == 'm3-pager' and row['workload'] in ('hot_16_pages', 'cyclic_64_pages_cache_8'):
        return 'managed page lease versus native page reference; caller-buffer controls retained separately'
    if family == 'm3-pager' and row.get('durability') == 'FULL':
        return 'native PSOW policy: ' + row['reference'] + '; managed conservative padding retained'
    if family == 'm3-pager-basic':
        return 'historical subsystem boundary; native includes B-tree wrapper, managed page leases allocate'
    if family == 'm3-savepoints':
        return 'unchanged-savepoint diagnostic; includes managed name lookup, no commit or durability sync'
    if family == 'fts-merge' and row['workload'].startswith('step-'):
        return 'equal requested page budget, not guaranteed equal bytes or work; completion controls retained'
    if family == 'parity-maintenance':
        return row['contract']
    return None


def span(values, digits=2, suffix=''):
    a, b = min(values), max(values)
    x, y = f'{a:.{digits}f}', f'{b:.{digits}f}'
    return (x if x == y else x + '–' + y) + suffix


def paired(values, digits=3):
    return ' / '.join('—' if value is None else f'{value:,.{digits}f}' for value in values)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prefix', default='m15-baseline')
    parser.add_argument('--title', default='M15 baseline: complete slowdown inventory')
    args = parser.parse_args()
    manifest_path = ROOT / 'benchmarks/results' / (args.prefix + '-manifest.json')
    manifest = json.loads(manifest_path.read_text())
    assert manifest.get('completedUtc') and manifest['independentRuns'] == 2
    proof = manifest['provenance']
    engine = proof['engineSha256']
    data, reports, harnesses = {}, [], {}
    for run in manifest['runs']:
        assert run['engineSha256'] == engine
        if run['family'] in harnesses:
            assert harnesses[run['family']] == run['harnessSha256']
        harnesses[run['family']] = run['harnessSha256']
        for entry in run['reports']:
            path = ROOT / entry['path']
            assert digest(path) == entry['sha256'], path
            report = json.loads(path.read_text())
            assert report.get('managedAssemblySha256', engine) == engine, path
            source = report.get('nativeSourceId', report.get('sqliteSourceId', report.get('sourceId')))
            assert source is None or source == proof['sqlite']['sourceId'], path
            rows = {identity(row): row for row in report['measurements']}
            assert len(rows) == len(report['measurements']) == entry['measurements'], path
            key = (entry['family'], run['repeat'])
            assert key not in data
            data[key] = rows
            reports.append(entry)
    rows = []
    for family in dict.fromkeys(key[0] for key in data):
        assert data[family, 1].keys() == data[family, 2].keys(), family
        for key, first in data[family, 1].items():
            samples = [data[family, repeat][key] for repeat in (1, 2)]
            for sample in samples:
                assert sample.get('status', 'measured') == 'measured' and sample.get('error') is None
                n, m = sample['native']['elapsedMs'], sample['managed']['elapsedMs']
                assert n > 0 and m > 0 and math.isclose(sample['slowdown'], m / n, rel_tol=1e-9)
                for check in ('checksum', 'stateChecksum', 'expectedHash', 'expectedRows', 'metadataHash', 'operationsPerRepeat',
                              'operations', 'sql', 'nativePlan', 'managedPlan', 'contract', 'timedOperation'):
                    if check in first:
                        assert sample[check] == first[check], (family, key, check)
            ratios = [sample['slowdown'] for sample in samples]
            state = 'below-target' if max(ratios) < 1.2 else 'above-target' if min(ratios) >= 1.2 else 'crosses-target'
            operations = first.get('operationsPerRepeat', first.get('operations', 1))
            row = {field: first[field] for field in IDENTITY if field in first}
            row.update(family=family, scenario=label(first), status=state, slowdown=ratios,
                nativeMedianMs=[sample['native']['elapsedMs'] for sample in samples],
                managedMedianMs=[sample['managed']['elapsedMs'] for sample in samples],
                operationsPerRepeat=operations, operationUnit=first.get('operationUnit'),
                allocatedBytesPerOperation=[allocation(sample) for sample in samples],
                minimumManagedReductionTo1_2Percent=max(0, 100 * (1 - 1.2 / max(ratios))),
                comparisonCaveat=caveat(family, first),
                native=[sample['native'] for sample in samples], managed=[sample['managed'] for sample in samples])
            rows.append(row)
    assert len(rows) == manifest['scenarios']
    counts = collections.Counter(row['status'] for row in rows)
    families = []
    for family in dict.fromkeys(row['family'] for row in rows):
        group = [row for row in rows if row['family'] == family]
        families.append(dict(family=family, scenarios=len(group),
            counts=dict(collections.Counter(row['status'] for row in group)),
            thresholdCounts=threshold_counts(group),
            slowdownRange=[min(min(row['slowdown']) for row in group), max(max(row['slowdown']) for row in group)]))
    summary = dict(schemaVersion=1, kind='m15-current-versus-native-summary',
        manifest=manifest_path.relative_to(ROOT).as_posix(), manifestSha256=digest(manifest_path),
        measuredFromUtc=manifest['startedUtc'], measuredToUtc=manifest['completedUtc'],
        engineSha256=engine, gitCommit=proof['gitCommit'], nativeSourceId=proof['sqlite']['sourceId'],
        scenarioCount=len(rows), independentRuns=2, reportCount=len(reports),
        unavailable=manifest.get('unavailable', []),
        populationCount=len(rows)+len(manifest.get('unavailable', [])),
        target='Strictly less than 1.2x managed median / native median in BOTH independent runs; this is a measured inventory, not full-engine qualification.',
        counts=dict(counts), thresholdCounts=threshold_counts(rows), thresholdCountRule=THRESHOLD_COUNT_RULE,
        families=families, measurements=rows)
    output = ROOT / 'benchmarks/results' / (args.prefix + '-summary.json')
    output.write_text(json.dumps(summary, indent=2) + '\n', encoding='utf-8')
    lines = ['# ' + args.title, '',
        f'Generated by `python3 tools/report-m15-baseline.py --prefix {args.prefix}`.',
        f'**{len(rows)} measured scenarios, two independent runs, {len(reports)} hashed raw reports.**',
        *(['Unavailable controls: ' + '; '.join(summary['unavailable']) + '.'] if summary['unavailable'] else []),
        'See [analysis, contracts and priorities](performance-m15-baseline.md) and [M15 tasks](../archive/todo-m0-m17-2026-10-21.md#m15--close-the-native-performance-gap-on-local-macos).', '',
        'Every pair of numbers is run 1 / run 2. Slowdown = managed median / native median.',
        'Native and managed milliseconds are for the entire timed batch; operations per batch are',
        'shown explicitly. Bytes are total managed allocation per normalized operation, not retained',
        'heap or native allocation. Missing telemetry is shown as —. Raw reports preserve samples,',
        'checksums, plans, latency/GC/I/O fields where supplied by each harness.', '',
        '`below-target` means both unrounded ratios are strictly below 1.2×; `above-target` means',
        'both are at least 1.2×; `crosses-target` needs more measurement. These counts include the',
        'labelled diagnostic and ownership controls and do not define the frequency of production workloads.', '',
        '| Cumulative threshold | Scenarios below threshold in both runs |',
        '| --- | ---: |',
        *[f"| <{threshold:.1f}× | {summary['thresholdCounts'][f'below{threshold:.1f}x']} / {len(rows)} |"
          for threshold in THRESHOLDS], '',
        'Counts use unrounded ratios and overlap: every scenario below 1.2× also counts below 1.6× and 2.0×.', '',
        '| Family | Scenarios | Below / crossing / above 1.2× | Slowdown range |',
        '| --- | ---: | ---: | ---: |']
    for family in families:
        c = family['counts']
        lines.append(f"| {family['family']} | {family['scenarios']} | {c.get('below-target', 0)} / {c.get('crosses-target', 0)} / {c.get('above-target', 0)} | {span(family['slowdownRange'], suffix='×')} |")
    for family in families:
        lines.extend(['', '## ' + family['family'], '',
            '| Scenario | Native ms | Managed ms | Slowdown × | Operations / batch | Managed B / operation | Status |',
            '| --- | ---: | ---: | ---: | ---: | ---: | --- |'])
        notes = collections.defaultdict(list)
        for row in rows:
            if row['family'] != family['family']:
                continue
            lines.append(f"| {row['scenario']} | {paired(row['nativeMedianMs'])} | {paired(row['managedMedianMs'])} | {paired(row['slowdown'])} | {row['operationsPerRepeat']:,} | {paired(row['allocatedBytesPerOperation'], 1)} | {row['status']} |")
            if row['comparisonCaveat']:
                notes[row['comparisonCaveat']].append(row['workload'])
        for note, workloads in notes.items():
            lines.extend(['', ', '.join('`' + name + '`' for name in dict.fromkeys(workloads)) + ': ' + note + '.'])
    doc = ROOT / 'docs/performance' / ('performance-' + args.prefix + '-scenarios.md')
    doc.write_text('\n'.join(lines) + '\n', encoding='utf-8')
    print(json.dumps(dict(scenarios=len(rows), reports=len(reports), counts=dict(counts),
        thresholdCounts=summary['thresholdCounts'], thresholdCountRule=THRESHOLD_COUNT_RULE,
        largestGaps=[dict(family=r['family'], scenario=r['scenario'], slowdown=r['slowdown'], caveat=r['comparisonCaveat'])
            for r in sorted(rows, key=lambda r: min(r['slowdown']), reverse=True)[:20]]), indent=2))


if __name__ == '__main__':
    main()
