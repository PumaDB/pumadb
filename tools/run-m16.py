#!/usr/bin/env python3
"""Serial M16 diagnostics against frozen engines using one identical harness."""
import argparse, hashlib, json, os, shutil, subprocess
from pathlib import Path
from datetime import datetime, timezone

ROOT=Path(__file__).resolve().parents[1]
def digest(p): return hashlib.sha256(p.read_bytes()).hexdigest()
def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--baseline',default='artifacts/performance/m16-baseline/PumaDB.SqlBench')
    p.add_argument('--candidate')
    p.add_argument('--suite',choices=['read','execution','tail'],default='read')
    p.add_argument('--family',choices=['read','wal'],default='read')
    p.add_argument('--prefix',required=True)
    p.add_argument('--runtime',choices=['untiered','default'],default='untiered')
    p.add_argument('--rows',default='1000');p.add_argument('--width',type=int,default=0)
    p.add_argument('--cache',type=int,default=-2048)
    p.add_argument('--encoding',choices=['UTF-8','UTF-16le','UTF-16be'],default='UTF-8')
    p.add_argument('--text-width',type=int,default=0)
    p.add_argument('--budget',type=int,default=16777216);p.add_argument('--only')
    p.add_argument('--warmups',type=int,default=3)
    p.add_argument('--prepare-warmups',type=int,default=0)
    p.add_argument('--jit-info',action='store_true')
    p.add_argument('--plans',action='store_true')
    p.add_argument('--repeats',type=int,default=2)
    args=p.parse_args();roles={'baseline':ROOT/args.baseline}
    assert 0<=args.warmups<=100 and 0<=args.prepare_warmups<=10000
    assert args.family=='read' or (args.warmups==3 and args.prepare_warmups==0 and not args.jit_info and not args.plans)
    if args.candidate:roles['candidate']=ROOT/args.candidate
    directory=ROOT/'artifacts/performance'/args.prefix
    assert not directory.exists(),directory
    directory.mkdir()
    manifest=ROOT/'benchmarks/results'/(args.prefix+'-manifest.json')
    assert not manifest.exists(),manifest
    proof={'configuration':vars(args),'startedUtc':datetime.now(timezone.utc).isoformat(),'files':{},'runs':[]}
    for role,source in roles.items():
        target=directory/role;shutil.copytree(ROOT/'benchmarks/PumaDB.SqlBench/bin/Release/net10.0',target)
        for name in ('PumaDB.dll','PumaDB.pdb'):shutil.copy2(source/name,target/name)
        shutil.copy2(ROOT/'artifacts/native/m16-diagnostics/libpumadb_m16_diagnostics.dylib',target/'libpumadb_m16_diagnostics.dylib')
        proof['files'][role]={f.name:digest(f) for f in target.iterdir() if f.is_file()}
    for file in [*sorted((ROOT/'benchmarks/PumaDB.SqlBench').glob('*.cs')),ROOT/'benchmarks/Fixtures/M16Fixtures.cs',ROOT/'benchmarks/Fixtures/M16ExecutionFixtures.cs',Path(__file__).resolve(),ROOT/'tools/native/m16-diagnostics.c',ROOT/'tools/build-m16-diagnostics.py',ROOT/'artifacts/native/m16-diagnostics/libpumadb_m16_diagnostics.dylib']:
        proof['files'][str(file.relative_to(ROOT))]=digest(file)
    def save():manifest.write_text(json.dumps(proof,indent=2)+'\n')
    save()
    env={k:v for k,v in os.environ.items() if not k.startswith('PUMADB_')}
    env['PUMADB_M16_CACHE']=str(args.cache)
    env['PUMADB_M16_ENCODING']=args.encoding;env['PUMADB_M16_TEXT_WIDTH']=str(args.text_width)
    env['PUMADB_M16_SUITE']=args.suite
    env['PUMADB_M16_ROWS']=args.rows;env['PUMADB_M16_WIDTH']=str(args.width);env['PUMADB_M16_BUDGET']=str(args.budget)
    env['PUMADB_M16_WARMUPS']=str(args.warmups);env['PUMADB_M16_PREPARE_WARMUPS']=str(args.prepare_warmups)
    if args.jit_info:env['PUMADB_M16_JIT_INFO']='1'
    if args.plans:env['PUMADB_M16_PLANS']='1'
    if args.only:env['PUMADB_M16_ONLY']=args.only
    if args.runtime=='untiered':env['DOTNET_TieredCompilation']='0'
    else:env.pop('DOTNET_TieredCompilation',None)
    for repeat in range(1,args.repeats+1):
        for role in list(roles) if repeat%2 else reversed(list(roles)):
            output=ROOT/'benchmarks/results'/f'{args.prefix}-{role}-{repeat}.json'
            assert not output.exists(),output
            with (directory/f'{role}-{repeat}.log').open('x') as log:
                subprocess.run(['dotnet',str(directory/role/'PumaDB.SqlBench.dll'),'--m16-diagnostics' if args.family=='read' else '--m16-wal-diagnostics',str(output)],cwd=ROOT,env=env,stdout=log,stderr=subprocess.STDOUT,check=True)
            data=json.loads(output.read_text())
            assert data['managedAssemblySha256']==proof['files'][role]['PumaDB.dll']
            assert data['harnessSha256']==proof['files'][role]['PumaDB.SqlBench.dll']
            assert data['nativeHelperSha256']==proof['files'][role]['libpumadb_m16_diagnostics.dylib']
            proof['runs'].append({'role':role,'repeat':repeat,'path':str(output.relative_to(ROOT)),'sha256':digest(output),'scenarios':len(data['measurements'])});save()
            print(output.name,'complete',flush=True)
    proof['completedUtc']=datetime.now(timezone.utc).isoformat();save()

if __name__=='__main__':main()
