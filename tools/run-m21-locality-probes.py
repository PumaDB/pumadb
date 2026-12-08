#!/usr/bin/env python3
"""Preserved M21 locality consumers, isolated budget ladders and work attribution."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--baseline', required=True)
    p.add_argument('--current', required=True)
    p.add_argument('--prefix', required=True)
    p.add_argument('--only', choices=('consumers', 'budgets', 'work', 'undo'), required=True)
    p.add_argument('--profiles', nargs='+', choices=('rtree1', 'rtree2', 'rtree5', 'blob-local', 'blob-overflow'))
    p.add_argument('--jit-info', action='store_true', help='Separate compilation attribution; not primary acceptance timing.')
    a = p.parse_args()
    folder = ROOT / 'artifacts/performance' / a.prefix
    folder.mkdir()
    archives = {r: ROOT / getattr(a, r) for r in ('baseline', 'current')}
    proofs = {r: json.loads((f / 'provenance.json').read_text()) for r, f in archives.items()}
    for role, proof in proofs.items():
        for path, digest in proof['archiveFiles'].items():
            assert sha(archives[role] / path) == digest, path
        for path, digest in proof['nativeFiles'].items():
            assert sha(ROOT / path) == digest, path
    inputs = {str(f.relative_to(ROOT)): sha(f) for f in (ROOT / 'tools/PumaDB.FtsOwnership').glob('*.cs')}
    project = ROOT / 'tools/PumaDB.FtsOwnership/PumaDB.FtsOwnership.csproj'
    inputs[str(project.relative_to(ROOT))] = sha(project)
    inputs[str(Path(__file__).relative_to(ROOT))] = sha(Path(__file__))
    for path in inputs:
        dest = folder / 'inputs' / path
        dest.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT / path, dest)
    manifest = ROOT / 'benchmarks/results' / (a.prefix + '-manifest.json')
    assert not manifest.exists()
    report = dict(kind='m21-locality-' + a.only, configuration=vars(a), sourceFiles=inputs,
                  startedUtc=datetime.now(timezone.utc).isoformat(), timingIsPrimaryAcceptance=False,
                  engines={}, runs=[], diskChecks=[])

    def save():
        manifest.write_text(json.dumps(report, indent=2) + '\n')

    def run(command, name, env=None):
        disk = shutil.disk_usage(ROOT)
        report['diskChecks'].append(dict(free=disk.free, total=disk.total))
        assert disk.free / disk.total >= .2
        save()
        with (folder / (name + '.log')).open('x') as log:
            subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)

    env = {k: v for k, v in os.environ.items() if not k.startswith(('PUMADB_', 'DOTNET_Tiered'))}
    env['DOTNET_TieredCompilation'] = '0'
    if a.jit_info:
        env['PUMADB_M21_LOCALITY_JIT'] = '1'
    harness = folder / 'harness'
    if a.only != 'work':
        run(['dotnet', 'build', str(project), '-c', 'Release', '--no-restore', '--disable-build-servers', '-m:1',
             '-p:PumaDBAssembly=' + str(archives['current'] / 'PumaDB.SqlBench/PumaDB.dll'), '-o', str(harness)], 'harness-build')
    roles = ('current',) if a.only == 'budgets' else ('baseline', 'current')
    for role in roles:
        archive, proof = archives[role], proofs[role]
        target = folder / role
        shutil.copytree(archive / 'PumaDB.SqlBench' if a.only == 'work' else harness, target)
        shutil.copy2(archive / 'PumaDB.SqlBench/libpumadb_vfs.dylib', target / 'libpumadb_vfs.dylib')
        if a.only in ('consumers', 'undo'):
            for name in ('PumaDB.dll', 'PumaDB.pdb'):
                shutil.copy2(archive / 'PumaDB.SqlBench' / name, target / name)
        else:
            source = folder / (role + '-source')
            shutil.copytree(ROOT / proof['sourceSnapshot'], source)
            for path, digest in proof['sourceFiles'].items():
                assert sha(source / path) == digest
            engine = source / 'src/PumaDB'
            if a.only == 'budgets':
                file = engine / 'Extensions/RtreeReadNodes.cs'
                text = file.read_text()
                assert text.count('ReadBudget=>256L*') == 1
                file.write_text(text.replace('ReadBudget=>256L*',
                    'ReadBudget=>M21BudgetMultiplier*256L*').replace('private long ReadBudget=>',
                    'private static readonly long M21BudgetMultiplier=long.Parse(Environment.GetEnvironmentVariable("PUMADB_M21_RTREE_FACTOR")??"1");\n    private long ReadBudget=>'))
            else:
                # Inclusive, perturbing clocks corroborate stack samples and
                # counts; they are never treated as exclusive CPU percentages.
                methods = [
                    ('Extensions/RtreeReadNodes.cs', 'private CachedNode? FindReadNode(', 'rtree-cache'),
                    ('Extensions/RtreeReadNodes.cs', 'private PackedNode ReadPacked(', 'rtree-acquire-validate'),
                    ('Api/Database.Functions.cs', 'internal SqlValue InvokeFunction(', 'scalar-context'),
                    ('Api/Database.Functions.cs', 'internal void InvokeAggregateStep(', 'aggregate-context'),
                    ('Storage/BtreePayload.cs', 'private void Locate()', 'payload-locate'),
                    ('Storage/BtreePayload.cs', 'internal void Read(int offset,', 'payload-read'),
                    ('Storage/BtreePayload.cs', 'internal void Write(int offset,', 'payload-write'),
                    ('Storage/BtreeDatabase.cs', 'private Node ReadNode(uint pageNumber, int usable)', 'decode-page'),
                    ('Maintenance/DatabaseImage.cs', 'public ResultCode Step(int pages = -1)', 'backup-step')]
                for file, signature, label in methods:
                    file = engine / file
                    text = file.read_text()
                    assert text.count(signature) == 1, signature
                    at = text.index('{', text.index(signature)) + 1
                    file.write_text(text[:at] + 'using var m21Phase=new PumaDB.Core.M21LocalityPhase("' + label + '");' + text[at:])
                (engine / 'Core/M21LocalityPhase.cs').write_text('''using System.Diagnostics;
namespace PumaDB.Core;
internal readonly struct M21LocalityPhase : IDisposable
{
    private static readonly Dictionary<string,(long Calls,long Ticks,long Bytes)> Totals=[];
    private readonly string _name;private readonly long _start,_bytes;
    static M21LocalityPhase(){AppDomain.CurrentDomain.ProcessExit+=(_,_)=>{
        string? path=Environment.GetEnvironmentVariable("PUMADB_M21_PHASES");
        if(path is not null)File.WriteAllText(path,System.Text.Json.JsonSerializer.Serialize(new {
            scope="Inclusive instrumented phases including setup/warmups. Clocks perturb execution; nested phases overlap. Not exclusive CPU shares or acceptance timing.",
            phases=Totals.ToDictionary(p=>p.Key,p=>new{calls=p.Value.Calls,elapsedMs=p.Value.Ticks*1000.0/Stopwatch.Frequency,allocatedBytes=p.Value.Bytes})
        },new System.Text.Json.JsonSerializerOptions{WriteIndented=true})+"\\n");};}
    internal M21LocalityPhase(string name){_name=name;_bytes=GC.GetAllocatedBytesForCurrentThread();_start=Stopwatch.GetTimestamp();}
    public void Dispose(){long ticks=Stopwatch.GetTimestamp()-_start,bytes=GC.GetAllocatedBytesForCurrentThread()-_bytes;
        var old=Totals.GetValueOrDefault(_name);Totals[_name]=(old.Calls+1,old.Ticks+ticks,old.Bytes+bytes);}
}
''')
            built = source / 'build'
            run(['dotnet', 'build', str(engine / 'PumaDB.csproj'), '-c', 'Release', '--disable-build-servers', '-m:1',
                 '-p:DefineConstants=PUMADB_WORK_DIAGNOSTICS', '-o', str(built)], role + '-engine-build')
            for name in ('PumaDB.dll', 'PumaDB.pdb'):
                shutil.copy2(built / name, target / name)
        report['engines'][role] = dict(sourceArchive=str(archive.relative_to(ROOT)), sourceSha256=proof['engineSha256'],
            engineSha256=sha(target / 'PumaDB.dll'), files={str(f.relative_to(folder)): sha(f) for f in target.iterdir() if f.is_file()})
        if a.only in ('budgets', 'work'):
            report['engines'][role]['modifiedSourceFiles'] = {str(f.relative_to(folder)): sha(f)
                for f in engine.rglob('*.cs') if not {'bin', 'obj'}.intersection(f.parts)}
    save()
    jobs = []
    if a.only == 'work':
        cases = [('rtree', '--extensions', {'PUMADB_EXTENSIONS_ONLY': 'rtree'}), ('api', '--api', {}),
                 ('blob', '--maintenance', {}), ('backup', '--parity-maintenance', {})]
        for name, flag, settings in cases:
            jobs += [(role + '-' + name, role, [flag], env | settings) for role in roles]
    elif a.only == 'undo':
        ladder = [('baseline', 'managed'), ('current', 'managed'), ('current', 'native')]
        for repeat in (1, 2):
            for profile in ('capacity-base', 'undo2', 'undo4'):
                for role, backend in ladder if repeat == 1 else reversed(ladder):
                    name = f'{role}-{backend}-{profile}-{repeat}'
                    jobs.append((name, role, ['--m21-memory', backend, '1', profile, str(ROOT)], env))
    else:
        cases = [(profile, pages) for profile in ('rtree1', 'rtree2', 'rtree5') for pages in (0, 1, 483)]
        if a.only == 'consumers':
            cases += [(profile, pages) for profile in ('blob-local', 'blob-overflow') for pages in (1, 483)]
        else:
            cases = [('rtree2', 483), ('rtree5', 483)]
        if a.profiles:
            cases = [case for case in cases if case[0] in a.profiles]
        ladder = [(role, 'managed', 1) for role in roles] + [('current', 'native', 1)] if a.only == 'consumers' else [
            ('current', 'managed', factor) for factor in (1, 2, 4)] + [('current', 'native', 1)]
        for repeat in (1, 2):
            for profile, pages in cases if repeat == 1 else reversed(cases):
                for role, backend, factor in ladder if repeat == 1 else reversed(ladder):
                    name = f'{role}-{backend}-{profile}-{pages}-{factor}-{repeat}'
                    jobs.append((name, role, ['--m21-locality', backend, profile, str(pages), str(ROOT)], env | {'PUMADB_M21_RTREE_FACTOR': str(factor)}))
    for name, role, flags, settings in jobs:
        output = ROOT / 'benchmarks/results' / (a.prefix + '-' + name + '.json')
        assert not output.exists()
        counts, phases = output.with_name(output.stem + '-counts.json'), output.with_name(output.stem + '-phases.json')
        if a.only == 'work':
            command = ['dotnet', str(folder / role / 'PumaDB.SqlBench.dll'), *flags, str(output)]
            settings = settings | {'PUMADB_WORK_DIAGNOSTICS': str(counts), 'PUMADB_M21_PHASES': str(phases)}
        else:
            command = ['dotnet', str(folder / role / 'PumaDB.FtsOwnership.dll'), flags[0], str(output), *flags[1:]]
            settings = settings | {'PUMADB_WORK_DIAGNOSTICS': str(counts)}
        run(command, name, settings)
        data = json.loads(output.read_text())
        assert data.get('engineSha256', data.get('managedAssemblySha256')) == report['engines'][role]['engineSha256']
        if a.only not in ('work', 'undo'):
            assert data['samples'][-1]['stage'] == 'disposed'
            assert data['samples'][-1]['cacheChargeBytes'] == data['samples'][-1]['nativeAllocatorBytes'] == 0
        if a.only == 'undo':
            last = data['samples'][-1]
            assert last['stage'] == 'disposed' and last['pagerCacheChargeBytes'] == last['preparedStatements'] == 0
            assert last['sqliteAllocatorCurrentBytes'] == 0 if data['backend'] == 'native' else last['managedVfsNativeReservedBytes'] == 0
        paths = [p for p in (output, counts, phases) if p.exists()]
        report['runs'].append(dict(name=name, role=role, command=command,
            environment={k: v for k, v in settings.items() if k.startswith('PUMADB_')},
            reports={str(p.relative_to(ROOT)): sha(p) for p in paths}))
        save()
        print(name, 'complete', flush=True)
    assert all(sha(ROOT / path) == digest for path, digest in inputs.items())
    for engine in report['engines'].values():
        assert all(sha(folder / path) == digest for path, digest in engine['files'].items())
        assert all(sha(folder / path) == digest for path, digest in engine.get('modifiedSourceFiles', {}).items())
    report['completedUtc'] = datetime.now(timezone.utc).isoformat()
    save()


if __name__ == '__main__':
    main()
