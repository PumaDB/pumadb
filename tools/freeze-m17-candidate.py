#!/usr/bin/env python3
"""Archive a built candidate with unchanged harnesses and an exact source snapshot."""
import argparse
import importlib.util
from pathlib import Path
import shutil

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('baseline', ROOT / 'tools/run-m15-baseline.py')
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--archive', required=True)
    parser.add_argument('--harness', default='artifacts/performance/m17-late-c23')
    args = parser.parse_args()
    archive = ROOT / args.archive
    snapshot = archive.with_name(archive.name + '-source')
    assert not snapshot.exists(), f'Preserve prior source: {snapshot}'
    engine = ROOT / 'src/PumaDB/bin/Release/net10.0/PumaDB.dll'
    for project in {case[1] for case in base.CASES}:
        assert base.digest(ROOT / 'benchmarks' / project / 'bin/Release/net10.0/PumaDB.dll') == base.digest(engine), \
            'Rebuild the Release solution: a benchmark still contains an older engine.'
    proof = base.freeze(archive, ROOT / args.harness)
    for name, digest in proof['sourceFiles'].items():
        assert base.digest(ROOT / name) == digest
        target = snapshot / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT / name, target)
    print(proof['engineSha256'])


if __name__ == '__main__':
    main()
