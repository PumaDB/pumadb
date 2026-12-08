#!/usr/bin/env python3
"""Retain M17 late qualification flags, cold observations and complete follow-ups."""
import argparse
import importlib.util
import json
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
spec=importlib.util.spec_from_file_location('evidence',ROOT/'tools/report-m16-execution-evidence.py')
e=importlib.util.module_from_spec(spec);spec.loader.exec_module(e)
FLAGS=('managedRegressionBothPairs','slowdownRegressionBothPairs','prepareRegressionBothPairs')
def label(row):
    if 'scenario' in row:return (row.get('family','')+' / '+row['scenario']).strip(' /')
    return ' / '.join(str(v) for v in row['identity'].values() if v is not None)
def pair(values,digits=1):return ' / '.join('—' if v is None else f'{v:.{digits}f}' for v in values) if values else '—'
def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--prefix',required=True)
    p.add_argument('--followup',nargs='*',default=[]);a=p.parse_args()
    proof_path=ROOT/'artifacts/performance'/a.prefix/'provenance.json';proof=e.read(proof_path)
    evidence={str(proof_path.relative_to(ROOT)):e.sha(proof_path)};populations=[];flags=[];cold=[];risks=[]
    cohorts=list(e.COHORTS)+['front','front-default','writes','fts4','fixed','default-families','maintenance','maintenance-clean']
    for prefix in [a.prefix+'-'+suffix for suffix in cohorts]+a.followup:
        path=ROOT/'benchmarks/results'/(prefix+'-summary.json');data=e.read(path)
        manifest=ROOT/data['manifest'];m=e.read(manifest)
        assert e.sha(manifest)==data['manifestSha256'] and m.get('completedUtc')
        engine=m['provenance']['current']['engineSha256'] if 'provenance' in m else m['files']['candidate']['PumaDB.dll']
        assert engine==proof['engineSha256'],prefix
        for source in (path,manifest):evidence[str(source.relative_to(ROOT))]=e.sha(source)
        count=0
        for row in data['measurements']:
            if any(row.get(k) for k in FLAGS):
                count+=1;item=dict(cohort=prefix,scenario=label(row),
                    **{k:row.get(k) for k in (*FLAGS,'baselineSlowdown','slowdown','managedChangePercent','slowdownChangePercent','prepareChangePercent')})
                flags.append(item)
            before=[r.get('cold') for r in row.get('baseline',[])]
            after=[r.get('cold') for r in row.get('current',[])]
            if len(before)==len(after)==2 and all(before+after):
                change=[(c['managedMs']/b['managedMs']-1)*100 for b,c in zip(before,after)]
                if min(change)>10:cold.append(dict(cohort=prefix,scenario=label(row),managedChangePercent=change,before=before,after=after))
        populations.append(dict(cohort=prefix,scenarios=data['scenarios'],flags=count,followup=prefix in a.followup))
    # A follow-up is another complete history, never a replacement or an
    # automatic causal explanation. Reviewed dispositions belong in the overview.
    for i,row in enumerate(flags):
        risks.append(dict(id=f'flag-{i+1}',status='recorded-requires-review',cohort=row['cohort'],
            scenario=row['scenario'],finding='See implementation overview for attribution and complete-family follow-ups. This retained observation is not waived.'))
    lines=['# M17.9–M17.11 regression and history observations','',
        '[Implementation and reviewed findings](performance-m17-late.md). All original observations remain below. A ratio-only flag is separate from increased managed time. Flags use unrounded values; displayed values are rounded. Unchanged source or a successful follow-up alone does not establish a CPU cause.','',
        '| Cohort | Scenarios | Repeated >10% flags | Follow-up |','| --- | ---: | ---: | --- |']
    for row in populations:lines.append(f'| {row["cohort"]} | {row["scenarios"]} | {row["flags"]} | {row["followup"]} |')
    lines+=['','| Cohort / scenario | Managed change % | Ratio change % | Prepare change % | Current slowdown × |',
        '| --- | ---: | ---: | ---: | ---: |']
    for row in flags:lines.append(f'| {row["cohort"]} / {row["scenario"]} | {pair(row["managedChangePercent"])} | {pair(row["slowdownChangePercent"])} | {pair(row["prepareChangePercent"])} | {pair(row["slowdown"],3)} |')
    lines+=['','## Cold observations','',
        'These are first executions in each complete process history, not steady-state confidence intervals. Both observations increased more than 10%; they remain separate from median acceptance.','',
        '| Cohort / scenario | Managed change % |','| --- | ---: |']
    for row in cold:lines.append(f'| {row["cohort"]} / {row["scenario"]} | {pair(row["managedChangePercent"])} |')
    lines+=['']
    output=dict(kind='m17-late-regression-dispositions',productionEngine=proof['engineSha256'],evidence=evidence,
        populations=populations,recordedFlags=flags,coldObservations=cold,risks=risks,
        scope='Machine-collected flags are not waivers. Reviewed explanations and residual obligations are in performance-m17-late.md.')
    (ROOT/'benchmarks/results'/(a.prefix+'-regression-dispositions.json')).write_text(json.dumps(output,indent=2)+'\n')
    (ROOT/'docs/performance'/('performance-'+a.prefix+'-regressions.md')).write_text('\n'.join(lines))
    print(json.dumps(dict(populations=len(populations),flags=len(flags),cold=len(cold)),indent=2))
if __name__=='__main__':main()
