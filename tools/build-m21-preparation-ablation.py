#!/usr/bin/env python3
"""Build frozen-source preparation ablations without modifying the checkout."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]


def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--variant', choices=('baseline-rebuilt','binding-only','catalog-only'), required=True)
    p.add_argument('--prefix', required=True)
    a = p.parse_args()
    original = ROOT/'artifacts/performance/m21-start-source/src/PumaDB'
    candidate = ROOT/'artifacts/performance/m21-prepare-p3-source/src/PumaDB'
    folder = ROOT/'artifacts/performance'/a.prefix
    source = ROOT/'artifacts/performance'/(a.prefix+'-source')
    assert not folder.exists() and not source.exists()
    shutil.copytree(candidate,source/'engine')
    shutil.copy2(ROOT/'Directory.Build.props',source/'Directory.Build.props')
    restore = []
    if a.variant in ('baseline-rebuilt','binding-only'):
        restore += ['Api/Database.Planner.cs','Api/Database.Storage.cs']
    if a.variant in ('baseline-rebuilt','catalog-only'):
        restore += ['Vm/SqlSemanticValidator.cs']
    for relative in restore: shutil.copy2(original/relative,source/'engine'/relative)
    files={str(f.relative_to(ROOT)):sha(f) for f in (source/'engine').rglob('*') if f.is_file()}
    if a.variant=='baseline-rebuilt':
        for f in (source/'engine').rglob('*'):
            if f.is_file(): assert sha(f)==sha(original/f.relative_to(source/'engine'))
    with (source/'build.log').open('x') as log:
        subprocess.run(['dotnet','build',str(source/'engine/PumaDB.csproj'),'-c','Release',
            '--nologo','--disable-build-servers','-m:1'],cwd=ROOT,stdout=log,stderr=subprocess.STDOUT,check=True)
    shutil.copytree(ROOT/'artifacts/performance/m21-prepare-p3',folder)
    for f in folder.glob('*/PumaDB.dll'):
        for name in ('PumaDB.dll','PumaDB.pdb'):
            shutil.copy2(source/'engine/bin/Release/net10.0'/name,f.parent/name)
    proof=json.loads((folder/'provenance.json').read_text())
    proof.update(kind='m21-preparation-ablation',variant=a.variant,sourceFiles=files,
        engineSha256=sha(folder/'PumaDB.SqlBench/PumaDB.dll'),builderSha256=sha(Path(__file__)))
    proof['archiveFiles']={str(f.relative_to(folder)):sha(f) for f in folder.rglob('*') if f.is_file() and f.name!='provenance.json'}
    (folder/'provenance.json').write_text(json.dumps(proof,indent=2)+'\n')
    print(a.variant,proof['engineSha256'])


if __name__=='__main__': main()
