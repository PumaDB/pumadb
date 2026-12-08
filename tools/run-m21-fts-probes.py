#!/usr/bin/env python3
"""Isolated FTS budget/ownership and work attribution; never replaces the 448."""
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
    p.add_argument('--archive', required=True)
    p.add_argument('--prefix', required=True)
    p.add_argument('--only', choices=('budgets', 'work'), required=True)
    a = p.parse_args()
    archive = ROOT / a.archive
    proof = json.loads((archive / 'provenance.json').read_text())
    folder = ROOT / 'artifacts/performance' / a.prefix
    assert not folder.exists()
    folder.mkdir()
    source = folder / 'source'
    shutil.copytree(ROOT / proof['sourceSnapshot'], source)
    engine = source / 'src/PumaDB'
    for name, digest in proof['sourceFiles'].items():
        assert sha(source / name) == digest, name

    def replace(file, old, new):
        f = engine / file
        text = f.read_text()
        assert text.count(old) == 1, (file, old)
        f.write_text(text.replace(old, new))

    if a.only == 'budgets':
        replace('Extensions/Fts5Reader.cs', 'internal const long Budget=8*1024*1024;',
                'internal static readonly long Budget=long.Parse(Environment.GetEnvironmentVariable("PUMADB_M21_FTS_MIB")??"8")*1024*1024;\n'
                '    private static readonly int EntryLimit=int.Parse(Environment.GetEnvironmentVariable("PUMADB_M21_FTS_ENTRIES")??"128");')
        replace('Extensions/Fts5Reader.cs', '_entries.Count>=128', '_entries.Count>=EntryLimit')
        replace('Extensions/Fts5PostingStream.cs', 'long budget=Fts5ReadCache.Budget', 'long budget=0')
        replace('Extensions/Fts5PostingStream.cs', '_budget=budget;', '_budget=budget==0?Fts5ReadCache.Budget:budget;')
    else:
        replace('Core/WorkDiagnostics.cs', 'RecordDecodes, DecodedFields,',
                'FtsPrefixExpansions, FtsPackedExpansions, FtsKeyCopies, FtsSortedRowLookups, FtsSortedRowAdmissions, RecordDecodes, DecodedFields,')
        replace('Extensions/Fts5Reader.cs', 'if(!lookup.Prefix)return [lookup];',
                'if(!lookup.Prefix)return [lookup];PumaDB.Core.WorkDiagnostics.Count(PumaDB.Core.WorkCounter.FtsPrefixExpansions);')
        replace('Extensions/Fts5PackedPosting.cs', 'var result=new FtsIndex();SortedDictionary',
                'WorkDiagnostics.Count(WorkCounter.FtsPackedExpansions);var result=new FtsIndex();SortedDictionary')
        replace('Extensions/FtsIndex.cs', 'internal static string Key(ReadOnlySpan<byte> token)=>token.Length==1?SingleByteKeys.Values[token[0]]:Encoding.Latin1.GetString(token);',
                'internal static string Key(ReadOnlySpan<byte> token){PumaDB.Core.WorkDiagnostics.Count(PumaDB.Core.WorkCounter.FtsKeyCopies,token.Length==1?0:1);return token.Length==1?SingleByteKeys.Values[token[0]]:Encoding.Latin1.GetString(token);}')
        replace('Extensions/FtsIndex.cs', 'if(!docs.TryGetValue(id,out var positions)){docs[id]=positions=[];',
                'PumaDB.Core.WorkDiagnostics.Count(PumaDB.Core.WorkCounter.FtsSortedRowLookups);if(!docs.TryGetValue(id,out var positions)){PumaDB.Core.WorkDiagnostics.Count(PumaDB.Core.WorkCounter.FtsSortedRowAdmissions);docs[id]=positions=[];')
        for file, signature, label in (
            ('Extensions/FtsModule.cs', 'private void Add(long id,', 'document-tokenize-and-add'),
            ('Extensions/FtsIndex.cs', 'internal void Add(FtsKey key,', 'term-row-position-maps'),
            ('Extensions/FtsModule.cs', 'private void Pending(FtsKey key,', 'pending-map-and-undo'),
            ('Extensions/FtsPendingUndo.cs', 'private void LogPending(', 'log-undo'),
            ('Extensions/FtsPendingUndo.cs', 'private void CapturePendingSavepoints(', 'freeze-undo'),
            ('Extensions/FtsIndex.cs', 'internal static long Save(ShadowStore sql,', 'fts4-encode-publish'),
            ('Extensions/Fts5Index.cs', 'private static int Save(ShadowStore sql,', 'fts5-encode-publish'),
            ('Extensions/Fts5Merge.cs', 'private static int MergeLevel(', 'fts5-merge'),
            ('Extensions/Fts5Merge.cs', 'internal void Append(byte[] term,', 'fts5-merge-encode'),
            ('Extensions/Fts5Merge.cs', 'internal void Flush()', 'fts5-merge-publish'),
            ('Extensions/ShadowStore.cs', 'private Statement Bind(', 'shadow-bind'),
            ('Extensions/ShadowStore.cs', 'internal SqlValue? Scalar(', 'shadow-scalar'),
            ('Extensions/ShadowStore.cs', 'internal long Write(', 'shadow-write'),
            ('Extensions/FtsModule.cs', 'internal SqlValue[]? Content(long id)', 'content')):
            f = engine / file; text = f.read_text()
            assert text.count(signature) == 1, signature
            at = text.index('{', text.index(signature)) + 1
            f.write_text(text[:at] + 'using var m21Phase=new PumaDB.Core.M21FtsPhase("' + label + '");' + text[at:])
        (engine / 'Core/M21FtsPhase.cs').write_text('''using System.Diagnostics;
namespace PumaDB.Core;
internal readonly struct M21FtsPhase : IDisposable
{
    private static readonly Dictionary<string,(long Calls,long Ticks,long Bytes)> Totals=[];
    private readonly string _name;private readonly long _start,_bytes;
    static M21FtsPhase(){AppDomain.CurrentDomain.ProcessExit+=(_,_)=>{
        string? path=Environment.GetEnvironmentVariable("PUMADB_M21_FTS_PHASES");
        if(path is not null)File.WriteAllText(path,System.Text.Json.JsonSerializer.Serialize(new {
            scope="Inclusive instrumented process phases, including setup/warmups. Nested phases overlap; clocks and dictionary accounting perturb execution. Not CPU shares or acceptance timing.",
            phases=Totals.ToDictionary(p=>p.Key,p=>new{calls=p.Value.Calls,elapsedMs=p.Value.Ticks*1000.0/Stopwatch.Frequency,allocatedBytes=p.Value.Bytes})
        },new System.Text.Json.JsonSerializerOptions{WriteIndented=true})+"\\n");};}
    internal M21FtsPhase(string name){_name=name;_bytes=GC.GetAllocatedBytesForCurrentThread();_start=Stopwatch.GetTimestamp();}
    public void Dispose(){long ticks=Stopwatch.GetTimestamp()-_start,bytes=GC.GetAllocatedBytesForCurrentThread()-_bytes;
        var old=Totals.GetValueOrDefault(_name);Totals[_name]=(old.Calls+1,old.Ticks+ticks,old.Bytes+bytes);}
}
''')
    manifest = ROOT / 'benchmarks/results' / (a.prefix + '-manifest.json')
    assert not manifest.exists()
    inputs = {str(f.relative_to(ROOT)): sha(f) for f in (ROOT / 'tools/PumaDB.FtsOwnership').glob('*.cs')}
    inputs[str(Path(__file__).relative_to(ROOT))] = sha(Path(__file__))
    project = ROOT / 'tools/PumaDB.FtsOwnership/PumaDB.FtsOwnership.csproj'
    inputs[str(project.relative_to(ROOT))] = sha(project)
    for name in inputs:
        target = folder / 'input-source' / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT / name, target)
    report = dict(kind='m21-fts-' + a.only, startedUtc=datetime.now(timezone.utc).isoformat(),
                  timingIsAcceptance=False, sourceArchive=a.archive, sourceEngineSha256=proof['engineSha256'],
                  sourceFiles=inputs, modifiedSourceFiles={str(f.relative_to(source)): sha(f) for f in engine.rglob('*.cs')}, runs=[])

    def save():
        manifest.write_text(json.dumps(report, indent=2) + '\n')

    def run(command, name, env=None):
        disk = shutil.disk_usage(ROOT)
        assert disk.free / disk.total >= .2, '20% disk reserve'
        with (folder / (name + '.log')).open('x') as log:
            subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)

    built = folder / 'engine'
    run(['dotnet', 'build', str(engine / 'PumaDB.csproj'), '-c', 'Release', '--disable-build-servers', '-m:1',
         *(['-p:DefineConstants=PUMADB_WORK_DIAGNOSTICS'] if a.only == 'work' else []), '-o', str(built)], 'engine-build')
    report['engineSha256'] = sha(built / 'PumaDB.dll')
    env = {k: v for k, v in os.environ.items() if not k.startswith(('PUMADB_', 'DOTNET_Tiered'))}
    env['DOTNET_TieredCompilation'] = '0'
    if a.only == 'budgets':
        project = ROOT / 'tools/PumaDB.FtsOwnership/PumaDB.FtsOwnership.csproj'
        harness = folder / 'harness'
        run(['dotnet', 'build', str(project), '-c', 'Release', '--no-restore', '--disable-build-servers', '-m:1',
             '-p:PumaDBAssembly=' + str(built / 'PumaDB.dll'), '-o', str(harness)], 'harness-build')
        shutil.copy2(archive / 'PumaDB.SqlBench/libpumadb_vfs.dylib', harness / 'libpumadb_vfs.dylib')
        report['harnessSha256'] = sha(harness / 'PumaDB.FtsOwnership.dll')
        report['nativeSha256'] = sha(ROOT / 'artifacts/native/m16-diagnostics/libpumadb_m16_diagnostics.dylib')
        cases = []
        for profile in ('read-bytes', 'read-entries'):
            ladder = [('native', 8, 128)] + ([('managed', b, 128) for b in (8, 16, 32)] if profile == 'read-bytes'
                                           else [('managed', 8, n) for n in (128, 256, 512)])
            ladder.append(('managed', 16, 512))  # Combined policy, separately labelled.
            for repeat in (1, 2):
                cases += [(backend, profile, budget, entries, repeat)
                          for backend, budget, entries in (ladder if repeat == 1 else reversed(ladder))]
        cases += [(backend, profile, budget, 128, 1) for profile in ('pending-memory', 'pending-normal', 'pending-full')
                  for budget in (1, 2, 4) for backend in ('native', 'managed')]
        for backend, profile, budget, entries, repeat in cases:
            name = f'{backend}-{profile}-{budget}-{entries}-{repeat}'
            output = ROOT / 'benchmarks/results' / (a.prefix + '-' + name + '.json')
            settings = env | {'PUMADB_M21_FTS_MIB': str(budget if profile.startswith('read') else 8),
                              'PUMADB_M21_FTS_ENTRIES': str(entries)}
            command = ['dotnet', str(harness / 'PumaDB.FtsOwnership.dll'), '--m21-fts', str(output), backend,
                       profile, str(budget), str(ROOT)]
            run(command, name, settings)
            data = json.loads(output.read_text())
            assert data['engineSha256'] == report['engineSha256']
            assert data['samples'][-1]['stage'] == 'disposed'
            assert data['samples'][-1]['cacheChargeBytes'] == data['samples'][-1]['nativeAllocatorBytes'] == 0
            report['runs'].append(dict(name=name, command=command, environment={k: v for k, v in settings.items() if k.startswith('PUMADB_')},
                path=str(output.relative_to(ROOT)), sha256=sha(output)))
            save(); print(name, 'complete', flush=True)
    else:
        harness = folder / 'harness'; shutil.copytree(archive / 'PumaDB.SqlBench', harness)
        for name in ('PumaDB.dll', 'PumaDB.pdb'): shutil.copy2(built / name, harness / name)
        report['harnessSha256'] = sha(harness / 'PumaDB.SqlBench.dll')
        # Use the frozen names, selecting representative cases by their identity.
        summary_path = ROOT / 'benchmarks/results/m21-fts-r3-summary.json'
        summary = json.loads(summary_path.read_text())
        report['selectionSummary'] = dict(path=str(summary_path.relative_to(ROOT)), sha256=sha(summary_path))
        names = [r['scenario'] for r in summary['measurements'] if r['family'] == 'fts-lookup']
        assert len(names) == 49
        cases = [(n, '--fts-lookup', {'PUMADB_FTS_LOOKUP_ONLY': n}) for n in names]
        cases += [('fts4-reads', '--extensions', {'PUMADB_EXTENSIONS_ONLY': 'fts4', 'PUMADB_EXTENSION_CASES': 'term,phrase,prefix,prefix-indexed,rowid-point,snippet'}),
                  ('fts5-reads', '--extensions', {'PUMADB_EXTENSIONS_ONLY': 'fts5', 'PUMADB_EXTENSION_CASES': 'term,phrase,prefix,prefix-indexed,rowid-point,snippet,rank-top10'}),
                  ('writes', '--fts-maintenance', {}), ('fts4-merge', '--m16-fts4-diagnostics', {}),
                  ('fts5-merge', '--m15-merge-diagnostics', {})]
        for name, flag, selection in cases:
            output = ROOT / 'benchmarks/results' / (a.prefix + '-' + name + '.json')
            counts = output.with_name(output.stem + '-counts.json')
            phases = output.with_name(output.stem + '-phases.json')
            command = ['dotnet', str(harness / 'PumaDB.SqlBench.dll'), flag, str(output)]
            run(command, name, env | selection | {'PUMADB_WORK_DIAGNOSTICS': str(counts), 'PUMADB_M21_FTS_PHASES': str(phases)})
            assert json.loads(output.read_text())['managedAssemblySha256'] == report['engineSha256']
            report['runs'].append(dict(name=name, command=command, selection=selection,
                path=str(output.relative_to(ROOT)), sha256=sha(output), counts=str(counts.relative_to(ROOT)), countsSha256=sha(counts),
                phases=str(phases.relative_to(ROOT)), phasesSha256=sha(phases)))
            save(); print(name, 'complete', flush=True)
    assert all(sha(ROOT / name) == digest for name, digest in inputs.items())
    report['completedUtc'] = datetime.now(timezone.utc).isoformat(); save()


if __name__ == '__main__':
    main()
