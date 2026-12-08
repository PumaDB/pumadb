#!/usr/bin/env python3
"""Measure planner hints and partial ordering with the unchanged M8 timing/checksum loop and a separately pinned native fixture."""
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
        new("bound_zero", "SELECT * FROM t1 JOIN t2 ON t1.b=t2.x WHERE t1.a=5 AND t2.y=?1",128),
        new("bound_zero_rebind", "SELECT * FROM t1 JOIN t2 ON t1.b=t2.x WHERE t1.a=5 AND t2.y=?1",128),
        new("literal_zero_control", "SELECT * FROM t1 JOIN t2 ON t1.b=t2.x WHERE t1.a=5 AND t2.y=0",128),
        new("hinted_equality", "SELECT a,b,payload FROM h WHERE likelihood(a=7,0.014) AND b BETWEEN 0 AND 4096",32),
        new("ordinary_equality_control", "SELECT a,b,payload FROM h WHERE a=7 AND b BETWEEN 0 AND 4096",32),
        new("hinted_likely", "SELECT a,b,payload FROM h WHERE unlikely(a=7)",32),
        new("partial_two_full", "SELECT * FROM ordered ORDER BY a,b,+c",16),
        new("partial_one_full", "SELECT * FROM ordered ORDER BY a,+b,+c",16),
        new("partial_two_limit", "SELECT * FROM ordered ORDER BY a,b,+c LIMIT 3 OFFSET 1",128),
        new("full_topk_control", "SELECT * FROM ordered ORDER BY a,+b,+c LIMIT 3",32),
        new("range_control", "SELECT a,b,payload FROM h WHERE b BETWEEN 100 AND 110",128),
        new("point_control", "SELECT a,b,payload FROM h WHERE rowid=17",256)
    ];

''' + source[end:]
    source = source.replace('kind = "paired-m8-queries"', 'kind = "m19-planner-hints-supplement"')
    source = source.replace('Run(string root, string output)', 'Run(string root, string output, string preparedSeed)')
    source = source.replace('Check(NativeQuery.Fixture(seed));', 'File.Copy(preparedSeed, seed);')
    source = source.replace('version = "m8-queries-v1", rows = 2048, secondaryRows = 64',
        'version = "m19-planner-hints-v1", rows = 4096, secondaryRows = 512')
    source = source.replace('    private sealed record Case', '    private static bool _rebind;\n    private sealed record Case')
    source = source.replace('Check(NativeQuery.Prepare(native, test.Sql), native);',
        '_rebind=test.Name.EndsWith("_rebind",StringComparison.Ordinal);NativeQuery.Rebind(_rebind?1:0);\n                    Check(NativeQuery.Prepare(native, test.Sql), native);')
    source = source.replace('IReadOnlyList<QueryPlanEntry>? managedPlan=',
        'if(statement is {ParameterCount:>0})Check((int)statement.Bind(1,0L));\n                    IReadOnlyList<QueryPlanEntry>? managedPlan=')
    source = source.replace('                    foreach (bool prepareOnly in new[] { true, false })',
        '                    managedPlan=statement?.GetQueryPlan();\n                    foreach (bool prepareOnly in new[] { true, false })')
    source = source.replace('            ResultCode code;\n',
        '            if(_rebind)Check((int)statement.Bind(1,0L));\n            ResultCode code;\n')
    source = source.replace('        private const string Library = "pumadb_query_bench";',
        '        private const string Library = "pumadb_query_bench";\n        [LibraryImport(Library, EntryPoint = "pumadb_query_rebind")] internal static partial void Rebind(int enabled);')
    (project / 'QueryBench.cs').write_text(source)
    (project / 'Program.cs').write_text('''using System.Runtime.InteropServices;
NativeLibrary.SetDllImportResolver(typeof(QueryBench).Assembly, (name, assembly, path) =>
    name == "pumadb_query_bench" ? NativeLibrary.Load(Path.Combine(args[0], "artifacts/native/query/libpumadb_query_bench.dylib")) : 0);
QueryBench.Run(args[0], args[1], args[2]);
''')
    reference = archives['baseline'] / 'PumaDB.SqlBench/PumaDB.dll'
    (project / 'PlannerHintsBench.csproj').write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup>
  <ItemGroup><Reference Include="PumaDB"><HintPath>{escape(str(reference))}</HintPath></Reference></ItemGroup>
</Project>
''')
    manifest = ROOT / 'benchmarks/results' / (args.prefix + '-manifest.json')
    assert not manifest.exists()
    report = dict(kind='m19-planner-hints-supplement', configuration=dict(vars(args), repeats=2),
        startedUtc=paired.baseline.now(), provenance=proofs, scriptSha256=digest(Path(__file__)),
        originalHarnessSha256=digest(original), sourceFiles={p.name: digest(p) for p in project.iterdir()}, runs=[],
        caveat='Twelve supplemental SQL identities / twenty-four prepare-execute measurements, never added to 448. Native-created original eqp2 population (1000 and 60 rows), a 4096-row indexed hint input, and a 512-row partial-sort input. Fixed INTEGER zero bindings precede validation; managed plans are refreshed after validation triggers any bound-sensitive reprepare; only the named rebind case binds inside every timed execution in both engines. Prepare-only retains unbound prepare/finalize. Original M8 held WAL/NORMAL, 128 cache pages, no mmap, one worker; unchanged timing, typed multiset checksum, row-count consumption and reset loop. Three warmups, seven alternating samples, two reversed AB/BA process pairs, untiered .NET. Generated case list, fixture, explicit binding setup, report metadata and the hashed native binding shim are the only harness adaptations.')
    fixture_sql = """
PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;PRAGMA page_size=4096;
CREATE TABLE t1(a INT,b INT);CREATE TABLE t2(x INT,y INT);
CREATE INDEX t1_a ON t1(a);CREATE INDEX t1_b ON t1(b);CREATE INDEX t2_x ON t2(x);
WITH s(i) AS(SELECT 0 UNION ALL SELECT i+1 FROM s WHERE i<999) INSERT INTO t1 SELECT i%33,i FROM s;
WITH s(i) AS(SELECT 0 UNION ALL SELECT i+1 FROM s WHERE i<59) INSERT INTO t2 SELECT i,i%3 FROM s;
CREATE TABLE ordered(a,b,c,d);CREATE INDEX ordered_abc ON ordered(a,b,c);
WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<512)
INSERT INTO ordered SELECT CASE WHEN i%31=0 THEN NULL ELSE (i-1)/16 END,(i-1)%4,512-i,printf('%080d',i) FROM n;
ANALYZE;
CREATE TABLE h(a,b,payload TEXT);CREATE INDEX ha ON h(a);CREATE INDEX hb ON h(b);
WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<4096)
INSERT INTO h SELECT i%256,i,printf('%080d',i) FROM n;
PRAGMA wal_checkpoint(TRUNCATE);
"""
    native_root = work / 'native-root'
    library = native_root / 'artifacts/native/query/libpumadb_query_bench.dylib'
    library.parent.mkdir(parents=True)
    original_c = native_root / 'tools/native/query-benchmark.c'
    original_c.parent.mkdir(parents=True)
    shutil.copy2(ROOT / 'tools/native/query-benchmark.c', original_c)
    profile = json.loads((ROOT / 'artifacts/native/query/metadata.json').read_text())
    wrapper = ROOT / 'tools/m19/planner-hints-benchmark.c'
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
        subprocess.run(['dotnet', 'build', str(project / 'PlannerHintsBench.csproj'), '-c', 'Release'],
            cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, check=True)
    output = project / 'bin/Release/net10.0'
    harness = digest(output / 'PlannerHintsBench.dll')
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
            command = ['dotnet', str(work / role / 'PlannerHintsBench.dll'), str(native_root), str(destination), str(seed)]
            with (work / (stem + '.log')).open('x') as log:
                subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
            data = json.loads(destination.read_text())
            assert data['managedAssemblySha256'] == proofs[role]['engineSha256'] and len(data['measurements']) == 24
            for row in data['measurements']:
                assert row.get('status') == 'measured' and row.get('error') is None
            report['runs'].append(dict(family='planner-hints', role=role, repeat=repeat, command=command,
                engineSha256=proofs[role]['engineSha256'], harnessSha256=harness,
                reports=[dict(family='planner-hints', path=str(destination.relative_to(ROOT)), sha256=digest(destination))]))
            write()
            print(stem, 'complete', flush=True)
    for role, archive in archives.items():
        assert paired.validate(archive) == proofs[role]
    report['completedUtc'] = paired.baseline.now()
    write()


if __name__ == '__main__':
    main()
