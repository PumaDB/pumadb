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
    parser.add_argument('--prefix',default='m11-opt4-followup')
    parser.add_argument('--only',nargs='*')
    parser.add_argument('--baseline',default='artifacts/performance/m11-opt4-followups-baseline')
    parser.add_argument('--current',default='artifacts/performance/m11-opt4-followups-current')
    parser.add_argument('--controls-baseline',default='artifacts/performance/m11-opt4-final-controls-baseline')
    parser.add_argument('--controls-current',default='artifacts/performance/m11-opt4-final-controls-current')
    args=parser.parse_args()
    cases=[('varints','PumaDB.PrimitiveBench',[],{'PUMADB_VARINT_ONLY':'1'}),
           ('unaliased-expression','PumaDB.SqlBench',['--prepare'],{'PUMADB_PREPARE_ONLY':'unaliased_expression','PUMADB_PREPARE_SCALE':'32'}),
           ('api-client-data','PumaDB.SqlBench',['--api'],{'PUMADB_API_ONLY':'client_data'}),
           ('builtin-flags','PumaDB.SqlBench',['--builtins'],{'PUMADB_BUILTINS_ONLY':'jsonb_tree,pragma_indexes','PUMADB_BUILTINS_SCALE':'32','PUMADB_BUILTINS_PREPARE_SCALE':'32'}),
           ('query-flags','PumaDB.SqlBench',['--queries'],{'PUMADB_QUERY_ONLY':'aggregate,sort_top100,covering_range','PUMADB_QUERY_SCALE':'64','PUMADB_QUERY_PREPARE_SCALE':'64'}),
           ('values','PumaDB.PrimitiveBench',[],{'PUMADB_VALUE_ONLY':'1'}),
           ('records','PumaDB.PrimitiveBench',[],{'PUMADB_RECORD_ONLY':'1'}),
           ('vfs','PumaDB.VfsBench',[],{}),
           ('btree','PumaDB.BtreeBench',[],{}),
           ('indexes','PumaDB.BtreeBench',['--indexes'],{}),
           ('indexes-owned','PumaDB.BtreeBench',['--indexes-owned'],{}),
           ('dml-long','PumaDB.SqlBench',['--dml-long'],{}),
           ('table-point','PumaDB.SqlBench',['--prepare'],{'PUMADB_PREPARE_ONLY':'table_point_query','PUMADB_PREPARE_SCALE':'32'}),
           ('tail-read-sql','PumaDB.SqlBench',['--prepare'],{'PUMADB_PREPARE_ONLY':'first_statement_long_tail_read_sql','PUMADB_PREPARE_SCALE':'32'}),
           ('aliased-expression','PumaDB.SqlBench',['--prepare'],{'PUMADB_PREPARE_ONLY':'aliased_expression','PUMADB_PREPARE_SCALE':'32'}),
           ('execution','PumaDB.SqlBench',['--execution'],{}),
           ('maintenance','PumaDB.SqlBench',['--maintenance'],{}),
           ('api-partitions','PumaDB.SqlBench',['--api'],{'PUMADB_API_ONLY':'custom_collation_partitions'})]
    cases += [(name.replace('_','-'),'PumaDB.SqlBench',['--builtins'],{'PUMADB_BUILTINS_ONLY':name,'PUMADB_BUILTINS_SCALE':'32','PUMADB_BUILTINS_PREPARE_SCALE':'32'}) for name in ['jsonb_extract','json_tree']]
    cases += [(name.replace('_','-'),'PumaDB.SqlBench',['--queries'],{'PUMADB_QUERY_ONLY':name,'PUMADB_QUERY_SCALE':'64','PUMADB_QUERY_PREPARE_SCALE':'64'}) for name in ['sort_top100','expression_index','recursive_cte']]
    cases += [('pager','PumaDB.PagerWorkloads',['--output'],{}),
              ('rtree-writes','PumaDB.SqlBench',['--extensions'],{'PUMADB_EXTENSIONS_ONLY':'rtree','PUMADB_EXTENSION_CASES':'update,update-changing,wal-update-batch,wal-update-commits'}),
              ('fts5-wal-batch','PumaDB.SqlBench',['--extensions'],{'PUMADB_EXTENSIONS_ONLY':'fts5','PUMADB_EXTENSION_CASES':'wal-update-batch'}),
              ('fts5-detail-none','PumaDB.SqlBench',['--fts-maintenance'],{'PUMADB_FTS_MAINTENANCE_ONLY':'detail-none'}),
              ('lookup-warm','PumaDB.SqlBench',['--fts-lookup'],{'PUMADB_FTS_LOOKUP_ONLY':'rare-warm,phrase-warm,common-limit-warm,common-large-warm'}),
              ('lookup-flags','PumaDB.SqlBench',['--fts-lookup'],{'PUMADB_FTS_LOOKUP_ONLY':'detail-column,contentless-deleted,rank-cold,common-limit-segments'}),
              ('merge-long','PumaDB.SqlBench',['--fts-merge'],{'PUMADB_FTS_MERGE_ONLY':'default-inserts-normal,default-inserts-full','PUMADB_FTS_MERGE_SCALE':'4'}),
              ('merge-gc','PumaDB.SqlBench',['--fts-merge'],{'PUMADB_FTS_MERGE_ONLY':'default-inserts-normal,default-inserts-full','PUMADB_FTS_MERGE_DIAGNOSTIC_GC':'1'}),
              ('merge-flags','PumaDB.SqlBench',['--fts-merge'],{'PUMADB_FTS_MERGE_ONLY':'step-none,step-column,resume-native,default-inserts-normal,default-inserts-full'}),
              ('lookup-rare','PumaDB.SqlBench',['--fts-lookup'],{'PUMADB_FTS_LOOKUP_ONLY':'rare-small,rare-cold,absent-cold,detail-none,detail-column,contentless-deleted'}),
              ('fts5-update-long','PumaDB.SqlBench',['--fts-maintenance'],{'PUMADB_FTS_MAINTENANCE_ONLY':'update-commits','PUMADB_FTS_MAINTENANCE_SCALE':'4'}),
              ('fts5-maintenance-long','PumaDB.SqlBench',['--fts-maintenance'],{'PUMADB_FTS_MAINTENANCE_ONLY':'insert-commits,detail-none,detail-column','PUMADB_FTS_MAINTENANCE_SCALE':'4'}),
              ('fts5-gc-diagnostic','PumaDB.SqlBench',['--fts-maintenance'],{'PUMADB_FTS_MAINTENANCE_ONLY':'insert-commits,update-commits,delete-commits,delete-threshold,detail-none,detail-column','PUMADB_FTS_DIAGNOSTIC_GC':'1'}),
              ('fts5-small-maintenance','PumaDB.SqlBench',['--fts-maintenance'],{'PUMADB_FTS_MAINTENANCE_ONLY':'insert-commits,update-commits,delete-commits,delete-threshold,detail-none,detail-column'}),
              ('fts5-commits','PumaDB.SqlBench',['--extensions'],{'PUMADB_EXTENSIONS_ONLY':'fts5','PUMADB_EXTENSION_CASES':'wal-update-commits'}),
              ('covering-range','PumaDB.SqlBench',['--queries'],{'PUMADB_QUERY_ONLY':'covering_range','PUMADB_QUERY_SCALE':'64','PUMADB_QUERY_PREPARE_SCALE':'64'}),
              ('pragma-tables','PumaDB.SqlBench',['--builtins'],{'PUMADB_BUILTINS_ONLY':'pragma_tables','PUMADB_BUILTINS_SCALE':'32','PUMADB_BUILTINS_PREPARE_SCALE':'32'}),
              ('query-prepare','PumaDB.SqlBench',['--queries'],{'PUMADB_QUERY_ONLY':'aggregate,distinct_collation','PUMADB_QUERY_SCALE':'64','PUMADB_QUERY_PREPARE_SCALE':'64'}),
              ('json-each','PumaDB.SqlBench',['--builtins'],{'PUMADB_BUILTINS_ONLY':'json_each','PUMADB_BUILTINS_SCALE':'32','PUMADB_BUILTINS_PREPARE_SCALE':'32'}),
              ('window-frame','PumaDB.SqlBench',['--queries'],{'PUMADB_QUERY_ONLY':'window_frame','PUMADB_QUERY_SCALE':'64','PUMADB_QUERY_PREPARE_SCALE':'64'})]
    if args.only:
        assert set(args.only)<=set(case[0] for case in cases)
        cases=[next(case for case in cases if case[0]==name) for name in args.only]
    digest=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
    manifest=ROOT/'benchmarks/results'/f'{args.prefix}-manifest.json'
    assert not manifest.exists(),'Choose a new prefix to preserve earlier evidence.'
    report=dict(schemaVersion=1,kind='m11-optimization-regression-followups',startedUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(),runs=[])
    for repeat in ['primary','repeat']:
        for name,project,flags,extra in cases:
            paths={role:ROOT/archive/project for role,archive in
                ([('baseline',args.controls_baseline),('current',args.controls_current)] if project!='PumaDB.SqlBench' else [('baseline',args.baseline),('current',args.current)])}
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
                pair[role]=[(m['workload'],m.get('phase'),m.get('durability'),m.get('reference'),m.get('module'),m.get('checksum'),m.get('stateChecksum')) for m in data['measurements']]
                report['runs'].append(dict(role=role,case=name,repeat=repeat,command=command,environment=extra,report=str(output.relative_to(ROOT)),reportSha256=digest(output),engineSha256=data['managedAssemblySha256'],harnessSha256=digest(paths[role]/f'{project}.dll')))
                manifest.write_text(json.dumps(report,indent=2)+'\n');print(stem,'complete',flush=True)
            assert pair['baseline']==pair['current']
    report['completedUtc']=datetime.datetime.now(datetime.timezone.utc).isoformat();manifest.write_text(json.dumps(report,indent=2)+'\n')


if __name__=='__main__':main()
