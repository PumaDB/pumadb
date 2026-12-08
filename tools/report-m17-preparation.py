#!/usr/bin/env python3
"""Report every original M17.2 target, including phase and first-use evidence."""
import argparse
import hashlib
import json
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
def read(path): return json.loads((ROOT/path).read_text())
def sha(path): return hashlib.sha256((ROOT/path).read_bytes()).hexdigest()
def pair(values,digits=3): return ' / '.join(f'{v:.{digits}f}' for v in values)


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--prefix',required=True)
    p.add_argument('--qualification',required=True)
    p.add_argument('--phases',required=True)
    p.add_argument('--baseline-phases',default='m17-preparation-c10-warm')
    p.add_argument('--lifecycle',required=True,help='Prefix followed by -untiered and -default.')
    a=p.parse_args()
    evidence={}
    def load(path):
        evidence[path]=sha(path);return read(path)
    ledger=load('benchmarks/results/m17-inventory-ledger.json')
    targets=[r for r in ledger['measurements'] if r['primaryOwner']=='M17.2' and r['initialTarget']]
    assert len(targets)==57
    qualified=load(a.qualification)
    results={(r['family'],r['scenario']):r for r in qualified['measurements']}
    phases={}
    for role,prefix in [('baseline',a.baseline_phases),('current',a.phases)]:
        manifest=load('benchmarks/results/'+prefix+'-manifest.json')
        assert manifest.get('completedUtc')
        phases[role]={}
        for family in ('queries','builtins','parity-functions'):
            rows=load('benchmarks/results/'+prefix+'-'+family+'-phases.json')['measurements']
            phases[role][family]={r['Sql']:r for r in rows if r['Input']=='string'}
    lifecycle={}
    for runtime in ('untiered','default'):
        summary=load('benchmarks/results/'+a.lifecycle+'-'+runtime+'-cold-summary.json')
        assert summary['runtime']==runtime and summary['workloads']==63
        lifecycle[runtime]={(r['family'],r['workload']):r for r in summary['measurements']}
    def phase(row):
        return dict(preparations=row['Preparations'],counts=row['Counts'],
            warm=[dict(phase=r['phase'],microseconds=r['milliseconds']*1000/r['visits'],
                       allocatedBytes=r['allocatedBytes']/r['visits'],visits=r['visits']) for r in row['WarmPhaseTotals']])
    rows=[]
    for target in targets:
        key=(target['family'],target['scenario']);r=results[key]
        life=lifecycle['untiered'][target['family'],target['identity']['workload']]
        sql=life['sql']
        execution=results[target['family'],target['identity']['workload']+' / execute']
        rows.append(dict(id=target['id'],family=target['family'],scenario=target['scenario'],sql=sql,
            originalSlowdown=target['initial']['slowdown'],baselineSlowdown=r['baselineSlowdown'],slowdown=r['slowdown'],
            closed=max(r['slowdown'])<2,managedChangePercent=r['managedChangePercent'],
            baselineMicroseconds=[v*1000/r['operationsPerRepeat'] for v in r['baselineManagedMs']],
            microseconds=[v*1000/r['operationsPerRepeat'] for v in r['managedMs']],
            nativeMicroseconds=[v*1000/r['operationsPerRepeat'] for v in r['nativeMs']],
            baselineBytes=r['baselineAllocatedBytesPerOperation'],bytes=r['allocatedBytesPerOperation'],
            executionSlowdown=execution['slowdown'],executionManagedChangePercent=execution['managedChangePercent'],
            phases={role:phase(data[target['family']][sql]) for role,data in phases.items()},
            lifecycle={runtime:data[target['family'],target['identity']['workload']] for runtime,data in lifecycle.items()}))
    output=ROOT/'benchmarks/results'/(a.prefix+'-preparation-ledger.json');assert not output.exists(),output
    data=dict(kind='m17-preparation-targets',scenarios=57,closed=sum(r['closed'] for r in rows),
        caveat='Closure here means both original clean untiered prepare ratios below 2x. Default-runtime and regression gates also remain mandatory. Instrumented phases are attribution only, not acceptance. First execution is one complete validation run per process after plan extraction, including first-use JIT; it is not repeated throughput. Supplemental lifecycle measurements never expand the 448 denominator.',
        evidence=evidence,measurements=rows)
    output.write_text(json.dumps(data,indent=2)+'\n')
    lines=['# M17 preparation: all 57 initial targets','',data['caveat'],'',
        f"**{data['closed']} / 57** pass the original <2× preparation ratios; **{57-data['closed']} remain**.",'',
        '| Family / scenario | Fresh control × | Current × | Managed µs/prepare | Time change % | Before → current B/prepare | Repeated execution × |',
        '| --- | ---: | ---: | ---: | ---: | ---: | ---: |']
    for r in rows:
        lines.append(f"| {r['family']} / {r['scenario']} | {pair(r['baselineSlowdown'])} | {pair(r['slowdown'])} | {pair(r['microseconds'])} | {pair(r['managedChangePercent'],1)} | {pair(r['baselineBytes'],0)} → {pair(r['bytes'],0)} | {pair(r['executionSlowdown'])} |")
    lines += ['','## Phase attribution','','Instrumented recurring phases exclude the first occurrence of each SQL text. These totals include instrumentation overhead. Rank within this diagnostic; do not subtract them from clean timings.','',
              '| Scenario | Largest recurring phase | Before → current µs | Before → current B | Second recurring phase | Current µs |','| --- | --- | ---: | ---: | --- | ---: |']
    for r in sorted(rows,key=lambda x:max(x['microseconds']),reverse=True):
        top=sorted(r['phases']['current']['warm'],key=lambda x:x['microseconds'],reverse=True)[:2]
        before=next(x for x in r['phases']['baseline']['warm'] if x['phase']==top[0]['phase'])
        lines.append(f"| {r['family']} / {r['scenario']} | {top[0]['phase']} | {before['microseconds']:.3f} → {top[0]['microseconds']:.3f} | {before['allocatedBytes']:.0f} → {top[0]['allocatedBytes']:.0f} | {top[1]['phase']} | {top[1]['microseconds']:.3f} |")
    lines += ['','## First complete execution and default preparation','','First-use observations include JIT and preexisting family history, with two process observations. They are neither confidence intervals nor steady throughput. See the JSON for native times, allocations, GC and per-runtime warm prepare ratios.','',
              '| Scenario | Untiered first execution native ratio × | Default first execution native ratio × | Default fresh prepare × |','| --- | ---: | ---: | ---: |']
    for r in rows:
        u=r['lifecycle']['untiered'];d=r['lifecycle']['default']
        lines.append(f"| {r['family']} / {r['scenario']} | {pair([c['slowdown'] for c in u['currentCold']])} | {pair([c['slowdown'] for c in d['currentCold']])} | {pair(d['prepareSlowdown'])} |")
    lines += ['',f'[Complete measurements and evidence hashes](../../benchmarks/results/{output.name}).','']
    (ROOT/'docs/performance'/('performance-'+a.prefix+'-preparation-targets.md')).write_text('\n'.join(lines))
    print(json.dumps(dict(scenarios=57,closed=data['closed'],remaining=57-data['closed'])))


if __name__=='__main__':main()
