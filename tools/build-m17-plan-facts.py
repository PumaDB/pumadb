#!/usr/bin/env python3
"""Build an isolated plan-layout pilot; restore production source before returning."""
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
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--archive', required=True)
    parser.add_argument('--prefix', required=True)
    args = parser.parse_args()
    archive = ROOT / args.archive
    proof = json.loads((archive / 'provenance.json').read_text())
    for name, digest in proof['sourceFiles'].items():
        assert sha(ROOT / name) == digest, name
    name = 'src/PumaDB/Vm/SqlProgram.cs'
    source = ROOT / name
    original = source.read_bytes()
    before = b'''    internal bool ContainsFunctions;
    internal bool OnlyScalarFunctions, OnlyScalarValues;'''
    after = b'''    // select.c retains expression facts in flags on the owned SELECT.
    // Keep these independent proofs in one byte rather than growing every
    // simple statement plan by another alignment unit.
    private byte _functionFacts;
    internal bool ContainsFunctions
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)] get=>(_functionFacts&1)!=0;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] set=>_functionFacts=(byte)(value?_functionFacts|1:_functionFacts&~1);
    }
    internal bool OnlyScalarFunctions
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)] get=>(_functionFacts&2)!=0;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] set=>_functionFacts=(byte)(value?_functionFacts|2:_functionFacts&~2);
    }
    internal bool OnlyScalarValues
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)] get=>(_functionFacts&4)!=0;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] set=>_functionFacts=(byte)(value?_functionFacts|4:_functionFacts&~4);
    }'''
    assert original.count(before) == 1
    replacement = original.replace(before, after)
    target = ROOT / 'artifacts/performance' / args.prefix
    assert not target.exists(), target
    target.mkdir()
    override = target / 'SqlProgram.cs'
    override.write_bytes(replacement)
    build = target / 'engine'
    command = ['dotnet', 'build', 'src/PumaDB/PumaDB.csproj', '-c', 'Release',
               '--no-restore', '-m:1', '-nr:false', '-p:UseSharedCompilation=false',
               '-p:OutputPath=' + str(build) + '/',
               '-p:IntermediateOutputPath=' + str(target / 'obj') + '/', '-v:q']
    try:
        source.write_bytes(replacement)
        with (target / 'build.log').open('x') as log:
            subprocess.run(command, cwd=ROOT, stdout=log,
                           stderr=subprocess.STDOUT, check=True)
    finally:
        source.write_bytes(original)
    assert source.read_bytes() == original
    derived = target / 'archive'
    shutil.copytree(archive, derived)
    for project in {Path(f).parts[0] for f in proof['archiveFiles'] if f.endswith('/PumaDB.dll')}:
        for suffix in ('dll', 'pdb'):
            shutil.copy2(build / ('PumaDB.' + suffix), derived / project / ('PumaDB.' + suffix))
    proof['engineSha256'] = sha(build / 'PumaDB.dll')
    proof['sourceFiles'][name] = sha(override)
    proof['prototype'] = dict(
        kind='plan-facts-layout-pilot-not-acceptance', parent=args.archive,
        sourceOverride=str(override.relative_to(ROOT)),
        scope='Only three SELECT proof booleans become independent bit flags. '
              'No validation, lifetime, warmup or GC policy changes. '
              'Complete affected families and correctness must qualify any production use.')
    proof['archiveFiles'] = {
        str(f.relative_to(derived)): sha(f) for f in sorted(derived.rglob('*'))
        if f.is_file() and f.name != 'provenance.json'}
    (derived / 'provenance.json').write_text(json.dumps(proof, indent=2) + '\n')
    receipt = ROOT / 'benchmarks/results' / (args.prefix + '-build.json')
    assert not receipt.exists(), receipt
    receipt.write_text(json.dumps(dict(
        kind='m17-plan-facts-layout-build', command=command,
        restoredSourceSha256=sha(source), overrideSha256=sha(override),
        engineSha256=proof['engineSha256'],
        provenanceSha256=sha(derived / 'provenance.json')), indent=2) + '\n')
    print(derived.relative_to(ROOT), proof['engineSha256'])


if __name__ == '__main__':
    main()
