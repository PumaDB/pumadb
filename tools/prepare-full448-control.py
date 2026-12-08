#!/usr/bin/env python3
"""Give an archived engine the current frozen harness without changing either input."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
from pathlib import Path
import shutil

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline', type=Path, required=True)
    parser.add_argument('--current', type=Path, required=True)
    parser.add_argument('--destination', type=Path, required=True)
    args = parser.parse_args()
    baseline = args.baseline.resolve()
    current = args.current.resolve()
    destination = args.destination.resolve()
    before = json.loads((baseline / 'provenance.json').read_text())
    after = json.loads((current / 'provenance.json').read_text())
    assert not destination.exists()
    for archive, proof in ((baseline, before), (current, after)):
        for name, digest in proof['archiveFiles'].items():
            assert sha(archive / name) == digest, name
        for name, digest in proof['nativeFiles'].items():
            assert sha(ROOT / name) == digest, name
    assert all(after['nativeFiles'][name] == digest for name, digest in before['nativeFiles'].items())
    shutil.copytree(baseline, destination)
    for project in current.iterdir():
        if project.is_dir():
            for suffix in ('.dll', '.pdb', '.deps.json', '.runtimeconfig.json'):
                name = project.name + suffix
                if (project / name).exists():
                    shutil.copy2(project / name, destination / project.name / name)
    before.update(createdUtc=datetime.now(timezone.utc).isoformat(),
        originalEngineArchive=str(baseline), originalEngineProvenanceSha256=sha(baseline / 'provenance.json'),
        harnessArchive=str(current), harnessProvenanceSha256=sha(current / 'provenance.json'),
        purpose='Matched historical/current control: original engine and native inputs with identical current harness bytes.',
        archiveFiles={file.relative_to(destination).as_posix(): sha(file)
            for file in sorted(destination.rglob('*')) if file.is_file() and file.name != 'provenance.json'})
    (destination / 'provenance.json').write_text(json.dumps(before, indent=2) + '\n')
    print(before['engineSha256'])


if __name__ == '__main__':
    main()
