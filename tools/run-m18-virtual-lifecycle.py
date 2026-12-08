#!/usr/bin/env python3
"""Supplement original extension families with matched prepare/full-execution costs."""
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

CASES = [
    ('fts4_term', "SELECT rowid FROM f4 WHERE f4 MATCH 'database'"),
    ('fts4_phrase', "SELECT rowid FROM f4 WHERE f4 MATCH '\"database engine\"' LIMIT 10"),
    ('fts5_term', "SELECT rowid FROM f5 WHERE f5 MATCH 'database'"),
    ('fts5_prefix', "SELECT rowid FROM f5 WHERE f5 MATCH 'data*' ORDER BY rowid DESC LIMIT 1"),
    ('fts5_rank', "SELECT rowid FROM f5 WHERE f5 MATCH 'database' ORDER BY rank,rowid LIMIT 10"),
    ('fts5_empty', "SELECT rowid FROM f5 WHERE f5 MATCH 'absent'"),
    ('rtree_point', 'SELECT id FROM rt WHERE id=521'),
    ('rtree_range', 'SELECT id FROM rt WHERE x0<=350 AND x1>=300 AND y0<=750 AND y1>=250'),
    ('json_each', "SELECT t.id,e.key,e.value FROM t,json_each(t.j,'$.a') e WHERE t.id<=64"),
    ('json_outer', "SELECT t.id,e.value FROM t LEFT JOIN json_each(t.j,'$.a') e ON e.value>100 WHERE t.id<=32"),
    ('pragma_tables', "SELECT name,type,ncol FROM pragma_table_list WHERE schema='main' ORDER BY name"),
    ('pragma_indexes', "SELECT seqno,cid,coll FROM pragma_index_xinfo('t_k_v') ORDER BY seqno"),
]


def main():
    folder = ROOT/'artifacts/performance/m18-c6-virtual-lifecycle'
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
    code.write_text(text)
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
CREATE VIRTUAL TABLE rt USING rtree(id,x0,x1,y0,y1);
BEGIN;
INSERT INTO f4(rowid,body) SELECT id,label||' database engine transaction' FROM t WHERE id<=1000;
INSERT INTO f5(rowid,body) SELECT id,label||' database engine transaction' FROM t WHERE id<=1000;
INSERT INTO rt SELECT id,id*73%1000,id*73%1000+10,id*137%1000,id*137%1000+10 FROM t WHERE id<=1000;
COMMIT;PRAGMA wal_checkpoint(TRUNCATE);"""
    try: assert native.sqlite3_exec(handle, setup.encode(), None, None, None) == 0
    finally: assert native.sqlite3_close(handle) == 0
    command = ['dotnet', 'build', str(project/'PumaDB.SqlBench.csproj'), '-c', 'Release', '--nologo', '--disable-build-servers', '-m:1']
    with (folder/'build.log').open('x') as log:
        subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, check=True)
    harness = project/'bin/Release/net10.0'
    for file in (original/'benchmarks/PumaDB.SqlBench/bin/Release/net10.0').glob('*pumadb_vfs*'):
        shutil.copy2(file, harness/file.name)
    archives = {r: ROOT/'artifacts/performance'/n for r, n in [('baseline', 'm18-start'), ('current', 'm18-c6')]}
    proofs = {r: paired.validate(p) for r, p in archives.items()}
    copies, files = {}, {}
    for role, archive in archives.items():
        target = folder/role
        shutil.copytree(harness, target)
        for name in ('PumaDB.dll', 'PumaDB.pdb'): shutil.copy2(archive/'PumaDB.SqlBench'/name, target/name)
        copies[role] = target
        files.update(base.files_digest(p for p in target.iterdir() if p.is_file()))
    fixture_sha = base.digest(fixture)
    for runtime in ('untiered', 'default'):
        prefix = 'm18-c6-virtual-lifecycle-'+runtime
        path = ROOT/'benchmarks/results'/(prefix+'-manifest.json')
        assert not path.exists(), path
        report = dict(kind='m18-virtual-lifecycle', configuration=dict(runtime=runtime, repeats=2), startedUtc=base.now(),
            provenance=proofs, sources=base.files_digest([Path(__file__), code, original/'provenance.json']),
            files=files, fixture=dict(path=str(fixture.relative_to(ROOT)), sha256=fixture_sha, setup=setup,
                nativeLibrarySha256=base.digest(library)), runs=[],
            caveat='Supplemental 12 virtual SQL workloads on one native-generated image. Same lifecycle/hash-consumption loop, 250 prepares/eight executions, three warmups/seven alternating samples, two AB/BA observations. First prepare/first execution retained. Does not change the original 448 or substitute for full extension/lookup families.')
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
        subprocess.run(['python3', 'tools/report-m15-foundations.py', '--prefix', prefix, '--title', 'M18 complete virtual lifecycle ('+runtime+')',
            '--overview', 'performance-m18-preparation-execution.md'], cwd=ROOT, check=True)
    for file, sha in files.items(): assert base.digest(ROOT/file) == sha
    for role, archive in archives.items(): assert paired.validate(archive) == proofs[role]


if __name__ == '__main__': main()
