#!/usr/bin/env python3
"""Freeze reconstructable M18 source inputs for the final host confirmation."""
import hashlib
import json
from pathlib import Path
import subprocess
import tarfile

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    archive = ROOT / 'artifacts/performance/m18-final-source.tar.gz'
    manifest = ROOT / 'benchmarks/results/m18-final-source-manifest.json'
    assert not archive.exists() and not manifest.exists(), 'Preserve the existing snapshot.'
    previous = json.loads((ROOT / 'benchmarks/results/m18-start-source-manifest.json').read_text())
    candidates = set(previous['files'])
    candidates.update(subprocess.check_output(
        ['git', 'ls-files', '--cached', '--others', '--exclude-standard', '-z'], cwd=ROOT
    ).decode().split('\0'))
    files = {}
    required_reports = {'m18-start-source-manifest.json', 'm18-planning-inventory.json'}
    for name in sorted(candidates):
        file = ROOT / name
        if not file.is_file() or {'bin', 'obj', '__pycache__'} & set(file.parts):
            continue
        if name.startswith(('docs/testing/results/', 'benchmarks/results/')) and file.name not in required_reports:
            continue
        if name.startswith('artifacts/') and not name.startswith('artifacts/native/'):
            continue
        files[name] = sha(file)
    candidate = json.loads((ROOT / 'artifacts/performance/m18-t4/provenance.json').read_text())
    for name, digest in candidate['sourceFiles'].items():
        assert files[name] == digest, name
    with tarfile.open(archive, 'w:gz') as saved:
        for name, digest in files.items():
            assert sha(ROOT / name) == digest, name
            saved.add(ROOT / name, arcname=name, recursive=False)
    report = dict(kind='m18-final-reconstructable-source', archive=archive.relative_to(ROOT).as_posix(),
        archiveSha256=sha(archive), files=files, macosEngineSha256=candidate['engineSha256'],
        startingArchiveSha256=previous['sha256'],
        scope='Production/generated sources, tests, samples, tools, fixtures and pinned SQLite. '
              'Per-host native binaries replace only the isolated native artifact copies after input verification. '
              'Final reports are archived separately; they do not change production sources.')
    manifest.write_text(json.dumps(report, indent=2) + '\n')
    print(json.dumps(dict(archive=report['archive'], sha256=report['archiveSha256'], files=len(files)), indent=2))


if __name__ == '__main__':
    main()
