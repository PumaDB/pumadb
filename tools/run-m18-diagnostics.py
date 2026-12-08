#!/usr/bin/env python3
"""Rebuild frozen sources with isolated M18 probes; never time production acceptance here."""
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

    edit('Core/WorkDiagnostics.cs', 'RtreePublicationSlots\n',
         'RtreePublicationSlots, AggregateStateArrays, AggregateStateClones, CoveringRowMaps, BoundOperandBuilds, VirtualArgumentCells\n')
    edit('Sql/SqlFunctionCatalog.Generated.cs', 'internal static Function? Resolve(string name,int arguments)\n    {',
         'internal static Function? Resolve(string name,int arguments)\n    {\n        PumaDB.Core.PreparationDiagnostics.Count("function-catalog-lookups");')
    edit('Api/Database.QueryPreparation.cs', 'void Expression(SqlExpression expression)\n        {\n            if(',
         'void Expression(SqlExpression expression)\n        {\n            PreparationDiagnostics.Count("query-tree-expression-visits");\n            if(', optional=True)
    edit('Api/Database.AggregateScan.cs', '            (result ??= new ScanAggregate[calls.Length])[i] = new()',
         '            if(result is null)WorkDiagnostics.Count(WorkCounter.AggregateStateArrays);\n            (result ??= new ScanAggregate[calls.Length])[i] = new()')
    edit('Api/Database.AggregateScan.cs', 'var direct=(ScanAggregate[])states.Clone();',
         'WorkDiagnostics.Count(WorkCounter.AggregateStateClones);var direct=(ScanAggregate[])states.Clone();', optional=True)
    edit('Api/Database.Percentiles.cs', 'private static void CopyPercentileCoveringRow(QueryAccess path,SqlValue[] cells,SqlValue[] values,long rowid)\n    {',
         'private static void CopyPercentileCoveringRow(QueryAccess path,SqlValue[] cells,SqlValue[] values,long rowid)\n    {\n        WorkDiagnostics.Count(WorkCounter.CoveringRowMaps);')
    edit('Vm/BoundExpression.cs', 'PreparationDiagnostics.Count("bound-expression-visits");',
         'PreparationDiagnostics.Count("bound-expression-visits");WorkDiagnostics.Count(WorkCounter.BoundOperandBuilds);')
    edit('Api/Database.VirtualPlanner.cs', 'private void VirtualScalarValues(VirtualQueryPlan plan,SqlValue[] bindings,SqlRow? context,Span<SqlValue> values)\n    {',
         'private void VirtualScalarValues(VirtualQueryPlan plan,SqlValue[] bindings,SqlRow? context,Span<SqlValue> values)\n    {\n        WorkDiagnostics.Count(WorkCounter.VirtualArgumentCells,values.Length);')
    for name, signature, label in (
        ('Api/Database.QueryPreparation.cs', 'private SqlRow QueryMetadata(SelectPlan plan)', 'metadata'),
        ('Api/Database.Aggregates.cs', 'private PreparedAggregates PrepareAggregates(SelectPlan plan)', 'aggregate-binding'),
        ('Api/Database.VirtualPlanner.cs', 'private QueryAccess PlanVirtual(SelectPlan plan,int sourceIndex,SqlExpression? predicate,ResolvedTable target,bool allowLimit=true)', 'virtual-planning'),
        ('Api/Database.AggregateScan.cs', 'private static ScanAggregate[]? BindScanAggregates(SelectPlan plan, PreparedAggregates prepared,\n        SqlRow metadata, SqlValue[] bindings)', 'aggregate-state-binding')):
        edit(name, signature + '\n    {', signature + '\n    {\n        using var m18Phase=new PumaDB.Core.M18Phase("' + label + '");')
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
        '-p:DefineConstants=PUMADB_WORK_DIAGNOSTICS%3BPUMADB_PREPARATION_DIAGNOSTICS',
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
    cases = [(family, family, {}) for family in ('queries', 'builtins', 'parity-functions', 'prepare')]
    cases += [(case, 'queries', {'PUMADB_QUERY_ONLY': case}) for case in
              ('aggregate', 'join', 'covering_range', 'correlated_subquery', 'derived_table', 'union_all')]
    cases += [(case, 'builtins', {'PUMADB_BUILTINS_ONLY': case}) for case in ('json_each', 'json_tree', 'pragma_tables')]
    cases += [(case, 'parity-functions', {'PUMADB_BUILTINS_ONLY': case}) for case in ('median_covering_filtered', 'median_index_range')]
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
            reports={str(p.relative_to(ROOT)):sha(p) for p in (output, work, phases, detail)}))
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
