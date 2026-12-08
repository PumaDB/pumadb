#!/usr/bin/env python3
"""Report RTREE geometry, retained memory and all API controls without hiding histories."""
import argparse
import hashlib
import json
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def read(path):return json.loads(path.read_text())
def pair(values,digits=3):return ' / '.join(f'{v:.{digits}f}' for v in values)
def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--prefix',required=True);a=p.parse_args()
    evidence={};summaries={}
    for suffix in ('qualification','default-families','retained','default-retained','rtree-scale','rtree-zero','rtree-tiny','startup8'):
        path=ROOT/'benchmarks/results'/(a.prefix+'-'+suffix+'-summary.json');data=read(path)
        manifest=ROOT/data['manifest']
        assert sha(manifest)==data['manifestSha256'] and read(manifest).get('completedUtc')
        for source in (path,manifest):evidence[str(source.relative_to(ROOT))]=sha(source)
        summaries[suffix]=data
    lines=['# M17.9–M17.11: API controls and RTREE geometry','',
        '[Implementation and regression review](performance-m17-late.md). Each pair uses its complete original family/history. Default runtime is separate from untiered acceptance. Memory and geometry are sampled outside the timed loop.','']
    api=[]
    for suffix in ('qualification','default-families'):
        rows=[r for r in summaries[suffix]['measurements'] if r['family']=='api'];assert len(rows)==14
        api.append(dict(cohort=suffix,measurements=rows))
        lines+=['## All 14 API controls: '+suffix,'',
            '| Scenario | Before × | Current × | Managed change % | Managed batch ms | Operations / batch | Allocation B/op |',
            '| --- | ---: | ---: | ---: | ---: | ---: | ---: |']
        for r in rows:
            lines.append(f'| {r["scenario"]} | {pair(r["baselineSlowdown"])} | {pair(r["slowdown"])} | {pair(r["managedChangePercent"],1)} | {pair(r["managedMs"],4)} | {r["operationsPerRepeat"]} | {pair(r["allocatedBytesPerOperation"],1)} |')
        lines+=['']
    geometry=[]
    for suffix in ('retained','default-retained'):
        for row in summaries[suffix]['measurements']:
            if not row.get('current') or not row['current'][0].get('geometry',{}).get('managed',{}).get('nodes'):continue
            geometry.append(dict(cohort=suffix,scenario=row['scenario'],slowdown=row['slowdown'],
                managedChangePercent=row['managedChangePercent'],
                before=[r['geometry'] for r in row['baseline']],current=[r['geometry'] for r in row['current']],
                allocatedBytes=[r['managed']['allocatedBytes'] for r in row['current']],
                retainedHeapDeltaBytes=[r['managed']['retainedHeapDeltaBytes'] for r in row['current']]))
    lines+=['## Spatial geometry and ownership','',
        'Each geometry entry is node count / encoded bytes / root depth. Tables show pair 1; pair 2 is retained in the JSON. Native-readable validity does not require identical shape. Existing underflow shapes can differ from SQLite; comparison with the immediate anchor identifies whether this work changed them. Retained heap delta follows forced GC and is neither a peak nor a cache-budget measurement.','',
        '| Cohort / scenario | Slowdown × | Before managed geometry | Current managed geometry | Current native geometry | Allocation B/batch | Retained heap delta B |',
        '| --- | ---: | --- | --- | --- | ---: | ---: |']
    def shape(g):return f'{g["nodes"]:,} / {g["bytes"]:,} / {int(g["rootDepth"],16)}'
    for r in geometry:
        lines.append(f'| {r["cohort"]} / {r["scenario"]} | {pair(r["slowdown"])} | {shape(r["before"][0]["managed"])} | {shape(r["current"][0]["managed"])} | {shape(r["current"][0]["native"])} | {pair(r["allocatedBytes"],0)} | {pair(r["retainedHeapDeltaBytes"],0)} |')
    lines+=['','## Large-tree and cache controls','',
        'The six workloads in each complete cohort are unchanged. Auxiliary-column lookups at cache_size=0/1 retain their large residual ratios; faster ordinary RTREE queries do not close those cases.','',
        '| Cohort / workload | Before × | Current × | Managed change % |','| --- | ---: | ---: | ---: |']
    for suffix in ('rtree-scale','rtree-zero','rtree-tiny'):
        for r in summaries[suffix]['measurements']:
            lines.append(f'| {suffix} / {r["identity"]["workload"]} | {pair(r["baselineSlowdown"])} | {pair(r["slowdown"])} | {pair(r["managedChangePercent"],1)} |')
    lines+=['','## Exact eight-case startup controls','',
        '| Scenario | Before × | Current × | Managed change % |','| --- | ---: | ---: | ---: |']
    for r in summaries['startup8']['measurements']:
        lines.append(f'| {r["scenario"]} | {pair(r["baselineSlowdown"])} | {pair(r["slowdown"])} | {pair(r["managedChangePercent"],1)} |')
    lines+=['',f'[Instrumented node visits, validation and coordinate bytes, shadow calls and choose/split counts](performance-{a.prefix}-work.md).',
        f'[Clean maintenance phases and page/WAL geometry](performance-{a.prefix}-maintenance-clean.md), '
        f'[I/O attribution](performance-{a.prefix}-maintenance.md).','']
    output=dict(kind='m17-late-control-metrics',evidence=evidence,api=api,rtreeGeometry=geometry)
    (ROOT/'benchmarks/results'/(a.prefix+'-metrics.json')).write_text(json.dumps(output,indent=2)+'\n')
    (ROOT/'docs/performance'/('performance-'+a.prefix+'-metrics.md')).write_text('\n'.join(lines))
    print(len(geometry),'spatial geometry histories, 28 API controls')
if __name__=='__main__':main()
