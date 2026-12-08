#!/usr/bin/env python3
"""Supplemental IN probes using the frozen M8 fixture and unchanged timing loop."""
import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import shutil
import statistics
import subprocess
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('paired', ROOT / 'tools/run-m15-foundations.py')
paired = importlib.util.module_from_spec(spec)
spec.loader.exec_module(paired)
digest = lambda path: hashlib.sha256(path.read_bytes()).hexdigest()

CASES = [
    ('rowid_small_outer', 'SELECT id,id IN (SELECT id FROM t) FROM u'),
    ('rowid_large_outer', 'SELECT id,id IN (SELECT id FROM u) FROM t'),
    ('index_small_outer', 'SELECT id,k IN (SELECT k FROM t) FROM u'),
    ('index_large_outer', 'SELECT id,k IN (SELECT k FROM u) FROM t'),
    ('unique_rhs_loop', 'SELECT id FROM t WHERE id IN (SELECT id FROM u)'),
    ('unindexed_control', 'SELECT id,w IN (SELECT v FROM t) FROM u'),
    ('expression_control', 'SELECT id,k IN (SELECT k+0 FROM t) FROM u'),
    ('distinct_limit_control', 'SELECT id,k IN (SELECT DISTINCT k FROM t ORDER BY k LIMIT 8) FROM u'),
]

LOOP_CASES = [
    ('aggregate_tuple_count', "SELECT id FROM t WHERE (k,label) IN (SELECT count(*)/4,'tag-16' FROM u)"),
    ('aggregate_tuple_min', "SELECT id FROM t WHERE (k,label) IN (SELECT min(k),'tag-00' FROM u)"),
    ('complete_physical_key', 'SELECT t.v FROM u CROSS JOIN t INDEXED BY t_k_v WHERE t.k=u.k AND t.v=(u.id*7919)%10007 AND t.id=u.id'),
    ('grouped_tuple_control', "SELECT id FROM t WHERE (k,label) IN (SELECT k,'tag-16' FROM u GROUP BY k)"),
]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline', required=True)
    parser.add_argument('--current', required=True)
    parser.add_argument('--prefix', required=True)
    parser.add_argument('--runtime', choices=['untiered', 'default'], default='untiered')
    parser.add_argument('--suite', choices=['membership', 'loops'], default='membership')
    parser.add_argument('--only', nargs='+', help='Separate isolated-control history; never pooled with the complete suite.')
    args = parser.parse_args()
    selected_cases = LOOP_CASES if args.suite == 'loops' else CASES
    if args.only:
        if not set(args.only) <= {name for name, _ in selected_cases}:
            parser.error('--only must name cases in the selected suite')
        selected_cases = [case for case in selected_cases if case[0] in args.only]
    archives = {role: ROOT / getattr(args, role) for role in ('baseline', 'current')}
    proofs = {role: paired.validate(folder) for role, folder in archives.items()}
    work = ROOT / 'artifacts/performance' / args.prefix
    work.mkdir(exist_ok=False)
    project = work / 'source'
    project.mkdir()
    original = ROOT / 'benchmarks/PumaDB.SqlBench/QueryBench.cs'
    source = original.read_text()
    a = source.index('    private static readonly Case[] Cases =')
    b = source.index('    internal static void Run(', a)
    cases = '    private static readonly Case[] Cases =\n    [\n' + ',\n'.join(
        '        new(' + json.dumps(name) + ', ' + json.dumps(sql) + ', 16)' for name, sql in selected_cases) + '\n    ];\n\n'
    source = source[:a] + cases + source[b:]
    source = source.replace('kind = "paired-m8-queries"', 'kind = "m19-in-index-supplement"')
    (project / 'QueryBench.cs').write_text(source)
    (project / 'Program.cs').write_text('''using System.Runtime.InteropServices;
NativeLibrary.SetDllImportResolver(typeof(QueryBench).Assembly, (name, assembly, path) =>
    name == "pumadb_query_bench" ? NativeLibrary.Load(Path.Combine(args[0], "artifacts/native/query/libpumadb_query_bench.dylib")) : 0);
QueryBench.Run(args[0], args[1]);
''')
    reference = archives['baseline'] / 'PumaDB.SqlBench/PumaDB.dll'
    (project / 'InIndexBench.csproj').write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup>
  <ItemGroup><Reference Include="PumaDB"><HintPath>{escape(str(reference))}</HintPath></Reference></ItemGroup>
</Project>
''')
    manifest = ROOT / 'benchmarks/results' / (args.prefix + '-manifest.json')
    assert not manifest.exists()
    report = dict(kind='m19-in-index-supplement', configuration=vars(args), provenance=proofs, cases=selected_cases,
        scriptSha256=digest(Path(__file__)), originalHarnessSha256=digest(original),
        sourceFiles={p.name: digest(p) for p in project.iterdir()}, runs=[],
        caveat=f'{len(selected_cases)*2} supplemental prepare/execute identities, never added to the 448. Original M8 native/managed timing, typed result consumption, 2048/64-row fixture, three warmups and seven alternating samples retained. Two AB/BA process pairs. First execution is separately recorded; only the case list and report kind change.')
    def write():
        manifest.write_text(json.dumps(report, indent=2) + '\n')
    write()
    with (work / 'build.log').open('x') as log:
        subprocess.run(['dotnet', 'build', str(project / 'InIndexBench.csproj'), '-c', 'Release'],
                       cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, check=True)
    output = project / 'bin/Release/net10.0'
    report['harnessSha256'] = digest(output / 'InIndexBench.dll')
    for role, archive in archives.items():
        shutil.copytree(output, work / role)
        shutil.copy2(archive / 'PumaDB.SqlBench/PumaDB.dll', work / role / 'PumaDB.dll')
        # A direct assembly reference does not transitively copy the product's
        # native VFS. Use the matching frozen dependency, not a local rebuild.
        for library in (archive / 'PumaDB.SqlBench').glob('*.dylib'):
            shutil.copy2(library, work / role / library.name)
        assert digest(work / role / 'PumaDB.dll') == proofs[role]['engineSha256']
    report['nativeDependencies'] = {role: {p.name: digest(p) for p in (work / role).glob('*.dylib')}
                                    for role in archives}
    env = {k: v for k, v in os.environ.items() if not k.startswith(('PUMADB_', 'DOTNET_Tiered'))}
    if args.runtime == 'untiered':
        env['DOTNET_TieredCompilation'] = '0'
    env['PUMADB_M17_FIRST_EXECUTION'] = '1'
    results = {}
    for repeat in (1, 2):
        for role in ('baseline', 'current') if repeat == 1 else ('current', 'baseline'):
            stem = f'{args.prefix}-{role}-{repeat}'
            destination = ROOT / 'benchmarks/results' / (stem + '.json')
            assert not destination.exists()
            with (work / (stem + '.log')).open('x') as log:
                subprocess.run(['dotnet', str(work / role / 'InIndexBench.dll'), str(ROOT), str(destination)],
                               cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
            data = json.loads(destination.read_text())
            assert data['managedAssemblySha256'] == proofs[role]['engineSha256']
            assert len(data['measurements']) == len(selected_cases) * 2
            for row in data['measurements']:
                assert row['status'] == 'measured' and row['error'] is None
                results[role, repeat, row['workload'], row['phase']] = row
            report['runs'].append(dict(role=role, repeat=repeat, report=str(destination.relative_to(ROOT)), sha256=digest(destination)))
            write()
            print(stem, 'complete', flush=True)
    comparisons = []
    for name, sql in selected_cases:
        for phase in ('prepare', 'execute'):
            before = [results['baseline', r, name, phase] for r in (1, 2)]
            after = [results['current', r, name, phase] for r in (1, 2)]
            for row in before + after:
                for key in ('sql', 'expectedRows', 'expectedHash', 'operationsPerRepeat', 'nativePlan'):
                    assert row[key] == before[0][key], key
            allocation = lambda row: statistics.median(row['managed']['allocatedBytesPerRepeat']) / row['operationsPerRepeat']
            comparisons.append(dict(workload=name, phase=phase, baselineSlowdown=[r['slowdown'] for r in before],
                slowdown=[r['slowdown'] for r in after],
                managedChangePercent=[100 * (c['managed']['elapsedMs'] / b['managed']['elapsedMs'] - 1) for b, c in zip(before, after)],
                baselineAllocatedBytes=[allocation(r) for r in before], allocatedBytes=[allocation(r) for r in after]))
    for role, archive in archives.items():
        assert paired.validate(archive) == proofs[role]
    report['comparisons'] = comparisons
    report['complete'] = True
    write()
    print(json.dumps(comparisons, indent=2))


if __name__ == '__main__':
    main()
