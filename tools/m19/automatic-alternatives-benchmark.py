#!/usr/bin/env python3
"""Measure automatic range alternatives and recursive join planning with the unchanged M8 timing loop."""
import argparse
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
        new("automatic_greater_range", "SELECT t.id,u.id FROM t,u WHERE t.k>u.k AND t.v=u.w",32),
        new("automatic_less_range", "SELECT t.id,u.id FROM t,u WHERE t.k<u.k AND t.v=u.w",32),
        new("declared_equality_control", "SELECT t.id,u.id FROM t,u WHERE t.k=u.k AND t.v=u.w",32),
        new("single_probe_range_control", "SELECT t.id,u.id FROM u CROSS JOIN t WHERE u.id=1 AND t.k>u.k AND t.v=u.w",32),
        new("forced_index_range_control", "SELECT t.id,u.id FROM u CROSS JOIN t INDEXED BY t_k_v WHERE t.k>u.k AND t.v=u.w",8),
        new("early_limit_range_control", "SELECT t.id,u.id FROM t,u WHERE t.k>u.k AND t.v=u.w LIMIT 1",32),
        new("recursive_join_lookup", "WITH RECURSIVE n(x) AS(SELECT id FROM t WHERE id=1 UNION ALL SELECT t.id FROM t JOIN n ON t.id=n.x+1 WHERE t.id<129) SELECT count(*) FROM n",16),
        new("point_control", "SELECT k,v FROM t WHERE id=17",256)
    ];

''' + source[end:]
    source = source.replace('kind = "paired-m8-queries"', 'kind = "m19-automatic-alternatives-supplement"')
    (project / 'QueryBench.cs').write_text(source)
    (project / 'Program.cs').write_text('''using System.Runtime.InteropServices;
NativeLibrary.SetDllImportResolver(typeof(QueryBench).Assembly, (name, assembly, path) =>
    name == "pumadb_query_bench" ? NativeLibrary.Load(Path.Combine(args[0], "artifacts/native/query/libpumadb_query_bench.dylib")) : 0);
QueryBench.Run(args[0], args[1]);
''')
    reference = archives['baseline'] / 'PumaDB.SqlBench/PumaDB.dll'
    (project / 'AutomaticAlternativeBench.csproj').write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup>
  <ItemGroup><Reference Include="PumaDB"><HintPath>{escape(str(reference))}</HintPath></Reference></ItemGroup>
</Project>
''')
    manifest = ROOT / 'benchmarks/results' / (args.prefix + '-manifest.json')
    assert not manifest.exists()
    report = dict(kind='m19-automatic-alternatives-supplement', configuration=dict(vars(args), repeats=2),
        startedUtc=paired.baseline.now(), provenance=proofs, scriptSha256=digest(Path(__file__)),
        originalHarnessSha256=digest(original), sourceFiles={p.name: digest(p) for p in project.iterdir()}, runs=[],
        caveat='Eight supplemental SQL identities, sixteen prepare/execute measurements; never added to the 448. Unchanged M8 native fixture: 2048/64 rows, WAL/NORMAL, held read transaction, 128 cache pages, no mmap, one worker. Identical timing/checksum loop, three warmups and seven alternating samples; two reversed AB/BA process pairs with untiered .NET. Original autoindex3 and companion tests independently validate declared-index dominance, range/skip-scan alternatives, full automatic builds, recursive current-row identity, typed keys/NULLs, collations, spill, reset, rebound parameters and rollback; this timing supplement exercises the existing 2048/64-row range and recursive-point fixtures, not the separate original STAT1 skip-scan population; this loop retains typed multiset checksum, complete row count, plans and reset validation. Only case definitions and report kind change.')

    def write():
        manifest.write_text(json.dumps(report, indent=2) + '\n')

    write()
    with (work / 'build.log').open('x') as log:
        subprocess.run(['dotnet', 'build', str(project / 'AutomaticAlternativeBench.csproj'), '-c', 'Release'],
            cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, check=True)
    output = project / 'bin/Release/net10.0'
    harness = digest(output / 'AutomaticAlternativeBench.dll')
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
            command = ['dotnet', str(work / role / 'AutomaticAlternativeBench.dll'), str(ROOT), str(destination)]
            with (work / (stem + '.log')).open('x') as log:
                subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
            data = json.loads(destination.read_text())
            assert data['managedAssemblySha256'] == proofs[role]['engineSha256'] and len(data['measurements']) == 16
            for row in data['measurements']:
                assert row.get('status') == 'measured' and row.get('error') is None
            report['runs'].append(dict(family='automatic-alternatives', role=role, repeat=repeat, command=command,
                engineSha256=proofs[role]['engineSha256'], harnessSha256=harness,
                reports=[dict(family='automatic-alternatives', path=str(destination.relative_to(ROOT)), sha256=digest(destination))]))
            write()
            print(stem, 'complete', flush=True)
    for role, archive in archives.items():
        assert paired.validate(archive) == proofs[role]
    report['completedUtc'] = paired.baseline.now()
    write()


if __name__ == '__main__':
    main()
