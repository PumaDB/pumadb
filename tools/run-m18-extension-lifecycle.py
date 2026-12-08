#!/usr/bin/env python3
"""Supplement original extension families with matched prepare/full-execution costs."""
import argparse
import ctypes
import importlib.util
import json
import os
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('paired', ROOT/'tools/run-m15-foundations.py')
paired = importlib.util.module_from_spec(spec)
spec.loader.exec_module(paired)
base = paired.baseline

CASES = [('json_constant', 'SELECT json_extract(\'{"a":[1,2],"b":"é😀"}\',\'$.a[1]\') FROM t WHERE id<=64'),
 ('json_changing_long', "SELECT json_extract(j,'$.n'),json_extract(j,'$.s') FROM jd"),
 ('json_escaped_label', 'SELECT json_extract(j,\'$."\\u0061"\') FROM jd'),
 ('json_long_validate', 'SELECT json_valid(j),json_valid(jb,8),json_error_position(j) FROM jd'),
 ('json_long_edits', "SELECT json_set(j,'$.n',7,'$.a[0]',9,'$.s','short','$.new[0].x',4,'$.n',8) FROM jd"),
 ('jsonb_long_edits', "SELECT jsonb_set(jb,'$.n',7,'$.a[0]',9,'$.s','short','$.new[0].x',4,'$.n',8) FROM jd"),
 ('json_long_each', 'SELECT d.id,e.key,e.value FROM jd d,json_each(d.j) e'),
 ('json_long_tree', 'SELECT d.id,e.fullkey,e.atom FROM jd d,json_tree(d.jb) e'),
 ('fts4_phrase', 'SELECT rowid FROM f4 WHERE f4 MATCH \'"database engine"\' '),
 ('fts4_prefix_phrase', 'SELECT rowid FROM f4 WHERE f4 MATCH \'"data* engine"\' '),
 ('fts5_complete', "SELECT rowid FROM f5 WHERE f5 MATCH 'database'"),
 ('fts5_reverse', "SELECT rowid FROM f5 WHERE f5 MATCH 'database' ORDER BY rowid DESC"),
 ('fts5_later_phrase', 'SELECT rowid FROM f5 WHERE f5 MATCH \'"database engine"\' '),
 ('fts5_later_rank', "SELECT rowid,bm25(f5) FROM f5 WHERE f5 MATCH 'database' ORDER BY rank,rowid LIMIT 10"),
 ('fts5_later_aux', "SELECT rowid,highlight(f5,0,'[',']') FROM f5 WHERE f5 MATCH 'database'"),
 ('fts5_dense_complete', "SELECT rowid FROM fm WHERE fm MATCH 'database'"),
 ('fts5_later_dense_aux', "SELECT rowid,highlight(fm,0,'[',']') FROM fm WHERE fm MATCH 'database' LIMIT 20"),
 ('rtree_point', 'SELECT id FROM rt WHERE id=521'),
 ('rtree_selective', 'SELECT id FROM rt WHERE x0<=350 AND x1>=300 AND y0<=750 AND y1>=250'),
 ('rtree_broad', 'SELECT id,x0,x1,y0,y1 FROM rt WHERE x0<=1000 AND x1>=0')]


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline',required=True)
    parser.add_argument('--current',required=True)
    parser.add_argument('--prefix',required=True)
    parser.add_argument('--jit-info',action='store_true',help='Separate first-execution JIT attribution; never acceptance timing.')
    parser.add_argument('--fts-candidates',action='store_true',help='Add M21 repeated-prefix companions; never alter the original 448.')
    args=parser.parse_args()
    if args.fts_candidates:
        CASES.extend([
            ('fts5_repeated_prefix_near', "SELECT rowid FROM f5 WHERE f5 MATCH 'NEAR(dat* dat* dat* dat* dat* dat* dat* dat*, 12)' ORDER BY rowid LIMIT 1"),
            ('fts5_repeated_prefix_boolean', "SELECT rowid FROM f5 WHERE f5 MATCH '(dat* AND engine) OR (dat* AND transaction)' ORDER BY rowid DESC LIMIT 10")])
    folder=ROOT/'artifacts/performance'/args.prefix
    assert not folder.exists(), folder
    original = ROOT/'artifacts/performance/m18-lifecycle-harness-r2'
    receipt = json.loads((original/'provenance.json').read_text())
    for name, sha in (receipt['sourceFiles'] | receipt['sourceOverrides']).items():
        assert base.digest(original/name) == sha, name
    shutil.copytree(original, folder, ignore=shutil.ignore_patterns('bin', 'obj', 'build.log', 'provenance.json'))
    project = folder/'benchmarks/PumaDB.SqlBench'
    code = project/'BuiltinsBench.cs'
    text = code.read_text()
    start = text.index('    private static readonly Case[] Cases =')
    end = text.index('    private static readonly Case[] ParityCases =', start)
    text = text[:start]+'    private static readonly Case[] Cases =\n    [\n'+',\n'.join(
        '        new('+json.dumps(name)+','+json.dumps(sql)+')' for name, sql in CASES)+'\n    ];\n\n'+text[end:]
    fixture = folder/'seed.db'
    old = 'string seed = Path.Combine(directory, "seed.db"); Check(NativeQuery.Fixture(seed));'
    assert text.count(old) == 1
    text = text.replace(old, 'string seed = '+json.dumps(str(fixture))+';')
    text = text.replace('kind = "paired-m9-builtins"', 'kind = "m18-virtual-lifecycle"')
    text = text.replace('version = "m9-builtins-v2", rows = 2048', 'version = "m18-virtual-lifecycle-v1", virtualRows = 1000, rows = 2048')
    hook = '                    var preparation = db.Prepare(test.Sql);'
    assert hook in text
    text = text.replace(hook, r'''                    object? admission=null;
                    if(test.Name.StartsWith("fts5_later_",StringComparison.Ordinal))
                    {
                        string source=test.Name.Contains("dense",StringComparison.Ordinal)?"fm":"f5";
                        string admitSql="SELECT rowid FROM "+source+" WHERE "+source+" MATCH 'database'";
                        long ns=Stopwatch.GetTimestamp();Check(M18Admission.Run(native,admitSql,out ulong nh,out long nr),native);
                        double nm=Stopwatch.GetElapsedTime(ns).TotalMilliseconds;
                        using var admit=db.Prepare(admitSql).Statement!;
                        long bytes=GC.GetAllocatedBytesForCurrentThread(),ms=Stopwatch.GetTimestamp();
                        var mr=ManagedRun(db,admit,admitSql,1,false);
                        double mm=Stopwatch.GetElapsedTime(ms).TotalMilliseconds;
                        if(mr.Hash!=nh || mr.Rows!=nr)throw new Exception("Admission parity");
                        admission=new{nativeMs=nm,managedMs=mm,slowdown=mm/nm,allocatedBytes=GC.GetAllocatedBytesForCurrentThread()-bytes};
                        firstPrepareBytes=firstExecution?GC.GetAllocatedBytesForCurrentThread():0;
                        firstPrepareStart=firstExecution?Stopwatch.GetTimestamp():0;
                    }
''' + hook)
    text=text.replace('expectedRows, expectedHash, cold,', 'expectedRows, expectedHash, cold, admission,')
    if args.jit_info:
        before='                    var preparation = db.Prepare(test.Sql);'
        assert text.count(before)==1
        text=text.replace(before,'''                    long prepareMethods=System.Runtime.JitInfo.GetCompiledMethodCount();
                    long prepareIlBytes=System.Runtime.JitInfo.GetCompiledILBytes();
                    var prepareThread=System.Runtime.JitInfo.GetCompilationTime(true);
                    var prepareProcess=System.Runtime.JitInfo.GetCompilationTime();
                    int prepareGen0=GC.CollectionCount(0),prepareGen1=GC.CollectionCount(1),prepareGen2=GC.CollectionCount(2);
                    firstPrepareStart=Stopwatch.GetTimestamp();
'''+before)
        before='object? firstPrepare = firstExecution ? new {'
        assert text.count(before)==1
        text=text.replace(before,'''object? firstPrepare = firstExecution ? new {
                        jit=new {methods=System.Runtime.JitInfo.GetCompiledMethodCount()-prepareMethods,
                            ilBytes=System.Runtime.JitInfo.GetCompiledILBytes()-prepareIlBytes,
                            threadMs=(System.Runtime.JitInfo.GetCompilationTime(true)-prepareThread).TotalMilliseconds,
                            processMs=(System.Runtime.JitInfo.GetCompilationTime()-prepareProcess).TotalMilliseconds},
                        gcCollections=new[]{GC.CollectionCount(0)-prepareGen0,GC.CollectionCount(1)-prepareGen1,GC.CollectionCount(2)-prepareGen2},''')
        before='                            coldStart=firstExecution?Stopwatch.GetTimestamp():0;'
        assert text.count(before)==1
        text=text.replace(before,'''                            long jitMethods=System.Runtime.JitInfo.GetCompiledMethodCount();
                            long jitBytes=System.Runtime.JitInfo.GetCompiledILBytes();
                            var jitThread=System.Runtime.JitInfo.GetCompilationTime(true);
                            var jitProcess=System.Runtime.JitInfo.GetCompilationTime();
'''+before)
        before='cold=new {nativeMs=coldNativeMs,managedMs=coldManagedMs,'
        assert text.count(before)==1
        text=text.replace(before,'''cold=new {jit=new {
                                    methods=System.Runtime.JitInfo.GetCompiledMethodCount()-jitMethods,
                                    ilBytes=System.Runtime.JitInfo.GetCompiledILBytes()-jitBytes,
                                    threadMs=(System.Runtime.JitInfo.GetCompilationTime(true)-jitThread).TotalMilliseconds,
                                    processMs=(System.Runtime.JitInfo.GetCompilationTime()-jitProcess).TotalMilliseconds},
                                    nativeMs=coldNativeMs,managedMs=coldManagedMs,''')
    code.write_text(text)
    admission=project/'M18Admission.cs'
    admission.write_text(r'''using System.Runtime.InteropServices;
// Test-only ABI adapter for the pinned PumaQuery {db,stmt,sql} harness struct.
// Run the original native C hashing loop on a second statement in the same
// connection/transaction. No native library or production source is changed.
internal static partial class M18Admission
{
    private const string Library="pumadb_builtins_bench";
    [LibraryImport(Library,EntryPoint="sqlite3_prepare_v2",StringMarshalling=StringMarshalling.Utf8)]
    private static partial int Prepare(nint db,string sql,int length,out nint statement,nint tail);
    [LibraryImport(Library,EntryPoint="sqlite3_finalize")] private static partial int Finalize(nint statement);
    [LibraryImport(Library,EntryPoint="pumadb_query_run")] private static partial int Query(nint handle,int count,int prepare,out ulong hash,out long rows);
    internal static unsafe int Run(nint handle,string sql,out ulong hash,out long rows)
    {
        hash=0;rows=0;nint db=Marshal.ReadIntPtr(handle);int rc=Prepare(db,sql,-1,out nint statement,0);
        if(rc!=0)return rc;
        try {nint* temporary=stackalloc nint[3];temporary[0]=db;temporary[1]=statement;temporary[2]=0;return Query((nint)temporary,1,0,out hash,out rows);}
        finally {Finalize(statement);}
    }
}
''')
    # Use the frozen oracle to create one common database image. No candidate
    # engine participates in fixture construction or changes the native build.
    library = ROOT/'artifacts/native/builtins/libpumadb_builtins_bench.dylib'
    native = ctypes.CDLL(str(library))
    native.pumadb_builtins_fixture.argtypes = [ctypes.c_char_p]
    assert native.pumadb_builtins_fixture(os.fsencode(fixture)) == 0
    native.sqlite3_open.argtypes = [ctypes.c_char_p, ctypes.POINTER(ctypes.c_void_p)]
    native.sqlite3_exec.argtypes = [ctypes.c_void_p, ctypes.c_char_p, ctypes.c_void_p, ctypes.c_void_p, ctypes.c_void_p]
    native.sqlite3_close.argtypes = [ctypes.c_void_p]
    handle = ctypes.c_void_p()
    assert native.sqlite3_open(os.fsencode(fixture), ctypes.byref(handle)) == 0
    setup = """CREATE VIRTUAL TABLE f4 USING fts4(body);
CREATE VIRTUAL TABLE f5 USING fts5(body,prefix='4');
CREATE VIRTUAL TABLE fm USING fts5(body);
CREATE VIRTUAL TABLE rt USING rtree(id,x0,x1,y0,y1);
BEGIN;
INSERT INTO f4(rowid,body) SELECT id,label||' database engine transaction' FROM t WHERE id<=1000;
INSERT INTO f5(rowid,body) SELECT id,label||' database engine transaction' FROM t WHERE id<=1000;
INSERT INTO fm(rowid,body) SELECT id,replace(hex(zeroblob(40)),'0','database engine ') FROM t WHERE id<=1000;
INSERT INTO rt SELECT id,id*73%1000,id*73%1000+10,id*137%1000,id*137%1000+10 FROM t WHERE id<=1000;
COMMIT;
CREATE TABLE jd(id INTEGER PRIMARY KEY,j TEXT,jb BLOB);
INSERT INTO jd SELECT id,json_object('n',id,'a',json_array(id,2,3),'s',replace(hex(zeroblob(2048)),'0','x'),'b','é😀') ,NULL FROM t WHERE id<=64;
UPDATE jd SET jb=jsonb(j);
PRAGMA wal_checkpoint(TRUNCATE);"""
    try: assert native.sqlite3_exec(handle, setup.encode(), None, None, None) == 0
    finally: assert native.sqlite3_close(handle) == 0
    command = ['dotnet', 'build', str(project/'PumaDB.SqlBench.csproj'), '-c', 'Release', '--nologo', '--disable-build-servers', '-m:1']
    with (folder/'build.log').open('x') as log:
        subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, check=True)
    harness = project/'bin/Release/net10.0'
    archives = {r: ROOT/getattr(args,r) for r in ('baseline','current')}
    proofs = {r: paired.validate(p) for r, p in archives.items()}
    copies, files = {}, {}
    for role, archive in archives.items():
        target = folder/role
        shutil.copytree(harness, target)
        for name in ('PumaDB.dll', 'PumaDB.pdb', 'libpumadb_vfs.dylib'): shutil.copy2(archive/'PumaDB.SqlBench'/name, target/name)
        copies[role] = target
        files.update(base.files_digest(p for p in target.iterdir() if p.is_file()))
    fixture_sha = base.digest(fixture)
    for runtime in ('untiered', 'default'):
        prefix = args.prefix+'-'+runtime
        path = ROOT/'benchmarks/results'/(prefix+'-manifest.json')
        assert not path.exists(), path
        report = dict(kind='m18-virtual-lifecycle-jit' if args.jit_info else 'm18-virtual-lifecycle',
            configuration=dict(runtime=runtime, repeats=2, jitInfo=args.jit_info), startedUtc=base.now(),
            provenance=proofs, sources=base.files_digest([Path(__file__), code, admission, original/'provenance.json']),
            files=files, fixture=dict(path=str(fixture.relative_to(ROOT)), sha256=fixture_sha, setup=setup,
                nativeLibrarySha256=base.digest(library)), runs=[],
            caveat=f'Supplemental {len(CASES)} extension SQL workloads on one native-generated image. Same lifecycle/hash-consumption loop, 250 prepares/eight executions, three warmups/seven alternating samples, two AB/BA observations. First prepare/first execution retained. Does not change the original 448 or substitute for full extension/lookup families.')
        if args.jit_info:
            report['caveat']+=' JIT/GC counters surround first preparation and execution; diagnostic attribution only, never clean acceptance timing.'
        base.write(path, report)
        env = {k: v for k, v in os.environ.items() if not k.startswith('PUMADB_')}
        env['PUMADB_M17_FIRST_EXECUTION'] = '1'
        if runtime == 'untiered': env['DOTNET_TieredCompilation'] = '0'
        else: env.pop('DOTNET_TieredCompilation', None)
        for repeat in (1, 2):
            for role in ('baseline', 'current') if repeat == 1 else ('current', 'baseline'):
                stem = prefix+'-'+role+'-'+str(repeat)
                output = ROOT/'benchmarks/results'/(stem+'.json')
                assert not output.exists(), output
                command = ['dotnet', str(copies[role]/'PumaDB.SqlBench.dll'), '--builtins', str(output)]
                with (ROOT/'artifacts/performance'/(stem+'.log')).open('x') as log:
                    subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
                data = json.loads(output.read_text())
                assert data['managedAssemblySha256'] == proofs[role]['engineSha256']
                assert len(data['measurements']) == 2*len(CASES)
                assert all(r['status'] == 'measured' and r['error'] is None for r in data['measurements'])
                assert base.digest(fixture) == fixture_sha
                report['runs'].append(dict(family='builtins', role=role, repeat=repeat, command=command,
                    engineSha256=proofs[role]['engineSha256'], harnessSha256=base.digest(copies[role]/'PumaDB.SqlBench.dll'),
                    reports=[dict(family='builtins', path=str(output.relative_to(ROOT)), sha256=base.digest(output))]))
                base.write(path, report)
                print(stem, 'complete', flush=True)
        report['completedUtc'] = base.now()
        base.write(path, report)
        subprocess.run(['python3', 'tools/report-m15-foundations.py', '--prefix', prefix, '--title', 'M18 extension ownership lifecycle ('+runtime+')',
            '--overview', 'performance-m18-json-search.md'], cwd=ROOT, check=True)
    for file, sha in files.items(): assert base.digest(ROOT/file) == sha
    for role, archive in archives.items(): assert paired.validate(archive) == proofs[role]


if __name__ == '__main__': main()
