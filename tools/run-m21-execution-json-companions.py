#!/usr/bin/env python3
"""Serial first-row, memory, sort-budget and JSON-working-set companions."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import statistics
import subprocess
import time

ROOT=Path(__file__).resolve().parents[1]
def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--prefix',required=True)
    p.add_argument('--baseline',default='artifacts/performance/m21-prepare-p3')
    p.add_argument('--current',default='artifacts/performance/m21-json-j1')
    p.add_argument('--mode',choices=['sort','json','owners','cache'],required=True)
    p.add_argument('--runtime',choices=['untiered','default'],default='untiered')
    p.add_argument('--harness',default='artifacts/performance/m21-execution-json-probe-v2')
    p.add_argument('--case',default='*')
    p.add_argument('--operations',type=int,default=1)
    a=p.parse_args()
    folder=ROOT/'artifacts/performance'/a.prefix
    manifest=ROOT/'benchmarks/results'/(a.prefix+'-manifest.json')
    assert not folder.exists() and not manifest.exists()
    folder.mkdir()
    copies={}
    for role,archive in [('baseline',a.baseline),('current',a.current)]:
        target=folder/role
        shutil.copytree(ROOT/a.harness,target)
        for name in ['PumaDB.dll','PumaDB.pdb','libpumadb_vfs.dylib']:
            shutil.copy2(ROOT/archive/'PumaDB.SqlBench'/name,target/name)
        copies[role]=target
    proof=dict(kind='m21-execution-json-companions',configuration=vars(a),
        sourceFiles={str(f.relative_to(ROOT)):sha(f) for f in [Path(__file__),*list((ROOT/'tools/PumaDB.FtsOwnership').glob('*.cs'))]},
        binaries={str(f.relative_to(ROOT)):sha(f) for d in copies.values() for f in d.iterdir() if f.is_file()},runs=[])
    def save(): manifest.write_text(json.dumps(proof,indent=2)+'\n')
    save()
    env={k:v for k,v in os.environ.items() if not k.startswith(('PUMADB_','DOTNET_Tiered'))}
    if a.runtime=='untiered':env['DOTNET_TieredCompilation']='0'
    def run(role,backend,repeat,settings=None):
        settings=settings or {}
        tag=''.join('-'+str(settings[k]) for k in sorted(settings))
        stem=a.prefix+'-'+role+'-'+backend+'-'+str(repeat)+tag
        result=ROOT/'benchmarks/results'/(stem+'.json');assert not result.exists()
        command=['dotnet',str(copies[role]/'PumaDB.FtsOwnership.dll'),'--m21-execution-json',str(result),backend,
                 'json' if a.mode=='cache' else a.mode,str(ROOT),a.case,str(a.operations)]
        disks=[]
        with (folder/(stem+'.log')).open('x') as log:
            process=subprocess.Popen(command,cwd=ROOT,env=dict(env,**settings),stdout=log,stderr=subprocess.STDOUT)
            try:
                while True:
                    disk=shutil.disk_usage(ROOT);disks.append(disk.free/disk.total)
                    if disks[-1]<.2: raise RuntimeError('20% disk reserve reached')
                    if process.poll() is not None:break
                    time.sleep(1)
            except BaseException:process.terminate();process.wait();raise
        if process.returncode:raise RuntimeError('Probe failed: '+stem)
        data=json.loads(result.read_text())
        assert data['engineSha256']==sha(copies[role]/'PumaDB.dll')
        assert data['harnessSha256']==sha(copies[role]/'PumaDB.FtsOwnership.dll')
        proof['runs'].append(dict(role=role,backend=backend,repeat=repeat,settings=settings,
            command=command,report=str(result.relative_to(ROOT)),sha256=sha(result),minimumDiskFreeFraction=min(disks)))
        save(); print(stem,'complete',flush=True)
        return data
    for repeat in (1,2):
        if a.mode=='cache':
            run('baseline','native',repeat)
            if repeat==1:run('baseline','managed',repeat)
            policies=[(n,mib) for n in (4,8,16) for mib in (2,4,8)]
            for entries,mib in policies if repeat==1 else reversed(policies):
                run('current','managed',repeat,dict(PUMADB_JSON_CACHE_ENTRIES=str(entries),PUMADB_JSON_CACHE_MIB=str(mib)))
            if repeat==2:run('baseline','managed',repeat)
        else:
            for role,backend in ([('baseline','native'),('baseline','managed'),('current','managed')] if repeat==1 else
                                 [('current','managed'),('baseline','managed'),('baseline','native')]):run(role,backend,repeat)
    comparisons=[]
    if a.mode!='owners':
        for run_info in proof['runs']:
            if run_info['backend']!='managed':continue
            r=run_info['repeat']
            native=next(x for x in proof['runs'] if x['backend']=='native' and x['repeat']==r)
            reference={x['name']:x for x in json.loads((ROOT/native['report']).read_text())['measurements']}
            for row in json.loads((ROOT/run_info['report']).read_text())['measurements']:
                oracle=reference[row['name']]
                assert (row['rows'],row['checksum'])==(oracle['rows'],oracle['checksum']),(run_info['report'],row['name'])
                managed_ms=statistics.median(x['elapsedMs'] for x in row['samples'])
                native_ms=statistics.median(x['elapsedMs'] for x in oracle['samples'])
                comparisons.append(dict(role=run_info['role'],repeat=r,settings=run_info['settings'],name=row['name'],
                    managedMs=managed_ms,nativeMs=native_ms,slowdown=managed_ms/native_ms,
                    allocatedBytes=statistics.median(x['allocatedBytes'] for x in row['samples']),
                    firstRowMs=row['firstRowMs'],remainingMs=row['remainingMs'],spillBytes=row['spillBytes'],
                    cacheRetainedBytes=row['cacheRetainedBytes'],activeManagedHeap=row['activeManagedHeap']))
    proof['comparisons']=comparisons;proof['complete']=True;save()

if __name__=='__main__':main()
