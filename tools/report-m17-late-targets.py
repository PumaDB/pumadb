#!/usr/bin/env python3
"""Preserve the fourteen original M17.9–.11 targets across both complete histories."""
import argparse
import hashlib
import json
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
RESULTS=ROOT/'benchmarks/results'
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def read(path):return json.loads(path.read_text())
def pair(values,digits=3):return ' / '.join(f'{v:.{digits}f}' for v in values)
def key(row):return row['family'],row['scenario']
def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prefix',required=True)
    args=parser.parse_args()
    summaries={};evidence={}
    for suffix in ('qualification','fixed'):
        path=RESULTS/(args.prefix+'-'+suffix+'-summary.json');data=read(path)
        manifest=ROOT/data['manifest']
        assert sha(manifest)==data['manifestSha256'] and read(manifest).get('completedUtc')
        assert data['scenarios']==len(data['measurements'])==448
        summaries[suffix]=data
        for source in (path,manifest):evidence[str(source.relative_to(ROOT))]=sha(source)
    local,fixed=summaries['qualification'],summaries['fixed']
    assert local['currentEngineSha256']==fixed['currentEngineSha256']
    local_rows={key(r):r for r in local['measurements']};fixed_rows={key(r):r for r in fixed['measurements']}
    assert local_rows.keys()==fixed_rows.keys()
    path=RESULTS/'m17-inventory-ledger.json';ledger=read(path);evidence[str(path.relative_to(ROOT))]=sha(path)
    owners=('M17.9','M17.10','M17.11')
    targets=[r for r in ledger['measurements'] if r['initialTarget'] and r['primaryOwner'] in owners]
    assert len(targets)==14
    rows=[]
    for target in targets:
        a,b=local_rows[key(target)],fixed_rows[key(target)]
        rows.append(dict(owner=target['primaryOwner'],id=target['id'],family=target['family'],scenario=target['scenario'],
            immediate=a,fixed=b,comparisonCaveat=a.get('comparisonCaveat'),
            matchingEndpoint='adopts source page size' not in (a.get('comparisonCaveat') or ''),
            gate='pass' if max(a['slowdown']+b['slowdown'])<2 else 'open'))
    states={owner:dict(assigned=sum(r['owner']==owner for r in rows),
        below2=sum(r['owner']==owner and r['gate']=='pass' for r in rows),
        matchingEndpoints=sum(r['owner']==owner and r['matchingEndpoint'] for r in rows),
        matchingEndpointsBelow2=sum(r['owner']==owner and r['matchingEndpoint'] and r['gate']=='pass' for r in rows)) for owner in owners}
    lines=['# M17.9–M17.11: all fourteen original targets','',
        '[Implementation, contracts and remaining work](performance-m17-late.md).',
        'Both complete candidate histories must be strictly below 2× in both unrounded pairs. Different-page backup contracts remain explicitly labelled even when their numerical ratio passes. Matched-endpoint and default-runtime controls stay separate.','',
        '| Owner | Original targets | Below 2× in both complete histories | Matching endpoints below 2× |',
        '| --- | ---: | ---: | ---: |']
    for owner,s in states.items():lines.append(f'| {owner} | {s["assigned"]} | {s["below2"]} | {s["matchingEndpointsBelow2"]}/{s["matchingEndpoints"]} |')
    lines+=['','| Scenario | Endpoint | Immediate before × | Immediate current × | Fixed-anchor current × | Managed change % | Allocation before → current B/op | Numerical <2× gate |',
        '| --- | --- | ---: | ---: | ---: | ---: | ---: | --- |']
    for row in rows:
        a,b=row['immediate'],row['fixed']
        endpoint='matching' if row['matchingEndpoint'] else '**different page size / journal policy**'
        lines.append(f'| {row["owner"]} / {row["scenario"]} | {endpoint} | {pair(a["baselineSlowdown"])} | {pair(a["slowdown"])} | {pair(b["slowdown"])} | {pair(a["managedChangePercent"],1)} | {a["baselineAllocatedBytesPerOperation"][0]:,.0f} → {a["allocatedBytesPerOperation"][0]:,.0f} | {row["gate"]} |')
    lines+=['','For the two cross-page backups, SQLite adopts the source page size in its DELETE destination; PumaDB retains the requested destination size through a WAL rebuild. Their numerical states are retained in the original ledger, but do not establish equivalent conversion performance. VACUUM INTO matches logical contents and requested page size while preserving each engine’s existing output journal policy.','']
    lines+=['','## Complete original population','',
        '| Cumulative threshold | Fixed-anchor current / 448 | Fresh fixed control / 448 | Immediate-anchor current / 448 | Fresh immediate control / 448 |',
        '| --- | ---: | ---: | ---: | ---: |']
    for t in (1,1.2,1.6,2,5):
        k=f'below{t:.1f}x'
        lines.append(f'| <{t:g}× | {fixed["thresholdCounts"][k]} | {fixed["baselineThresholdCounts"][k]} | {local["thresholdCounts"][k]} | {local["baselineThresholdCounts"][k]} |')
    lines+=['','Counts overlap; there is no workload weighting. All absolute batch medians, operations, allocation/GC samples and flags remain in the linked raw reports. Numerical target closure does not waive a regression elsewhere.','']
    path=RESULTS/(args.prefix+'-maintenance-clean-summary.json');maintenance=read(path)
    manifest=ROOT/maintenance['manifest'];m=read(manifest)
    assert sha(manifest)==maintenance['manifestSha256'] and m.get('completedUtc')
    assert m['configuration']['maintenance_clean'] and m['provenance']['current']['engineSha256']==local['currentEngineSha256']
    assert maintenance['scenarios']==30
    for source in (path,manifest):evidence[str(source.relative_to(ROOT))]=sha(source)
    matched=[]
    for row in maintenance['measurements']:
        sample=row['current'][0]
        if sample['workload'].startswith('backup_') and sample['sourcePageSize']!=sample['destinationPageSize']:continue
        matched.append(dict(family=row['family'],scenario=row['scenario'],baselineSlowdown=row['baselineSlowdown'],
            slowdown=row['slowdown'],gate='pass' if max(row['slowdown'])<2 else 'open'))
    assert len(matched)==24
    lines+=['## Matched maintenance endpoints','',
        'These 24 additional clean controls remove both counting VFS wrappers. NORMAL, FULL and fullfsync remain separate. The six rich cross-page backups are different contracts and stay in the complete maintenance report. Instrumented I/O and conversion profiles are separate attribution, never substituted for these clean timings.','',
        '| Scenario | Before × | Current × | Both pairs <2× |','| --- | ---: | ---: | --- |']
    for row in matched:
        lines.append(f'| {row["family"]} / {row["scenario"]} | {pair(row["baselineSlowdown"])} | {pair(row["slowdown"])} | {row["gate"]} |')
    lines+=['']
    output=dict(kind='m17-late-targets',engineSha256=local['currentEngineSha256'],evidence=evidence,
        targetStates=states,targets=rows,matchedMaintenance=matched,
        matchedMaintenanceBelow2=sum(r['gate']=='pass' for r in matched),
        fixedThresholdCounts=fixed['thresholdCounts'],immediateThresholdCounts=local['thresholdCounts'])
    (RESULTS/(args.prefix+'-targets.json')).write_text(json.dumps(output,indent=2)+'\n')
    (ROOT/'docs/performance'/('performance-'+args.prefix+'-targets.md')).write_text('\n'.join(lines))
    print(json.dumps(states,indent=2))

if __name__=='__main__':main()
