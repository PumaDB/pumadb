#!/usr/bin/env python3
"""Build an isolated removal of the M17 numeric-cell fast path for attribution."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess

ROOT=Path(__file__).resolve().parents[1]
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--archive',required=True);p.add_argument('--prefix',required=True)
    a=p.parse_args();archive=ROOT/a.archive;proof=json.loads((archive/'provenance.json').read_text())
    for file,digest in proof['sourceFiles'].items():assert sha(ROOT/file)==digest,file
    source=ROOT/'src/PumaDB/Vm/SqliteMath.cs';name=str(source.relative_to(ROOT));original=source.read_bytes()
    target=ROOT/'artifacts/performance'/a.prefix;assert not target.exists();target.mkdir()
    replacement=subprocess.check_output(['git','show','2e83724c:'+name],cwd=ROOT)
    assert replacement!=original
    override=target/'SqliteMath.cs';override.write_bytes(replacement);build=target/'engine'
    command=['dotnet','build','src/PumaDB/PumaDB.csproj','-c','Release','--no-restore','-m:1','-nr:false',
             '-p:UseSharedCompilation=false','-p:OutputPath='+str(build)+'/',
             '-p:IntermediateOutputPath='+str(target/'obj')+'/','-v:q']
    try:
        source.write_bytes(replacement)
        with (target/'build.log').open('x') as log:subprocess.run(command,cwd=ROOT,stdout=log,stderr=subprocess.STDOUT,check=True)
    finally:source.write_bytes(original)
    assert source.read_bytes()==original
    derived=target/'archive';shutil.copytree(archive,derived)
    for project in {Path(f).parts[0] for f in proof['archiveFiles'] if f.endswith('/PumaDB.dll')}:
        for suffix in ('dll','pdb'):shutil.copy2(build/('PumaDB.'+suffix),derived/project/('PumaDB.'+suffix))
    proof['engineSha256']=sha(build/'PumaDB.dll');proof['sourceFiles'][name]=sha(override)
    proof['prototype']=dict(kind='math-affinity-ablation-not-acceptance',parent=a.archive,
        sourceOverride=str(override.relative_to(ROOT)),reference='2e83724c',
        scope='Only SqliteMath reverts to copying numeric cells through affinity. All other current preparation and execution code remains. Run complete parity-function families; diagnostics cannot replace production gates.')
    proof['archiveFiles']={str(f.relative_to(derived)):sha(f) for f in sorted(derived.rglob('*')) if f.is_file() and f.name!='provenance.json'}
    (derived/'provenance.json').write_text(json.dumps(proof,indent=2)+'\n')
    receipt=ROOT/'benchmarks/results'/(a.prefix+'-build.json');assert not receipt.exists()
    receipt.write_text(json.dumps(dict(kind='m17-math-ablation-build',command=command,
        restoredSourceSha256=sha(source),overrideSha256=sha(override),engineSha256=proof['engineSha256'],
        provenanceSha256=sha(derived/'provenance.json')),indent=2)+'\n')
    print(derived.relative_to(ROOT),proof['engineSha256'])


if __name__=='__main__':main()
