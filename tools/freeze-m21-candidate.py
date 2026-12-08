#!/usr/bin/env python3
"""Freeze a built engine with unchanged M21 harnesses and a source snapshot."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--name', required=True)
    parser.add_argument('--baseline', default='artifacts/performance/m21-prepare-p3')
    args = parser.parse_args()
    archive = ROOT / 'artifacts/performance' / args.name
    snapshot = archive.with_name(archive.name + '-source')
    assert not archive.exists() and not snapshot.exists(), 'Preserve earlier evidence'
    baseline = ROOT / args.baseline
    proof = json.loads((baseline / 'provenance.json').read_text())
    for path, digest in proof['archiveFiles'].items():
        assert sha(baseline / path) == digest, path
    for path, digest in proof['nativeFiles'].items():
        assert sha(ROOT / path) == digest, path
    source = {}
    for path in (ROOT / 'src/PumaDB').rglob('*'):
        if not path.is_file() or {'bin', 'obj'}.intersection(path.parts):
            continue
        relative = path.relative_to(ROOT)
        target = snapshot / relative
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(path, target)
        if path.suffix in ('.cs', '.csproj', '.c', '.h'):
            source[str(relative)] = sha(path)
    shutil.copy2(ROOT / 'Directory.Build.props', snapshot / 'Directory.Build.props')
    shutil.copytree(baseline, archive)
    binary = ROOT / 'src/PumaDB/bin/Release/net10.0'
    for folder in archive.iterdir():
        if folder.is_dir() and (folder / 'PumaDB.dll').exists():
            for name in ('PumaDB.dll', 'PumaDB.pdb'):
                shutil.copy2(binary / name, folder / name)
    proof.update(kind='m21-engine-candidate', createdUtc=datetime.now(timezone.utc).isoformat(), sourceFiles=source,
                 sourceSnapshot=str(snapshot.relative_to(ROOT)),
                 engineSha256=sha(binary / 'PumaDB.dll'),
                 gitCommit=subprocess.check_output(['git', 'rev-parse', 'HEAD'], cwd=ROOT, text=True).strip(),
                 harnessArchive=args.baseline, harnessProvenanceSha256=sha(baseline / 'provenance.json'),
                 freezerSha256=sha(Path(__file__)))
    proof['archiveFiles'] = {str(p.relative_to(archive)): sha(p) for p in archive.rglob('*')
                             if p.is_file() and p.name != 'provenance.json'}
    (archive / 'provenance.json').write_text(json.dumps(proof, indent=2) + '\n')
    print(args.name, proof['engineSha256'])


if __name__ == '__main__':
    main()
