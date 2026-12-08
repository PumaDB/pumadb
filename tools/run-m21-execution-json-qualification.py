#!/usr/bin/env python3
"""Serial macOS controls and lifecycle/memory qualification after the full sweep."""
import json
import os
from pathlib import Path
import shutil
import subprocess

ROOT=Path(__file__).resolve().parents[1]
BASE='artifacts/performance/m21-prepare-p3'
CURRENT='artifacts/performance/m21-execution-json-final'


def main():
    env={k:v for k,v in os.environ.items() if not k.startswith(('PUMADB_','DOTNET_Tiered'))}
    def run(name,command):
        assert shutil.disk_usage(ROOT).free/shutil.disk_usage(ROOT).total>=.2
        with (ROOT/'artifacts'/(name+'.log')).open('x') as log:
            subprocess.run(command,cwd=ROOT,env=env,stdout=log,stderr=subprocess.STDOUT,check=True)
        print(name,'complete',flush=True)
    for runtime in ['untiered','default']:
        run('m21-ej-common-'+runtime,['python3','tools/run-m18-common-control.py','--baseline',BASE,
            '--current',CURRENT,'--prefix','m21-ej-common-'+runtime,'--runtime',runtime])
    providers={}
    for role,archive in [('baseline',BASE),('current',CURRENT)]:
        folder=ROOT/'artifacts/performance'/('m21-ej-provider-'+role);assert not folder.exists()
        shutil.copytree(ROOT/'artifacts/performance/m21-provider-start',folder)
        for name in ['PumaDB.dll','PumaDB.pdb']:shutil.copy2(ROOT/archive/'PumaDB.SqlBench'/name,folder/name)
        providers[role]=str(folder)
    for runtime in ['untiered','default']:
        run('m21-ej-provider-'+runtime,['python3','tools/provider_candidate_compare.py',
            '--before',providers['baseline'],'--after',providers['current'],'--prefix','m21-ej-provider-'+runtime,
            '--engine-comparison',*(['--default-runtime'] if runtime=='default' else [])])
    for mode in ['json','sort','owners']:
        for runtime in (['untiered','default'] if mode=='json' else ['untiered']):
            prefix='m21-ej-'+mode+'-'+runtime
            run(prefix,['python3','tools/run-m21-execution-json-companions.py','--baseline',BASE,
                '--current',CURRENT,'--prefix',prefix,'--mode',mode,'--runtime',runtime])
    run('m21-ej-cache-pressure',['python3','tools/run-m21-execution-json-companions.py',
        '--baseline','artifacts/performance/m21-json-j1','--current','artifacts/performance/m21-json-cache',
        '--prefix','m21-ej-cache-pressure','--mode','cache'])
    for runtime in ['untiered','default']:
        prefix='m21-ej-lifecycle-'+runtime
        run(prefix,['python3','tools/run-m17-preparation-lifecycle.py','--baseline',BASE,'--current',CURRENT,
            '--prefix',prefix,'--runtime',runtime,'--harness',
            'artifacts/performance/m21-first-prepare-harness/benchmarks/PumaDB.SqlBench/bin/Release/net10.0',
            '--title','M21.4–M21.5 execution and JSON lifecycle','--overview','performance-m21-execution-json.md'])
    for runtime in ['untiered','default']:
        run('m21-ej-common-review-'+runtime,['python3','tools/report-m20-controls.py','m21-ej-common-'+runtime])

if __name__=='__main__':main()
