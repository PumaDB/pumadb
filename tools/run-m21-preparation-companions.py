#!/usr/bin/env python3
"""Serial M21.2 lifecycle, provider and distinct-statement memory qualification."""
import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('paired', ROOT/'tools/run-m15-foundations.py')
paired = importlib.util.module_from_spec(spec); spec.loader.exec_module(paired)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--baseline', default='artifacts/performance/m21-start')
    p.add_argument('--current', default='artifacts/performance/m21-prepare-p3')
    p.add_argument('--prefix', default='m21-prepare')
    p.add_argument('--stage', choices=['lifecycle','memory','topology','provider','diagnostics'], required=True)
    a = p.parse_args()
    archives = {r:ROOT/getattr(a,r) for r in ('baseline','current')}
    proofs = {r:paired.validate(d) for r,d in archives.items()}
    env = {k:v for k,v in os.environ.items() if not k.startswith(('PUMADB_','DOTNET_Tiered'))}
    def run(name, command, environment=env):
        with (ROOT/'artifacts/performance'/(name+'.log')).open('x') as log:
            subprocess.run(command,cwd=ROOT,env=environment,stdout=log,stderr=subprocess.STDOUT,check=True)
        print(name, 'complete', flush=True)
    if a.stage == 'diagnostics':
        project=ROOT/'artifacts/performance'/(a.prefix+'-diagnostic-source')
        assert not project.exists()
        shutil.copytree(ROOT/'src/PumaDB',project/'engine',ignore=shutil.ignore_patterns('bin','obj'))
        shutil.copy2(ROOT/'Directory.Build.props',project/'Directory.Build.props')
        output=project/'output'
        run(a.prefix+'-diagnostic-build',['dotnet','build',str(project/'engine/PumaDB.csproj'),
            '-c','Release','--nologo','--disable-build-servers','-m:1',
            '-p:DefineConstants=PUMADB_WORK_DIAGNOSTICS%3BPUMADB_PREPARATION_DIAGNOSTICS','-o',str(output)])
        run(a.prefix+'-diagnostic-run',['python3','tools/run-m15-preparation-phases.py','--engine',str(output),
            '--harness',str(archives['current']/'PumaDB.SqlBench'),'--prefix',a.prefix+'-phases',
            '--all-preparation-families'])
    elif a.stage == 'lifecycle':
        for runtime in ('untiered','default'):
            prefix=a.prefix+'-lifecycle-'+runtime
            run(prefix,['python3','tools/run-m17-preparation-lifecycle.py','--baseline',a.baseline,
                '--current',a.current,'--prefix',prefix,'--runtime',runtime,'--harness',
                'artifacts/performance/m21-first-prepare-harness/benchmarks/PumaDB.SqlBench/bin/Release/net10.0',
                '--title','M21.2 preparation lifecycle','--overview','performance-m21-preparation.md'])
    elif a.stage == 'provider':
        before=ROOT/'artifacts/performance/m21-provider-start'
        after=ROOT/'artifacts/performance'/(a.prefix+'-provider')
        assert not after.exists();shutil.copytree(before,after)
        for name in ('PumaDB.dll','PumaDB.pdb'):shutil.copy2(archives['current']/'PumaDB.SqlBench'/name,after/name)
        for runtime in ('untiered','default'):
            prefix=a.prefix+'-provider-'+runtime
            run(prefix,['python3','tools/provider_candidate_compare.py','--before',str(before),'--after',str(after),
                '--prefix',prefix,'--engine-comparison',*(['--default-runtime'] if runtime=='default' else [])])
    else:
        prefix=a.prefix+('-topology' if a.stage=='topology' else '-distinct')
        build=ROOT/'artifacts/performance'/(prefix+'-build')
        assert not build.exists()
        source=ROOT/'artifacts/performance'/(prefix+'-source')
        assert not source.exists();source.mkdir()
        for name in ('Program.cs','PumaDB.PreparationProbe.csproj'):
            shutil.copy2(ROOT/'tools/PumaDB.PreparationProbe'/name,source/name)
        shutil.copy2(ROOT/'Directory.Build.props',source/'Directory.Build.props')
        run(prefix+'-build',['dotnet','build','tools/PumaDB.PreparationProbe/PumaDB.PreparationProbe.csproj',
            '-c','Release','--nologo','--disable-build-servers','-m:1','-o',str(build),
            '-p:PumaDBAssembly='+str(archives['current']/'PumaDB.SqlBench/PumaDB.dll')])
        copies={}
        for role,archive in archives.items():
            target=ROOT/'artifacts/performance'/(prefix+'-'+role)
            assert not target.exists();shutil.copytree(build,target)
            for name in ('PumaDB.dll','PumaDB.pdb'):shutil.copy2(archive/'PumaDB.SqlBench'/name,target/name)
            copies[role]=target
        proof=dict(kind='m21-distinct-preparation-companion',provenance=proofs,runs=[],
                   files=paired.baseline.files_digest(f for folder in copies.values() for f in folder.rglob('*') if f.is_file()),
                   sourceFiles=paired.baseline.files_digest(source.iterdir()))
        manifest=ROOT/'benchmarks/results'/(prefix+'-manifest.json');assert not manifest.exists()
        for repeat in (1,2):
            for role in ('baseline','current') if repeat==1 else ('current','baseline'):
                for backend in ('native','managed') if repeat==1 else ('managed','native'):
                    name=f'{prefix}-{role}-{backend}-{repeat}';output=ROOT/'benchmarks/results'/(name+'.json')
                    run(name,['dotnet',str(copies[role]/'PumaDB.PreparationProbe.dll'),str(output),backend,str(ROOT),
                        *(['--topology'] if a.stage=='topology' else [])],
                        env|{'DOTNET_TieredCompilation':'0'})
                    data=json.loads(output.read_text());assert data['engineSha256']==proofs[role]['engineSha256']
                    if a.stage=='topology':
                        assert len(data['results'])==9 and all(r['checksum']==r['connections']*r['activeStatementsPerConnection'] for r in data['results'])
                    else:
                        assert len(data['results'])==3 and all(r['checksum']==256 for r in data['results'])
                    proof['runs'].append(dict(role=role,repeat=repeat,backend=backend,path=str(output.relative_to(ROOT)),
                        sha256=hashlib.sha256(output.read_bytes()).hexdigest()))
                    paired.baseline.write(manifest,proof)
        proof['completedUtc']=paired.baseline.now();paired.baseline.write(manifest,proof)
    for role,archive in archives.items():assert paired.validate(archive)==proofs[role]


if __name__ == '__main__': main()
