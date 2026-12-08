#!/usr/bin/env python3
"""Run bounded build-only work counters separately from clean performance acceptance."""
import argparse,hashlib,json,os,shutil,subprocess
from datetime import datetime, timezone
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--suite',choices=['original','execution','tail','mid','late'],default='original');p.add_argument('--engine',required=True);p.add_argument('--prefix',required=True)
    p.add_argument('--maintenance-engine',help='WORK-only build for the full maintenance family; avoids retaining every large setup SQL tail in preparation instrumentation.')
    p.add_argument('--build-proof',help='Explicit source/probe provenance for the M17 late instrumentation build.')
    args=p.parse_args()
    target=ROOT/'artifacts/performance'/args.prefix;assert not target.exists();shutil.copytree(ROOT/'benchmarks/PumaDB.SqlBench/bin/Release/net10.0',target)
    for name in ('PumaDB.dll','PumaDB.pdb'):shutil.copy2(ROOT/args.engine/name,target/name)
    shutil.copy2(ROOT/'artifacts/native/m16-diagnostics/libpumadb_m16_diagnostics.dylib',target/'libpumadb_m16_diagnostics.dylib')
    proof={'kind':'m17-late-instrumented-work' if args.suite=='late' else 'm16-instrumented-work','engineSha256':sha(target/'PumaDB.dll'),'harnessSha256':sha(target/'PumaDB.SqlBench.dll'),
           'scope':'Instrumented process totals include cold/warm executions, preparation and disposal. Allocation/elapsed from this build are not acceptance. Native VM steps and managed driver steps have different meanings.',
           'nativeFiles':{str(x.relative_to(ROOT)):sha(x) for x in [ROOT/'artifacts/native/m15-diagnostics/libpumadb_m15_diagnostics.dylib',target/'libpumadb_m16_diagnostics.dylib']},
           'sourceFiles':{str(x.relative_to(ROOT)):sha(x) for x in (ROOT/'src/PumaDB').rglob('*.cs') if not {'obj','bin'}.intersection(x.parts)},'runs':[]}
    if args.suite=='late':
        # API, original extension and backup profiles load additional native
        # helpers beyond the supplemental query diagnostic libraries.
        proof['nativeFiles'].update({str(x.relative_to(ROOT)):sha(x) for x in
            [*sorted((ROOT/'artifacts/native').glob('*/*.dylib')),
             *sorted((ROOT/'artifacts/native').glob('*/metadata.json'))]})
    if args.maintenance_engine:
        proof['maintenanceEngine']={'path':str((ROOT/args.maintenance_engine/'PumaDB.dll').relative_to(ROOT)),
            'sha256':sha(ROOT/args.maintenance_engine/'PumaDB.dll'),
            'scope':'Same production source, PUMADB_WORK_DIAGNOSTICS only. Preparation phase SQL retention is disabled for full maintenance setup. Work counters still include setup and timing is not acceptance.'}
    if args.build_proof:
        receipt=ROOT/args.build_proof;build=json.loads(receipt.read_text())
        assert build['kind']=='m17-late-instrumentation-build' and build['engineSha256']==proof['engineSha256']
        for name,digest in build['sourceFiles'].items():assert sha(ROOT/name)==digest,name
        for name,digest in build['sourceOverrides'].items():assert sha(ROOT/name)==digest,name
        proof['buildProof']={'path':str(receipt.relative_to(ROOT)),'sha256':sha(receipt)}
    manifest=ROOT/'benchmarks/results'/(args.prefix+'-manifest.json');assert not manifest.exists()
    cases=[(case,'--m16-diagnostics',{'PUMADB_M16_ONLY':case}) for case in ['count','max','block-sort','ordered-distinct','union-pushdown','automatic-join','four-join','check-unaffected','check-affected']]
    cases += [('wal','--m16-wal-diagnostics',{}),
              ('fts-pending','--m15-extensions-diagnostics',{'PUMADB_M15_DIAGNOSTIC_ONLY':'fts5_large_update'}),
              ('rtree-nodes','--m15-extensions-diagnostics',{'PUMADB_M15_DIAGNOSTIC_ONLY':'skewed5_changing'}),
              ('fts-merge','--m15-merge-diagnostics',{})]
    if args.suite=='execution':
        cases=[(case,'--m16-diagnostics',{'PUMADB_M16_SUITE':'execution','PUMADB_M16_ONLY':case,'PUMADB_M16_WIDTH':'256',
               'PUMADB_M16_ROWS':'100000' if case=='rtree-broad' else '1000'}) for case in
               ['numeric-long','numeric-mixed','group-low','group-high','group-desc','sort-descending','sort-full','rtree-selective','rtree-broad','rtree-coordinates','record-length','record-owned','record-set']]
    if args.suite=='tail':
        cases=[(case,'--m16-diagnostics',{'PUMADB_M16_ONLY':case}) for case in ['check-unaffected','check-affected']]
        cases += [(case,'--m16-diagnostics',{'PUMADB_M16_SUITE':'tail','PUMADB_M16_ONLY':case}) for case in ['json-changing','json-each-constant','json-multiple-consumers']]
        cases += [('wal','--m16-wal-diagnostics',{}),('writes','--m16-wal-diagnostics',{'PUMADB_M16_SUITE':'tail'}),
                  ('fts-phrase','--m15-extensions-diagnostics',{'PUMADB_M15_DIAGNOSTIC_ONLY':'phrase_cold_complete,phrase_warm_history'}),
                  ('fts-pending','--m15-extensions-diagnostics',{'PUMADB_M15_DIAGNOSTIC_ONLY':'fts5_large_update'}),
                  ('fts4-merge','--m16-fts4-diagnostics',{}),('fts-merge','--m15-merge-diagnostics',{}),
                  ('fts-maintenance','--fts-maintenance',{'PUMADB_FTS_MEMORY_INFO':'1'}),
                  ('ownership','--m15-coverage-diagnostics',{'PUMADB_M15_DIAGNOSTIC_ONLY':'eight_readers_one_writer_NORMAL'})]
    if args.suite=='mid':
        cases=[(case,'--queries',{'PUMADB_QUERY_ONLY':case}) for case in
            ['join','left_join','sort_top100','covering_range','or_in','correlated_subquery','derived_table','union_all']]
        cases += [(case,'--builtins',{'PUMADB_BUILTINS_ONLY':case}) for case in ['json_each','json_patch','pragma_tables']]
        cases += [(case,'--parity-functions',{'PUMADB_BUILTINS_ONLY':case}) for case in ['median_covering_filtered','median_index_range']]
    if args.suite=='late':
        cases=[('api-'+case,'--api',{'PUMADB_API_ONLY':case}) for case in
            ['scalar_callback','aggregate_callback','window_callback','custom_collation_sort','bind_and_columns','column_metadata',
             'trace_scan','progress_scan','client_data','format_helper','custom_collation_distinct','scalar_callback_scan',
             'multiple_window_callbacks','custom_collation_partitions']]
        cases += [('rtree-'+case,'--extensions',{'PUMADB_EXTENSIONS_ONLY':'rtree','PUMADB_EXTENSION_CASES':case}) for case in
            ['range','point','update','update-changing','insert','delete','wal-update-batch','wal-update-commits']]
        cases += [('maintenance-'+case,'--parity-maintenance',{'PUMADB_PARITY_MAINTENANCE_ONLY':case}) for case in
            ['backup_same_4096','backup_1024_to_4096','backup_4096_to_512','vacuum_into_4096','vacuum_into_1024']]
        cases += [('index-maintenance','--m17-maintenance-diagnostics',{})]
    for case,flag,selection in cases:
        stem=ROOT/'benchmarks/results'/(args.prefix+'-'+case);output=Path(str(stem)+'.json');work=Path(str(stem)+'-work.json');preparation=Path(str(stem)+'-preparation.json')
        assert not output.exists() and not work.exists() and not preparation.exists()
        prepare=args.suite!='late' and not (case=='fts-maintenance' and args.maintenance_engine)
        source=ROOT/(args.maintenance_engine if case=='fts-maintenance' and args.maintenance_engine else args.engine)
        for name in ('PumaDB.dll','PumaDB.pdb'):shutil.copy2(source/name,target/name)
        engine=sha(target/'PumaDB.dll')
        env={k:v for k,v in os.environ.items() if not k.startswith('PUMADB_')};env.update(DOTNET_TieredCompilation='0',PUMADB_M16_ROWS='1000',PUMADB_WORK_DIAGNOSTICS=str(work));env.update(selection)
        if prepare:env['PUMADB_PREPARATION_DIAGNOSTICS']=str(preparation)
        phases=Path(str(stem)+'-phases.jsonl')
        if args.build_proof:
            assert not phases.exists();env['PUMADB_M17_BACKUP_PHASES']=str(phases)
        command=['dotnet',str(target/'PumaDB.SqlBench.dll'),flag,str(output)]
        with (target/(case+'.log')).open('x') as log:subprocess.run(command,cwd=ROOT,env=env,stdout=log,stderr=subprocess.STDOUT,check=True)
        assert work.exists() and (preparation.exists() if prepare else not preparation.exists())
        proof['runs'].append({'case':case,'command':command,'selection':selection,'engineSha256':engine,'preparationInstrumented':prepare,
            'reports':{str(x.relative_to(ROOT)):sha(x) for x in ((output,work,preparation) if prepare else (output,work))}})
        if phases.exists():proof['runs'][-1]['reports'][str(phases.relative_to(ROOT))]=sha(phases)
        manifest.write_text(json.dumps(proof,indent=2)+'\n');print(case,'complete',flush=True)
    proof['completedUtc']=datetime.now(timezone.utc).isoformat()
    manifest.write_text(json.dumps(proof,indent=2)+'\n')
if __name__=='__main__':main()
