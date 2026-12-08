#!/usr/bin/env python3
"""Separate FTS preparation and VFS work without qualifying instrumented timing."""
import argparse
import hashlib
import json
from pathlib import Path
import statistics

ROOT = Path(__file__).resolve().parents[1]
NAMES = ('readCalls', 'readBytes', 'writeCalls', 'writeBytes', 'syncCalls',
         'fullSyncCalls', 'walWriteBytes', 'truncateCalls')


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prefix', required=True)
    parser.add_argument('--baseline-label', default='C24')
    parser.add_argument('--current-label', default='C12')
    args = parser.parse_args()
    manifest = ROOT / 'benchmarks/results' / (args.prefix + '-manifest.json')
    proof = json.loads(manifest.read_text())
    assert proof.get('completedUtc') and proof['configuration']['extension_io']
    assert len(proof['runs']) == 4 and proof.get('fixtureImages')
    runs = {}
    evidence = {str(manifest.relative_to(ROOT)): sha(manifest)}
    for run in proof['runs']:
        path = ROOT / run['path']
        assert sha(path) == run['sha256']
        evidence[run['path']] = run['sha256']
        raw = json.loads(path.read_text())
        assert raw['managedAssemblySha256'] == proof['provenance'][run['role']]['engineSha256']
        assert len(raw['measurements']) == 52
        rows = {}
        for row in raw['measurements']:
            samples = [sample['io'] for sample in row['samples']]
            assert len(samples) == 7 and all(samples)
            med = lambda key: statistics.median(sample[key] for sample in samples)
            def counts(key, managed=False):
                values = [sample[key]['counts'] if managed else sample[key] for sample in samples]
                assert all(len(value) == len(NAMES) for value in values)
                return dict(zip(NAMES, (statistics.median(value[i] for value in values) for i in range(len(NAMES)))))
            rows[row['workload']] = dict(
                fixture=row['fixture'], fixtureSha256=row['fixtureSha256'], operations=row['operationsPerRepeat'],
                nativePrepareUs=med('nativePrepareMs')*1000,
                managedPrepareUs=med('managedPrepareMs')*1000,
                managedPrepareBytes=med('managedPrepareBytes'),
                managedPrepareReadWriteIoUs=statistics.median(sample['managedPrepareIo']['ioMs'] for sample in samples)*1000,
                managedExecutionReadWriteIoUs=statistics.median(sample['managedExecutionIo']['ioMs'] for sample in samples)*1000,
                nativePrepare=counts('nativePrepareIo'), managedPrepare=counts('managedPrepareIo', True),
                nativeExecution=counts('nativeExecutionIo'), managedExecution=counts('managedExecutionIo', True),
                nativeExecutionMs=row['native']['elapsedMs'], managedExecutionMs=row['managed']['elapsedMs'])
        runs[run['role'], run['repeat']] = rows
    first = runs['current', 1]
    assert all(rows.keys() == first.keys() for rows in runs.values())
    measurements = []
    for name in first:
        entries = {role: [runs[role, repeat][name] for repeat in (1, 2)] for role in ('baseline', 'current')}
        assert len({row['fixtureSha256'] for rows in entries.values() for row in rows}) == 1
        changes = []
        for repeat, (before, current) in enumerate(zip(entries['baseline'], entries['current']), 1):
            for phase in ('nativePrepare', 'managedPrepare', 'nativeExecution', 'managedExecution'):
                for counter in NAMES:
                    if before[phase][counter] != current[phase][counter]:
                        changes.append(dict(repeat=repeat, phase=phase, counter=counter,
                                            before=before[phase][counter], current=current[phase][counter]))
        measurements.append(dict(workload=name, **entries, counterChanges=changes))
    caveat = ('Diagnostic VFS decorators and clocks change timing. The 52 complete-family cases keep '
              'their original writer/warmup history and identical frozen images. Counts are VFS calls '
              'and requested bytes, not physical I/O or kernel syscalls. Read/write I/O clocks also '
              'cover truncate/sync, but exclude locks, mappings, metadata calls and database open/close. '
              'Preparation is one prepare per sample; execution covers the stated repetitions. '
              'No instrumented ratio replaces clean performance acceptance.')
    result = dict(kind='m17-fts-io-attribution', scenarios=52, caveat=caveat,
                  evidence=evidence, measurements=measurements)
    output = ROOT / 'benchmarks/results' / (args.prefix + '-io-summary.json')
    assert not output.exists(), output
    output.write_text(json.dumps(result, indent=2) + '\n')
    pair = lambda values: ' / '.join(f'{value:.3f}' for value in values)
    lines = ['# M17 FTS preparation and VFS attribution', '', caveat, '',
             f'| Case | Native prepare µs | Managed prepare µs, {args.baseline_label} → {args.current_label} | Current prepare B | Current prepare / execution read-write I/O µs |',
             '| --- | ---: | ---: | ---: | ---: |']
    for row in measurements:
        b, c = row['baseline'], row['current']
        lines.append(f"| {row['workload']} | {pair(v['nativePrepareUs'] for v in c)} | "
                     f"{pair(v['managedPrepareUs'] for v in b)} → {pair(v['managedPrepareUs'] for v in c)} | "
                     f"{pair(v['managedPrepareBytes'] for v in c)} | "
                     f"{pair(v['managedPrepareReadWriteIoUs'] for v in c)} / {pair(v['managedExecutionReadWriteIoUs'] for v in c)} |")
    lines += ['', f'| Case / execution repetitions | Current native read calls / bytes | Current managed read calls / bytes | Changed counters vs {args.baseline_label} |',
              '| --- | ---: | ---: | ---: |']
    for row in measurements:
        c = row['current']
        native = '; '.join(f"{v['nativeExecution']['readCalls']:,} / {v['nativeExecution']['readBytes']:,}" for v in c)
        managed = '; '.join(f"{v['managedExecution']['readCalls']:,} / {v['managedExecution']['readBytes']:,}" for v in c)
        lines.append(f"| {row['workload']} / {c[0]['operations']} | {native} | {managed} | {len(row['counterChanges'])} |")
    lines += ['', f'[All preparation/execution counters, paired clocks and hashes](../../benchmarks/results/{output.name}).', '']
    (ROOT / 'docs/performance' / ('performance-' + args.prefix + '-io.md')).write_text('\n'.join(lines))
    print(json.dumps(dict(scenarios=52, casesWithChangedCounters=sum(bool(r['counterChanges']) for r in measurements))))


if __name__ == '__main__':
    main()
