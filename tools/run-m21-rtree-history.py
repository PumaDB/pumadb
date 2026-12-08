#!/usr/bin/env python3
"""Separate RTREE default-runtime history; preserve the original three-warmup drivers."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline', required=True)
    parser.add_argument('--current', required=True)
    parser.add_argument('--prefix', required=True)
    args = parser.parse_args()
    folder = ROOT / 'artifacts/performance' / args.prefix
    folder.mkdir()
    source = folder / 'source'
    project = source / 'benchmarks/PumaDB.SqlBench'
    shutil.copytree(ROOT / 'benchmarks/PumaDB.SqlBench', project, ignore=shutil.ignore_patterns('bin', 'obj'))
    shutil.copytree(ROOT / 'benchmarks/Fixtures', source / 'benchmarks/Fixtures')
    shutil.copy2(ROOT / 'Directory.Build.props', source / 'Directory.Build.props')
    inputs = {str(p.relative_to(source)): sha(p) for p in source.rglob('*') if p.is_file()}
    file = project / 'ExtensionsBench.cs'
    text = file.read_text()
    assert text.count('for(int run=-3;run<7;run++)') == text.count('warmups=3') == 1
    file.write_text(text.replace('for(int run=-3;run<7;run++)', 'for(int run=-30;run<7;run++)').replace('warmups=3', 'warmups=30'))
    csproj = project / 'PumaDB.SqlBench.csproj'
    text = csproj.read_text()
    old = '<ProjectReference Include="../../src/PumaDB/PumaDB.csproj" />'
    assert text.count(old) == 1
    csproj.write_text(text.replace(old, '<Reference Include="PumaDB" HintPath="' + str(ROOT / args.current / 'PumaDB.SqlBench/PumaDB.dll') + '" />'))
    modified = {str(p.relative_to(source)): sha(p) for p in (file, csproj)}
    built = folder / 'build'
    command = ['dotnet', 'build', str(csproj), '-c', 'Release', '--disable-build-servers', '-m:1', '-o', str(built)]
    with (folder / 'build.log').open('x') as log:
        subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, check=True)
    proof = dict(kind='m21-rtree-default-runtime-history', configuration=vars(args), startedUtc=datetime.now(timezone.utc).isoformat(),
        caveat='Supplemental original RTREE fixtures/counts/checksums with 30 whole-batch warmups and seven alternating samples. Default runtime. These observations diagnose tier/PGO history and never replace original three-warmup or 448 timings.',
        originalSources=inputs, sourceOverrides=modified, buildCommand=command, engines={}, provenance={}, runs=[])
    for role in ('baseline', 'current'):
        archive = ROOT / getattr(args, role)
        provenance = json.loads((archive / 'provenance.json').read_text())
        for name, digest in provenance['nativeFiles'].items():
            assert sha(ROOT / name) == digest, name
        target = folder / role
        shutil.copytree(built, target)
        for name in ('PumaDB.dll', 'PumaDB.pdb', 'libpumadb_vfs.dylib'):
            shutil.copy2(archive / 'PumaDB.SqlBench' / name, target / name)
        assert sha(target / 'PumaDB.dll') == provenance['engineSha256']
        proof['engines'][role] = provenance['engineSha256']
        proof['provenance'][role] = provenance
    assert sha(folder / 'baseline/PumaDB.SqlBench.dll') == sha(folder / 'current/PumaDB.SqlBench.dll')
    proof['files'] = {str(p.relative_to(ROOT)): sha(p) for role in ('baseline', 'current') for p in (folder / role).iterdir() if p.is_file()}
    manifest = ROOT / 'benchmarks/results' / (args.prefix + '-manifest.json')
    assert not manifest.exists()
    def save(): manifest.write_text(json.dumps(proof, indent=2) + '\n')
    env = {k: v for k, v in os.environ.items() if not k.startswith(('PUMADB_', 'DOTNET_Tiered'))}
    env['PUMADB_EXTENSIONS_ONLY'] = 'rtree'
    save()
    for repeat in (1, 2):
        for role in ('baseline', 'current') if repeat == 1 else ('current', 'baseline'):
            disk = shutil.disk_usage(ROOT)
            assert disk.free / disk.total >= .2
            output = ROOT / 'benchmarks/results' / f'{args.prefix}-{role}-{repeat}.json'
            command = ['dotnet', str(folder / role / 'PumaDB.SqlBench.dll'), '--extensions', str(output)]
            with (folder / f'{role}-{repeat}.log').open('x') as log:
                subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
            data = json.loads(output.read_text())
            assert data['managedAssemblySha256'] == proof['engines'][role] and len(data['measurements']) == 10
            assert data['method']['warmups'] == 30 and data['environment']['tieredCompilation'] is None
            proof['runs'].append(dict(role=role, repeat=repeat, command=command, reports=[dict(family='rtree-history', path=str(output.relative_to(ROOT)), sha256=sha(output))]))
            save(); print(role, repeat, 'complete', flush=True)
    assert all(sha(ROOT / path) == digest for path, digest in proof['files'].items())
    assert all(sha(source / path) == digest for path, digest in (inputs | modified).items())
    proof['completedUtc'] = datetime.now(timezone.utc).isoformat()
    save()


if __name__ == '__main__':
    main()
