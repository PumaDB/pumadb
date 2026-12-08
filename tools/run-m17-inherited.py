#!/usr/bin/env python3
"""Preserve inherited query/FTS histories separately from the fixed M17 C10 gate."""
import argparse
import importlib.util
import json
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('paired', ROOT/'tools/run-m15-foundations.py')
paired = importlib.util.module_from_spec(spec); spec.loader.exec_module(paired)
base = paired.baseline


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--current', required=True)
    p.add_argument('--prefix', required=True)
    p.add_argument('--only', nargs='+')
    a = p.parse_args()
    current = ROOT/a.current
    proof = paired.validate(current)
    old_harness = ROOT/'artifacts/performance/m15-extension-revisit-baseline'
    inherited = ROOT/'artifacts/performance'/(a.prefix+'-old-harness')
    if inherited.exists():
        inherited_proof = paired.validate(inherited)
    else:
        assert base.digest(ROOT/'benchmarks/PumaDB.SqlBench/bin/Release/net10.0/PumaDB.dll') == proof['engineSha256']
        inherited_proof = base.freeze(inherited, old_harness)
    assert inherited_proof['engineSha256'] == proof['engineSha256']
    read = ['python3','tools/run-m16.py','--baseline','artifacts/performance/m16-baseline/PumaDB.SqlBench',
            '--candidate',str(current.relative_to(ROOT)/'PumaDB.SqlBench'),'--runtime','default','--rows','1000,10000']
    long = 'composite,derived,range,between,clustered,membership,aggregate-control,topk-control,indexed-join,materialized,recursive-control,automatic-join,mixed-distinct'
    short = 'composite,derived,clustered,aggregate-control,topk-control,indexed-join,materialized,recursive-control,automatic-join,mixed-distinct'
    extension = ['python3','tools/run-m15-query-diagnostics.py','--current',a.current,'--only','extensions']
    jobs = [
        ('long-history',26,'m16',read+['--only',long,'--warmups','100','--prepare-warmups','2000','--jit-info']),
        ('control-history',20,'m16',read+['--only',short,'--warmups','3','--prepare-warmups','0']),
        ('original-default',74,'m16',read),
        ('original-default-jit',74,'m16',read+['--jit-info']),
        ('contentless-family',12,'foundations',['python3','tools/run-m15-foundations.py','--baseline',str(old_harness.relative_to(ROOT)),
            '--current',str(inherited.relative_to(ROOT)),'--only','fts-maintenance']),
        ('fts-default-family',52,'query',extension+['--baseline',str(old_harness.relative_to(ROOT)),'--runtime','default']),
        ('fts-images',52,'query',extension+['--baseline','artifacts/performance/m16-execution-c24','--fixture-cache','artifacts/performance/m17-fts-images-c24','--jit-info']),
        ('fts-images-default',52,'query',extension+['--baseline','artifacts/performance/m16-execution-c24','--fixture-cache','artifacts/performance/m17-fts-images-c24','--jit-info','--runtime','default']),
    ]
    receipt = ROOT/'benchmarks/results'/(a.prefix+'-history-plan.json')
    plan = dict(kind='m17-inherited-histories',engineSha256=proof['engineSha256'],
        sourcePlan='benchmarks/results/m16-tail-c10-inherited-history-plan.json',
        sourcePlanSha256=base.digest(ROOT/'benchmarks/results/m16-tail-c10-inherited-history-plan.json'),
        runnerSha256=base.digest(Path(__file__).resolve()),
        caveat='Original populations and warmups are separate gates. Extra preparation/JIT histories never replace the original short/default runs. Fixed images preserve original fixture construction before replacement. Separate denominators; serial CPU jobs.',
        jobs=[dict(name=n,scenarios=c,command=cmd+['--prefix',a.prefix+'-'+n],report=r) for n,c,r,cmd in jobs])
    if receipt.exists(): assert json.loads(receipt.read_text()) == plan
    else: base.write(receipt,plan)
    if a.only:
        assert set(a.only) <= {j[0] for j in jobs}
        jobs = [j for j in jobs if j[0] in a.only]
    for name,count,report,command in jobs:
        prefix = a.prefix+'-'+name
        manifest = ROOT/'benchmarks/results'/(prefix+'-manifest.json')
        if manifest.exists(): assert json.loads(manifest.read_text()).get('completedUtc'),manifest
        else:
            print('START',prefix,flush=True)
            subprocess.run(command+['--prefix',prefix],cwd=ROOT,check=True)
        if report=='m16': summarize=['python3','tools/report-m16.py','--prefix',prefix]
        elif report=='query': summarize=['python3','tools/report-m15-query-diagnostics.py','--prefix',prefix,'--title','M17 inherited history: '+name]
        else: summarize=['python3','tools/report-m15-foundations.py','--prefix',prefix,'--allow-plan-changes',
                         '--title','M17 inherited contentless maintenance','--overview','performance-m17-preparation.md']
        subprocess.run(summarize,cwd=ROOT,check=True)
        summary=json.loads((ROOT/'benchmarks/results'/(prefix+'-summary.json')).read_text())
        assert summary['scenarios']==count,(name,summary['scenarios'])
        print('COMPLETE',prefix,flush=True)
    paired.validate(current)


if __name__=='__main__': main()
