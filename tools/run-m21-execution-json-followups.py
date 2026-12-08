#!/usr/bin/env python3
"""Retain targeted follow-ups for full-sweep and cold/default-runtime flags."""
import os
from pathlib import Path
import subprocess

ROOT=Path(__file__).resolve().parents[1]
BASE='artifacts/performance/m21-prepare-p3'
CURRENT='artifacts/performance/m21-execution-json-final'


def main():
    env={k:v for k,v in os.environ.items() if not k.startswith(('PUMADB_','DOTNET_Tiered'))}
    def run(name,command):
        with (ROOT/'artifacts'/(name+'.log')).open('x') as log:
            subprocess.run(command,cwd=ROOT,env=env,stdout=log,stderr=subprocess.STDOUT,check=True)
        print(name,'complete',flush=True)
    run('m21-ej-lab-v3-build',['dotnet','build','tools/PumaDB.FtsOwnership/PumaDB.FtsOwnership.csproj',
        '-c','Release','--disable-build-servers','-m:1','--nologo','-p:PumaDBAssembly='+str(ROOT/CURRENT/'PumaDB.SqlBench/PumaDB.dll'),
        '-o','artifacts/performance/m21-execution-json-probe-v3'])
    run('m21-ej-json-default-identical',['python3','tools/run-m21-execution-json-companions.py',
        '--baseline',CURRENT,'--current',CURRENT,'--prefix','m21-ej-json-default-identical','--mode','json','--runtime','default',
        '--harness','artifacts/performance/m21-execution-json-probe-v2'])
    run('m21-ej-json-unique-default-long',['python3','tools/run-m21-execution-json-companions.py',
        '--baseline',BASE,'--current',CURRENT,'--prefix','m21-ej-json-unique-default-long','--mode','json','--runtime','default',
        '--harness','artifacts/performance/m21-execution-json-probe-v3','--case','extract-16384-128','--operations','16'])
    for family,case,runtime in [
        ('builtins','jsonb_tree','untiered'),('builtins','json_tree','untiered'),
        ('queries','expression_index','default'),('queries','intersect','default'),
        ('builtins','jsonb_mutate','default'),('builtins','json_insert_array','default'),
        ('builtins','jsonb_aggregate','default'),('parity-functions','median_index_range','default'),
        ('parity-functions','aggregate_covering_control','default'),('parity-functions','percentiles_grouped','default')]:
        prefix='m21-ej-cold-'+case+'-'+runtime
        run(prefix,['python3','tools/run-m18-cold-control.py','--baseline',BASE,'--current',CURRENT,
            '--prefix',prefix,'--case',case,'--family',family,'--runtime',runtime,'--harness',
            'artifacts/performance/m21-first-prepare-harness/benchmarks/PumaDB.SqlBench/bin/Release/net10.0'])
    run('m21-ej-maintenance-identical',['python3','tools/run-m15-foundations.py','--baseline',CURRENT,
        '--current',CURRENT,'--prefix','m21-ej-maintenance-identical','--only','parity-maintenance'])
    run('m21-ej-maintenance-identical-report',['python3','tools/report-m15-foundations.py',
        '--prefix','m21-ej-maintenance-identical','--no-doc'])
    run('m21-ej-transfer-isolated',['python3','tools/run-m21-lookup-control.py','--baseline',BASE,'--current',CURRENT,
        '--prefix','m21-ej-transfer-isolated','--family','parity-maintenance','--cases','generated_transfer_no_index',
        'generated_stored_transfer','generated_transfer_overflow','generated_transfer_small_pages','backup_same_4096'])
    run('m21-ej-lookup-isolated',['python3','tools/run-m21-lookup-control.py','--baseline',BASE,'--current',CURRENT,
        '--prefix','m21-ej-lookup-isolated','--cases','rare-small','rare-cold','prefix-cold','common-desc-deleted','common-rowid-multilevel'])

if __name__=='__main__':main()
