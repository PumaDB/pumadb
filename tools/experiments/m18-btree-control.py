#!/usr/bin/env python3
"""Diagnose the short owned-scan median with a separately built, longer sample."""
import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import shutil
import subprocess
import tarfile

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('paired', ROOT/'tools/run-m15-foundations.py')
paired = importlib.util.module_from_spec(spec)
spec.loader.exec_module(paired)
base = paired.baseline


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prefix', required=True)
    parser.add_argument('--baseline', required=True)
    parser.add_argument('--current', required=True)
    args = parser.parse_args()
    folder = ROOT/'artifacts/performance'/args.prefix
    assert not folder.exists(), folder
    folder.mkdir()
    path = ROOT/'benchmarks/results'/(args.prefix+'-manifest.json')
    assert not path.exists(), path
    proofs = {r:paired.validate(ROOT/getattr(args,r)) for r in ('baseline','current')}
    start = json.loads((ROOT/'benchmarks/results/m18-start-source-manifest.json').read_text())
    archive = ROOT/start['archive']
    assert base.digest(archive) == start['sha256']
    inputs = {}
    with tarfile.open(archive) as saved:
        for name, digest in start['files'].items():
            if not (name in ('Directory.Build.props','global.json','benchmarks/PumaDB.StorageInvestigation/CountingVfs.cs') or
                    name.startswith('benchmarks/PumaDB.BtreeBench/') and name.endswith(('.cs','.csproj'))):
                continue
            data = saved.extractfile(name).read()
            assert hashlib.sha256(data).hexdigest() == digest
            target = folder/name
            target.parent.mkdir(parents=True,exist_ok=True)
            target.write_bytes(data)
            inputs[name] = digest
    project = folder/'benchmarks/PumaDB.BtreeBench'
    csproj = project/'PumaDB.BtreeBench.csproj'
    text = csproj.read_text()
    old = '<ProjectReference Include="../../src/PumaDB/PumaDB.csproj" />'
    assert text.count(old) == 1
    engine = ROOT/args.baseline/'PumaDB.BtreeBench/PumaDB.dll'
    csproj.write_text(text.replace(old,f'<Reference Include="PumaDB"><HintPath>{engine}</HintPath></Reference>'))
    program = project/'Program.cs'
    text = program.read_text()
    assert text.count('passes = 10, repeats = 7') == 1
    program.write_text(text.replace('passes = 10, repeats = 7','passes = 100, repeats = 7'))
    build = ['dotnet','build',str(csproj),'-c','Release','--nologo','--disable-build-servers','-m:1']
    with (folder/'build.log').open('x') as log:
        subprocess.run(build,cwd=ROOT,stdout=log,stderr=subprocess.STDOUT,check=True)
    native = list(engine.parent.glob('*pumadb_vfs*'))
    assert native,engine.parent
    for file in native:
        shutil.copy2(file,project/'bin/Release/net10.0'/file.name)
    report = dict(kind='m18-longer-btree-control',configuration=vars(args),startedUtc=base.now(),
        provenance=proofs,sourceArchiveSha256=start['sha256'],sourceFiles=inputs,
        overrides={str(p.relative_to(folder)):base.digest(p) for p in (csproj,program)},buildCommand=build,
        scriptSha256=base.digest(Path(__file__)),runs=[],
        caveat='Supplemental complete six-case B-tree family. Only scan passes increase from 10 to 100 (300,000 rather than 30,000 owned/copied rows/sample); setup, three warmups, seven alternating pairs, immutable payload contract and cache/I/O policy stay the same. Longer samples include multiple collections and reduce the original seven-sample median dependence on one slow non-GC sample. Never replaces original 448 results or flags.')
    copies = {}
    for role in proofs:
        copies[role] = folder/role
        shutil.copytree(project/'bin/Release/net10.0',copies[role])
        for name in ('PumaDB.dll','PumaDB.pdb'):
            shutil.copy2(ROOT/getattr(args,role)/'PumaDB.BtreeBench'/name,copies[role]/name)
    report['files'] = base.files_digest(p for d in copies.values() for p in d.iterdir() if p.is_file())
    assert base.digest(copies['baseline']/'PumaDB.BtreeBench.dll') == base.digest(copies['current']/'PumaDB.BtreeBench.dll')
    env = {k:v for k,v in os.environ.items() if not k.startswith('PUMADB_')}
    env['DOTNET_TieredCompilation'] = '0'
    rows = {}
    for repeat in (1,2):
        for role in ('baseline','current') if repeat==1 else ('current','baseline'):
            stem = args.prefix+'-'+role+'-'+str(repeat)
            output = ROOT/'benchmarks/results'/(stem+'.json')
            assert not output.exists(),output
            command = ['dotnet',str(copies[role]/'PumaDB.BtreeBench.dll'),str(output)]
            with (folder/(role+'-'+str(repeat)+'.log')).open('x') as log:
                subprocess.run(command,cwd=ROOT,env=env,stdout=log,stderr=subprocess.STDOUT,check=True)
            data = json.loads(output.read_text())
            assert data['managedAssemblySha256'] == proofs[role]['engineSha256'] and len(data['measurements'])==6
            rows[role,repeat] = data['measurements']
            report['runs'].append(dict(role=role,repeat=repeat,command=command,report=str(output.relative_to(ROOT)),sha256=base.digest(output)))
            base.write(path,report)
            print(stem,'complete',flush=True)
    comparisons = []
    for i in range(6):
        before = [rows['baseline',r][i] for r in (1,2)]
        after = [rows['current',r][i] for r in (1,2)]
        for row in before+after:
            assert row.get('status','measured') == 'measured' and row.get('error') is None
            for key in ('workload','durability','operationsPerRepeat'):
                assert row[key] == before[0][key]
        comparisons.append(dict(workload=before[0]['workload'],durability=before[0]['durability'],
            baselineSlowdown=[r['slowdown'] for r in before],slowdown=[r['slowdown'] for r in after],
            managedChangePercent=[100*(c['managed']['elapsedMs']/b['managed']['elapsedMs']-1) for b,c in zip(before,after)]))
    for name,sha in report['files'].items(): assert base.digest(ROOT/name)==sha
    for role in proofs: assert paired.validate(ROOT/getattr(args,role)) == proofs[role]
    report.update(completedUtc=base.now(),comparisons=comparisons)
    base.write(path,report)
    print(json.dumps(comparisons,indent=2))


if __name__ == '__main__': main()
