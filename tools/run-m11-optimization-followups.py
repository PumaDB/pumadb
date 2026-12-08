#!/usr/bin/env python3
"""Repeat isolated M11 optimization timing flags, lengthening SQL jobs where supported."""
import argparse
import datetime
import hashlib
import json
import os
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[1]


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prefix',default='m11-opt1-followup')
    parser.add_argument('--long-partial-prepare',action='store_true')
    args=parser.parse_args()
    cases=[('values','PumaDB.PrimitiveBench',[],{'PUMADB_VALUE_ONLY':'1'}),
           ('table-point','PumaDB.SqlBench',['--prepare'],{'PUMADB_PREPARE_ONLY':'table_point_query','PUMADB_PREPARE_SCALE':'32'}),
           ('column-metadata','PumaDB.SqlBench',['--api'],{'PUMADB_API_ONLY':'column_metadata'})]
    cases += [(name.replace('_','-'),'PumaDB.SqlBench',['--builtins'],{'PUMADB_BUILTINS_ONLY':name,'PUMADB_BUILTINS_SCALE':'32','PUMADB_BUILTINS_PREPARE_SCALE':'32'}) for name in ['date_diff','json_each','json_tree','jsonb_each','jsonb_tree','pragma_tables','json_aggregate']]
    cases += [(name.replace('_','-'),'PumaDB.SqlBench',['--queries'],{'PUMADB_QUERY_ONLY':name,'PUMADB_QUERY_SCALE':'64'}) for name in ['partial_index','window_frame','window_rank']]
    cases += [('fts4-insert','PumaDB.SqlBench',['--extensions'],{'PUMADB_EXTENSIONS_ONLY':'fts4','PUMADB_EXTENSION_CASES':'insert'}),
              ('fts4-commits','PumaDB.SqlBench',['--extensions'],{'PUMADB_EXTENSIONS_ONLY':'fts4','PUMADB_EXTENSION_CASES':'wal-update-commits'}),
              ('fts5-update','PumaDB.SqlBench',['--extensions'],{'PUMADB_EXTENSIONS_ONLY':'fts5','PUMADB_EXTENSION_CASES':'update'})]
    if args.long_partial_prepare:cases=[('partial-index-long-prepare','PumaDB.SqlBench',['--queries'],{'PUMADB_QUERY_ONLY':'partial_index','PUMADB_QUERY_SCALE':'64','PUMADB_QUERY_PREPARE_SCALE':'64'})]
    digest=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
    manifest=ROOT/'benchmarks/results'/f'{args.prefix}-manifest.json'
    assert not manifest.exists(),'Choose a new prefix to preserve earlier evidence.'
    report=dict(schemaVersion=1,kind='m11-optimization-regression-followups',startedUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(),runs=[])
    for repeat in ['primary','repeat']:
        for name,project,flags,extra in cases:
            paths={role:ROOT/'artifacts/performance'/archive/project for role,archive in
                ([('baseline','m11-opt1-controls-baseline'),('current','m11-opt1-verified-controls')] if project=='PumaDB.PrimitiveBench' else [('baseline','m11-opt1-baseline'),('current','m11-opt1-verified')])}
            if args.long_partial_prepare:paths={role:ROOT/'artifacts/performance'/('m11-opt1-long-query-'+role)/project for role in ['baseline','current']}
            assert digest(paths['baseline']/f'{project}.dll')==digest(paths['current']/f'{project}.dll')
            pair={}
            for role in (['baseline','current'] if repeat=='primary' else ['current','baseline']):
                stem=f'{args.prefix}-{role}-{name}-{repeat}';output=ROOT/'benchmarks/results'/f'{stem}.json'
                env={k:v for k,v in os.environ.items() if not k.startswith('PUMADB_')}
                env.update(DOTNET_CLI_HOME='/tmp/pumadb-dotnet',DOTNET_TieredCompilation='0',DOTNET_CLI_TELEMETRY_OPTOUT='1',**extra)
                command=['dotnet',str(paths[role]/f'{project}.dll'),*flags,str(output)]
                assert not output.exists()
                with (ROOT/'artifacts/performance'/f'{stem}.log').open('w') as log:subprocess.run(command,cwd=ROOT,env=env,stdout=log,stderr=subprocess.STDOUT,check=True)
                data=json.loads(output.read_text());assert data['managedAssemblySha256']==digest(paths[role]/'PumaDB.dll')
                assert all(m.get('status','measured')=='measured' for m in data['measurements'])
                pair[role]=[(m['workload'],m.get('phase'),m.get('durability'),m.get('checksum'),m.get('stateChecksum')) for m in data['measurements']]
                report['runs'].append(dict(role=role,case=name,repeat=repeat,command=command,environment=extra,report=str(output.relative_to(ROOT)),reportSha256=digest(output),engineSha256=data['managedAssemblySha256'],harnessSha256=digest(paths[role]/f'{project}.dll')))
                manifest.write_text(json.dumps(report,indent=2)+'\n');print(stem,'complete',flush=True)
            assert pair['baseline']==pair['current']
    report['completedUtc']=datetime.datetime.now(datetime.timezone.utc).isoformat();manifest.write_text(json.dumps(report,indent=2)+'\n')


if __name__=='__main__':main()
