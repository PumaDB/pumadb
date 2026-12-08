#!/usr/bin/env python3
"""Export completed remote 448-scenario evidence with verified hashes."""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import tarfile

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prefix', required=True)
    parser.add_argument('--platform', choices=('windows', 'linux'), required=True)
    parser.add_argument('--batch', required=True)
    args = parser.parse_args()
    manifest = json.loads((ROOT / 'benchmarks/results' / (args.prefix + '-manifest.json')).read_text())
    assert manifest['completedUtc'] and len(manifest['runs']) == 46
    summary_path = ROOT / 'benchmarks/results' / (args.prefix + '-summary.json')
    summary = json.loads(summary_path.read_text())
    assert summary['populationCount'] == 448 and summary['independentRuns'] == 2
    assert sha(ROOT / summary['manifest']) == summary['manifestSha256']
    archive = ROOT / manifest['archive']
    proof_path = archive / 'provenance.json'
    assert sha(proof_path) == manifest['provenanceSha256']
    proof = json.loads(proof_path.read_text())
    spec = importlib.util.spec_from_file_location('baseline', ROOT / 'tools/run-m15-baseline.py')
    base = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(base)
    base.validate_archive(archive, proof)
    prepare = json.loads((ROOT / 'artifacts/full448/prepare.json').read_text())
    assert prepare['complete'] and prepare['engineSha256'] == proof['engineSha256']
    for command in prepare['commands']:
        assert command['exitCode'] == 0
        assert sha(ROOT / command['log']) == command['sha256']
    saved_root = f'artifacts/{args.batch}/{args.platform}'
    files = {}

    def add(file, name=None):
        assert file.is_file(), file
        key = name or file.relative_to(ROOT).as_posix()
        if key in files:
            assert files[key] == file
        files[key] = file

    for run in manifest['runs']:
        for entry in run['reports']:
            file = ROOT / entry['path']
            assert sha(file) == entry['sha256']
            add(file)
        add(ROOT / run['log'], saved_root + '/logs/' + Path(run['log']).name)
    for suffix in ('-manifest.json', '-summary.json'):
        add(ROOT / 'benchmarks/results' / (args.prefix + suffix))
    add(ROOT / 'docs/performance' / ('performance-' + args.prefix + '-scenarios.md'))
    for file in (ROOT / 'artifacts/full448').iterdir():
        if file.is_file():
            add(file, saved_root + '/build/' + file.name)
    for file in archive.rglob('*'):
        if file.is_file():
            add(file, saved_root + '/frozen/' + file.relative_to(archive).as_posix())
    for name in proof['nativeFiles']:
        if name.startswith('artifacts/native/'):
            add(ROOT / name, saved_root + '/native/' + name.removeprefix('artifacts/native/'))
    for name in ('source-manifest.json', 'tools/prepare-full448-host.py', 'tools/run-m15-baseline.py',
                 'tools/report-m15-baseline.py', 'tools/collect-full448-host.py'):
        add(ROOT / name, saved_root + '/inputs/' + name)
    for file in ROOT.parent.glob('*.log'):
        add(file, saved_root + '/setup/' + file.name)
    evidence = ROOT.parent / ('evidence-' + args.platform + '.tar.gz')
    receipt_path = ROOT.parent / ('evidence-' + args.platform + '-manifest.json')
    assert not evidence.exists() and not receipt_path.exists()
    receipt = dict(kind='full448-remote-evidence', prefix=args.prefix, platform=args.platform,
        engineSha256=proof['engineSha256'], files={name: sha(file) for name, file in sorted(files.items())})
    with tarfile.open(evidence, 'w:gz') as tar:
        for name, file in sorted(files.items()):
            assert sha(file) == receipt['files'][name]
            tar.add(file, arcname=name, recursive=False)
    receipt.update(archiveSha256=sha(evidence), archiveBytes=evidence.stat().st_size)
    receipt_path.write_text(json.dumps(receipt, indent=2) + '\n')
    print(json.dumps(dict(archive=str(evidence), manifest=str(receipt_path), files=len(files),
        bytes=evidence.stat().st_size, sha256=receipt['archiveSha256']), indent=2))


if __name__ == '__main__':
    main()
