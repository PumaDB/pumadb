#!/usr/bin/env python3
"""Closely pair frozen engines on the existing 28-operation common watchlist."""
import argparse
import importlib.util
import json
import math
import os
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[1]


def module(name, file):
    spec = importlib.util.spec_from_file_location(name, ROOT/'tools'/file)
    result = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(result)
    return result


paired = module('paired', 'run-m15-foundations.py')
common = module('common', 'run-m13-performance.py')
base = paired.baseline


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline', required=True)
    parser.add_argument('--current', required=True)
    parser.add_argument('--prefix', required=True)
    parser.add_argument('--runtime', choices=('untiered','default'), default='default')
    parser.add_argument('--only', nargs='+', choices=[c[0] for c in common.CASES])
    parser.add_argument('--allow-test-observer-drift', action='store_true',
                        help='Record changed Tcl parity observer; native benchmark libraries and metadata remain strict.')
    args = parser.parse_args()
    archives = {r:ROOT/getattr(args,r) for r in ('baseline','current')}
    proofs = {r:paired.validate(folder, allow_test_observer_drift=args.allow_test_observer_drift) for r,folder in archives.items()}
    harnesses = {r:folder/'PumaDB.SqlBench/PumaDB.SqlBench.dll' for r,folder in archives.items()}
    assert len({base.digest(p) for p in harnesses.values()}) == 1
    cases = [c for c in common.CASES if not args.only or c[0] in args.only]
    path = ROOT/'benchmarks/results'/(args.prefix+'-manifest.json')
    assert not path.exists(),path
    report = dict(kind='m18-common-control',configuration=dict(vars(args),repeats=2),startedUtc=base.now(),provenance=proofs,
        sources=base.files_digest([Path(__file__).resolve(),ROOT/'tools/run-m13-performance.py']),runs=[],
        caveat='Original filtered common watchlist, same work/warmups/seven alternating pairs; two AB/BA observations with reversed family order. Supplemental history, never added to or substituted into the 448.')
    env = {k:v for k,v in os.environ.items() if not k.startswith(('PUMADB_','DOTNET_Tiered'))}
    if args.runtime=='untiered': env['DOTNET_TieredCompilation']='0'
    for repeat in (1,2):
        for family,flags,settings,count in cases if repeat==1 else reversed(cases):
            for role in ('baseline','current') if repeat==1 else ('current','baseline'):
                stem=args.prefix+'-'+family+'-'+role+'-'+str(repeat)
                output=ROOT/'benchmarks/results'/(stem+'.json')
                assert not output.exists(),output
                command=['dotnet',str(harnesses[role]),*flags,str(output)]
                with (ROOT/'artifacts/performance'/(stem+'.log')).open('x') as log:
                    subprocess.run(command,cwd=ROOT,env=env|settings,stdout=log,stderr=subprocess.STDOUT,check=True)
                data=json.loads(output.read_text())
                assert data['managedAssemblySha256']==proofs[role]['engineSha256'] and len(data['measurements'])==count
                for row in data['measurements']:
                    assert row.get('status','measured')=='measured' and row.get('error') is None
                    assert math.isclose(row['slowdown'],row['managed']['elapsedMs']/row['native']['elapsedMs'],rel_tol=1e-9)
                report['runs'].append(dict(family=family,role=role,repeat=repeat,command=command,settings=settings,
                    engineSha256=proofs[role]['engineSha256'],harnessSha256=base.digest(harnesses[role]),
                    reports=[dict(family=family,path=str(output.relative_to(ROOT)),sha256=base.digest(output))]))
                base.write(path,report)
                print(stem,'complete',flush=True)
    for role,folder in archives.items(): assert paired.validate(folder, allow_test_observer_drift=args.allow_test_observer_drift)==proofs[role]
    report['completedUtc']=base.now()
    base.write(path,report)


if __name__ == '__main__': main()
