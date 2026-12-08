#!/usr/bin/env python3
"""Keep the original M17 population and report every paired threshold movement."""
import argparse
import collections
import hashlib
import importlib.util
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('report', ROOT / 'tools/report-m15-baseline.py')
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)
INITIAL = 'benchmarks/results/m16-tail-c10-qualification-summary.json'


def identity(row):
    fields = row.get('identity', row)
    return (row['family'], *(fields.get(k) for k in base.IDENTITY))


def owner(row):
    family = row['family']
    fields = row.get('identity', row)
    if fields.get('phase') == 'prepare' and family in ('queries', 'builtins', 'parity-functions'):
        return 'M17.2', ['parser', 'schema/name resolution', 'planner', 'expression binding']
    if family.startswith('m1-'): return 'M17.13', ['record/value codec']
    if family == 'm2-vfs': return 'M17.12', ['VFS', 'lock ownership']
    if family == 'm5-prepare': return 'M17.3', ['SQL ownership', 'UTF-8', 'prepare']
    if family == 'queries': return 'M17.5', ['query planner', 'cursor', 'VM', 'materialization']
    if family in ('builtins', 'parity-functions'):
        return ('M17.5', ['aggregate', 'index traversal']) if 'median' in row['scenario'] else ('M17.4', ['functions', 'JSON', 'virtual cursor'])
    if family == 'api': return 'M17.10', ['callbacks', 'registers', 'ordering']
    if family == 'extensions' and (fields.get('module') or '').startswith('rtree'):
        return 'M17.9', ['RTREE', 'virtual cursor', 'pager']
    if family in ('extensions', 'fts-lookup', 'fts-maintenance', 'fts-merge'):
        if family == 'fts-merge': return 'M17.8', ['FTS segments', 'merge', 'pager/WAL']
        if family == 'fts-maintenance' or any(s in row['scenario'] for s in ('insert', 'delete', 'update')):
            return 'M17.7', ['FTS pending', 'shadow SQL', 'pager/WAL']
        return 'M17.6', ['FTS postings', 'shadow SQL', 'cursor', 'pager']
    if family == 'parity-maintenance': return 'M17.11', ['maintenance', 'record transfer', 'pager/WAL']
    return 'M17.14', ['regression control', family]


def snapshot(row):
    managed = row.get('managedMs', row.get('managedMedianMs'))
    native = row.get('nativeMs', row.get('nativeMedianMs'))
    operations = row['operationsPerRepeat']
    return dict(slowdown=row['slowdown'], managedMs=managed, nativeMs=native,
                managedMicrosecondsPerOperation=[v*1000/operations for v in managed],
                nativeMicrosecondsPerOperation=[v*1000/operations for v in native],
                excessMicrosecondsPerOperation=[(m-n)*1000/operations for m,n in zip(managed,native)],
                operationsPerRepeat=row['operationsPerRepeat'], allocatedBytesPerOperation=row['allocatedBytesPerOperation'],
                managed=row['managed'], native=row['native'],
                # A missing GC field means unmeasured, never zero.
                gc=[{k: v for k, v in sample.items() if 'gc' in k.lower() or 'gen' in k.lower()} or None for sample in row['managed']])


def evidence(path, summary):
    manifest = ROOT / summary['manifest']
    assert base.digest(manifest) == summary['manifestSha256']
    data = json.loads(manifest.read_text())
    reports = []
    for run in data['runs']:
        for report in run['reports']:
            assert base.digest(ROOT / report['path']) == report['sha256'], report['path']
            reports.append(dict(family=report['family'], repeat=run['repeat'], role=run.get('role', 'current'),
                                path=report['path'], sha256=report['sha256']))
    return dict(summary=str(path.relative_to(ROOT)), sha256=base.digest(path), manifest=summary['manifest'], reports=reports)


def contracts(proof):
    rows, families = {}, {}
    for entry in proof['reports']:
        if entry['role']!='current' or entry['repeat']!=1: continue
        data=json.loads((ROOT/entry['path']).read_text())
        families[entry['family']]={k:v for k,v in data.items() if k!='measurements'}
        for row in data['measurements']:
            key=(entry['family'], *base.identity(row))
            rows[key]={k:v for k,v in row.items() if k not in ('native','managed','slowdown','samples','allocations','managedBytesPerRepeat')}
    return rows, families


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--current', required=True, help='Complete 448 summary; historical files are never rewritten.')
    parser.add_argument('--prefix', required=True)
    args = parser.parse_args()
    initial_path, current_path = ROOT / INITIAL, ROOT / args.current
    initial, current = [json.loads(p.read_text()) for p in (initial_path, current_path)]
    initial_rows = {identity(r): r for r in initial['measurements']}
    current_rows = {identity(r): r for r in current['measurements']}
    assert len(initial_rows) == len(current_rows) == 448 and initial_rows.keys() == current_rows.keys()
    proof = [evidence(p, s) for p, s in ((initial_path, initial), (current_path, current))]
    contract_rows, family_contracts=contracts(proof[0])
    rows = []
    for key, before in initial_rows.items():
        after = current_rows[key]
        target = max(before['slowdown']) >= 2
        miss = max(after['slowdown']) >= 2
        primary, layers = owner(before)
        rows.append(dict(id=key[0] + ':' + hashlib.sha256(json.dumps(key).encode()).hexdigest()[:16],
            family=key[0], scenario=before['scenario'], identity=dict(zip(base.IDENTITY, key[1:])),
            primaryOwner=primary, contributingLayers=layers, initialTarget=target,
            initialCrossing=min(before['slowdown']) < 2 <= max(before['slowdown']), initialFails5=max(before['slowdown']) >= 5,
            state='remaining' if target and miss else 'closed' if target else 'new-miss' if miss else 'control',
            crossing=min(after['slowdown']) < 2 <= max(after['slowdown']),
            initial=snapshot(before), current=snapshot(after),
            phase=key[3], contract=contract_rows[key], comparisonCaveat=before.get('comparisonCaveat'),
            evidence=[dict(summary=p['summary'], reports=[r for r in p['reports'] if r['family']==key[0] and r['role']=='current']) for p in proof],
            managedRegressionBothPairs=after.get('managedRegressionBothPairs'), slowdownRegressionBothPairs=after.get('slowdownRegressionBothPairs')))
    assert sum(r['initialTarget'] for r in rows) == 165
    assert sum(r['initialCrossing'] for r in rows) == 7 and sum(r['initialFails5'] for r in rows) == 11
    families = []
    for name in dict.fromkeys(r['family'] for r in rows):
        group = [r for r in rows if r['family']==name]
        families.append(dict(family=name, scenarios=len(group), initialTargets=sum(r['initialTarget'] for r in group),
            states=dict(collections.Counter(r['state'] for r in group)), crossings=sum(r['crossing'] for r in group),
            thresholdCounts=base.threshold_counts([r['current'] for r in group])))
    result = dict(kind='m17-fixed-population-ledger', schemaVersion=1, scenarios=448,
        initialTargets=165, initialCrossings=7, initialFails5=[r['id'] for r in rows if r['initialFails5']],
        evidence=proof, familyContracts=family_contracts, initialThresholdCounts=base.threshold_counts(initial_rows.values()),
        thresholdCounts=base.threshold_counts(current_rows.values()), thresholdRule=base.THRESHOLD_COUNT_RULE,
        states=dict(collections.Counter(r['state'] for r in rows)), families=families, measurements=rows)
    output = ROOT / 'benchmarks/results' / (args.prefix + '-ledger.json')
    assert not output.exists(), f'Preserve existing evidence: {output}'
    lines = ['# M17 fixed population: '+args.prefix, '',
        'Both unrounded ratios must be below each cumulative threshold. The original 165 targets remain identifiable even when timings cross 2×. Missing GC observations are unmeasured, not zero.', '',
        '| Threshold | Original C10 / 448 | Current / 448 |', '| --- | ---: | ---: |']
    for t in base.THRESHOLDS:
        k=f'below{t:.1f}x'; lines.append(f"| <{t:g}× | {result['initialThresholdCounts'][k]} | {result['thresholdCounts'][k]} |")
    lines += ['', '| Family | Cases | Initial targets | Closed | Remaining | New misses | Crossings |', '| --- | ---: | ---: | ---: | ---: | ---: | ---: |']
    for f in families:
        s=f['states']; lines.append(f"| {f['family']} | {f['scenarios']} | {f['initialTargets']} | {s.get('closed',0)} | {s.get('remaining',0)} | {s.get('new-miss',0)} | {f['crossings']} |")
    lines += ['', '## Initial failures of <5×', '', '| Scenario | Original ratio | Current ratio | Owner |', '| --- | ---: | ---: | --- |']
    for r in rows:
        if r['initialFails5']: lines.append(f"| {r['family']} / {r['scenario']} | {base.paired(r['initial']['slowdown'])} | {base.paired(r['current']['slowdown'])} | {r['primaryOwner']} |")
    ranking = sorted((r for r in rows if r['state'] in ('remaining','new-miss')),
                     key=lambda r:min(r['current']['excessMicrosecondsPerOperation']),reverse=True)
    result['absoluteGapRanking'] = [r['id'] for r in ranking]
    # An operation is the harness's stated unit (for example one complete
    # query/merge, one commit, or one scalar codec operation), not a SQL row.
    # Ranking these is an investigation aid, never application weighting.
    output.write_text(json.dumps(result, indent=2)+'\n')
    lines += ['', '## Largest remaining absolute gaps', '',
        'Ordered by the smaller paired managed-minus-native gap per stated harness operation. '
        'A complete scan/merge and a scalar primitive are different units; this is an investigation '
        'priority aid, not a weighted application speedup. Full operation counts and contracts remain in the ledger.', '',
        '| Scenario | Current × | Excess µs / stated operation | Owner |', '| --- | ---: | ---: | --- |']
    for r in ranking[:25]:
        lines.append(f"| {r['family']} / {r['scenario']} | {base.paired(r['current']['slowdown'])} | {base.paired(r['current']['excessMicrosecondsPerOperation'])} | {r['primaryOwner']} |")
    lines += ['', f'[Full ledger and hashed raw evidence](../../benchmarks/results/{output.name}). Supplemental populations keep separate denominators.', '']
    (ROOT / 'docs/performance' / ('performance-'+args.prefix+'-ledger.md')).write_text('\n'.join(lines))
    print(json.dumps({k:result[k] for k in ('scenarios','thresholdCounts','states')}, indent=2))


if __name__ == '__main__': main()
