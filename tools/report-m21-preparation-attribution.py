#!/usr/bin/env python3
"""Map all 107 unchanged preparation identities to measured phases and work."""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
RESULTS = ROOT/'benchmarks/results'
spec=importlib.util.spec_from_file_location('baseline',ROOT/'tools/report-m15-baseline.py')
base=importlib.util.module_from_spec(spec);spec.loader.exec_module(base)


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--after-prefix',default='m21-prepare-phases')
    parser.add_argument('--output-prefix',default='m21-preparation-attribution')
    args=parser.parse_args()
    ledger=json.loads((RESULTS/'m21-foundation-ledger.json').read_text())['measurements']
    families={'m5-prepare':('m21-prepare-before-m5','prepare'),
              'queries':('m21-probes-queries','queries'), 'builtins':('m21-probes-builtins','builtins'),
              'parity-functions':('m21-probes-parity','parity-functions')}
    rows=[]; inputs={}
    def read(name):
        path=RESULTS/(name+'.json');inputs[str(path.relative_to(ROOT))]=hashlib.sha256(path.read_bytes()).hexdigest()
        return json.loads(path.read_text())
    for family,(before,after) in families.items():
        observed=read(before)['measurements']
        old=read(before+'-preparation')['measurements']
        new=read(args.after_prefix+'-'+after+'-phases')['measurements']
        for scenario in observed:
            if family!='m5-prepare' and scenario.get('phase')!='prepare':continue
            identity=(family,*base.identity(scenario))
            entry=next(x for x in ledger if tuple(x['identity'])==identity)
            sql=scenario['sql'];kind='utf8' if scenario.get('managedInput')=='preencoded_utf8' else 'string'
            profiles=[]
            for data in (old,new):
                match=[p for p in data if p['Sql']==sql and p['Input']==kind];assert len(match)==1,(family,entry['id'])
                p=match[0]
                profiles.append(dict(preparations=p['Preparations'],input=kind,
                    countersPerPrepare={k:v/p['Preparations'] for k,v in p['Counts'].items()},
                    warmPhases={v['phase']:dict(microseconds=1000*v['milliseconds']/v['visits'],
                        bytes=v['allocatedBytes']/v['visits'],visits=v['visits']) for v in p['WarmPhaseTotals']},
                    rawPhaseTotals=p['PhaseTotals']))
            total=sum(v['microseconds'] for v in profiles[0]['warmPhases'].values())
            ast=profiles[0]['warmPhases']['command-ast']['microseconds']
            rows.append(dict(id=entry['id'],identity=identity,scenario=entry['scenario'],sql=sql,
                before=profiles[0],after=profiles[1],instrumentedAstFraction=ast/total,
                profileOwnership='M5 profiles aggregate equal SQL/input across transaction/tail-access variants; timings for all 44 remain independent.' if family=='m5-prepare' else 'Exact SQL/input; warm phase totals exclude its first observed preparation.'))
    assert len(rows)==107 and len({r['id'] for r in rows})==107
    report=dict(kind='m21-preparation-attribution',scenarioCount=107,inputs=inputs,measurements=rows,
        limits='Instrumentation changes timing and allocation; phases are inclusive of nested prepares. Tokenization/grammar/parameter assignment share one timer. Type/dependency/demand and virtual setup are attributed by semantic/planning/binding phases plus visit/callback counts, not invented separate CPU percentages. Native comparisons use original uninstrumented harness ratios and pinned source ownership.')
    output=RESULTS/(args.output_prefix+'.json')
    assert not output.exists(), output
    output.write_text(json.dumps(report,indent=2)+'\n')
    lines=['# M21 preparation attribution: all 107 identities','',report['limits'],'',
        'M5 rows with equal SQL/input share a diagnostic observation across transaction and full-SQL-access variants; the 448 timing identities remain separate. Values below are baseline → candidate **instrumented microseconds per warm preparation**, not acceptance timing or CPU samples. Full phase bytes, counts and source hashes are in [the machine-readable attribution](../../benchmarks/results/'+args.output_prefix+'.json).','',
        '| ID | Scenario | Lex/grammar | AST | Resolution | Loop planning | Binding | AST share |',
        '| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |']
    for r in rows:
        values=[]
        for key in ['tokenize-grammar-parameters','command-ast','name-resolution','loop-planning','query-binding']:
            values.append(' → '.join(f"{p['warmPhases'].get(key,{}).get('microseconds',0):.3f}" for p in (r['before'],r['after'])))
        lines.append('| '+r['id']+' | '+r['scenario'].replace('|','\\|')+' | '+' | '.join(values)+f" | {100*r['instrumentedAstFraction']:.1f}% |")
    document=ROOT/'docs/performance'/('performance-'+args.output_prefix+'.md')
    assert not document.exists(), document
    document.write_text('\n'.join(lines)+'\n')
    print(json.dumps(dict(scenarios=len(rows),minAstFraction=min(r['instrumentedAstFraction'] for r in rows),maxAstFraction=max(r['instrumentedAstFraction'] for r in rows))))


if __name__=='__main__':main()
