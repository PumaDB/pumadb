#!/usr/bin/env python3
"""Attribute JSON, FTS, RTREE and callback work in frozen build-only probe copies."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tarfile

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--archive', required=True)
    parser.add_argument('--prefix', required=True)
    parser.add_argument('--fts-write', action='store_true', help='Separate FTS ingestion/undo/encoding/publication attribution; not acceptance timings.')
    args = parser.parse_args()
    archive = ROOT / args.archive
    source = archive.with_name(archive.name + '-source')
    proof = json.loads((archive / 'provenance.json').read_text())
    folder = ROOT / 'artifacts/performance' / args.prefix
    assert not folder.exists(), folder
    folder.mkdir()
    project = folder / 'project'
    start = json.loads((ROOT / 'benchmarks/results/m18-start-source-manifest.json').read_text())
    tar_path = ROOT / start['archive']
    assert sha(tar_path) == start['sha256']
    with tarfile.open(tar_path) as saved:
        for name, digest in proof['sourceFiles'].items():
            data = (source / name).read_bytes() if source.exists() else saved.extractfile(name).read()
            assert hashlib.sha256(data).hexdigest() == digest, name
            target = project / name
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(data)
        for name in ('Directory.Build.props', 'global.json'):
            data = saved.extractfile(name).read()
            assert hashlib.sha256(data).hexdigest() == start['files'][name]
            (project / name).write_bytes(data)
    core = project / 'src/PumaDB'
    overrides = {}

    def edit(name, before, after, optional=False):
        path = core / name
        text = path.read_text()
        if optional and before not in text:
            return
        assert text.count(before) == 1, (name, before)
        path.write_text(text.replace(before, after))
        overrides[str(path.relative_to(project))] = sha(path)

    def phase(name,signature,label,optional=False):
        path=core/name
        if optional and not path.exists():return
        text=path.read_text()
        if optional and signature not in text:return
        assert text.count(signature)==1,(name,signature)
        at=text.index('{',text.index(signature))+1
        text=text[:at]+'\n        using var m18Phase=new PumaDB.Core.M18Phase("'+label+'");'+text[at:]
        path.write_text(text);overrides[str(path.relative_to(project))]=sha(path)

    for name,signature,label in (
        ('Json/JsonFunctions.cs','internal static JsonBinary Parse(Database db,SqlValue input)','json-cache-parse'),
        ('Json/JsonBinary.cs','internal static JsonBinary ParseText(ReadOnlySpan<byte> bytes)','json-text-parse'),
        ('Json/JsonBinary.Paths.cs','private int Lookup(int at,ReadOnlySpan<byte> path,out int label)','json-path'),
        ('Json/JsonBinary.Values.cs','internal SqlValue Result(int at,bool binary,bool subtype=true)','json-result'),
        ('Json/JsonBinary.Values.cs','internal SqlValue Sql(int at,bool binary=false,bool subtype=true)','json-value'),
        ('Json/JsonBinary.Values.cs','internal int Validate()','json-validation'),
        ('Json/JsonTableModule.cs','internal override void FilterValues(','json-adapter-filter'),
        ('Json/JsonTableModule.cs','private SqlValue Value()','json-adapter-value'),
        ('Extensions/FtsModule.cs','internal SqlValue[]? Content(long id)','fts-content'),
        ('Extensions/FtsQuery.cs','internal static Dictionary<long,List<FtsHit>> Match(','fts-phrase-match'),
        ('Extensions/ShadowStore.cs','internal Statement Bind(','shadow-bind'),
        ('Extensions/ShadowStore.cs','internal SqlValue[]? One(','shadow-one'),
        ('Extensions/ShadowStore.cs','internal SqlValue? Scalar(','shadow-scalar'),
        ('Extensions/ShadowStore.cs','internal long Write(','shadow-write'),
        ('Extensions/RtreeCursor.cs','private void NextOrdinary()','rtree-traversal'),
        ('Api/Database.Functions.cs','internal SqlValue InvokeFunction(','scalar-callback'),
        ('Api/Database.Functions.cs','internal void InvokeAggregateStep(','aggregate-callback')):
        phase(name,signature,label)
    phase('Json/JsonBinary.Editor.cs','internal void Edit(','json-edit',optional=True)
    phase('Json/JsonBinary.Paths.cs','internal JsonBinary Edit(ReadOnlySpan<byte>','json-edit-old',optional=True)
    if args.fts_write:
        for name, signature, label in (
            ('Extensions/FtsModule.cs','private void Add(long id,','fts-token-posting-ingest'),
            ('Extensions/FtsModule.cs','private void Pending(FtsKey key,','fts-pending-ownership'),
            ('Extensions/FtsPendingUndo.cs','private void CapturePendingSavepoints()','fts-undo-capture'),
            ('Extensions/FtsIndex.cs','internal static void Save(ShadowStore sql,','fts4-encode-publish'),
            ('Extensions/Fts5Index.cs','private static int Save(ShadowStore sql,','fts5-encode-publish'),
            ('Extensions/Fts5Merge.cs','private static int MergeLevel(','fts5-merge-level'),
            ('Extensions/Fts5Merge.cs','internal void Append(byte[] term,','fts5-merge-append'),
            ('Extensions/Fts5Merge.cs','internal void Flush()','fts5-merge-publish')):
            phase(name,signature,label)
    probe = core / 'Core/M18Phase.cs'
    probe.write_text('''using System.Diagnostics;
namespace PumaDB.Core;
internal readonly struct M18Phase : IDisposable
{
    private sealed class Total { public long Calls {get;set;} public double Milliseconds {get;set;} public long Bytes {get;set;} }
    private static readonly Dictionary<string,Total> Totals=[];
    private readonly string _name; private readonly long _start,_bytes;
    static M18Phase()
    {
        AppDomain.CurrentDomain.ProcessExit+=(_,_)=>
        {
            if(Environment.GetEnvironmentVariable("PUMADB_M18_PHASES") is { } path)
                File.WriteAllText(path,System.Text.Json.JsonSerializer.Serialize(Totals));
        };
    }
    internal M18Phase(string name) { _name=name;_start=Stopwatch.GetTimestamp();_bytes=GC.GetAllocatedBytesForCurrentThread(); }
    public void Dispose()
    {
        long elapsed=Stopwatch.GetTimestamp()-_start,bytes=GC.GetAllocatedBytesForCurrentThread()-_bytes;
        if(!Totals.TryGetValue(_name,out var total))Totals.Add(_name,total=new());
        total.Calls++;total.Milliseconds+=elapsed*1000.0/Stopwatch.Frequency;total.Bytes+=bytes;
    }
}
''')
    overrides[str(probe.relative_to(project))] = sha(probe)
    engine = folder / 'engine'
    command = ['dotnet', 'build', str(core / 'PumaDB.csproj'), '-c', 'Release', '--nologo',
        '--disable-build-servers', '-m:1', '--ignore-failed-sources',
        '-p:DefineConstants=' + ('PUMADB_WORK_DIAGNOSTICS' if args.fts_write else 'PUMADB_WORK_DIAGNOSTICS%3BPUMADB_PREPARATION_DIAGNOSTICS'),
        '-p:OutputPath=' + str(engine) + '/']
    with (folder / 'build.log').open('x') as log:
        subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, check=True)
    harness = folder / 'harness'
    shutil.copytree(archive / 'PumaDB.SqlBench', harness)
    for name in ('PumaDB.dll', 'PumaDB.pdb'):
        shutil.copy2(engine / name, harness / name)
    report = dict(kind='m18-isolated-diagnostics', archive=args.archive, buildCommand=command,
        cleanEngineSha256=proof['engineSha256'], engineSha256=sha(engine / 'PumaDB.dll'),
        sourceFiles=proof['sourceFiles'], sourceOverrides=overrides,
        harnessSha256=sha(harness / 'PumaDB.SqlBench.dll'), nativeFiles=proof['nativeFiles'],
        scope='Instrumented process totals include fixture setup, warmups, nested calls and first-use JIT. M18 phase timings/bytes are inclusive and overlapping, not exclusive CPU percentages. Counters and warm PreparationDiagnostics phases support attribution only; no elapsed result qualifies production performance.', runs=[])
    path = ROOT / 'benchmarks/results' / (args.prefix + '-manifest.json')
    assert not path.exists(), path
    cases=[(family,family,{}) for family in ('builtins','api','extensions')]
    cases += [('fts-'+case,'fts-lookup',{'PUMADB_FTS_LOOKUP_ONLY':case}) for case in
        ('common-cold','common-limit-offset','common-desc-scan','cached-asc','cached-column','phrase-warm','prefix-cold')]
    cases += [('json-changing','m16-diagnostics',{'PUMADB_M16_SUITE':'tail','PUMADB_M16_ONLY':'json-changing,json-constant,json-each-changing,json-tree-changing,json-multiple-consumers'})]
    if args.fts_write:
        cases = [(name,name,{}) for name in ('extensions','fts-maintenance','fts-merge')]
    for case, flag, settings in cases:
        stem = ROOT / 'benchmarks/results' / (args.prefix + '-' + case)
        output, work, phases, detail = [Path(str(stem) + suffix + '.json') for suffix in ('', '-work', '-preparation', '-detail')]
        assert not any(p.exists() for p in (output, work, phases, detail))
        env = {k:v for k,v in os.environ.items() if not k.startswith('PUMADB_')}
        env.update(settings, DOTNET_TieredCompilation='0', PUMADB_WORK_DIAGNOSTICS=str(work),
            PUMADB_PREPARATION_DIAGNOSTICS=str(phases), PUMADB_M18_PHASES=str(detail))
        command = ['dotnet', str(harness / 'PumaDB.SqlBench.dll'), '--' + flag, str(output)]
        with (folder / (case + '.log')).open('x') as log:
            subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
        data = json.loads(output.read_text())
        assert data['managedAssemblySha256'] == report['engineSha256']
        assert all(r.get('status', 'measured') == 'measured' and r.get('error') is None for r in data['measurements'])
        report['runs'].append(dict(case=case, command=command, selection=settings,
            reports={str(p.relative_to(ROOT)):sha(p) for p in ((output, work, detail) if args.fts_write else (output, work, phases, detail))}))
        path.write_text(json.dumps(report, indent=2) + '\n')
        print(case, 'complete', flush=True)
    for name, digest in overrides.items():
        assert sha(project / name) == digest
    for name, digest in proof['nativeFiles'].items():
        assert sha(ROOT / name) == digest
    report['complete'] = True
    path.write_text(json.dumps(report, indent=2) + '\n')


if __name__ == '__main__':
    main()
