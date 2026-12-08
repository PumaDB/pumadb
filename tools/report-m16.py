#!/usr/bin/env python3
"""Verify paired M16 read or CHECK/WAL results and retain every scenario and flag."""
import argparse,hashlib,json,math,statistics
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
FIELDS=('workload','rows','width','queryMemoryBytes','mode','prepared')
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def pair(v,d=3):return ' / '.join('—' if x is None else f'{x:.{d}f}' for x in v)
def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--prefix',required=True);args=p.parse_args()
    manifest=ROOT/'benchmarks/results'/(args.prefix+'-manifest.json');proof=json.loads(manifest.read_text());assert proof.get('completedUtc')
    assert [(r['role'],r['repeat']) for r in proof['runs']]==[('baseline',1),('candidate',1),('candidate',2),('baseline',2)]
    data={}
    for run in proof['runs']:
        file=ROOT/run['path'];assert sha(file)==run['sha256'];report=json.loads(file.read_text())
        assert report['managedAssemblySha256']==proof['files'][run['role']]['PumaDB.dll']
        assert report['harnessSha256']==proof['files'][run['role']]['PumaDB.SqlBench.dll']
        native=proof['files'][run['role']].get('libpumadb_m16_diagnostics.dylib')
        if native is not None:assert report['nativeHelperSha256']==native
        rows={tuple(r.get(k) for k in FIELDS):r for r in report['measurements']};assert len(rows)==len(report['measurements']);data[run['role'],run['repeat']]=rows
    keys=data['baseline',1].keys();assert all(rows.keys()==keys for rows in data.values());measurements=[]
    for key in keys:
        before=[data['baseline',i][key] for i in (1,2)];after=[data['candidate',i][key] for i in (1,2)]
        for row in before+after:
            assert math.isclose(row['slowdown'],row['managed']['elapsedMs']/row['native']['elapsedMs'],rel_tol=1e-9)
            for field in ('sql','resultRows','resultHash','pageSize','cacheKiB','cacheSetting','encoding','textWidth','managedImageFileLimit','checks','operations','autoCheckpoint','fullFileSync'):
                assert row.get(field)==before[0].get(field),(key,field)
        change=lambda section,field:[100*(c[section][field]/b[section][field]-1) for b,c in zip(before,after)]
        time=change('managed','elapsedMs');ratio=[100*(c['slowdown']/b['slowdown']-1) for b,c in zip(before,after)]
        prepare=change('managed','prepareMs') if 'prepareMs' in before[0]['managed'] else [None,None]
        allocation=lambda rows:[statistics.median(r['managed']['allocatedBytesPerOperation']) for r in rows]
        measurements.append(dict(identity=dict(zip(FIELDS,key)),baselineSlowdown=[r['slowdown'] for r in before],slowdown=[r['slowdown'] for r in after],
            managedChangePercent=time,slowdownChangePercent=ratio,prepareChangePercent=prepare,
            baselineAllocatedBytes=allocation(before),allocatedBytes=allocation(after),
            managedRegressionBothPairs=min(time)>10,slowdownRegressionBothPairs=min(ratio)>10,
            prepareRegressionBothPairs=all(v is not None and v>10 for v in prepare),baseline=before,current=after))
    summary={'kind':'m16-paired-summary','manifest':str(manifest.relative_to(ROOT)),'manifestSha256':sha(manifest),'scenarios':len(measurements),
        'thresholdCounts':{f'below{t:.1f}x':sum(max(r['slowdown'])<t for r in measurements) for t in (1.0,1.2,1.6,2.0,5.0)},
        'countsAreSupplemental':True,'measurements':measurements,
        'regressions':[r['identity'] for r in measurements if r['managedRegressionBothPairs'] or r['slowdownRegressionBothPairs'] or r['prepareRegressionBothPairs']]}
    (ROOT/'benchmarks/results'/(args.prefix+'-summary.json')).write_text(json.dumps(summary,indent=2)+'\n')
    lines=['# M16 paired measurements: '+args.prefix,'',
        'Slowdown = managed median / pinned SQLite median. Both reversed pairs appear separately. These supplemental cases do not change the original 448 denominator.',
        'Fresh prepare, first result, cold observations, allocation samples and complete typed result hashes remain in the linked raw reports. Cold observations include JIT/history and are not repeated startup medians.',
        'Forced managed spill uses the stated per-operator budget; native retains its standard in-memory temporary-storage policy. This is a resource-policy stress comparison, not an equal allocator limit.',
        '', '| Scenario | Before × | Current × | Managed elapsed change % | Prepare change % | Before → current B/op (pairs) |',
        '| --- | ---: | ---: | ---: | ---: | ---: |']
    config=proof['configuration']
    note=f"Runtime: {config['runtime']}; query warmup batches: {config.get('warmups',3)}; additional prepare warmups: {config.get('prepare_warmups',0)}; JIT counters: {'enabled' if config.get('jit_info') else 'disabled'}."
    if config.get('text_width',0) or config.get('encoding','UTF-8')!='UTF-8':
        note+=f" Text fixture: {config.get('encoding','UTF-8')}, {config.get('text_width',0)} repetitions of aé𐀀 per payload."
    if config.get('jit_info') or config.get('warmups',3)!=3 or config.get('prepare_warmups',0)!=0:
        note+=' This is a runtime-history/instrumentation diagnostic, not a replacement for the original warmup contract.'
    if 'ablation' in str(config.get('candidate','')):
        note+=' The candidate is an isolated ablation that removes implementation work; it is not a qualifying production engine. Engine identities and the baseline archive are recorded in the manifest configuration.'
    if 'prototype' in str(config.get('candidate','')):
        note+=' This is an experimental prototype, not a qualifying production engine; later correctness fixes and clean qualification are recorded separately.'
    if config.get('plans'):
        note+=' Query plans are captured after timing; this focused plan diagnostic does not replace the complete cohort.'
    lines[2:2]=[note,'']
    for row in measurements:
        label=' / '.join(str(v) for v in row['identity'].values() if v is not None)
        lines.append(f'| {label} | {pair(row["baselineSlowdown"])} | {pair(row["slowdown"])} | {pair(row["managedChangePercent"],1)} | {pair(row["prepareChangePercent"],1)} | {pair(row["baselineAllocatedBytes"],0)} → {pair(row["allocatedBytes"],0)} |')
    lines+=['','Repeated >10% flags include preparation and are retained for investigation; an execution gain does not erase a preparation tradeoff.',
            '',f'[Hashed manifest](../../benchmarks/results/{args.prefix}-manifest.json) · [Complete summary and samples](../../benchmarks/results/{args.prefix}-summary.json)','']
    (ROOT/'docs/performance'/('performance-'+args.prefix+'.md')).write_text('\n'.join(lines))
    print(summary['scenarios'],summary['thresholdCounts'],'flags',len(summary['regressions']))
if __name__=='__main__':main()
