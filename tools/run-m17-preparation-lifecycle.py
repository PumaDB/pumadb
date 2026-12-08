#!/usr/bin/env python3
"""Retain fresh preparation, first complete execution and repeated execution separately."""
import argparse
import importlib.util
import json
import math
import os
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('paired', ROOT/'tools/run-m15-foundations.py')
paired = importlib.util.module_from_spec(spec); spec.loader.exec_module(paired)
base = paired.baseline


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--baseline', default='artifacts/performance/m17-c10-control')
    p.add_argument('--current', required=True)
    p.add_argument('--prefix', required=True)
    p.add_argument('--runtime', choices=['untiered', 'default'], default='untiered')
    p.add_argument('--overview', default='performance-m17-preparation.md')
    p.add_argument('--title', default='M17 preparation and execution lifecycle')
    p.add_argument('--harness', type=Path, help='Optional separately built lifecycle harness; never part of the original 448.')
    a = p.parse_args()
    archives = {r: ROOT/getattr(a,r) for r in ('baseline','current')}
    proofs = {r: paired.validate(d) for r,d in archives.items()}
    path = ROOT/'benchmarks/results'/(a.prefix+'-manifest.json')
    assert not path.exists(), path
    copies, files = {}, {}
    for role, archive in archives.items():
        target = ROOT/'artifacts/performance'/(a.prefix+'-'+role)
        assert not target.exists(), target
        shutil.copytree(a.harness or ROOT/'benchmarks/PumaDB.SqlBench/bin/Release/net10.0', target)
        for name in ('PumaDB.dll','PumaDB.pdb'):
            shutil.copy2(archive/'PumaDB.SqlBench'/name,target/name)
        for name in ('libpumadb_vfs.so', 'libpumadb_vfs.dylib'):
            if (archive/'PumaDB.SqlBench'/name).exists():
                shutil.copy2(archive/'PumaDB.SqlBench'/name,target/name)
        copies[role] = target
        files.update(base.files_digest(f for f in target.iterdir() if f.is_file()))
    assert base.digest(copies['baseline']/'PumaDB.SqlBench.dll') == base.digest(copies['current']/'PumaDB.SqlBench.dll')
    manifest = dict(kind='m17-preparation-lifecycle',configuration=dict(vars(a),harness=str(a.harness) if a.harness else None,repeats=2),
        startedUtc=base.now(), provenance=proofs, files=files,
        sourceFiles=base.files_digest([ROOT/'benchmarks/PumaDB.SqlBench/QueryBench.cs',ROOT/'benchmarks/PumaDB.SqlBench/BuiltinsBench.cs',Path(__file__).resolve()]),
        caveat='Supplemental 63-workload lifecycle evidence, not additional original scenarios. First execution uses the existing pre-warmup validation in original family order, after preparation and plan extraction. Two process observations include first-use JIT; never substitute them for repeated throughput or pool them into the 448.',runs=[])
    base.write(path,manifest)
    env = {k:v for k,v in os.environ.items() if not k.startswith('PUMADB_')}
    env['PUMADB_M17_FIRST_EXECUTION']='1'
    if a.runtime=='untiered': env['DOTNET_TieredCompilation']='0'
    else: env.pop('DOTNET_TieredCompilation',None)
    cases = [('queries',38),('builtins',60),('parity-functions',28)]
    observations = {}
    for repeat in (1,2):
        for family,count in cases if repeat==1 else reversed(cases):
            for role in ('baseline','current') if repeat==1 else ('current','baseline'):
                stem=f'{a.prefix}-{family}-{role}-{repeat}'
                output=ROOT/'benchmarks/results'/(stem+'.json'); assert not output.exists(),output
                command=['dotnet',str(copies[role]/'PumaDB.SqlBench.dll'),'--'+family,str(output)]
                with (ROOT/'artifacts/performance'/(stem+'.log')).open('x') as log:
                    subprocess.run(command,cwd=ROOT,env=env,stdout=log,stderr=subprocess.STDOUT,check=True)
                data=json.loads(output.read_text());assert len(data['measurements'])==count
                assert data['managedAssemblySha256']==proofs[role]['engineSha256']
                for row in data['measurements']:
                    assert row['status']=='measured' and row['error'] is None
                    cold=row['cold'];assert cold['nativeMs']>0 and cold['managedMs']>0
                    assert math.isclose(cold['slowdown'],cold['managedMs']/cold['nativeMs'],rel_tol=1e-9)
                    if row['phase']=='prepare':
                        key=(family,row['workload']); observations.setdefault(key,{})[role,repeat]=row
                manifest['runs'].append(dict(family=family,role=role,repeat=repeat,command=command,
                    engineSha256=proofs[role]['engineSha256'],harnessSha256=base.digest(copies[role]/'PumaDB.SqlBench.dll'),
                    reports=[dict(family=family,path=str(output.relative_to(ROOT)),sha256=base.digest(output))]))
                base.write(path,manifest); print(stem,'complete',flush=True)
    for file,sha in files.items(): assert base.digest(ROOT/file)==sha,file
    for archive in archives.values(): paired.validate(archive)
    manifest['completedUtc']=base.now();base.write(path,manifest)
    rows=[]
    for (family,workload),pairs in observations.items():
        assert len(pairs)==4
        before=[pairs['baseline',i] for i in (1,2)]; after=[pairs['current',i] for i in (1,2)]
        for row in before+after:
            for field in ('sql','expectedHash','expectedRows','nativePlan'):
                assert row[field]==before[0][field],(family,workload,field)
        rows.append(dict(family=family,workload=workload,sql=before[0]['sql'],
            baselineCold=[r['cold'] for r in before],currentCold=[r['cold'] for r in after],
            coldManagedChangePercent=[100*(c['cold']['managedMs']/b['cold']['managedMs']-1) for b,c in zip(before,after)],
            baselinePrepareSlowdown=[r['slowdown'] for r in before],prepareSlowdown=[r['slowdown'] for r in after]))
        if 'firstPrepare' in before[0]:
            for row in before+after:
                first=row['firstPrepare']
                assert first['nativeMs']>0 and first['managedMs']>0
                assert math.isclose(first['slowdown'],first['managedMs']/first['nativeMs'],rel_tol=1e-9)
            rows[-1].update(baselineFirstPrepare=[r['firstPrepare'] for r in before],
                currentFirstPrepare=[r['firstPrepare'] for r in after],
                firstPrepareManagedChangePercent=[100*(c['firstPrepare']['managedMs']/b['firstPrepare']['managedMs']-1) for b,c in zip(before,after)])
    assert len(rows)==63
    base.write(ROOT/'benchmarks/results'/(a.prefix+'-cold-summary.json'),dict(kind='m17-first-execution',
        manifest=str(path.relative_to(ROOT)),manifestSha256=base.digest(path),runtime=a.runtime,
        caveat=manifest['caveat'],workloads=len(rows),measurements=rows))
    subprocess.run([sys.executable,'tools/report-m15-foundations.py','--prefix',a.prefix,'--allow-plan-changes',
                    '--title',a.title+' ('+a.runtime+')','--overview',a.overview],cwd=ROOT,check=True)


if __name__=='__main__': main()
