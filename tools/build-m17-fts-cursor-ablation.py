#!/usr/bin/env python3
"""Build only the FTS reusable-iterator toggle for default-history attribution."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--archive', required=True)
    p.add_argument('--prefix', required=True)
    a = p.parse_args()
    archive = ROOT / a.archive
    proof = json.loads((archive / 'provenance.json').read_text())
    for file, digest in proof['sourceFiles'].items():
        assert sha(ROOT / file) == digest, file
    source = ROOT / 'src/PumaDB/Extensions/FtsModule.cs'
    original = source.read_bytes()
    needle = b'internal override bool ReuseCursor=>true;'
    assert original.count(needle) == 1
    replacement = original.replace(needle, b'internal override bool ReuseCursor=>false;')
    target = ROOT / 'artifacts/performance' / a.prefix
    assert not target.exists(), target
    target.mkdir()
    override = target / 'FtsModule.cs'
    override.write_bytes(replacement)
    build = target / 'engine'
    command = ['dotnet', 'build', 'src/PumaDB/PumaDB.csproj', '-c', 'Release', '--no-restore', '-m:1', '-nr:false',
               '-p:UseSharedCompilation=false', '-p:OutputPath=' + str(build) + '/',
               '-p:IntermediateOutputPath=' + str(target / 'obj') + '/', '-v:q']
    try:
        source.write_bytes(replacement)
        with (target / 'build.log').open('x') as log:
            subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, check=True)
    finally:
        source.write_bytes(original)
    assert source.read_bytes() == original
    derived = target / 'archive'
    shutil.copytree(archive, derived)
    for project in {Path(f).parts[0] for f in proof['archiveFiles'] if f.endswith('/PumaDB.dll')}:
        for suffix in ('dll', 'pdb'):
            shutil.copy2(build / ('PumaDB.' + suffix), derived / project / ('PumaDB.' + suffix))
    proof['engineSha256'] = sha(build / 'PumaDB.dll')
    proof['sourceFiles'][str(source.relative_to(ROOT))] = sha(override)
    proof['prototype'] = dict(kind='fts-cursor-ablation-not-acceptance', parent=a.archive,
                             sourceOverride=str(override.relative_to(ROOT)),
                             scope='Only FtsTable.ReuseCursor becomes false. The reusable cursor class, constraint metadata and all other FTS code stay unchanged. The ordinary adapter calls FilterValues without the reusable virtual iterator. Complete default/untiered families test shared iterator history; this prototype does not replace qualification.')
    proof['archiveFiles'] = {str(f.relative_to(derived)): sha(f) for f in sorted(derived.rglob('*'))
                             if f.is_file() and f.name != 'provenance.json'}
    (derived / 'provenance.json').write_text(json.dumps(proof, indent=2) + '\n')
    receipt = ROOT / 'benchmarks/results' / (a.prefix + '-build.json')
    assert not receipt.exists(), receipt
    receipt.write_text(json.dumps(dict(kind='m17-fts-cursor-ablation-build', command=command,
                                      restoredSourceSha256=sha(source), overrideSha256=sha(override),
                                      engineSha256=proof['engineSha256'],
                                      provenanceSha256=sha(derived / 'provenance.json')), indent=2) + '\n')
    print(derived.relative_to(ROOT), proof['engineSha256'])


if __name__ == '__main__':
    main()
