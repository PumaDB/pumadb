#!/usr/bin/env python3
"""Archive one completed host's M18 confirmation without rewriting its raw reports."""
import argparse
import gzip
import hashlib
import json
from pathlib import Path
import tarfile

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--platform', choices=('windows','linux'), required=True)
    args = parser.parse_args()
    prefix = 'm18-final-' + args.platform
    folder = ROOT / 'artifacts/qualification' / prefix
    archive = ROOT.parent / (prefix + '-evidence.tar.gz')
    assert not archive.exists(), archive
    files = {}
    def add(path, name=None):
        assert path.is_file(), path
        files[name or path.relative_to(ROOT).as_posix()] = path
    receipts = {}
    for stage in ('prepare','test','package','performance'):
        path = folder / (stage+'.json')
        data = json.loads(path.read_text())
        assert data['complete'], stage
        for entry in data['commands']:
            assert entry['exitCode'] == 0
            assert sha(ROOT / entry['log']) == entry['sha256']
        receipts[stage] = data
    proof = json.loads((ROOT/'artifacts/performance/m18-host-final/provenance.json').read_text())
    for name,digest in proof['sourceFiles'].items(): assert sha(ROOT/name)==digest,name
    for name,digest in proof['nativeFiles'].items(): assert sha(ROOT/name)==digest,name
    tests = receipts['test']['tests']
    for row in tests:
        raw = ROOT / row['path']
        assert sha(raw) == row['sha256']
        compressed = ROOT/'docs/testing/results/m18'/(args.platform+'-t4-'+row['configuration'].lower()+'-'+row['project'].lower()+'.trx.gz')
        compressed.parent.mkdir(parents=True, exist_ok=True)
        assert not compressed.exists(), compressed
        compressed.write_bytes(gzip.compress(raw.read_bytes(),mtime=0))
        add(compressed)
        row.update(compressedTrx=compressed.relative_to(ROOT).as_posix(),compressedSha256=sha(compressed))
    test_report = ROOT/'docs/testing/results/m18'/('validation-'+args.platform+'-t4.json')
    test_report.write_text(json.dumps(dict(complete=True,platform=args.platform,
        engineSha256=proof['engineSha256'],productionSources=proof['sourceFiles'],tests=tests),indent=2)+'\n')
    add(test_report)
    for path in folder.rglob('*'):
        if not path.is_file() or {'bin','obj','cache','consumer','feed','run'} & set(path.relative_to(folder).parts): continue
        if path.suffix in ('.json','.log','.nupkg'): add(path)
    for source in ('benchmarks/results','docs/performance'):
        for path in (ROOT/source).glob('*'+prefix+'*'):
            if path.is_file(): add(path)
    for path in (ROOT/'artifacts/performance').glob(prefix+'*.log'): add(path)
    for name in ('prior-evidence.json','source-proof.json'):
        add(ROOT.parent/name,'artifacts/qualification/'+prefix+'/'+name)
    for directory,label in ((ROOT/'artifacts/native','native'),
            (ROOT/'artifacts/performance/m18-host-start','start'),
            (ROOT/'artifacts/performance/m18-host-final','final')):
        for path in directory.rglob('*'):
            if path.is_file(): add(path,'artifacts/qualification/'+prefix+'/frozen/'+label+'/'+path.relative_to(directory).as_posix())
    if args.platform == 'windows':
        add(ROOT.parents[2]/'m18-upload-t4/windows-original-inputs.json',
            'artifacts/qualification/'+prefix+'/confirmation-tools/windows-original-inputs.json')
    add(Path(__file__),'artifacts/qualification/'+prefix+'/confirmation-tools/collect-m18-platform.py')
    add(ROOT/'tools/confirm-m18-platform.py','artifacts/qualification/'+prefix+'/confirmation-tools/confirm-m18-platform.py')
    manifest = dict(kind='m18-host-confirmation-archive',platform=args.platform,engineSha256=proof['engineSha256'],
        sourceArchiveSha256=json.loads((ROOT.parent/'source-proof.json').read_text())['archiveSha256'],
        files={name:sha(path) for name,path in sorted(files.items())})
    with tarfile.open(archive,'w:gz') as saved:
        for name,path in sorted(files.items()): saved.add(path,arcname=name,recursive=False)
    manifest.update(archiveSha256=sha(archive),archiveBytes=archive.stat().st_size)
    path=ROOT.parent/(prefix+'-evidence-manifest.json')
    path.write_text(json.dumps(manifest,indent=2)+'\n')
    print(json.dumps(dict(archive=str(archive),manifest=str(path),files=len(files),bytes=archive.stat().st_size),indent=2))


if __name__ == '__main__':
    main()
