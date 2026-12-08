#!/usr/bin/env python3
"""Pair pathological pattern and full spill fixtures; separate from the 448.

The original M8 timer, warmups, alternating order and typed result checks are
unchanged. Only the case list, identical prepared image and memory budget differ.
Build finishes before any timing begins; run this with no tests/builds in flight.
"""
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
digest = lambda p: hashlib.sha256(p.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline', required=True)
    parser.add_argument('--current', required=True)
    parser.add_argument('--prefix', required=True)
    args = parser.parse_args()
    archives = {role: ROOT / getattr(args, role) for role in ('baseline', 'current')}
    proofs = {role: paired.validate(path, allow_test_observer_drift=True) for role, path in archives.items()}
    work = ROOT / 'artifacts/performance' / args.prefix
    work.mkdir(exist_ok=False)
    project = work / 'source'; project.mkdir()
    original = ROOT / 'benchmarks/PumaDB.SqlBench/QueryBench.cs'
    source = original.read_text()
    start = source.index('    private static readonly Case[] Cases =')
    end = source.index('    internal static void Run(', start)
    source = source[:start] + '''    private static readonly Case[] Cases =
    [
        new("original_glob_backtracking", "SELECT 'aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaz' GLOB '*a*a*a*a*a*a*a*a*y'", 2),
        new("like_backtracking_control", "SELECT 'aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaz' LIKE '%a%a%a%a%a%a%a%a%y'", 2),
        new("glob_fast_control", "SELECT 'alphabet' GLOB 'alpha*'", 4096),
        new("like_fast_control", "SELECT 'ALPHABET' LIKE 'alpha%'", 4096),
        new("status_full_75000_row_sort", "SELECT b FROM spill ORDER BY b", 1),
        new("point_control", "SELECT b FROM spill WHERE rowid=1", 2048)
    ];

''' + source[end:]
    source = source.replace('Run(string root, string output)', 'Run(string root, string output, string preparedSeed)')
    source = source.replace('Check(NativeQuery.Fixture(seed));', 'File.Copy(preparedSeed, seed);')
    source = source.replace('new() { Storage = new() { Durability = Durability.Normal,',
                            'new() { QueryMemoryBytes = 1048576, Storage = new() { Durability = Durability.Normal,')
    source = source.replace('kind = "paired-m8-queries"', 'kind = "m19-builtin-safety-supplement"')
    source = source.replace('version = "m8-queries-v1", rows = 2048, secondaryRows = 64',
                            'version = "m19-builtin-safety-v1", rows = 75000, queryMemoryBytes = 1048576')
    (project / 'QueryBench.cs').write_text(source)
    (project / 'Program.cs').write_text('''using System.Runtime.InteropServices;
NativeLibrary.SetDllImportResolver(typeof(QueryBench).Assembly, (name, assembly, path) =>
    name == "pumadb_query_bench" ? NativeLibrary.Load(Path.Combine(args[0], "artifacts/native/query/libpumadb_query_bench.dylib")) : 0);
QueryBench.Run(args[0], args[1], args[2]);
''')
    reference = archives['baseline'] / 'PumaDB.SqlBench/PumaDB.dll'
    (project / 'BuiltinSafetyBench.csproj').write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup>
  <ItemGroup><Reference Include="PumaDB"><HintPath>{escape(str(reference))}</HintPath></Reference></ItemGroup>
</Project>
''')
    seed = work / 'seed.db'
    native = ctypes.CDLL(str(ROOT / 'artifacts/native/enabled/libsqlite3.dylib'))
    native.sqlite3_open.argtypes = [ctypes.c_char_p, ctypes.POINTER(ctypes.c_void_p)]
    native.sqlite3_exec.argtypes = [ctypes.c_void_p, ctypes.c_char_p, ctypes.c_void_p, ctypes.c_void_p, ctypes.c_void_p]
    native.sqlite3_close.argtypes = [ctypes.c_void_p]
    handle = ctypes.c_void_p()
    assert native.sqlite3_open(str(seed).encode(), ctypes.byref(handle)) == 0
    try:
        sql = b'''PRAGMA page_size=4096;PRAGMA journal_mode=WAL;CREATE TABLE spill(b);
WITH RECURSIVE c(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<75000)
INSERT INTO spill SELECT hex(randomblob(50)) FROM c;'''
        assert native.sqlite3_exec(handle, sql, None, None, None) == 0
    finally:
        assert native.sqlite3_close(handle) == 0
    output = work / 'build'
    with (work / 'build.log').open('x') as log:
        subprocess.run(['dotnet', 'build', str(project), '-c', 'Release', '-o', str(output)],
                       cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, check=True)
    harness = digest(output / 'BuiltinSafetyBench.dll')
    for role, archive in archives.items():
        shutil.copytree(output, work / role)
        shutil.copy2(archive / 'PumaDB.SqlBench/PumaDB.dll', work / role / 'PumaDB.dll')
        for library in (archive / 'PumaDB.SqlBench').glob('*.dylib'):
            shutil.copy2(library, work / role / library.name)
        assert digest(work / role / 'PumaDB.dll') == proofs[role]['engineSha256']
    manifest = ROOT / 'benchmarks/results' / (args.prefix + '-manifest.json')
    assert not manifest.exists()
    report = dict(kind='m19-builtin-safety-supplement', configuration=dict(vars(args), repeats=2),
        startedUtc=paired.baseline.now(), provenance=proofs, runs=[],
        sources={str(p.relative_to(ROOT)): digest(p) for p in [Path(__file__), original, *project.iterdir()] if p.is_file()},
        fixture=dict(path=str(seed.relative_to(ROOT)), sha256=digest(seed), rows=75000, queryMemoryBytes=1048576),
        boundary='12 supplemental prepare/execute observations; original LIKE/GLOB backtracking inputs and full status spill rows. Not part of the 448. No bridge/process setup is timed.')
    env = {k: v for k, v in os.environ.items() if not k.startswith(('PUMADB_', 'DOTNET_Tiered'))}
    env['DOTNET_TieredCompilation'] = '0'
    for repeat in (1, 2):
        for role in ('baseline', 'current') if repeat == 1 else ('current', 'baseline'):
            stem = f'{args.prefix}-{role}-{repeat}'
            destination = ROOT / 'benchmarks/results' / (stem + '.json')
            assert not destination.exists()
            command = ['dotnet', str(work / role / 'BuiltinSafetyBench.dll'), str(ROOT), str(destination), str(seed)]
            with (work / (stem + '.log')).open('x') as log:
                subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
            data = json.loads(destination.read_text())
            assert data['managedAssemblySha256'] == proofs[role]['engineSha256'] and len(data['measurements']) == 12
            assert all(r['status'] == 'measured' and r['error'] is None for r in data['measurements'])
            report['runs'].append(dict(family='builtin-safety', role=role, repeat=repeat, command=command,
                engineSha256=proofs[role]['engineSha256'], harnessSha256=harness,
                reports=[dict(family='builtin-safety', path=str(destination.relative_to(ROOT)), sha256=digest(destination))]))
            manifest.write_text(json.dumps(report, indent=2) + '\n')
            print(stem, 'complete', flush=True)
    for role, archive in archives.items():
        assert paired.validate(archive, allow_test_observer_drift=True) == proofs[role]
    assert digest(seed) == report['fixture']['sha256']
    report['completedUtc'] = paired.baseline.now()
    manifest.write_text(json.dumps(report, indent=2) + '\n')


if __name__ == '__main__':
    main()
