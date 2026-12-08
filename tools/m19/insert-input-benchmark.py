#!/usr/bin/env python3
"""Paired INSERT SELECT supplement using the existing maintenance timing loop."""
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


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline', required=True)
    parser.add_argument('--current', required=True)
    parser.add_argument('--prefix', required=True)
    parser.add_argument('--runtime', choices=['untiered', 'default'], default='untiered')
    args = parser.parse_args()
    archives = {role: ROOT / getattr(args, role) for role in ('baseline', 'current')}
    proofs = {role: paired.validate(folder) for role, folder in archives.items()}
    work = ROOT / 'artifacts/performance' / args.prefix
    work.mkdir(exist_ok=False)
    project = work / 'source'
    project.mkdir()
    original = ROOT / 'benchmarks/PumaDB.SqlBench/ParityMaintenanceBench.cs'
    source = original.read_text()
    start = source.index('    private static readonly Case[] Cases=')
    end = source.index('    internal static void Run(', start)
    source = source[:start] + '''    private static readonly Case[] Cases=
    [
        new("stream_resident","transfer",4096,4096,1024,16,false),
        new("stream_wide","transfer",4096,4096,10000,512,false),
        new("stream_indexed","transfer",4096,4096,10000,16,true),
        new("buffered_self","transfer",4096,4096,10000,512,false,10000),
        new("buffered_trigger","transfer",4096,4096,10000,512,false)
    ];
    private static string InsertSql(Case test)=>test.Name=="buffered_self"
        ?"INSERT INTO target(k,w) SELECT k+20000,w FROM target"
        :"INSERT INTO target(k,w) SELECT id,v FROM t";

''' + source[end:]
    needle = '"PRAGMA wal_checkpoint(TRUNCATE)");'
    assert source.count(needle) == 1
    source = source.replace(needle, '(test.Name=="buffered_trigger"?"CREATE TRIGGER buffer_input AFTER INSERT ON target BEGIN SELECT 1;END;":"")+' + needle)
    source = source.replace('else Exec(source,"INSERT INTO target SELECT * FROM t");', 'else Exec(source,InsertSql(test));')
    source = source.replace('else source.Execute("INSERT INTO target SELECT * FROM t");', 'else source.Execute(InsertSql(test));')
    source = source.replace(':"INSERT INTO target SELECT * FROM t inside explicit transaction",', ':InsertSql(test)+" inside explicit transaction",')
    source = source.replace('kind="parity-maintenance"', 'kind="m19-insert-input-supplement"')
    (project / 'ParityMaintenanceBench.cs').write_text(source)
    (project / 'Program.cs').write_text('''using System.Runtime.InteropServices;
NativeLibrary.SetDllImportResolver(typeof(ParityMaintenanceBench).Assembly, (name, assembly, path) =>
    name == "pumadb_parity_native" ? NativeLibrary.Load(Path.Combine(args[0], "artifacts/native/enabled/libsqlite3.dylib")) : 0);
ParityMaintenanceBench.Run(args[0], args[1]);
''')
    reference = archives['baseline'] / 'PumaDB.SqlBench/PumaDB.dll'
    (project / 'InsertInputBench.csproj').write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup>
  <ItemGroup><Reference Include="PumaDB"><HintPath>{escape(str(reference))}</HintPath></Reference></ItemGroup>
</Project>
''')
    manifest = ROOT / 'benchmarks/results' / (args.prefix + '-manifest.json')
    assert not manifest.exists()
    report = dict(kind='m19-insert-input-supplement', configuration=vars(args), provenance=proofs,
        scriptSha256=digest(Path(__file__)), originalHarnessSha256=digest(original),
        sourceFiles={p.name: digest(p) for p in project.iterdir()}, runs=[],
        caveat='Five supplemental identities, never added to the 448. Existing maintenance timing loop: fresh matched native seed copies, WAL/NORMAL, explicit transaction, three warmups and seven alternating samples, complete prepare/execute timed, final logical contents and integrity checked. Only case definitions and insert SQL change; self-read and trigger inputs retain the default query memory budget. Two AB/BA process pairs. No commit is timed; original NORMAL/FULL controls remain separate.')
    def write():
        manifest.write_text(json.dumps(report, indent=2) + '\n')
    write()
    with (work / 'build.log').open('x') as log:
        subprocess.run(['dotnet', 'build', str(project / 'InsertInputBench.csproj'), '-c', 'Release'],
            cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, check=True)
    output = project / 'bin/Release/net10.0'
    report['harnessSha256'] = digest(output / 'InsertInputBench.dll')
    for role, archive in archives.items():
        shutil.copytree(output, work / role)
        shutil.copy2(archive / 'PumaDB.SqlBench/PumaDB.dll', work / role / 'PumaDB.dll')
        for library in (archive / 'PumaDB.SqlBench').glob('*.dylib'):
            shutil.copy2(library, work / role / library.name)
        assert digest(work / role / 'PumaDB.dll') == proofs[role]['engineSha256']
    report['nativeDependencies'] = {role: {p.name: digest(p) for p in (work / role).glob('*.dylib')}
        for role in archives}
    env = {k: v for k, v in os.environ.items() if not k.startswith(('PUMADB_', 'DOTNET_Tiered'))}
    if args.runtime == 'untiered':
        env['DOTNET_TieredCompilation'] = '0'
    results = {}
    for repeat in (1, 2):
        for role in ('baseline', 'current') if repeat == 1 else ('current', 'baseline'):
            stem = f'{args.prefix}-{role}-{repeat}'
            destination = ROOT / 'benchmarks/results' / (stem + '.json')
            assert not destination.exists()
            with (work / (stem + '.log')).open('x') as log:
                subprocess.run(['dotnet', str(work / role / 'InsertInputBench.dll'), str(ROOT), str(destination)],
                    cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
            data = json.loads(destination.read_text())
            assert data['managedAssemblySha256'] == proofs[role]['engineSha256'] and len(data['measurements']) == 5
            for row in data['measurements']:
                assert row.get('status', 'measured') == 'measured' and row.get('error') is None
                results[role, repeat, row['workload']] = row
            report['runs'].append(dict(role=role, repeat=repeat, report=str(destination.relative_to(ROOT)), sha256=digest(destination)))
            write()
            print(stem, 'complete', flush=True)
    comparisons = []
    for name in [r['workload'] for r in data['measurements']]:
        before = [results['baseline', r, name] for r in (1, 2)]
        after = [results['current', r, name] for r in (1, 2)]
        comparisons.append(dict(workload=name, baselineSlowdown=[r['slowdown'] for r in before],
            slowdown=[r['slowdown'] for r in after],
            managedChangePercent=[100 * (c['managed']['elapsedMs'] / b['managed']['elapsedMs'] - 1) for b, c in zip(before, after)],
            baselineAllocatedBytes=[statistics.median(r['managed']['allocatedBytesPerRepeat']) for r in before],
            allocatedBytes=[statistics.median(r['managed']['allocatedBytesPerRepeat']) for r in after]))
    for role, archive in archives.items():
        assert paired.validate(archive) == proofs[role]
    report['comparisons'] = comparisons
    report['complete'] = True
    write()
    print(json.dumps(comparisons, indent=2))


if __name__ == '__main__':
    main()
