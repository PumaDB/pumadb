#!/usr/bin/env python3
"""Measure bound partial indexes with the unchanged M8 timing/checksum loop and a separately pinned native fixture."""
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
        new("bound_subset", "SELECT x,payload FROM t WHERE y=?1 ORDER BY x",16),
        new("bound_subset_rebind", "SELECT x,payload FROM t WHERE y=?1 ORDER BY x",16),
        new("commuted_subset", "SELECT x,payload FROM t WHERE ?1=y ORDER BY x",16),
        new("literal_control", "SELECT x,payload FROM t WHERE y=45 ORDER BY x",16),
        new("unmatched_control", "SELECT x,payload FROM t WHERE y=?1+1 ORDER BY x",8),
        new("declared_equality_control", "SELECT x,payload FROM indexed WHERE y=?1 ORDER BY x",16),
        new("text_control", "SELECT x,payload FROM t WHERE y=CAST(?1 AS TEXT) ORDER BY x",8),
        new("point_control", "SELECT y,payload FROM t WHERE x=17",256)
    ];

''' + source[end:]
    source = source.replace('kind = "paired-m8-queries"', 'kind = "m19-bound-partial-supplement"')
    source = source.replace('Run(string root, string output)', 'Run(string root, string output, string preparedSeed)')
    source = source.replace('Check(NativeQuery.Fixture(seed));', 'File.Copy(preparedSeed, seed);')
    source = source.replace('version = "m8-queries-v1", rows = 2048, secondaryRows = 64',
        'version = "m19-bound-partial-v1", rows = 4098, secondaryRows = 4098')
    source = source.replace('    private sealed record Case', '    private static bool _rebind;\n    private sealed record Case')
    source = source.replace('Check(NativeQuery.Prepare(native, test.Sql), native);',
        '_rebind=test.Name.EndsWith("_rebind",StringComparison.Ordinal);NativeQuery.Rebind(_rebind?1:0);\n                    Check(NativeQuery.Prepare(native, test.Sql), native);')
    source = source.replace('IReadOnlyList<QueryPlanEntry>? managedPlan=',
        'if(statement is {ParameterCount:>0})Check((int)statement.Bind(1,45L));\n                    IReadOnlyList<QueryPlanEntry>? managedPlan=')
    source = source.replace('            ResultCode code;\n',
        '            if(_rebind)Check((int)statement.Bind(1,45L));\n            ResultCode code;\n')
    source = source.replace('        private const string Library = "pumadb_query_bench";',
        '        private const string Library = "pumadb_query_bench";\n        [LibraryImport(Library, EntryPoint = "pumadb_query_rebind")] internal static partial void Rebind(int enabled);')
    (project / 'QueryBench.cs').write_text(source)
    (project / 'Program.cs').write_text('''using System.Runtime.InteropServices;
NativeLibrary.SetDllImportResolver(typeof(QueryBench).Assembly, (name, assembly, path) =>
    name == "pumadb_query_bench" ? NativeLibrary.Load(Path.Combine(args[0], "artifacts/native/query/libpumadb_query_bench.dylib")) : 0);
QueryBench.Run(args[0], args[1], args[2]);
''')
    reference = archives['baseline'] / 'PumaDB.SqlBench/PumaDB.dll'
    (project / 'BoundPartialBench.csproj').write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup>
  <ItemGroup><Reference Include="PumaDB"><HintPath>{escape(str(reference))}</HintPath></Reference></ItemGroup>
</Project>
''')
    manifest = ROOT / 'benchmarks/results' / (args.prefix + '-manifest.json')
    assert not manifest.exists()
    report = dict(kind='m19-bound-partial-supplement', configuration=dict(vars(args), repeats=2),
        startedUtc=paired.baseline.now(), provenance=proofs, scriptSha256=digest(Path(__file__)),
        originalHarnessSha256=digest(original), sourceFiles={p.name: digest(p) for p in project.iterdir()}, runs=[],
        caveat='Eight supplemental SQL identities / sixteen prepare-execute measurements, never added to 448. Native-created 4098-row input with 16 partial members, text/NULL controls and a separately indexed copy. Fixed INTEGER 45 bindings are applied before plan extraction and validation; the explicitly named rebind case binds inside every timed execution in both engines. Prepare-only keeps the original unbound prepare/finalize contract. Original M8 held WAL/NORMAL read transaction, 128 cache pages, no mmap, one worker; timing, typed multiset checksum, row-count consumption and reset loop unchanged. Three warmups, seven alternating samples, two reversed AB/BA process pairs, untiered .NET. Case definitions, fixture construction/metadata, binding setup, explicit rebind control and report kind differ; original M8 row/checksum and timing loops remain.')
    fixture_sql = """
PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;PRAGMA page_size=4096;
CREATE TABLE t(x INTEGER PRIMARY KEY,y,payload TEXT);
WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<4096)
INSERT INTO t SELECT i,CASE WHEN i%256=0 THEN 45 ELSE i%37 END,printf('%080d',i) FROM n;
INSERT INTO t VALUES(4097,'45','text'),(4098,NULL,'null');
CREATE INDEX partial_x ON t(x) WHERE y=45;
CREATE TABLE indexed(x INTEGER PRIMARY KEY,y,payload TEXT);
INSERT INTO indexed SELECT * FROM t;CREATE INDEX indexed_y ON indexed(y);
ANALYZE;PRAGMA wal_checkpoint(TRUNCATE);
"""
    native_root = work / 'native-root'
    library = native_root / 'artifacts/native/query/libpumadb_query_bench.dylib'
    library.parent.mkdir(parents=True)
    original_c = native_root / 'tools/native/query-benchmark.c'
    original_c.parent.mkdir(parents=True)
    shutil.copy2(ROOT / 'tools/native/query-benchmark.c', original_c)
    profile = json.loads((ROOT / 'artifacts/native/query/metadata.json').read_text())
    wrapper = ROOT / 'tools/m19/bound-partial-benchmark.c'
    command = ['clang', *profile['flags'], str(wrapper), '-o', str(library)]
    with (work / 'native-build.log').open('x') as log:
        subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, check=True)
    report['nativeWrapper'] = dict(path=str(wrapper.relative_to(ROOT)),sha256=digest(wrapper),
        originalHelperSha256=digest(original_c),amalgamationSha256=digest(ROOT / 'vendor/sqlite/amalgamation/sqlite3.c'),
        command=command,librarySha256=digest(library),profile=profile)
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
        subprocess.run(['dotnet', 'build', str(project / 'BoundPartialBench.csproj'), '-c', 'Release'],
            cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, check=True)
    output = project / 'bin/Release/net10.0'
    harness = digest(output / 'BoundPartialBench.dll')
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
            command = ['dotnet', str(work / role / 'BoundPartialBench.dll'), str(native_root), str(destination), str(seed)]
            with (work / (stem + '.log')).open('x') as log:
                subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
            data = json.loads(destination.read_text())
            assert data['managedAssemblySha256'] == proofs[role]['engineSha256'] and len(data['measurements']) == 16
            for row in data['measurements']:
                assert row.get('status') == 'measured' and row.get('error') is None
            report['runs'].append(dict(family='bound-partial', role=role, repeat=repeat, command=command,
                engineSha256=proofs[role]['engineSha256'], harnessSha256=harness,
                reports=[dict(family='bound-partial', path=str(destination.relative_to(ROOT)), sha256=digest(destination))]))
            write()
            print(stem, 'complete', flush=True)
    for role, archive in archives.items():
        assert paired.validate(archive) == proofs[role]
    report['completedUtc'] = paired.baseline.now()
    write()


if __name__ == '__main__':
    main()
