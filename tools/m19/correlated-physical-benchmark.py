#!/usr/bin/env python3
"""Measure physical correlated automatic indexes with the unchanged M8 timing/checksum loop and a separately pinned native fixture."""
import argparse
import ctypes
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import shutil
import subprocess
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('paired', ROOT / 'tools/run-m15-foundations.py')
paired = importlib.util.module_from_spec(spec)
spec.loader.exec_module(paired)
digest = lambda path: hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline', required=True)
    parser.add_argument('--current', required=True)
    parser.add_argument('--prefix', required=True)
    args = parser.parse_args()
    archives = {role: ROOT / getattr(args, role) for role in ('baseline', 'current')}
    proofs = {role: paired.validate(folder) for role, folder in archives.items()}
    work = ROOT / 'artifacts/performance' / args.prefix
    work.mkdir(exist_ok=False)
    project = work / 'source'
    project.mkdir()
    original = ROOT / 'benchmarks/PumaDB.SqlBench/QueryBench.cs'
    source = original.read_text()
    start = source.index('    private static readonly Case[] Cases =')
    end = source.index('    internal static void Run(', start)
    source = source[:start] + '''    private static readonly Case[] Cases =
    [
        new("correlated_scalar", "SELECT p.id,(SELECT payload FROM d WHERE d.k=p.k ORDER BY v) FROM p ORDER BY p.id",16),
        new("correlated_aggregate", "SELECT p.id,(SELECT sum(v) FROM d WHERE d.k=p.k) FROM p ORDER BY p.id",16),
        new("correlated_in", "SELECT p.id FROM p WHERE p.id IN(SELECT v FROM d WHERE d.k=p.k) ORDER BY p.id",16),
        new("correlated_exists", "SELECT p.id FROM p WHERE EXISTS(SELECT 1 FROM d WHERE d.k=p.k) ORDER BY p.id",16),
        new("single_probe_control", "SELECT p.id,(SELECT payload FROM d WHERE d.k=p.k ORDER BY v) FROM p WHERE p.id=1",64),
        new("not_indexed_control", "SELECT p.id,(SELECT sum(v) FROM d NOT INDEXED WHERE d.k=p.k) FROM p ORDER BY p.id",8),
        new("declared_equality_control", "SELECT p.id,(SELECT sum(v) FROM indexed WHERE indexed.k=p.k) FROM p ORDER BY p.id",32),
        new("point_control", "SELECT k,v FROM d WHERE id=17",256)
    ];

''' + source[end:]
    source = source.replace('kind = "paired-m8-queries"', 'kind = "m19-correlated-physical-supplement"')
    source = source.replace('Run(string root, string output)', 'Run(string root, string output, string preparedSeed)')
    source = source.replace('Check(NativeQuery.Fixture(seed));', 'File.Copy(preparedSeed, seed);')
    source = source.replace('version = "m8-queries-v1", rows = 2048, secondaryRows = 64',
        'version = "m19-correlated-physical-v1", rows = 256, secondaryRows = 66')
    (project / 'QueryBench.cs').write_text(source)
    (project / 'Program.cs').write_text('''using System.Runtime.InteropServices;
NativeLibrary.SetDllImportResolver(typeof(QueryBench).Assembly, (name, assembly, path) =>
    name == "pumadb_query_bench" ? NativeLibrary.Load(Path.Combine(args[0], "artifacts/native/query/libpumadb_query_bench.dylib")) : 0);
QueryBench.Run(args[0], args[1], args[2]);
''')
    reference = archives['baseline'] / 'PumaDB.SqlBench/PumaDB.dll'
    (project / 'CorrelatedPhysicalBench.csproj').write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup>
  <ItemGroup><Reference Include="PumaDB"><HintPath>{escape(str(reference))}</HintPath></Reference></ItemGroup>
</Project>
''')
    manifest = ROOT / 'benchmarks/results' / (args.prefix + '-manifest.json')
    assert not manifest.exists()
    report = dict(kind='m19-correlated-physical-supplement', configuration=dict(vars(args), repeats=2),
        startedUtc=paired.baseline.now(), provenance=proofs, scriptSha256=digest(Path(__file__)),
        originalHarnessSha256=digest(original), sourceFiles={p.name: digest(p) for p in project.iterdir()}, runs=[],
        caveat='Eight supplemental SQL identities / sixteen prepare-execute measurements, never added to 448. Native-created 256-row physical input, 66 probes, and a separately indexed control copy. Original M8 held WAL/NORMAL read transaction, 128 cache pages, no mmap, one worker; timing, typed multiset checksum, row-count consumption and reset loop unchanged. Three warmups, seven alternating samples, two reversed AB/BA process pairs, untiered .NET. Only case definitions, fixture construction/metadata and report kind change.')
    fixture_sql = """
PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;PRAGMA page_size=4096;
CREATE TABLE p(id INTEGER PRIMARY KEY,k INT);
CREATE TABLE d(id INTEGER PRIMARY KEY,k INT,v INT,payload TEXT);
WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<256)
INSERT INTO d SELECT x,x%16,x,printf('%0200d',x) FROM n;
WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<64)
INSERT INTO p SELECT x,x%16 FROM n;
INSERT INTO p(k) VALUES(NULL),(999);
CREATE TABLE indexed(id INTEGER PRIMARY KEY,k INT,v INT,payload TEXT);
INSERT INTO indexed SELECT * FROM d;CREATE INDEX indexed_k ON indexed(k);
ANALYZE;UPDATE sqlite_stat1 SET stat='10000' WHERE tbl='p';ANALYZE sqlite_master;
PRAGMA wal_checkpoint(TRUNCATE);
"""
    library = ROOT / 'artifacts/native/query/libpumadb_query_bench.dylib'
    native = ctypes.CDLL(str(library))
    native.sqlite3_open.argtypes = [ctypes.c_char_p, ctypes.POINTER(ctypes.c_void_p)]
    native.sqlite3_open.restype = ctypes.c_int
    native.sqlite3_exec.argtypes = [ctypes.c_void_p, ctypes.c_char_p, ctypes.c_void_p, ctypes.c_void_p, ctypes.c_void_p]
    native.sqlite3_exec.restype = ctypes.c_int
    native.sqlite3_errmsg.argtypes = [ctypes.c_void_p]
    native.sqlite3_errmsg.restype = ctypes.c_char_p
    native.sqlite3_close.argtypes = [ctypes.c_void_p]
    native.sqlite3_close.restype = ctypes.c_int
    seed = work / 'seed.db'
    connection = ctypes.c_void_p()
    assert native.sqlite3_open(str(seed).encode(), ctypes.byref(connection)) == 0
    try:
        assert native.sqlite3_exec(connection, fixture_sql.encode(), None, None, None) == 0, native.sqlite3_errmsg(connection)
    finally:
        assert native.sqlite3_close(connection) == 0
    assert not Path(str(seed) + '-wal').exists()
    report['fixture'] = dict(sql=fixture_sql, sqlSha256=hashlib.sha256(fixture_sql.encode()).hexdigest(),
        database=str(seed.relative_to(ROOT)), databaseSha256=digest(seed), nativeLibrarySha256=digest(library),
        nativeProfile=json.loads((ROOT / 'artifacts/native/query/metadata.json').read_text()))


    def write():
        manifest.write_text(json.dumps(report, indent=2) + '\n')

    write()
    with (work / 'build.log').open('x') as log:
        subprocess.run(['dotnet', 'build', str(project / 'CorrelatedPhysicalBench.csproj'), '-c', 'Release'],
            cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, check=True)
    output = project / 'bin/Release/net10.0'
    harness = digest(output / 'CorrelatedPhysicalBench.dll')
    for role, archive in archives.items():
        shutil.copytree(output, work / role)
        shutil.copy2(archive / 'PumaDB.SqlBench/PumaDB.dll', work / role / 'PumaDB.dll')
        for library in (archive / 'PumaDB.SqlBench').glob('*.dylib'):
            shutil.copy2(library, work / role / library.name)
        assert digest(work / role / 'PumaDB.dll') == proofs[role]['engineSha256']
    report['nativeDependencies'] = {role: {p.name: digest(p) for p in (work / role).glob('*.dylib')}
        for role in archives}
    env = {k: v for k, v in os.environ.items() if not k.startswith(('PUMADB_', 'DOTNET_Tiered'))}
    env['DOTNET_TieredCompilation'] = '0'
    for repeat in (1, 2):
        for role in ('baseline', 'current') if repeat == 1 else ('current', 'baseline'):
            stem = f'{args.prefix}-{role}-{repeat}'
            destination = ROOT / 'benchmarks/results' / (stem + '.json')
            assert not destination.exists()
            command = ['dotnet', str(work / role / 'CorrelatedPhysicalBench.dll'), str(ROOT), str(destination), str(seed)]
            with (work / (stem + '.log')).open('x') as log:
                subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
            data = json.loads(destination.read_text())
            assert data['managedAssemblySha256'] == proofs[role]['engineSha256'] and len(data['measurements']) == 16
            for row in data['measurements']:
                assert row.get('status') == 'measured' and row.get('error') is None
            report['runs'].append(dict(family='correlated-physical', role=role, repeat=repeat, command=command,
                engineSha256=proofs[role]['engineSha256'], harnessSha256=harness,
                reports=[dict(family='correlated-physical', path=str(destination.relative_to(ROOT)), sha256=digest(destination))]))
            write()
            print(stem, 'complete', flush=True)
    for role, archive in archives.items():
        assert paired.validate(archive) == proofs[role]
    report['completedUtc'] = paired.baseline.now()
    write()


if __name__ == '__main__':
    main()
