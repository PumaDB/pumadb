#!/usr/bin/env python3
"""Build isolated work/conversion probes, restoring the clean production source."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess

ROOT=Path(__file__).resolve().parents[1]
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--archive',required=True);p.add_argument('--prefix',required=True)
    a=p.parse_args();archive=ROOT/a.archive;proof=json.loads((archive/'provenance.json').read_text())
    for name,digest in proof['sourceFiles'].items():assert sha(ROOT/name)==digest,name
    directory=ROOT/'artifacts/performance'/a.prefix;directory.mkdir()
    source=ROOT/'src/PumaDB/Maintenance/DatabaseImage.cs';original=source.read_bytes()
    needle=b'if(staging is not null)new BtreeDatabase(staging).CopyTo(new(destination));'
    assert original.count(needle)==1
    replacement=b'''if(staging is not null)
            {
                long probeStart=System.Diagnostics.Stopwatch.GetTimestamp();
                long probeAllocation=GC.GetAllocatedBytesForCurrentThread();
                new BtreeDatabase(staging).CopyTo(new(destination));
                double probeMs=System.Diagnostics.Stopwatch.GetElapsedTime(probeStart).TotalMilliseconds;
                long probeBytes=GC.GetAllocatedBytesForCurrentThread()-probeAllocation;
                if(Environment.GetEnvironmentVariable("PUMADB_M17_BACKUP_PHASES") is { } probePath)
                    File.AppendAllText(probePath,System.Text.Json.JsonSerializer.Serialize(new {
                        sourcePages=PageCount,sourcePageSize=source.PageSize,destinationPageSize=destination.PageSize,
                        durability=destination.Options.Durability.ToString(),fullFileSync=destination.Options.FullFileSync,
                        conversionMs=probeMs,conversionAllocatedBytes=probeBytes
                    })+"\\n");
            }'''
    changed=original.replace(needle,replacement);override=directory/'DatabaseImage.cs';override.write_bytes(changed)
    output=directory/'engine'
    command=['dotnet','build','src/PumaDB/PumaDB.csproj','-c','Release','--no-restore','-m:1','-nr:false',
        '-p:UseSharedCompilation=false','-p:DefineConstants=PUMADB_WORK_DIAGNOSTICS',
        '-p:OutputPath='+str(output)+'/', '-p:IntermediateOutputPath='+str(directory/'obj')+'/']
    try:
        source.write_bytes(changed)
        with (directory/'build.log').open('x') as log:subprocess.run(command,cwd=ROOT,stdout=log,stderr=subprocess.STDOUT,check=True)
    finally:source.write_bytes(original)
    assert source.read_bytes()==original
    receipt=dict(kind='m17-late-instrumentation-build',engineSha256=sha(output/'PumaDB.dll'),
        cleanEngineSha256=proof['engineSha256'],command=command,sourceFiles=proof['sourceFiles'],
        sourceOverrides={str(override.relative_to(ROOT)):sha(override)},
        scope='WORK counters plus an exclusive OnlineBackup final CopyTo time/allocation probe. Original production source is restored. File output is after the measured conversion. This build is attribution only; its elapsed/native ratios are never acceptance.')
    path=ROOT/'benchmarks/results'/(a.prefix+'-build.json');assert not path.exists()
    path.write_text(json.dumps(receipt,indent=2)+'\n');print(output.relative_to(ROOT))
if __name__=='__main__':main()
