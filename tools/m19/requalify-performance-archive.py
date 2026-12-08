#!/usr/bin/env python3
"""Requalify an unchanged performance archive after a test-only Tcl observer edit."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil

ROOT = Path(__file__).resolve().parents[2]
OBSERVER = 'artifacts/native/m19-testfixture/m19observer.dylib'


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--archive', required=True)
    parser.add_argument('--output', required=True)
    args = parser.parse_args()
    origin, destination = (ROOT / args.archive).resolve(), (ROOT / args.output).resolve()
    assert not destination.exists()
    proof_path = origin / 'provenance.json'
    proof = json.loads(proof_path.read_text())
    for name, expected in proof['archiveFiles'].items():
        assert digest(origin / name) == expected, name
    changes = {}
    for name, expected in proof['nativeFiles'].items():
        actual = digest(ROOT / name)
        if actual != expected:
            assert name == OBSERVER, f'Timed native dependency or metadata changed: {name}'
            changes[name] = dict(archived=expected, current=actual)
    assert changes, 'No observer drift to requalify'
    # Preserve the original proof and all DLLs. This library only observes Tcl
    # parity tests; none of the six frozen performance harnesses loads it.
    shutil.copytree(origin, destination)
    proof['testObserverRequalification'] = dict(
        archive=str(origin.relative_to(ROOT)), provenanceSha256=digest(proof_path),
        sourceSnapshot=str(origin.with_name(origin.name + '-source').relative_to(ROOT)),
        changes=changes,
        boundary='Only the untimed M19 Tcl observer changed. Engine, six harnesses, all timed native libraries, build metadata and original source proof are unchanged. Original archive remains intact.')
    for name, change in changes.items():
        proof['nativeFiles'][name] = change['current']
    (destination / 'provenance.json').write_text(json.dumps(proof, indent=2) + '\n')
    for name, expected in proof['archiveFiles'].items():
        assert digest(destination / name) == expected, name
    print(json.dumps(proof['testObserverRequalification'], indent=2))


if __name__ == '__main__':
    main()
