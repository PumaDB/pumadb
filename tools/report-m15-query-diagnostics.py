#!/usr/bin/env python3
"""Verify and summarize paired supplemental M15 measurements."""
import argparse
import importlib.util
import json
import math
from pathlib import Path
import statistics

ROOT=Path(__file__).resolve().parents[1]
spec=importlib.util.spec_from_file_location('baseline',ROOT/'tools/run-m15-baseline.py')
base=importlib.util.module_from_spec(spec);spec.loader.exec_module(base)
def pair(values,digits=3):return ' / '.join('—' if v is None else f'{v:.{digits}f}' for v in values)
def median(rows,field):return statistics.median(r[field] for r in rows)

def main():
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('--prefix',required=True)
    parser.add_argument('--title',default='M15.5–M15.8 supplemental query and maintenance diagnostics')
    args=parser.parse_args()
    manifest=ROOT/'benchmarks/results'/(args.prefix+'-manifest.json');proof=json.loads(manifest.read_text());assert proof.get('completedUtc')
    data={}
    for run in proof['runs']:
        path=ROOT/run['path'];assert base.digest(path)==run['sha256'];report=json.loads(path.read_text())
        assert report['managedAssemblySha256']==proof['provenance'][run['role']]['engineSha256']
        for companion in run.get('companions',[]):assert base.digest(ROOT/companion['path'])==companion['sha256']
        rows={(r['workload'],r.get('mode'),r.get('fullFileSync')):r for r in report['measurements']}
        data[run['family'],run['role'],run['repeat']]=rows
    measurements=[];lines=['# '+args.title,'',
        'Two reversed before/after pairs; identical supplemental harnesses. Original qualification controls remain in the separate 448-case inventory.',
        'Ratios are managed/native median elapsed time. These are additional workloads, not substitutes for original fixtures.',
        'Managed retained memory uses untimed forced-GC samples at the row intervals recorded in each report: a lower bound on peak, not an exact allocator high-water mark.',
        'I/O counters measure VFS bytes/calls; native and managed memory allocators and journal policies differ. See raw reports for contracts and samples.','']
    clean_maintenance=proof['configuration'].get('maintenance_clean',False)
    if clean_maintenance:
        lines+=['This maintenance population uses native default VFS and managed MacOsVfs without either counting wrapper. It retains the same fixtures, modes, Steps, warmups and sample counts. I/O values are unavailable (-1); separate instrumented histories retain the calls/bytes.','']
    for family in proof['configuration']['only']:
        first=data[family,'baseline',1]
        assert all(data[family,role,repeat].keys()==first.keys() for role in ('baseline','current') for repeat in (1,2))
        lines+=['## '+family,'','| Scenario | Before × | Current × | Managed change % | Before / current first result or Step, ms | Managed allocation before / current, B |',
                '| --- | ---: | ---: | ---: | ---: | ---: |']
        for key,original in first.items():
            before=[data[family,'baseline',i][key] for i in (1,2)];after=[data[family,'current',i][key] for i in (1,2)]
            for r in before+after:
                for k in ('warmups','sql','rows','width','queryMemoryBytes','managedQueryMemoryBytes','operationsPerRepeat','durability','requestedPages','completion','geometryProbesBetweenSteps','expectedRows','expectedHash','contract','sourcePageSize','destinationPageSize','fixtureSha256'):
                    if k in original:assert original[k]==r[k],(key,k)
                assert math.isclose(r['slowdown'],r['managed']['elapsedMs']/r['native']['elapsedMs'],rel_tol=1e-9)
                if original.get('postMutationQuery') is not None:
                    post=r['postMutationQuery']
                    for k in ('sql','operationsPerRepeat','contract'):
                        assert post[k]==original['postMutationQuery'][k],(key,k)
                    assert math.isclose(post['slowdown'],post['managedMs']/post['nativeMs'],rel_tol=1e-9)
                if family in ('maintenance','index-maintenance'):
                    for side in ('native','managed'):
                        for sample in r[side]['samples']:
                            expected=original['sourcePageSize'] if side=='native' and key[0].startswith('backup_') else original['destinationPageSize']
                            assert sample['OutputPageSize']==expected
                            assert sample['ContentHash']==original['native']['samples'][0]['ContentHash']
            current=[r['slowdown'] for r in after];previous=[r['slowdown'] for r in before]
            changes=[100*(c['managed']['elapsedMs']/b['managed']['elapsedMs']-1) for b,c in zip(before,after)]
            ratio_changes=[100*(c/b-1) for b,c in zip(previous,current)]
            if family=='query':
                latency=lambda r:r['managed']['firstRowMs'];allocation=lambda r:statistics.median(r['managed']['allocatedBytesPerRepeat'])
            elif family in ('maintenance','index-maintenance'):
                latency=lambda r:median(r['managed']['samples'],'FirstStepMs');allocation=lambda r:median(r['managed']['samples'],'AllocatedBytes')
            else:
                latency=lambda r:r['managed'].get('firstRowMs',r['managed'].get('p50StepMs'))
                allocation=lambda r:r['managed']['allocatedBytes']
            label=key[0]+(' / '+key[1]+(' / fullfsync' if key[2] else '') if key[1] else '')
            row=dict(family=family,scenario=label,baselineSlowdown=previous,slowdown=current,managedChangePercent=changes,slowdownChangePercent=ratio_changes,
                managedRegressionBothPairs=min(changes)>10,slowdownRegressionBothPairs=min(ratio_changes)>10,
                beforeFirstMs=[latency(r) for r in before],firstMs=[latency(r) for r in after],
                baselineAllocatedBytes=[allocation(r) for r in before],allocatedBytes=[allocation(r) for r in after],
                baseline=before,current=after)
            measurements.append(row)
            lines.append(f'| {label} | {pair(previous)} | {pair(current)} | {pair(changes,1)} | {pair(row["beforeFirstMs"],4)} → {pair(row["firstMs"],4)} | {pair(row["baselineAllocatedBytes"],0)} → {pair(row["allocatedBytes"],0)} |')
        if family in ('maintenance','index-maintenance'):
            lines+=['','Complete and Step timings remain separate; phase medians must not be summed. Backup LastStep includes remaining copies, conversion, publication and commit; the exclusive conversion probe is reported separately. For VACUUM there is one Step, so FirstStep and LastStep both cover the rebuild.','',
                '| Scenario | Native complete, ms | Managed complete, ms | Managed initialization, ms | Managed first Step, ms | Managed last Step, ms |',
                '| --- | ---: | ---: | ---: | ---: | ---: |']
            for r in (r for r in measurements if r['family']==family):
                current=r['current']
                elapsed=lambda role:pair([a[role]['elapsedMs'] for a in current],4)
                phase=lambda key:pair([median(a['managed']['samples'],key) for a in current],4)
                lines.append(f'| {r["scenario"]} | {elapsed("native")} | {elapsed("managed")} | {phase("InitMs")} | {phase("FirstStepMs")} | {phase("LastStepMs")} |')
            lines+=['','| Scenario | Source pages | Native output pages | Managed output pages | Native WAL length, B | Managed WAL length, B |',
                '| --- | ---: | ---: | ---: | ---: | ---: |']
            for r in (r for r in measurements if r['family']==family):
                field=lambda role,key:pair([median(a[role]['samples'],key) for a in r['current']],0)
                lines.append(f'| {r["scenario"]} | {field("native","SourcePages")} | {field("native","OutputPages")} | {field("managed","OutputPages")} | {field("native","WalLength")} | {field("managed","WalLength")} |')
        if family in ('maintenance','index-maintenance') and not clean_maintenance:
            lines+=['','| Scenario | Native / managed read calls (pair 1) | Native / managed write calls | Native / managed writes, B | Native / managed WAL writes, B | Native / managed sync calls |','| --- | ---: | ---: | ---: | ---: | ---: |']
            for r in (r for r in measurements if r['family']==family):
                a=r['current'][0];io=lambda side,i:statistics.median(s['Io'][i] for s in a[side]['samples'])
                lines.append(f'| {r["scenario"]} | {io("native",0):.0f} / {io("managed",0):.0f} | {io("native",2):.0f} / {io("managed",2):.0f} | {io("native",3):.0f} / {io("managed",3):.0f} | {io("native",6):.0f} / {io("managed",6):.0f} | {io("native",4):.0f} / {io("managed",4):.0f} |')
        if family=='query':
            lines+=['','| Scenario | Before / current sampled retained heap increase, B | Native / managed first row, ms (pair 1) |','| --- | ---: | ---: |']
            for r in (r for r in measurements if r['family']==family):
                retained=lambda rows:[a['managed']['sampledRetainedHeapIncreaseBytes'] for a in rows]
                a=r['current'][0]
                lines.append(f'| {r["scenario"]} | {pair(retained(r["baseline"]),0)} → {pair(retained(r["current"]),0)} | {a["native"]["firstRowMs"]:.4f} / {a["managed"]["firstRowMs"]:.4f} |')
        post_rows=[r for r in measurements if r['family']==family and r['current'][0].get('postMutationQuery') is not None]
        if post_rows:
            lines+=['','Post-mutation range queries are timed separately, after retained-heap sampling. Preparation is excluded; the first query is included. Their time/allocation does not contribute to the mutation measurement.','',
                    '| Scenario | Before × | Current × | Before / current managed batch, ms |',
                    '| --- | ---: | ---: | ---: |']
            for r in post_rows:
                before=[a['postMutationQuery'] for a in r['baseline']];after=[a['postMutationQuery'] for a in r['current']]
                lines.append(f'| {r["scenario"]} | {pair([a["slowdown"] for a in before])} | {pair([a["slowdown"] for a in after])} | {pair([a["managedMs"] for a in before],4)} → {pair([a["managedMs"] for a in after],4)} |')
        lines.append('')
    summary=dict(kind='m15-query-diagnostics-summary',manifest=str(manifest.relative_to(ROOT)),manifestSha256=base.digest(manifest),
        scenarios=len(measurements),measurements=measurements,
        thresholdCounts={f'below{t:.1f}x':sum(max(r['slowdown'])<t for r in measurements) for t in (1.0,1.2,1.6,2.0,5.0)},
        regressions=[dict(scenario=r['scenario'],managedChangePercent=r['managedChangePercent'],slowdownChangePercent=r['slowdownChangePercent'])
                     for r in measurements if r['managedRegressionBothPairs'] or r['slowdownRegressionBothPairs']])
    base.write(ROOT/'benchmarks/results'/(args.prefix+'-summary.json'),summary)
    (ROOT/'docs/performance'/('performance-'+args.prefix+'.md')).write_text('\n'.join(lines)+'\n')
    print(json.dumps({k:summary[k] for k in ('scenarios','regressions')},indent=2))

if __name__=='__main__':main()
