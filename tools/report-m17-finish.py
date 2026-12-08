#!/usr/bin/env python3
"""Retain five-target gates, >5% reviews, cold observations and new crossings."""
import argparse
import importlib.util
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('evidence', ROOT / 'tools/report-m16-execution-evidence.py')
e = importlib.util.module_from_spec(spec)
spec.loader.exec_module(e)


def pair(values, digits=1):
    return ' / '.join('—' if v is None else f'{v:.{digits}f}' for v in values) if values else '—'


def label(row):
    if 'scenario' in row:
        return (row.get('family', '') + ' / ' + row['scenario']).strip(' /')
    return ' / '.join(str(v) for v in row['identity'].values() if v is not None)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--prefix', required=True)
    p.add_argument('--followup', nargs='*', default=[])
    p.add_argument('--overview', default='performance-m17-qualification.md')
    p.add_argument('--title', default='M17.12–M17.14')
    a = p.parse_args()
    proof_path = ROOT / 'artifacts/performance' / a.prefix / 'provenance.json'
    proof = e.read(proof_path)
    evidence = {str(proof_path.relative_to(ROOT)): e.sha(proof_path)}
    cohorts = [*e.COHORTS, 'front', 'front-default', 'writes', 'fts4', 'fixed', 'default-families']
    populations, flags, cold, crossings = [], [], [], []
    histories = {}
    for prefix in [a.prefix + '-' + c for c in cohorts] + a.followup:
        path = ROOT / 'benchmarks/results' / (prefix + '-summary.json')
        data = e.read(path)
        manifest = ROOT / data['manifest']
        m = e.read(manifest)
        assert e.sha(manifest) == data['manifestSha256'] and m.get('completedUtc')
        engine = m['provenance']['current']['engineSha256'] if 'provenance' in m else m['files']['candidate']['PumaDB.dll']
        assert engine == proof['engineSha256']
        for source in (path, manifest):
            evidence[str(source.relative_to(ROOT))] = e.sha(source)
        count = 0
        for row in data['measurements']:
            changes = {k: row.get(k) for k in ('managedChangePercent', 'slowdownChangePercent', 'prepareChangePercent')}
            review = [k for k, values in changes.items() if values and len(values) == 2 and all(v is not None and v > 5 for v in values)]
            major = [k for k in review if min(changes[k]) > 10]
            if review:
                count += 1
                flags.append(dict(cohort=prefix, scenario=label(row), review=review, major=major,
                    **changes, slowdown=row['slowdown'], baselineSlowdown=row['baselineSlowdown']))
            if max(row['baselineSlowdown']) < 2 <= max(row['slowdown']):
                crossings.append(dict(cohort=prefix, scenario=label(row),
                    baselineSlowdown=row['baselineSlowdown'], slowdown=row['slowdown']))
            before = [r.get('cold') for r in row.get('baseline', [])]
            after = [r.get('cold') for r in row.get('current', [])]
            if len(before) == len(after) == 2 and all(before + after):
                change = [(c['managedMs'] / b['managedMs'] - 1) * 100 for b, c in zip(before, after)]
                if min(change) > 5:
                    cold.append(dict(cohort=prefix, scenario=label(row), managedChangePercent=change, before=before, after=after))
        populations.append(dict(cohort=prefix, scenarios=data['scenarios'], reviews=count,
            thresholdCounts=e.counts(data['measurements'], 'slowdown'), followup=prefix in a.followup))
        if prefix in (a.prefix + '-fixed', a.prefix + '-qualification'):
            histories[prefix.rsplit('-', 1)[1]] = data
    targets = [('M17.12', 'm2-vfs', n) for n in ('already_held_shared_lock', 'shared_owner_churn', 'database_already_held_shared_lock')]
    targets += [('M17.13', 'm1-codecs-representative', n) for n in ('packed_record_header_decode', 'exact_span_page_edge_decode')]
    target_rows = []
    for owner, family, scenario in targets:
        records = {h: next(r for r in d['measurements'] if r['family'] == family and r['scenario'] == scenario)
                   for h, d in histories.items()}
        passed = all(max(r['slowdown']) < 2 for r in records.values())
        target_rows.append(dict(owner=owner, family=family, scenario=scenario, numericalGatePassed=passed, histories=records))
    risks = [dict(id=f'review-{i+1}', status='requires-reviewed-disposition', cohort=r['cohort'], scenario=r['scenario'],
        finding='All original observations retained; see qualification overview for evidence and follow-ups. Neither unchanged code nor a single successful repeat waives this flag.')
        for i, r in enumerate(flags)]
    output = dict(kind='m17-finish-regression-dispositions', productionEngine=proof['engineSha256'],
        evidence=evidence, populations=populations, recordedFlags=flags, coldObservations=cold,
        newlyCrossing=crossings, targets=target_rows, risks=risks,
        scope='Repeated >5% time/ratio/prepare increases are review candidates. >10% cases and new <2x failures remain explicit. Cold histories and full-family follow-ups never replace original rows.')
    (ROOT / 'benchmarks/results' / (a.prefix + '-regression-dispositions.json')).write_text(json.dumps(output, indent=2) + '\n')
    lines = ['# ' + a.title + ': gates and regression review', '',
        '[Implementation and reviewed dispositions](' + a.overview + ').',
        'Both unrounded pairs must pass. A target passes below 2× only in both complete 448 histories.',
        'Every original row is retained. Follow-up populations are additional histories.', '',
        '| Target | Fixed-history current × | Immediate-history current × | Fixed-history managed ns/op | Fixed-history native ns/op | <2× in both histories |',
        '|---|---:|---:|---:|---:|---|']
    for r in target_rows:
        fixed, immediate = r['histories']['fixed'], r['histories']['qualification']
        operations = fixed['operationsPerRepeat']
        lines.append(f'| {r["owner"]} / {r["scenario"]} | {pair(fixed["slowdown"],3)} | {pair(immediate["slowdown"],3)} | '
            f'{pair([v*1e6/operations for v in fixed["managedMs"]],3)} | {pair([v*1e6/operations for v in fixed["nativeMs"]],3)} | {r["numericalGatePassed"]} |')
    lines += ['', '| Population | Cases | <1× | <1.2× | <1.6× | <2× | <5× | Repeated >5% reviews |',
        '|---|---:|---:|---:|---:|---:|---:|---:|']
    for r in populations:
        values = ' | '.join(str(v) for v in r['thresholdCounts'].values())
        lines.append(f'| {r["cohort"]} | {r["scenarios"]} | {values} | {r["reviews"]} |')
    lines += ['', '## All repeated >5% observations', '',
        'These include ratio-only changes. The major column identifies values >10% in both pairs.',
        'First-use observations are listed separately below. Attribution and unresolved status remain in the overview.', '',
        '| Population / scenario | Managed change % | Ratio change % | Prepare change % | Major fields | Current slowdown × |',
        '|---|---:|---:|---:|---|---:|']
    for r in flags:
        lines.append(f'| {r["cohort"]} / {r["scenario"]} | {pair(r["managedChangePercent"])} | {pair(r["slowdownChangePercent"])} | {pair(r["prepareChangePercent"])} | {", ".join(r["major"])} | {pair(r["slowdown"],3)} |')
    lines += ['', '## Newly crossing below 2×', '',
        '| Population / scenario | Before × | Current × |', '|---|---:|---:|']
    for r in crossings:
        lines.append(f'| {r["cohort"]} / {r["scenario"]} | {pair(r["baselineSlowdown"],3)} | {pair(r["slowdown"],3)} |')
    lines += ['', '## Cold execution observations', '',
        'Two first-execution observations per complete history are not a steady-state confidence interval.',
        '',
        '| Population / scenario | Managed change % |', '|---|---:|']
    for r in cold:
        lines.append(f'| {r["cohort"]} / {r["scenario"]} | {pair(r["managedChangePercent"])} |')
    lines += ['', f'[Raw rows, hashes and review ledger](../../benchmarks/results/{a.prefix}-regression-dispositions.json).', '']
    (ROOT / 'docs/performance' / ('performance-' + a.prefix + '-regressions.md')).write_text('\n'.join(lines))
    print(json.dumps(dict(populations=len(populations), reviews=len(flags),
        major=sum(bool(r['major']) for r in flags), newCrossings=len(crossings), cold=len(cold),
        assignedTargetsPassed=sum(r['numericalGatePassed'] for r in target_rows)), indent=2))


if __name__ == '__main__':
    main()
