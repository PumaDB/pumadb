#!/usr/bin/env python3
"""Capture complete API/extension families for sampled runtime attribution only."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
from datetime import datetime, timezone

ROOT=Path(__file__).resolve().parents[1]
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--baseline',required=True);p.add_argument('--current',required=True)
    p.add_argument('--prefix',required=True)
    p.add_argument('--family',choices=('api','rtree'),default='api')
    p.add_argument('--runtime',choices=('both','default','untiered'),default='both');a=p.parse_args()
    option,scenarios,frames=('--api',14,('PumaDB.Api.Database.ComputeWindows','PumaDB.Api.Database.EvaluateWindowPartition')) if a.family=='api' else (
        '--extensions',39,('PumaDB.Extensions.RtreeTable.Update','PumaDB.Extensions.RtreeTable.Insert','PumaDB.Extensions.RtreeTable.Split','PumaDB.Extensions.RtreeTable.Flush'))
    folder=ROOT/'artifacts/performance'/a.prefix;folder.mkdir()
    proof=dict(kind='m17-'+a.family+'-runtime-profile',configuration=vars(a),runs=[],
        caveat=f'Full original {scenarios}-case family, original warmups and sample counts. Tracing changes compilation/allocation history; no timing here qualifies performance. Allocation ticks and macOS safepoint-biased sampled thread time are attribution estimates, not exact allocation sizes or CPU shares.')
    analyzer=ROOT/'tools/PumaDB.PreparationProfile'
    command=['dotnet','build',str(analyzer/'PumaDB.PreparationProfile.csproj'),'-c','Release',
             '--no-restore','-p:UseSharedCompilation=false','-nodeReuse:false','-m:1']
    with (folder/'analyzer-build.log').open('x') as log:
        subprocess.run(command,cwd=ROOT,stdout=log,stderr=subprocess.STDOUT,check=True)
    parser=analyzer/'bin/Release/net10.0/PumaDB.PreparationProfile.dll'
    proof['analyzer']={str(path.relative_to(ROOT)):sha(path) for path in
        [analyzer/'Program.cs',analyzer/'PumaDB.PreparationProfile.csproj',parser,Path(__file__).resolve()]}
    manifest=ROOT/'benchmarks/results'/(a.prefix+'-manifest.json');assert not manifest.exists()
    def save():manifest.write_text(json.dumps(proof,indent=2)+'\n')
    save()
    for role in ('baseline','current'):
        archive=ROOT/getattr(a,role);provenance=json.loads((archive/'provenance.json').read_text())
        target=folder/role;shutil.copytree(archive/'PumaDB.SqlBench',target)
        assert sha(target/'PumaDB.dll')==provenance['engineSha256']
        proof[role]=dict(engineSha256=provenance['engineSha256'],provenanceSha256=sha(archive/'provenance.json'),
            files={str(path.relative_to(ROOT)):sha(path) for path in target.iterdir() if path.is_file()})
    assert sha(folder/'baseline/PumaDB.SqlBench.dll')==sha(folder/'current/PumaDB.SqlBench.dll')
    for runtime in ('default','untiered') if a.runtime=='both' else (a.runtime,):
        for role in ('baseline','current'):
            stem=a.prefix+'-'+runtime+'-'+role;trace=folder/(runtime+'-'+role+'.nettrace')
            report=ROOT/'benchmarks/results'/(stem+'.json');assert not report.exists()
            env={k:v for k,v in os.environ.items() if not k.startswith('PUMADB_')}
            if runtime=='untiered':env['DOTNET_TieredCompilation']='0'
            else:env.pop('DOTNET_TieredCompilation',None)
            command=[str(ROOT/'artifacts/tools/dotnet-trace'),'collect','--profile','dotnet-sampled-thread-time,gc-verbose',
                '--output',str(trace),'--','dotnet',str(folder/role/'PumaDB.SqlBench.dll'),option,str(report)]
            with (folder/(runtime+'-'+role+'.log')).open('x') as log:
                subprocess.run(command,cwd=ROOT,env=env,stdout=log,stderr=subprocess.STDOUT,check=True)
            data=json.loads(report.read_text())
            assert data['managedAssemblySha256']==proof[role]['engineSha256'] and len(data['measurements'])==scenarios
            reports=[report];analyses=[]
            for frame in frames:
                short=frame.rsplit('.',1)[1]
                output=ROOT/'benchmarks/results'/(stem+'-'+short+'.json')
                command2=['dotnet',str(parser),str(trace),str(output),frame]
                with (folder/(runtime+'-'+role+'-'+short+'.log')).open('x') as log:
                    subprocess.run(command2,cwd=ROOT,stdout=log,stderr=subprocess.STDOUT,check=True)
                reports.append(output);analyses.append(command2)
            proof['runs'].append(dict(role=role,runtime=runtime,command=command,analysisCommands=analyses,
                trace=str(trace.relative_to(ROOT)),traceSha256=sha(trace),
                reports={str(path.relative_to(ROOT)):sha(path) for path in reports}))
            save();print(stem,'complete',flush=True)
    proof['completedUtc']=datetime.now(timezone.utc).isoformat();save()
if __name__=='__main__':main()
