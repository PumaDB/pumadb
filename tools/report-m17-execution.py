#!/usr/bin/env python3
"""Report the fixed 32 M17.3–.5 targets and separate SQL ownership controls."""
import argparse
import hashlib
import json
from pathlib import Path
import statistics

ROOT = Path(__file__).resolve().parents[1]
RESULTS = ROOT/'benchmarks/results'
DOCS = ROOT/'docs/performance'


def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest()
def read(path): return json.loads(path.read_text())
def pair(values, digits=3): return ' / '.join(f'{v:.{digits}f}' for v in values)
def key(row): return row['family'], row['scenario']
def summary(prefix):
    path = RESULTS/(prefix+'-summary.json'); data = read(path)
    manifest = ROOT/data['manifest']; assert sha(manifest) == data['manifestSha256']
    assert read(manifest).get('completedUtc'), manifest
    return path, data


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--prefix', required=True)
    a = p.parse_args()
    fixed_path, fixed = summary(a.prefix+'-qualification')
    anchor_path, anchor = summary(a.prefix+'-anchor')
    assert fixed['scenarios'] == anchor['scenarios'] == 448
    assert fixed['currentEngineSha256'] == anchor['currentEngineSha256']
    original_path = RESULTS/'m17-inventory-ledger.json'; original = read(original_path)
    selected = [r for r in original['measurements'] if r['initialTarget'] and r['primaryOwner'] in ('M17.3','M17.4','M17.5')]
    assert len(selected) == 32
    by_fixed = {key(r):r for r in fixed['measurements']}
    by_anchor = {key(r):r for r in anchor['measurements']}
    rows = []
    for initial in selected:
        current, local = by_fixed[key(initial)], by_anchor[key(initial)]
        rows.append(dict(owner=initial['primaryOwner'], family=initial['family'], scenario=initial['scenario'],
            initial=initial['initial'], local=local, fixed=current,
            gate='pass' if max(current['slowdown']+local['slowdown']) < 2 else 'open'))
    states = {owner:dict(total=sum(r['owner']==owner for r in rows),
        passed=sum(r['owner']==owner and r['gate']=='pass' for r in rows)) for owner in ('M17.3','M17.4','M17.5')}
    text = ['# M17.3–M17.5: all 32 assigned original targets', '',
        '[Implementation and source comparison](performance-m17-execution.md).', '',
        f"Engine `{fixed['currentEngineSha256']}`. The fixed-reference qualification and immediate C12-anchor runs each retain two native/managed process pairs. The 448 threshold counts below use the fixed-reference qualification; target closure conservatively requires both candidate histories to pass. Original M16 targets are never removed or replaced.", '',
        '| Cumulative threshold, both unrounded pairs | Current / 448 | Fresh fixed control / 448 |',
        '| --- | ---: | ---: |']
    for t in (1.0,1.2,1.6,2.0,5.0):
        k=f'below{t:.1f}x';text.append(f"| <{t:g}× | {fixed['thresholdCounts'][k]} | {fixed['baselineThresholdCounts'][k]} |")
    text += ['', '| Owner | Assigned | Passed in both complete histories | Remaining |', '| --- | ---: | ---: | ---: |']
    for owner,v in states.items():text.append(f"| {owner} | {v['total']} | {v['passed']} | {v['total']-v['passed']} |")
    text += ['', 'Ratios use unrounded data for classification. Allocation is bytes per complete measured operation; a query operation consumes and resets the whole statement. Absolute batch medians, operation counts, all samples, allocation and available GC fields are retained in the [machine-readable report](../../benchmarks/results/'+a.prefix+'-execution-summary.json).', '',
        '| Owner / scenario | Before: immediate C12 × | Candidate: C12-anchor pair × | Candidate: fixed-reference pair × | Managed time change vs C12 % | Allocated B/op before → after (pair 1) | Gate |',
        '| --- | ---: | ---: | ---: | ---: | ---: | --- |']
    for row in rows:
        c,l=row['fixed'],row['local']
        before=l['baselineAllocatedBytesPerOperation'][0];after=l['allocatedBytesPerOperation'][0]
        text.append(f"| {row['owner']} · {row['family']} · {row['scenario']} | {pair(l['baselineSlowdown'])} | {pair(l['slowdown'])} | {pair(c['slowdown'])} | {pair(l['managedChangePercent'],1)} | {before:,.0f} → {after:,.0f} | {row['gate']} |")
    text += ['', 'Complete populations: [448 fixed-reference scenarios](performance-'+a.prefix+'-qualification-scenarios.md), [448 immediate-anchor scenarios](performance-'+a.prefix+'-anchor-scenarios.md). Supplemental populations and default-runtime histories retain separate denominators in the [qualification overview](performance-'+a.prefix+'-overview.md).', '']
    (DOCS/('performance-'+a.prefix+'-targets.md')).write_text('\n'.join(text))
    source_reports = {}
    ownership = ['# M17 SQL source ownership controls', '', '[Contracts, method and limitations](performance-m17-execution.md#ownership-and-cold-path-controls). These twelve scenarios per runtime are supplemental; they do not change the original 448 denominator. Full-SQL native/managed contracts differ as documented. Retained deltas include runtime/connection state and can be negative. Retained values are whole-measurement deltas, not bytes per operation or per-connection cache sizes.', '']
    evidence = {str(path.relative_to(ROOT)):sha(path) for path in (fixed_path,anchor_path,original_path)}
    for suffix in ('source','source-default'):
        path, data = summary(a.prefix+'-'+suffix); source_reports[suffix]=data
        assert data['scenarios']==len(data['measurements'])==12
        assert read(ROOT/data['manifest'])['provenance']['current']['engineSha256']==fixed['currentEngineSha256']
        evidence[str(path.relative_to(ROOT))]=sha(path)
        ownership += ['## '+data['runtime'], '',
            '| Scenario | Slowdown × | Managed time change % | Allocated B/op before → after (pair 1) | Retained B after full GC, medians | GC collections, totals across 7 samples (pair 1; generations 0/1/2) |',
            '| --- | ---: | ---: | ---: | ---: | --- |']
        for row in data['measurements']:
            c,b=row['current'],row['baseline'];count=c[0]['operationsPerRepeat']
            alloc=lambda v:statistics.median(v['managed']['allocatedBytesPerRepeat'])/count
            collections=[sum(s[i] for s in c[0]['managed']['collections']) for i in range(3)]
            ownership.append(f"| {row['workload']} / {row['phase']} | {pair([v['slowdown'] for v in c])} | {pair(row['managedChangePercent'],1)} | {alloc(b[0]):,.0f} → {alloc(c[0]):,.0f} | {pair([statistics.median(v['managed']['retainedBytesAfterFullGc']) for v in c],0)} | {' / '.join(map(str,collections))} |")
        ownership += ['', '[Raw paired summary](../../'+str(path.relative_to(ROOT))+') retains native/managed milliseconds, all samples and retained deltas for both engines.', '']
    work_path=RESULTS/(a.prefix+'-source-work-manifest.json')
    work=read(work_path);assert work['kind']=='m17-source-instrumented-work' and work.get('completedUtc') and len(work['runs'])==6
    proof=read(ROOT/'artifacts/performance'/a.prefix/'provenance.json')
    assert work['engineSha256']!=proof['engineSha256']
    for name,digest in work['sourceFiles'].items():assert proof['sourceFiles'][name]==digest,name
    evidence[str(work_path.relative_to(ROOT))]=sha(work_path)
    ownership += ['## Instrumented ownership work', '', work['scope'], '',
        '| Workload (both consumption variants) | Decoded input bytes | Copied UTF-8 cache-key bytes | Exact cache hits |',
        '| --- | ---: | ---: | ---: |']
    for run in work['runs']:
        for name,digest in run['reports'].items():assert sha(ROOT/name)==digest,name
        c=run['counters']
        ownership.append(f"| {run['case']} | {c['SqlDecodedBytes']:,} | {c['SqlSourceCopiedBytes']:,} | {c['SqlSourceCacheHits']:,} |")
    ownership += ['', '[Instrumented work manifest](../../'+str(work_path.relative_to(ROOT))+'). Clean-build timing remains the acceptance evidence.', '']
    (DOCS/('performance-'+a.prefix+'-ownership.md')).write_text('\n'.join(ownership))
    output=dict(kind='m17-execution-targets',engineSha256=fixed['currentEngineSha256'],evidence=evidence,
        thresholdRule=fixed['thresholdCountRule'],thresholdCounts=fixed['thresholdCounts'],
        targetGate='Both complete candidate histories strictly below 2x in both unrounded pairs.',
        targetStates=states,targets=rows,sourceReports=source_reports,sourceWork=work,
        immediateAnchorRegressions=anchor['regressions'],fixedReferenceRegressions=fixed['regressions'])
    (RESULTS/(a.prefix+'-execution-summary.json')).write_text(json.dumps(output,indent=2)+'\n')
    print(json.dumps(dict(thresholdCounts=fixed['thresholdCounts'],targetStates=states),indent=2))


if __name__ == '__main__': main()
