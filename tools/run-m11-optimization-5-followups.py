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
    parser.add_argument('--prefix',default='m11-opt5-followup')
    parser.add_argument('--only',nargs='*')
    parser.add_argument('--baseline',default='artifacts/performance/m11-opt5-final-baseline')
    parser.add_argument('--current',default='artifacts/performance/m11-opt5-final')
    parser.add_argument('--controls-baseline',default='artifacts/performance/m11-opt5-final-controls-baseline')
    parser.add_argument('--controls-current',default='artifacts/performance/m11-opt5-final-controls-current')
    args=parser.parse_args()
    cases=[('lookup-cold','PumaDB.SqlBench',['--fts-lookup'],{'PUMADB_FTS_LOOKUP_ONLY':'rare-cold,absent-cold,detail-column,contentless-deleted'}),
           ('lookup-smallpages','PumaDB.SqlBench',['--fts-lookup'],{'PUMADB_FTS_LOOKUP_ONLY':'common-rowid-multilevel,common-desc-multilevel,common-desc-none'}),
           ('merge-column','PumaDB.SqlBench',['--fts-merge'],{'PUMADB_FTS_MERGE_ONLY':'step-column'}),
           ('merge-column-gc','PumaDB.SqlBench',['--fts-merge'],{'PUMADB_FTS_MERGE_ONLY':'step-column','PUMADB_FTS_MERGE_DIAGNOSTIC_GC':'1'}),
           ('merge-steps','PumaDB.SqlBench',['--fts-merge'],{'PUMADB_FTS_MERGE_ONLY':'step-none,step-tombstones,default-inserts-full'}),
           ('merge-long','PumaDB.SqlBench',['--fts-merge'],{'PUMADB_FTS_MERGE_ONLY':'default-inserts-normal,default-inserts-full','PUMADB_FTS_MERGE_SCALE':'4'}),
           ('merge-gc','PumaDB.SqlBench',['--fts-merge'],{'PUMADB_FTS_MERGE_ONLY':'default-inserts-normal,default-inserts-full','PUMADB_FTS_MERGE_DIAGNOSTIC_GC':'1'}),
           ('jsonb-extract','PumaDB.SqlBench',['--builtins'],{'PUMADB_BUILTINS_ONLY':'jsonb_extract','PUMADB_BUILTINS_SCALE':'32','PUMADB_BUILTINS_PREPARE_SCALE':'32'}),
           ('json-pretty','PumaDB.SqlBench',['--builtins'],{'PUMADB_BUILTINS_ONLY':'json_pretty','PUMADB_BUILTINS_SCALE':'32','PUMADB_BUILTINS_PREPARE_SCALE':'32'}),
           ('aliased-expression','PumaDB.SqlBench',['--prepare'],{'PUMADB_PREPARE_ONLY':'aliased_expression','PUMADB_PREPARE_SCALE':'32'}),
           ('table-point','PumaDB.SqlBench',['--prepare'],{'PUMADB_PREPARE_ONLY':'table_point_query','PUMADB_PREPARE_SCALE':'32'}),
           ('sql','PumaDB.SqlBench',[],{}),
           ('varints','PumaDB.PrimitiveBench',[],{'PUMADB_VARINT_ONLY':'1'}),
           ('values','PumaDB.PrimitiveBench',[],{'PUMADB_VALUE_ONLY':'1'}),
           ('records','PumaDB.PrimitiveBench',[],{'PUMADB_RECORD_ONLY':'1'}),
           ('vfs','PumaDB.VfsBench',[],{}),
           ('btree','PumaDB.BtreeBench',[],{}),
           ('indexes','PumaDB.BtreeBench',['--indexes'],{}),
           ('indexes-owned','PumaDB.BtreeBench',['--indexes-owned'],{}),
           ('pager','PumaDB.PagerWorkloads',['--output'],{}),
           ('dml-long','PumaDB.SqlBench',['--dml-long'],{})]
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
                assert data['measurements'],f'No workloads selected for {name}; verify the harness filter syntax.'
                assert all(m.get('status','measured')=='measured' for m in data['measurements'])
                pair[role]=[(m['workload'],m.get('phase'),m.get('durability'),m.get('reference'),m.get('module'),m.get('checksum'),m.get('stateChecksum')) for m in data['measurements']]
                report['runs'].append(dict(role=role,case=name,repeat=repeat,command=command,environment=extra,report=str(output.relative_to(ROOT)),reportSha256=digest(output),engineSha256=data['managedAssemblySha256'],harnessSha256=digest(paths[role]/f'{project}.dll')))
                manifest.write_text(json.dumps(report,indent=2)+'\n');print(stem,'complete',flush=True)
            assert pair['baseline']==pair['current']
    report['completedUtc']=datetime.datetime.now(datetime.timezone.utc).isoformat();manifest.write_text(json.dumps(report,indent=2)+'\n')


if __name__=='__main__':main()
