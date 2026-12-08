#!/usr/bin/env python3
"""Pair complete first-operation and sustained API histories; separate from original448."""
import argparse
import importlib.util
import json
import os
from pathlib import Path
import shutil
import subprocess

ROOT=Path(__file__).resolve().parents[1]
spec=importlib.util.spec_from_file_location('paired',ROOT/'tools/run-m15-foundations.py')
paired=importlib.util.module_from_spec(spec);spec.loader.exec_module(paired)
base=paired.baseline
def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--baseline',required=True);p.add_argument('--current',required=True)
    p.add_argument('--prefix',required=True);a=p.parse_args()
    folder=ROOT/'artifacts/performance'/a.prefix;folder.mkdir()
    proof=dict(kind='m17-paired-api-runtime-history',configuration=vars(a)|{'runtime':'default'},provenance={},runs=[],
        scope='Supplemental first-operation and sustained histories. Original --api and original448 remain unchanged.')
    for role in ('baseline','current'):
        archive=ROOT/getattr(a,role);proof['provenance'][role]=paired.validate(archive)
        target=folder/role;shutil.copytree(ROOT/'benchmarks/PumaDB.SqlBench/bin/Release/net10.0',target)
        for name in ('PumaDB.dll','PumaDB.pdb'):shutil.copy2(archive/'PumaDB.SqlBench'/name,target/name)
    assert base.digest(folder/'baseline/PumaDB.SqlBench.dll')==base.digest(folder/'current/PumaDB.SqlBench.dll')
    proof['files']=base.files_digest(path for path in folder.rglob('*') if path.is_file())
    proof['sources']=base.files_digest([Path(__file__).resolve(),*sorted((ROOT/'benchmarks/PumaDB.SqlBench').glob('*.cs'))])
    manifest=ROOT/'benchmarks/results'/(a.prefix+'-manifest.json');assert not manifest.exists()
    base.write(manifest,proof)
    env={k:v for k,v in os.environ.items() if not k.startswith('PUMADB_')};env.pop('DOTNET_TieredCompilation',None)
    for repeat in (1,2):
        for role in ('baseline','current') if repeat==1 else ('current','baseline'):
            stem=f'{a.prefix}-{role}-{repeat}';report=ROOT/'benchmarks/results'/(stem+'.json')
            assert not report.exists()
            command=['dotnet',str(folder/role/'PumaDB.SqlBench.dll'),'--m17-api-history',str(report)]
            with (folder/(stem+'.log')).open('x') as log:
                subprocess.run(command,cwd=ROOT,env=env,stdout=log,stderr=subprocess.STDOUT,check=True)
            data=json.loads(report.read_text())
            assert data['managedAssemblySha256']==proof['provenance'][role]['engineSha256']
            assert len(data['measurements'])==28 and data['environment']['tieredCompilation'] is None
            proof['runs'].append(dict(role=role,repeat=repeat,command=command,report=str(report.relative_to(ROOT)),reportSha256=base.digest(report)))
            base.write(manifest,proof);print(stem,'complete',flush=True)
    for name,digest in proof['files'].items():assert base.digest(ROOT/name)==digest
    proof['completedUtc']=base.now();base.write(manifest,proof)
if __name__=='__main__':main()
