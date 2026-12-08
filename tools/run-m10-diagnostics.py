#!/usr/bin/env python3
"""Repeat flagged M10 controls serially; retain short controls and add longer batches.

Requires archives described in docs/performance/performance-m10.md. No concurrent builds/tests.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--final', action='store_true', help='Recheck outliers from the final M10 engine.')
args = parser.parse_args()
cases = [
    ('prepare', 'PumaDB.SqlBench', ['--prepare'], {'PUMADB_PREPARE_ONLY':'aliased_expression,first_statement_late_unicode_tail,first_statement_quoted_semicolon_tail', 'PUMADB_PREPARE_SCALE':'32'}),
    ('values', 'PumaDB.PrimitiveBench', [], {'PUMADB_VALUE_ONLY':'1'}),
    ('core-numeric', 'PumaDB.SqlBench', ['--builtins'], {'PUMADB_BUILTINS_ONLY':'core_numeric','PUMADB_BUILTINS_SCALE':'10'}),
    ('maintenance', 'PumaDB.SqlBench', ['--maintenance'], {}),
    ('pager', 'PumaDB.PagerWorkloads', ['--output'], {}),
]
if args.final:
    cases = [
        ('queries', 'PumaDB.SqlBench', ['--queries'], {}),
        ('codecs', 'PumaDB.PrimitiveBench', [], {}),
        ('prepare', 'PumaDB.SqlBench', ['--prepare'], {'PUMADB_PREPARE_ONLY':'unaliased_expression', 'PUMADB_PREPARE_SCALE':'32'}),
        ('maintenance', 'PumaDB.SqlBench', ['--maintenance'], {}),
    ]
prefix = 'm10-complete-followup' if args.final else 'm10-diagnostic'
base_env=dict(os.environ,DOTNET_CLI_HOME='/tmp/pumadb-dotnet',DOTNET_TieredCompilation='0')
hash_file=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
runs=[]
for repeat in range(2):
    for name,project,flags,environment in cases:
        for role in (['current','baseline'] if repeat==0 else ['baseline','current']):
            archive = ('m10-baseline' if role=='baseline' else 'm10-complete-controls') if args.final else 'm10-diagnostic-'+role if name=='core-numeric' else 'm10-baseline' if role=='baseline' else 'm10-verified-controls'
            directory=ROOT/'artifacts/performance'/archive/project
            if args.final:
                other = ROOT/'artifacts/performance'/('m10-complete-controls' if role=='baseline' else 'm10-baseline')/project
                assert hash_file(directory/f'{project}.dll') == hash_file(other/f'{project}.dll'), 'Use identical harnesses.'
            stem=f'{prefix}-{role}-{name}-{repeat+1}'
            output=ROOT/'benchmarks/results'/f'{stem}.json'
            command=['dotnet',str(directory/f'{project}.dll'),*flags,str(output)]
            with (ROOT/'artifacts/performance'/f'{stem}.log').open('w') as log:
                subprocess.run(command,cwd=ROOT,env=dict(base_env,**environment),stdout=log,stderr=subprocess.STDOUT,check=True)
            rows=json.loads(output.read_text())['measurements']
            assert all(row.get('status','measured')=='measured' for row in rows)
            runs.append(dict(role=role,repeat=repeat+1,case=name,command=command,environment=environment,
                report=str(output.relative_to(ROOT)),reportSha256=hash_file(output),
                engineSha256=hash_file(directory/'PumaDB.dll'),harnessSha256=hash_file(directory/f'{project}.dll')))
            manifest_name = 'm10-complete-followup-manifest.json' if args.final else 'm10-diagnostics-manifest.json'
            (ROOT/'benchmarks/results'/manifest_name).write_text(json.dumps(dict(schemaVersion=1,runs=runs),indent=2)+'\n')
            print(stem,'complete',flush=True)
