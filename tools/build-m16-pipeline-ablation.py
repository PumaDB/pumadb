#!/usr/bin/env python3
"""Isolate shared query-pipeline shape from the other M16 execution changes."""
import argparse,hashlib,json,shutil,subprocess
from datetime import datetime,timezone
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--archive',required=True);p.add_argument('--prefix',required=True)
    p.add_argument('--reference',default='4229315');a=p.parse_args()
    source=ROOT/'src/PumaDB/Api/Database.QueryPipeline.cs';name=str(source.relative_to(ROOT))
    archive=ROOT/a.archive;proof=json.loads((archive/'provenance.json').read_text())
    for file,digest in proof['sourceFiles'].items():assert sha(ROOT/file)==digest,file
    target=ROOT/'artifacts/performance'/a.prefix;assert not target.exists();target.mkdir()
    receipt=ROOT/'benchmarks/results'/(a.prefix+'-build.json');assert not receipt.exists()
    original=source.read_bytes()
    replacement=subprocess.check_output(['git','show',a.reference+':'+name],cwd=ROOT)
    assert replacement!=original
    (target/'Database.QueryPipeline.cs').write_bytes(replacement)
    build=target/'engine'
    command=['dotnet','build','src/PumaDB/PumaDB.csproj','-c','Release','--no-restore','-m:1',
             '-p:UseSharedCompilation=false','-p:OutputPath='+str(build)+'/',
             '-p:IntermediateOutputPath='+str(target/'obj')+'/']
    try:
        source.write_bytes(replacement)
        with (target/'build.log').open('x') as log:
            subprocess.run(command,cwd=ROOT,stdout=log,stderr=subprocess.STDOUT,check=True)
    finally:source.write_bytes(original)
    assert source.read_bytes()==original
    derived=target/'archive';shutil.copytree(archive,derived)
    for project in {Path(f).parts[0] for f in proof['archiveFiles'] if f.endswith('/PumaDB.dll')}:
        for suffix in ('dll','pdb'):shutil.copy2(build/('PumaDB.'+suffix),derived/project/('PumaDB.'+suffix))
    proof['engineSha256']=sha(build/'PumaDB.dll');proof['sourceFiles'][name]=sha(target/'Database.QueryPipeline.cs')
    proof['createdUtc']=datetime.now(timezone.utc).isoformat()
    proof['prototype']={'kind':'query-pipeline-ablation-not-acceptance','parent':a.archive,'reference':a.reference,
                        'sourceOverride':str((target/'Database.QueryPipeline.cs').relative_to(ROOT)),
                        'scope':'Only the shared query pipeline is restored; other current engine changes remain. Top-K key sharing/recycling admission is deliberately disabled by the original pipeline.'}
    proof['archiveFiles']={str(f.relative_to(derived)):sha(f) for f in sorted(derived.rglob('*')) if f.is_file() and f.name!='provenance.json'}
    (derived/'provenance.json').write_text(json.dumps(proof,indent=2)+'\n')
    receipt.write_text(json.dumps({'kind':'isolated-query-pipeline-ablation','command':command,
        'restoredProductionSource':{name:sha(source)},'engineSha256':proof['engineSha256'],
        'sourceOverrideSha256':proof['sourceFiles'][name],'provenanceSha256':sha(derived/'provenance.json')},indent=2)+'\n')
    print(derived.relative_to(ROOT),proof['engineSha256'])

if __name__=='__main__':main()
