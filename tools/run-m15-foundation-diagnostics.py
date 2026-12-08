#!/usr/bin/env python3
"""Retain longer preparation, original value controls and direct checksum diagnostics."""
import argparse
import importlib.util
import json
import os
from pathlib import Path
import shutil
import subprocess

ROOT=Path(__file__).resolve().parents[1]
spec=importlib.util.spec_from_file_location('foundation',ROOT/'tools/run-m15-foundations.py')
runner=importlib.util.module_from_spec(spec);spec.loader.exec_module(runner)
base=runner.baseline


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--current',required=True)
    parser.add_argument('--prefix',required=True)
    parser.add_argument('--baseline',default='artifacts/performance/m15-foundation-baseline')
    parser.add_argument('--checksum-harness',default='benchmarks/PumaDB.PrimitiveBench/bin/Release/net10.0')
    parser.add_argument('--sql-harness',help='Optional rebuilt SQL harness for additional GC telemetry; never replaces the qualification harness.')
    parser.add_argument('--only',nargs='+',help='Select diagnostic or original-condition regression groups.')
    args=parser.parse_args()
    archives={role:ROOT/getattr(args,role) for role in ('baseline','current')}
    proofs={role:runner.validate(path) for role,path in archives.items()}
    manifest=ROOT/'benchmarks/results'/(args.prefix+'-manifest.json')
    assert not manifest.exists(),manifest
    copies={};sql_copies={}
    for role,archive in archives.items():
        target=ROOT/'artifacts/performance'/(args.prefix+'-checksum-'+role)
        assert not target.exists(),target
        shutil.copytree(ROOT/args.checksum_harness,target)
        for name in ('PumaDB.dll','PumaDB.pdb'):
            shutil.copy2(archive/'PumaDB.PrimitiveBench'/name,target/name)
        copies[role]=target
        if args.sql_harness:
            sql_target=ROOT/'artifacts/performance'/(args.prefix+'-sql-'+role)
            assert not sql_target.exists(),sql_target
            shutil.copytree(ROOT/args.sql_harness,sql_target)
            for name in ('PumaDB.dll','PumaDB.pdb'):
                shutil.copy2(archive/'PumaDB.SqlBench'/name,sql_target/name)
            sql_copies[role]=sql_target
    assert base.digest(copies['baseline']/'PumaDB.PrimitiveBench.dll')==base.digest(copies['current']/'PumaDB.PrimitiveBench.dll')
    if sql_copies:
        assert base.digest(sql_copies['baseline']/'PumaDB.SqlBench.dll')==base.digest(sql_copies['current']/'PumaDB.SqlBench.dll')
    proof_files={str(p.relative_to(ROOT)):base.digest(p) for directory in [*copies.values(),*sql_copies.values()] for p in directory.iterdir() if p.is_file()}
    cases=[
        ('prepare-long','PumaDB.SqlBench',['--prepare'],dict(PUMADB_PREPARE_SCALE='16',PUMADB_PREPARE_ONLY='table_point_query,wide_projection_16,named_projection_64,table_query_24_indexes,first_statement_long_tail,first_statement_late_unicode_tail,first_statement_long_tail_read_sql,first_statement_quoted_semicolon_tail'),32),
        ('join-long','PumaDB.SqlBench',['--queries'],dict(PUMADB_QUERY_ONLY='join',PUMADB_QUERY_PREPARE_SCALE='32'),2),
        ('json-each-long','PumaDB.SqlBench',['--builtins'],dict(PUMADB_BUILTINS_ONLY='json_each',PUMADB_BUILTINS_PREPARE_SCALE='32'),2),
        ('json-tree-long','PumaDB.SqlBench',['--builtins'],dict(PUMADB_BUILTINS_ONLY='json_tree',PUMADB_BUILTINS_PREPARE_SCALE='32'),2),
        ('core-text-long','PumaDB.SqlBench',['--builtins'],dict(PUMADB_BUILTINS_ONLY='core_text',PUMADB_BUILTINS_PREPARE_SCALE='32'),2),
        ('values-original','PumaDB.PrimitiveBench',[],dict(PUMADB_VALUE_ONLY='1'),27),
        ('varints-original','PumaDB.PrimitiveBench',[],dict(PUMADB_VARINT_ONLY='1'),12),
        ('records-original','PumaDB.PrimitiveBench',[],dict(PUMADB_RECORD_ONLY='1'),16),
        ('checksums-direct','PumaDB.PrimitiveBench',[],dict(PUMADB_CHECKSUM_DIRECT='1'),12),
        ('pager-original','PumaDB.PagerWorkloads',['--output'],{},13),
        ('tail-original','PumaDB.SqlBench',['--prepare'],dict(PUMADB_PREPARE_ONLY='first_statement_long_tail_read_sql'),4),
        ('dml-original','PumaDB.SqlBench',['--dml'],{},10),
        ('fts5-delete-original','PumaDB.SqlBench',['--extensions'],dict(PUMADB_EXTENSIONS_ONLY='fts5',PUMADB_EXTENSION_CASES='delete'),1),
        ('fts5-write-original','PumaDB.SqlBench',['--extensions'],dict(PUMADB_EXTENSIONS_ONLY='fts5',PUMADB_EXTENSION_CASES='update-changing,insert,delete,wal-update-batch,wal-update-commits'),7),
        ('fts5-write-gc','PumaDB.SqlBench',['--extensions'],dict(PUMADB_EXTENSIONS_ONLY='fts5',PUMADB_EXTENSION_CASES='update-changing,insert,delete,wal-update-batch,wal-update-commits',PUMADB_EXTENSIONS_FORCE_GC='1'),7),
        ('extension-rank-original','PumaDB.SqlBench',['--extensions'],dict(PUMADB_EXTENSIONS_ONLY='fts5',PUMADB_EXTENSION_CASES='rank-top10'),1),
        ('rtree-family-original','PumaDB.SqlBench',['--extensions'],dict(PUMADB_EXTENSIONS_ONLY='rtree'),10),
        ('rtree-range-original','PumaDB.SqlBench',['--extensions'],dict(PUMADB_EXTENSIONS_ONLY='rtree',PUMADB_EXTENSION_CASES='range'),1),
        ('fts-warm-original','PumaDB.SqlBench',['--fts-lookup'],dict(PUMADB_FTS_LOOKUP_ONLY='common-large-warm'),1),
        ('merge-original','PumaDB.SqlBench',['--fts-merge'],dict(PUMADB_FTS_MERGE_ONLY='step-1,step-column'),2),
        ('transfer-original','PumaDB.SqlBench',['--parity-maintenance'],dict(PUMADB_PARITY_MAINTENANCE_ONLY='generated_transfer_narrow,generated_transfer_nonempty'),2),
        ('transfer-resident-original','PumaDB.SqlBench',['--parity-maintenance'],dict(PUMADB_PARITY_MAINTENANCE_ONLY='generated_transfer_resident,generated_transfer_small_pages'),2),
        ('merge-late-original','PumaDB.SqlBench',['--fts-merge'],dict(PUMADB_FTS_MERGE_ONLY='optimize,step-none'),2),
        ('maintenance-family-original','PumaDB.SqlBench',['--parity-maintenance'],{},12),
        ('query-rare-original','PumaDB.SqlBench',['--fts-lookup'],dict(PUMADB_FTS_LOOKUP_ONLY='rare-small'),1),
        ('merge-io-diagnostic','PumaDB.SqlBench',['--fts-merge'],dict(PUMADB_FTS_MERGE_ONLY='step-1,step-column',PUMADB_FTS_MERGE_DIAGNOSTIC_IO='1'),2),
        ('merge-io-regressions','PumaDB.SqlBench',['--fts-merge'],dict(PUMADB_FTS_MERGE_ONLY='step-1,step-none,step-column',PUMADB_FTS_MERGE_DIAGNOSTIC_IO='1'),3),
        ('contentless-original','PumaDB.SqlBench',['--fts-maintenance'],dict(PUMADB_FTS_MAINTENANCE_ONLY='detail-none,detail-column,update-commits'),3),
        ('contentless-gc-diagnostic','PumaDB.SqlBench',['--fts-maintenance'],dict(PUMADB_FTS_MAINTENANCE_ONLY='detail-none,detail-column,update-commits',PUMADB_FTS_DIAGNOSTIC_GC='1'),3),
        ('contentless-long-diagnostic','PumaDB.SqlBench',['--fts-maintenance'],dict(PUMADB_FTS_MAINTENANCE_ONLY='detail-none,detail-column,update-commits',PUMADB_FTS_MAINTENANCE_SCALE='4'),3),
        ('contentless-delete-original','PumaDB.SqlBench',['--fts-maintenance'],dict(PUMADB_FTS_MAINTENANCE_ONLY='delete-commits'),1),
        ('contentless-delete-gc','PumaDB.SqlBench',['--fts-maintenance'],dict(PUMADB_FTS_MAINTENANCE_ONLY='delete-commits',PUMADB_FTS_DIAGNOSTIC_GC='1'),1),
        ('contentless-delete-long','PumaDB.SqlBench',['--fts-maintenance'],dict(PUMADB_FTS_MAINTENANCE_ONLY='delete-commits',PUMADB_FTS_MAINTENANCE_SCALE='4'),1),
        ('contentless-delete-storage','PumaDB.SqlBench',['--fts-maintenance'],dict(PUMADB_FTS_MAINTENANCE_ONLY='delete-commits',PUMADB_FTS_MEMORY_INFO='1'),1),
        ('contentless-threshold-original','PumaDB.SqlBench',['--fts-maintenance'],dict(PUMADB_FTS_MAINTENANCE_ONLY='delete-threshold'),1),
        ('contentless-threshold-gc','PumaDB.SqlBench',['--fts-maintenance'],dict(PUMADB_FTS_MAINTENANCE_ONLY='delete-threshold',PUMADB_FTS_DIAGNOSTIC_GC='1'),1),
        ('contentless-threshold-long','PumaDB.SqlBench',['--fts-maintenance'],dict(PUMADB_FTS_MAINTENANCE_ONLY='delete-threshold',PUMADB_FTS_MAINTENANCE_SCALE='4'),1),
        ('merge-release-io','PumaDB.SqlBench',['--fts-merge'],dict(PUMADB_FTS_MERGE_ONLY='step-16,step-column',PUMADB_FTS_MERGE_DIAGNOSTIC_IO='1'),2),
        ('contentless-regressions','PumaDB.SqlBench',['--fts-maintenance'],dict(PUMADB_FTS_MAINTENANCE_ONLY='update-batch,wal-update-commits'),3),
        ('contentless-regressions-gc','PumaDB.SqlBench',['--fts-maintenance'],dict(PUMADB_FTS_MAINTENANCE_ONLY='update-batch,wal-update-commits',PUMADB_FTS_DIAGNOSTIC_GC='1'),3),
        ('fts-cold-original','PumaDB.SqlBench',['--fts-lookup'],dict(PUMADB_FTS_LOOKUP_ONLY='prefix-cold,rank-cold,phrase-cold'),3),
        ('fts-revisit-original','PumaDB.SqlBench',['--fts-lookup'],dict(PUMADB_FTS_LOOKUP_ONLY='rare-cold,common-limit,common-limit-desc,common-limit-deleted,cached-desc'),5),
        ('merge-complete-original','PumaDB.SqlBench',['--fts-merge'],dict(PUMADB_FTS_MERGE_ONLY='optimize,complete-16,resume-native'),3),
        ('gate-vfs','PumaDB.VfsBench',[],{},10),
        ('gate-pager','PumaDB.PagerBench',[],{},5),
        ('gate-index','PumaDB.BtreeBench',['--indexes-owned'],{},1),
        ('gate-prepare','PumaDB.SqlBench',['--prepare'],dict(PUMADB_PREPARE_ONLY='table_point_query,first_statement_long_tail_read_sql'),8),
        ('gate-execution','PumaDB.SqlBench',['--execution'],{},7),
        ('gate-query','PumaDB.SqlBench',['--queries'],dict(PUMADB_QUERY_ONLY='aggregate'),2),
        ('gate-builtins','PumaDB.SqlBench',['--builtins'],dict(PUMADB_BUILTINS_ONLY='json_each'),2),
        ('gate-api','PumaDB.SqlBench',['--api'],dict(PUMADB_API_ONLY='scalar_callback,bind_and_columns,custom_collation_sort'),3),
        ('gate-extension','PumaDB.SqlBench',['--extensions'],dict(PUMADB_EXTENSION_CASES='term,range,update,prefix-indexed'),8),
        ('gate-lookup','PumaDB.SqlBench',['--fts-lookup'],dict(PUMADB_FTS_LOOKUP_ONLY='common-limit,common-limit-column,common-desc-column,common-desc-warm,common-rowid-multilevel,rotating-terms,cached-desc,common-limit-offset'),8),
    ]
    if args.only:
        assert set(args.only)<=set(c[0] for c in cases),args.only
        if {'merge-io-diagnostic','merge-io-regressions','merge-release-io'}.intersection(args.only):assert args.sql_harness,'I/O diagnostics require the rebuilt SQL harness.'
        if 'contentless-delete-storage' in args.only:assert args.sql_harness,'Storage diagnostics require the rebuilt SQL harness.'
        cases=[c for c in cases if c[0] in args.only]
    else:
        defaults={'prepare-long','join-long','json-each-long','json-tree-long','core-text-long','values-original','records-original'}
        cases=[c for c in cases if c[0] in defaults]
    report=dict(kind='m15-before-after-native-diagnostics',startedUtc=base.now(),
        configuration=dict(baseline=args.baseline,current=args.current,repeats=2,only=args.only,sqlHarness=args.sql_harness),provenance=proofs,
        diagnosticFiles=proof_files,runs=[],
        caveat='Longer batches supplement original counts; direct checksums supplement all original delegate controls. Neither replaces the original 448-scenario qualification.')
    base.write(manifest,report)
    for repeat in (1,2):
        for family,project,flags,settings,expected in cases if repeat==1 else reversed(cases):
            for role in ('baseline','current') if repeat==1 else ('current','baseline'):
                directory=copies[role] if family=='checksums-direct' else sql_copies[role] if project=='PumaDB.SqlBench' and sql_copies else archives[role]/project
                env={k:v for k,v in os.environ.items() if not k.startswith('PUMADB_')}
                env.update(DOTNET_TieredCompilation='0',**settings)
                stem=f'{args.prefix}-{family}-{role}-{repeat}'
                output=ROOT/'benchmarks/results'/(stem+'.json');assert not output.exists(),output
                command=['dotnet',str(directory/(project+'.dll')),*flags,str(output)]
                started=base.now()
                with (ROOT/'artifacts/performance'/(stem+'.log')).open('x') as log:
                    subprocess.run(command,cwd=ROOT,env=env,stdout=log,stderr=subprocess.STDOUT,check=True)
                data=json.loads(output.read_text());assert len(data['measurements'])==expected
                assert data['managedAssemblySha256']==proofs[role]['engineSha256']
                report['runs'].append(dict(family=family,role=role,repeat=repeat,command=command,environment=settings,
                    startedUtc=started,completedUtc=base.now(),engineSha256=proofs[role]['engineSha256'],
                    harnessSha256=base.digest(directory/(project+'.dll')),
                    reports=[dict(family=family,path=str(output.relative_to(ROOT)),sha256=base.digest(output))]))
                base.write(manifest,report);print(stem,'complete',flush=True)
    for path,sha in proof_files.items():assert base.digest(ROOT/path)==sha,path
    for archive in archives.values():runner.validate(archive)
    report['completedUtc']=base.now();base.write(manifest,report)


if __name__=='__main__':main()
