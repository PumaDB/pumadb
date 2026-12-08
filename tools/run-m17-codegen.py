#!/usr/bin/env python3
"""Record generated code under complete, unchanged family histories; diagnostic only."""
import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import shutil
import subprocess

ROOT=Path(__file__).resolve().parents[1]
spec=importlib.util.spec_from_file_location('paired',ROOT/'tools/run-m15-foundations.py')
paired=importlib.util.module_from_spec(spec);spec.loader.exec_module(paired)
base=paired.baseline


def code_blocks(log):
    """Fail closed when concurrent JIT output interrupts a method's listing."""
    result=[]
    for match in re.finditer(r'^; Assembly listing for method ([^\n]+)\n(.*?)(?=^; Assembly listing for method |\Z)',log,re.M|re.S):
        body=match[2];size=re.search(r'^; Total bytes of code (\d+)',body,re.M)
        prefix=body[:size.end()] if size is not None else body
        offsets=[int(value,16) for value in re.findall(r'^G_M\d+_IG\d+:.*offset=0x([0-9A-Fa-f]+)',prefix,re.M)]
        instructions=re.findall(r'^ {12}([a-z][^\n]*)',prefix,re.M)
        claimed=int(size[1]) if size is not None else None
        # ARM64 instructions are four bytes. Literal pools/alignment can make
        # this strict check inconclusive; never attach another JIT's footer.
        reliable=(claimed is not None and bool(offsets) and offsets[0]==0 and
                  offsets==sorted(set(offsets)) and max(offsets)<claimed and
                  len(instructions)*4==claimed)
        result.append(dict(method=match[1],bytes=claimed if reliable else None,
            claimedFooterBytes=claimed,completeArm64Listing=reliable,
            instructionCount=len(instructions),largestBlockOffset=max(offsets,default=None),
            instructionSha256=hashlib.sha256('\n'.join(instructions).encode()).hexdigest() if reliable else None))
    return result


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--baseline',required=True);p.add_argument('--current',required=True)
    p.add_argument('--prefix',required=True)
    p.add_argument('--family',choices=['math','preparation','queries','fts','builtins','operators','api','rtree','codecs','vfs'],required=True)
    p.add_argument('--runtime',choices=['untiered','default','both'],default='both')
    p.add_argument('--methods',help='Optional JitDisasm method selection; family/history stays unchanged.')
    p.add_argument('--separate-jit-log',action='store_true',help='Keep JIT listings separate from benchmark stdout to avoid interleaving.')
    a=p.parse_args()
    flag,count,methods={
        'math':('--parity-functions',28,'PumaDB.Vm.SqliteMath:Invoke PumaDB.Vm.ProjectionProgram:EvaluateFunction'),
        'preparation':('--queries',38,'*:MoveNext'),
        'queries':('--m16-diagnostics',74,'*:MoveNext'),
        'fts':('--m15-extensions-diagnostics',52,'*:Match *:Locate *:ReadRow *:LoadPositions *:DecodePositions *:Reverse *:StartReversePage'),
        'builtins':('--builtins',60,'PumaDB.Vm.ProjectionProgram:ProjectRow PumaDB.Vm.ProjectionProgram:EvaluateValues PumaDB.Vm.ProjectionProgram:EvaluateFunction PumaDB.Vm.ProjectionProgram:ExecuteOperations PumaDB.Vm.ExpressionRuntime:CompiledFunction PumaDB.Values.SqlitePrintf:FormatUtf8 PumaDB.Values.SqliteNumeric:PrintfReal'),
        'operators':('--m16-diagnostics',74,'PumaDB.Vm.ProjectionProgram:ProjectRow PumaDB.Core.RecordCodec:DecodeInto PumaDB.Core.RecordCodec:DecodeIndexInto PumaDB.Core.RecordCodec:NumericIndexField'),
        'api':('--api',14,'PumaDB.Api.Database:InvokeAggregateStep PumaDB.Api.Database:InvokeFunction PumaDB.Api.Database+QueryAggregate:Step PumaDB.Api.Database:AggregateTableScan PumaDB.Api.Database:EvaluateWindowPartition PumaDB.Api.Database:EvaluateManagedRowsWindow PumaDB.Api.Database:RowsBoundary PumaDB.Api.Database:ComputeWindows PumaDB.Api.ManagedAggregate:* PumaDB.Vm.BoundKeyComparison:Compare'),
        'rtree':('--extensions',39,'PumaDB.Extensions.RtreeTable:Flush PumaDB.Extensions.RtreeTable:Load PumaDB.Extensions.RtreeTable:Insert PumaDB.Extensions.RtreeTable:Split PumaDB.Extensions.RtreeTable:SortByDimension PumaDB.Extensions.RtreeTable+Cursor:Pass PumaDB.Extensions.RtreeTable+Cursor:Filter'),
        'codecs':('',69,'PumaDB.Core.SqliteVarint:* PumaDB.PrimitiveBench.RepresentativeBench:Managed PumaDB.PrimitiveBench.RepresentativeBench:ManagedValidated'),
        'vfs':('',10,'PumaDB.Platform.MacOsVfs+MacFile:TryLock PumaDB.Platform.MacOsVfs+MacFile:TryLockDatabaseShared PumaDB.Platform.MacOsVfs+MacFile:LockRangeSlow'),
    }[a.family]
    project={'codecs':'PumaDB.PrimitiveBench','vfs':'PumaDB.VfsBench'}.get(a.family,'PumaDB.SqlBench')
    suffixes=next(c[3] for c in base.CASES if c[0]=='m1-codecs') if a.family=='codecs' else {'':count}
    if a.methods:methods=a.methods
    directory=ROOT/'artifacts/performance'/a.prefix;assert not directory.exists();directory.mkdir()
    shutil.copy2(Path(__file__).resolve(),directory/'run-m17-codegen.py')
    path=ROOT/'benchmarks/results'/(a.prefix+'-codegen.json');assert not path.exists()
    proof=dict(kind='m17-generated-code-diagnostic',configuration=vars(a),runs=[],
        caveat='Full family and original warmups, one process per engine/runtime. Disassembly changes compilation timing: no codegen timing is acceptance. A code size is reported only when the ARM64 listing passes strict footer/offset/instruction-count checks. Interleaved or incomplete listings retain a null size. Instruction hashes preserve every literal, including addresses: they are not address-independent machine-code equivalence proofs. Code size/JIT tier does not by itself measure CPU contribution.',
        sources=base.files_digest([Path(__file__).resolve(),*sorted((ROOT/'benchmarks'/project).glob('*.cs'))]))
    copies={}
    for role in ('baseline','current'):
        archive=ROOT/getattr(a,role);engine=paired.validate(archive)
        target=directory/role
        shutil.copytree(archive/project if a.family in ('codecs','vfs') else ROOT/'benchmarks'/project/'bin/Release/net10.0',target)
        for name in ('PumaDB.dll','PumaDB.pdb'):shutil.copy2(archive/project/name,target/name)
        copies[role]=target
        proof[role]=dict(engineSha256=engine['engineSha256'],provenanceSha256=base.digest(archive/'provenance.json'),files=base.files_digest(f for f in target.iterdir() if f.is_file()))
    assert base.digest(copies['baseline']/(project+'.dll'))==base.digest(copies['current']/(project+'.dll'))
    base.write(path,proof)
    for runtime in ('untiered','default') if a.runtime=='both' else (a.runtime,):
        for role,target in copies.items():
            stem=a.prefix+'-'+runtime+'-'+role
            output=ROOT/'benchmarks/results'/(stem+'.json');logpath=directory/(runtime+'-'+role+'.log')
            consolepath=directory/(runtime+'-'+role+'-console.log') if a.separate_jit_log else logpath
            assert not output.exists()
            env={k:v for k,v in os.environ.items() if not k.startswith('PUMADB_')}
            env.update(DOTNET_JitDisasm=methods,DOTNET_JitDisasmAssemblies='PumaDB '+project)
            if a.separate_jit_log:env['DOTNET_JitStdOutFile']=str(logpath)
            else:env.pop('DOTNET_JitStdOutFile',None)
            if runtime=='untiered':env['DOTNET_TieredCompilation']='0'
            else:env.pop('DOTNET_TieredCompilation',None)
            if a.family in ('queries','operators'):env.update(PUMADB_M16_ROWS='1000,10000',PUMADB_M16_JIT_INFO='1')
            if a.family=='fts':env['PUMADB_M15_JIT_INFO']='1'
            command=['dotnet',str(target/(project+'.dll')),*([flag] if flag else []),str(output)]
            with consolepath.open('x') as log:subprocess.run(command,cwd=ROOT,env=env,stdout=log,stderr=subprocess.STDOUT,check=True)
            reports=[]
            for suffix,expected in suffixes.items():
                part=output.with_name(output.stem+suffix+'.json')
                data=json.loads(part.read_text());assert len(data['measurements'])==expected
                assert data['managedAssemblySha256']==proof[role]['engineSha256']
                reports.append(dict(path=str(part.relative_to(ROOT)),sha256=base.digest(part),scenarios=expected))
            blocks=code_blocks(logpath.read_text())
            assert blocks,'No generated code captured; inspect '+str(logpath)
            proof['runs'].append(dict(role=role,runtime=runtime,command=command,scenarios=count,code=blocks,
                reports=reports,
                report=str(output.relative_to(ROOT)),reportSha256=base.digest(output),
                consoleLog=str(consolepath.relative_to(ROOT)),consoleLogSha256=base.digest(consolepath),
                log=str(logpath.relative_to(ROOT)),logSha256=base.digest(logpath)))
            base.write(path,proof);print(stem,len(blocks),'code bodies',flush=True)
    for role in copies:
        for file,sha in proof[role]['files'].items():assert base.digest(ROOT/file)==sha,file
    proof['completedUtc']=base.now();base.write(path,proof)


if __name__=='__main__':main()
