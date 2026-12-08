#!/usr/bin/env python3
"""Build isolated sorter ablations, restoring production sources in a finally block."""
import argparse,hashlib,json,subprocess
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
def sha(data):return hashlib.sha256(data).hexdigest()
def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--prefix',required=True);args=p.parse_args()
    sorter=ROOT/'src/PumaDB/Storage/RecordSorter.cs';pipeline=ROOT/'src/PumaDB/Api/Database.QueryPipeline.cs'
    originals={f:f.read_bytes() for f in (sorter,pipeline)}
    report=ROOT/'benchmarks/results'/(args.prefix+'-build.json');assert not report.exists()
    proofs=[]
    def replace_once(file,before,after):
        source=file.read_text();assert source.count(before)==1,(file,before)
        file.write_text(source.replace(before,after,1))
    try:
        for kind in ('no-recycle','separate-keys'):
            for f,data in originals.items():f.write_bytes(data)
            replace_once(sorter,'worst.Keys.Length==0 && worst.Values.Length==values.Length','worst.Keys.Length==int.MaxValue && worst.Values.Length==values.Length')
            if kind=='separate-keys':
                declaration='bool projectedKeys=' if 'bool projectedKeys=' in pipeline.read_text() else 'int[]? projectedKeys='
                replace_once(pipeline,declaration,declaration+'plan.Order.Length<0 && ')
            target=ROOT/'artifacts/performance'/(args.prefix+'-'+kind);assert not target.exists();target.mkdir()
            sources={str(f.relative_to(ROOT)):sha(f.read_bytes()) for f in originals}
            for f in originals:(target/f.name).write_bytes(f.read_bytes())
            command=['dotnet','build','src/PumaDB/PumaDB.csproj','-c','Release','--no-restore','-m:1','-p:UseSharedCompilation=false',
                     '-p:OutputPath='+str(target)+'/', '-p:IntermediateOutputPath='+str(target/'obj')+'/']
            with (target/'build.log').open('x') as log:subprocess.run(command,cwd=ROOT,stdout=log,stderr=subprocess.STDOUT,check=True)
            proofs.append(dict(kind=kind,command=command,sourceOverrides=sources,engineSha256=sha((target/'PumaDB.dll').read_bytes()),
                files={str(f.relative_to(ROOT)):sha(f.read_bytes()) for f in target.iterdir() if f.is_file()}))
            print(kind,'built',flush=True)
    finally:
        for f,data in originals.items():f.write_bytes(data)
    for f,data in originals.items():assert f.read_bytes()==data
    report.write_text(json.dumps(dict(kind='isolated-sorter-ablations',
        restoredProductionSources={str(f.relative_to(ROOT)):sha(data) for f,data in originals.items()},builds=proofs),indent=2)+'\n')
if __name__=='__main__':main()
