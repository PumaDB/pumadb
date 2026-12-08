#!/usr/bin/env python3
"""Pair a recorded historical engine with current frozen harnesses/native references."""
import argparse
import copy
import importlib.util
import json
from pathlib import Path
import shutil

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('runner', ROOT / 'tools/run-m15-foundations.py')
runner = importlib.util.module_from_spec(spec)
spec.loader.exec_module(runner)
base = runner.baseline


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--engine', required=True, help='Directory containing the historical PumaDB.dll/.pdb.')
    parser.add_argument('--evidence', required=True, help='Historical JSON manifest recording this engine SHA-256.')
    parser.add_argument('--harness', required=True, help='Current immutable M15 archive.')
    parser.add_argument('--archive', required=True)
    args = parser.parse_args()
    engine, evidence, target = (ROOT / getattr(args, k) for k in ('engine', 'evidence', 'archive'))
    sha = base.digest(engine / 'PumaDB.dll')
    recorded = json.loads(evidence.read_text())
    assert any(run.get('engineSha256') == sha for run in recorded['runs']), 'Historical engine is not authenticated by the supplied manifest.'
    template = ROOT / args.harness
    proof = copy.deepcopy(runner.validate(template))
    assert not target.exists(), 'Preserve prior archives.'
    target.mkdir(parents=True)
    for project in sorted({c[1] for c in base.CASES}):
        shutil.copytree(template / project, target / project)
        for name in ('PumaDB.dll', 'PumaDB.pdb'):
            shutil.copy2(engine / name, target / project / name)
    proof.update(createdUtc=base.now(), gitCommit=None, initialGitStatus=[], sourceFiles={}, engineSha256=sha,
        historicalEngine=args.engine, historicalEvidence=args.evidence, historicalEvidenceSha256=base.digest(evidence),
        sourceProvenance='Historical binary authenticated by its recorded digest. Original source snapshot is not reconstructed by this import.',
        harnessArchive=args.harness, harnessProvenanceSha256=base.digest(template / 'provenance.json'),
        archiveFiles={str(p.relative_to(target)): base.digest(p) for p in target.rglob('*') if p.is_file()})
    base.write(target / 'provenance.json', proof)
    print(sha)


if __name__ == '__main__':
    main()
