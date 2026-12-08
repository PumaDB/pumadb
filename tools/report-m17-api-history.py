#!/usr/bin/env python3
"""Preserve both first-operation observations and sustained API timing pairs."""
import argparse
import hashlib
import json
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def read(p):return json.loads(p.read_text())
def pair(values,digits=3):return ' / '.join('unavailable' if v is None else f'{v:.{digits}f}' for v in values)
def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--prefix',required=True);a=p.parse_args()
    manifest=ROOT/'benchmarks/results'/(a.prefix+'-manifest.json');proof=read(manifest)
    assert proof.get('completedUtc') and len(proof['runs'])==4
    runs={}
    for run in proof['runs']:
        path=ROOT/run['report'];assert sha(path)==run['reportSha256'];raw=read(path)
        runs[run['role'],run['repeat']]={(r['workload'],r['phase']):r for r in raw['measurements']}
    keys=runs['current',1].keys();assert len(keys)==28 and all(r.keys()==keys for r in runs.values())
    rows=[]
    for workload,phase in keys:
        before=[runs['baseline',i][workload,phase] for i in (1,2)];after=[runs['current',i][workload,phase] for i in (1,2)]
        changes=[(c['managed']['elapsedMs']/b['managed']['elapsedMs']-1)*100 for b,c in zip(before,after)]
        ratios=[(c['slowdown']/b['slowdown']-1)*100 if c['slowdown'] is not None and b['slowdown'] else None for b,c in zip(before,after)]
        rows.append(dict(family='api-runtime',scenario=workload+' / '+phase,phase=phase,baseline=before,current=after,
            baselineSlowdown=[r['slowdown'] for r in before],slowdown=[r['slowdown'] for r in after],
            managedChangePercent=changes,slowdownChangePercent=ratios,
            managedRegressionBothPairs=phase=='sustained' and min(changes)>10,
            slowdownRegressionBothPairs=phase=='sustained' and all(x is not None and x>10 for x in ratios),
            firstOperationObservationBothPairs=phase=='first-operation' and min(changes)>10))
    lines=['# M17 API first-operation and sustained histories','',
        'These complete 14-case histories are supplemental. They never replace the original --api family or the 448 cases. Each first-operation row is a single execution without workload warmup, after setup/prepare and any earlier cases in this process. It is not isolated process startup or a confidence interval. Sustained rows retain original operation counts and add 30 whole-batch warmups before seven alternating samples to check later tier/PGO behavior. No forced GC. Both runtime histories use the default runtime.','']
    for phase in ('first-operation','sustained'):
        lines+=['## '+phase,'','| Scenario | Before slowdown × | Current slowdown × | Before managed ms | Current managed ms | Managed change % | Current allocation B/op |',
            '| --- | ---: | ---: | ---: | ---: | ---: | ---: |']
        for r in rows:
            if r['phase']!=phase:continue
            lines.append(f'| {r["scenario"]} | {pair(r["baselineSlowdown"])} | {pair(r["slowdown"])} | {pair([x["managed"]["elapsedMs"] for x in r["baseline"]],4)} | {pair([x["managed"]["elapsedMs"] for x in r["current"]],4)} | {pair(r["managedChangePercent"],1)} | {pair([x["managed"]["allocatedBytesPerOperation"] for x in r["current"]],1)} |')
        lines+=['']
    result=dict(kind='m17-api-history-summary',manifest=str(manifest.relative_to(ROOT)),manifestSha256=sha(manifest),scenarios=28,
        measurements=rows,regressions=[r['scenario'] for r in rows if r['managedRegressionBothPairs'] or r['slowdownRegressionBothPairs']],
        firstOperationObservations=[r['scenario'] for r in rows if r['firstOperationObservationBothPairs']])
    (ROOT/'benchmarks/results'/(a.prefix+'-summary.json')).write_text(json.dumps(result,indent=2)+'\n')
    (ROOT/'docs/performance'/('performance-'+a.prefix+'.md')).write_text('\n'.join(lines))
    print(json.dumps(dict(regressions=result['regressions'],firstOperationObservations=result['firstOperationObservations'])))
if __name__=='__main__':main()
