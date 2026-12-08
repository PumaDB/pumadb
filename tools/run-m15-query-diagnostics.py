#!/usr/bin/env python3
"""Run supplemental query/maintenance diagnostics with identical before/after harnesses."""
import argparse
import importlib.util
import json
import math
import os
from pathlib import Path
import shutil
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[1]
spec=importlib.util.spec_from_file_location('paired',ROOT/'tools/run-m15-foundations.py')
paired=importlib.util.module_from_spec(spec);spec.loader.exec_module(paired)
base=paired.baseline

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline',default='artifacts/performance/m15-query-baseline')
    parser.add_argument('--current',required=True)
    parser.add_argument('--prefix',required=True)
    parser.add_argument('--only',nargs='+',choices=['query','maintenance','index-maintenance','extensions','coverage','merge','rtree','fts4'],default=['query','maintenance'])
    parser.add_argument('--query-only',help='Comma-separated diagnostic fixtures for a labelled focused run.')
    parser.add_argument('--runtime',choices=['untiered','default'],default='untiered',help='Default-runtime experiments remain separate from untiered qualification.')
    parser.add_argument('--coverage-io',action='store_true',help='Labelled BLOB VFS telemetry; preserve uninstrumented controls separately.')
    parser.add_argument('--extension-warmups',type=int,default=2,help='Separate runtime-history diagnostic for the extensions family; preserve original two-warmup controls.')
    parser.add_argument('--jit-info',action='store_true',help='Separate extension JIT-counter diagnostic; counts surround, but are outside, query timing.')
    parser.add_argument('--fixture-cache',help='M17 diagnostic: freeze and reuse the exact checkpointed extension database images across engine readers.')
    parser.add_argument('--extension-io',action='store_true',help='M17 attribution only: separate preparation and execution VFS calls/bytes and managed I/O time. Never acceptance timing.')
    parser.add_argument('--maintenance-clean',action='store_true',help='Separate clean maintenance timing with both VFS counting wrappers removed; retain I/O attribution separately.')
    args=parser.parse_args();archives={r:ROOT/getattr(args,r) for r in ('baseline','current')}
    assert 0<=args.extension_warmups<=100
    assert args.extension_warmups==2 or args.only==['extensions'],'Warmup overrides are limited to extension diagnostics.'
    assert not args.jit_info or args.only==['extensions']
    assert not args.extension_io or args.only==['extensions']
    assert not args.maintenance_clean or set(args.only)<= {'maintenance','index-maintenance'}
    proofs={r:paired.validate(a) for r,a in archives.items()}
    harnesses={};files={}
    for role,archive in archives.items():
        target=ROOT/'artifacts/performance'/(args.prefix+'-'+role)
        assert not target.exists(),target
        shutil.copytree(ROOT/'benchmarks/PumaDB.SqlBench/bin/Release/net10.0',target)
        for name in ('PumaDB.dll','PumaDB.pdb'):shutil.copy2(archive/'PumaDB.SqlBench'/name,target/name)
        harnesses[role]=target/'PumaDB.SqlBench.dll'
        files.update({str(p.relative_to(ROOT)):base.digest(p) for p in target.iterdir() if p.is_file()})
    assert base.digest(harnesses['baseline'])==base.digest(harnesses['current'])
    library='pumadb_m15_diagnostics.dll' if os.name=='nt' else 'libpumadb_m15_diagnostics.so' if sys.platform=='linux' else 'libpumadb_m15_diagnostics.dylib'
    native=ROOT/'artifacts/native/m15-diagnostics'/library
    files[str(native.relative_to(ROOT))]=base.digest(native)
    source=[*sorted((ROOT/'benchmarks/PumaDB.SqlBench').glob('*.cs')),ROOT/'tools/native/m15-diagnostics.c',ROOT/'tools/build-m15-diagnostics.py',Path(__file__).resolve()]
    manifest=ROOT/'benchmarks/results'/(args.prefix+'-manifest.json');assert not manifest.exists(),manifest
    report=dict(kind='m15-query-diagnostics-paired',startedUtc=base.now(),configuration=vars(args),provenance=proofs,
                sourceFiles=base.files_digest(source),archiveFiles=files,runs=[])
    base.write(manifest,report)
    env={k:v for k,v in os.environ.items() if not k.startswith('PUMADB_')}
    env.update(DOTNET_CLI_TELEMETRY_OPTOUT='1')
    if args.runtime=='untiered':env['DOTNET_TieredCompilation']='0'
    else:env.pop('DOTNET_TieredCompilation',None)
    if args.query_only:env['PUMADB_M15_DIAGNOSTIC_ONLY']=args.query_only
    if args.coverage_io:env['PUMADB_M15_COVERAGE_IO']='1'
    if args.extension_warmups!=2:env['PUMADB_M15_EXTENSION_WARMUPS']=str(args.extension_warmups)
    if args.jit_info:env['PUMADB_M15_JIT_INFO']='1'
    if args.extension_io:env['PUMADB_M17_EXTENSION_IO']='1'
    if args.maintenance_clean:env['PUMADB_M17_MAINTENANCE_CLEAN']='1'
    if args.fixture_cache:
        assert args.only==['extensions'], 'Shared images are extension diagnostics only.'
        env['PUMADB_M17_FIXTURE_CACHE']=str(ROOT/args.fixture_cache)
    identities={}
    expected_counts={'query':32,'maintenance':12,'index-maintenance':18,'extensions':52,'coverage':16,'merge':6,'rtree':2,'fts4':4}
    for repeat in (1,2):
        for family in args.only if repeat==1 else reversed(args.only):
            for role in ('baseline','current') if repeat==1 else ('current','baseline'):
                stem=f'{args.prefix}-{family}-{role}-{repeat}';output=ROOT/'benchmarks/results'/(stem+'.json')
                assert not output.exists(),output
                flag='--m17-maintenance-diagnostics' if family=='index-maintenance' else f'--m16-{family}-diagnostics' if family=='fts4' else f'--m15-{family}-diagnostics'
                command=['dotnet',str(harnesses[role]),flag,str(output)]
                with (ROOT/'artifacts/performance'/(stem+'.log')).open('x') as log:
                    subprocess.run(command,cwd=ROOT,env=env,stdout=log,stderr=subprocess.STDOUT,check=True)
                data=json.loads(output.read_text())
                if family in ('maintenance','index-maintenance'):
                    assert data['ioInstrumented']!=args.maintenance_clean
                assert data['managedAssemblySha256']==proofs[role]['engineSha256']
                assert data['harnessSha256']==base.digest(harnesses[role])
                assert data['nativeHelperSha256']==base.digest(native)
                # Maintenance repeats each workload under NORMAL/FULL/fullfsync.
                # Those durability contracts are distinct scenario identities.
                names=[(row['workload'],row.get('mode'),row.get('fullFileSync')) for row in data['measurements']]
                assert names and len(names)==len(set(names)),(family,names)
                if not args.query_only:assert len(names)==expected_counts[family],(family,len(names))
                if family in identities:assert names==identities[family],(family,names)
                else:identities[family]=names
                for row in data['measurements']:
                    assert math.isclose(row['slowdown'],row['managed']['elapsedMs']/row['native']['elapsedMs'],rel_tol=1e-9)
                    if args.fixture_cache:
                        image=ROOT/args.fixture_cache/(row['fixture']+'.db')
                        assert row['fixtureSha256']==base.digest(image)
                        shared=report.setdefault('fixtureImages',{})
                        assert shared.setdefault(str(image.relative_to(ROOT)),row['fixtureSha256'])==row['fixtureSha256']
                companions=[]
                if family=='coverage':
                    sidecar=Path(str(output)+'.sql.json');sql=json.loads(sidecar.read_text())
                    for field in ('managedAssemblySha256','harnessSha256','nativeHelperSha256'):
                        assert sql[field]==data[field],(sidecar,field)
                    assert data['measurements'][:len(sql['measurements'])]==sql['measurements']
                    companions.append(dict(path=str(sidecar.relative_to(ROOT)),sha256=base.digest(sidecar)))
                report['runs'].append(dict(family=family,role=role,repeat=repeat,command=command,path=str(output.relative_to(ROOT)),sha256=base.digest(output),scenarioCount=len(names),companions=companions))
                base.write(manifest,report);print(stem,'complete',flush=True)
    for name,sha in files.items():assert base.digest(ROOT/name)==sha,name
    report['completedUtc']=base.now();base.write(manifest,report)

if __name__=='__main__':main()
