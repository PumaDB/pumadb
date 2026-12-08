#!/usr/bin/env python3
"""Measure object allocation sizes in frozen engines; no constructor or timing claims."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess

ROOT=Path(__file__).resolve().parents[1]

def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prefix',required=True)
    parser.add_argument('--archives',nargs='+',required=True)
    args=parser.parse_args()
    directory=ROOT/'artifacts/performance'/args.prefix
    assert not directory.exists();directory.mkdir()
    project=directory/'Layout.csproj'
    project.write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup></Project>\n')
    source=directory/'Program.cs'
    source.write_text('''using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;
var assembly=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[0]));
string[] names=["PumaDB.Sql.SqlNameScope","PumaDB.Sql.SqlColumnSymbol","PumaDB.Sql.NameExpression",
    "PumaDB.Sql.SubqueryExpression","PumaDB.Vm.SelectPlan","PumaDB.Vm.QueryBindingState",
    "PumaDB.Vm.SqlSemanticValidator+ScopeState","PumaDB.Sql.ParsedSqlStatement"];
var rows=new List<object>();
foreach(string name in names)
{
    var type=assembly.GetType(name);
    if(type is null){rows.Add(new{name,bytes=(long?)null});continue;}
    for(int i=0;i<100;i++)GC.KeepAlive(RuntimeHelpers.GetUninitializedObject(type));
    long before=GC.GetAllocatedBytesForCurrentThread();
    for(int i=0;i<10000;i++)GC.KeepAlive(RuntimeHelpers.GetUninitializedObject(type));
    long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
    rows.Add(new{name,bytes=allocated/10000.0});
}
Console.WriteLine(JsonSerializer.Serialize(rows));
''')
    command=['dotnet','build',str(project),'-c','Release','--ignore-failed-sources','-m:1','-nr:false','-p:UseSharedCompilation=false','-v:q']
    with (directory/'build.log').open('x') as log:subprocess.run(command,cwd=ROOT,stdout=log,stderr=subprocess.STDOUT,check=True)
    env=os.environ|{'DOTNET_TieredCompilation':'0'}
    runs=[]
    for archive in args.archives:
        engine=ROOT/archive/'PumaDB.SqlBench/PumaDB.dll'
        result=subprocess.run(['dotnet',str(directory/'bin/Release/net10.0/Layout.dll'),str(engine)],cwd=ROOT,env=env,capture_output=True,text=True,check=True)
        runs.append(dict(archive=archive,engineSha256=sha(engine),measurements=json.loads(result.stdout)))
    output=ROOT/'benchmarks/results'/(args.prefix+'.json');assert not output.exists()
    output.write_text(json.dumps(dict(kind='m17-object-allocation-layout',caveat='Uninitialized object allocations exclude constructors, child objects and live retention. Not a timing or complete-prepare allocation benchmark.',
        source=str(source.relative_to(ROOT)),sourceSha256=sha(source),command=command,runs=runs),indent=2)+'\n')
    print(json.dumps(runs,indent=2))

if __name__=='__main__':main()
