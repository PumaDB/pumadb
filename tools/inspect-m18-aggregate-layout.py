#!/usr/bin/env python3
"""Inspect compiler-generated aggregate frames without executing either engine."""
import argparse
import importlib.util
import json
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('paired', ROOT/'tools/run-m15-foundations.py')
paired = importlib.util.module_from_spec(spec)
spec.loader.exec_module(paired)
base = paired.baseline


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prefix', required=True)
    parser.add_argument('--archives', nargs='+', required=True)
    args = parser.parse_args()
    folder = ROOT/'artifacts/performance'/args.prefix
    assert not folder.exists(),folder
    folder.mkdir()
    proof = {archive:paired.validate(ROOT/archive) for archive in args.archives}
    project = folder/'Inspect.csproj'
    project.write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>\n')
    source = folder/'Program.cs'
    source.write_text('''using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;

var reports = new List<object>();
foreach (string path in args)
{
    var context = new AssemblyLoadContext(path, isCollectible: true);
    var assembly = context.LoadFromAssemblyPath(path);
    const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
    bool Relevant(MethodInfo m) => m.Name.Contains("<AggregateScanRows>", StringComparison.Ordinal) || m.Name == "BindAggregateIndexOperand";
    var types = assembly.GetTypes().Where(t => t.Name.Contains("AggregateScanRows", StringComparison.Ordinal) ||
        t.GetMethods(flags).Any(Relevant)).ToList();
    foreach (var t in types.ToArray())
    {
        var references = t.GetFields(flags).Select(f => f.FieldType).Concat(
            t.GetMethods(flags).Where(Relevant).SelectMany(m => m.GetParameters()).Select(p => p.ParameterType));
        foreach (var reference in references)
        {
            var type = reference.IsByRef ? reference.GetElementType()! : reference;
            if (type.Name.Contains("DisplayClass", StringComparison.Ordinal) && !types.Contains(type)) types.Add(type);
        }
    }
    reports.Add(new { assembly = path, types = types.Select(t => new {
        name = t.FullName, valueType = t.IsValueType,
        fields = t.GetFields(flags).Where(_ => t.IsNested).Select(f => new { name = f.Name, type = f.FieldType.FullName }).ToArray(),
        methods = t.GetMethods(flags).Where(m => t.IsNested || Relevant(m)).Select(m => new { name = m.Name, ilBytes = m.GetMethodBody()?.GetILAsByteArray()?.Length }).ToArray()
    }).ToArray() });
    context.Unload();
}
Console.WriteLine(JsonSerializer.Serialize(reports, new JsonSerializerOptions { WriteIndented = true }));
''')
    command = ['dotnet','build',str(project),'-c','Release','--nologo','--disable-build-servers','-m:1']
    with (folder/'build.log').open('x') as log:
        subprocess.run(command,cwd=ROOT,stdout=log,stderr=subprocess.STDOUT,check=True)
    dll = folder/'bin/Release/net10.0/Inspect.dll'
    command = ['dotnet',str(dll),*[str(ROOT/a/'PumaDB.SqlBench/PumaDB.dll') for a in args.archives]]
    output = subprocess.check_output(command,cwd=ROOT,text=True)
    path = ROOT/'benchmarks/results'/(args.prefix+'.json')
    assert not path.exists(),path
    base.write(path,dict(kind='m18-compiler-frame-diagnostic',provenance=proof,
        sourceFiles=base.files_digest([Path(__file__),source,project]),command=command,
        inspectorSha256=base.digest(dll),caveat='Reflection-only compiler frame shapes and IL lengths; no execution timing, heap-size estimate or codegen equivalence claim.',observations=json.loads(output)))
    print(path)


if __name__ == '__main__': main()
