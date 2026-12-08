#!/usr/bin/env python3
"""Observe own-process kernel counters and public VFS calls; never acceptance timing."""
import argparse
import importlib.util
import json
import os
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('paired', ROOT / 'tools/run-m15-foundations.py')
paired = importlib.util.module_from_spec(spec)
spec.loader.exec_module(paired)
base = paired.baseline


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline', required=True)
    parser.add_argument('--current', required=True)
    parser.add_argument('--prefix', required=True)
    args = parser.parse_args()
    directory = ROOT / 'artifacts/performance' / args.prefix
    assert not directory.exists()
    directory.mkdir()
    project = ROOT / 'tools/PumaDB.LockDiagnostics'
    helper = directory / 'libm17_lock_probe.dylib'
    command = ['xcrun', 'clang', '-O3', '-DNDEBUG', '-dynamiclib',
               str(project / 'observer.c'), '-o', str(helper)]
    with (directory / 'native-build.log').open('x') as log:
        subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, check=True)
    sdk = Path(subprocess.check_output(['xcrun', '--show-sdk-path'], text=True).strip())
    proof = dict(kind='m17-lock-dispatch-and-kernel-observer', startedUtc=base.now(),
                 configuration=vars(args), nativeBuildCommand=command,
                 sdkCounterHeader=str(sdk / 'usr/include/sys/proc_info.h'),
                 sdkCounterHeaderSha256=base.digest(sdk / 'usr/include/sys/proc_info.h'),
                 nativeHelperSha256=base.digest(helper),
                 sources=base.files_digest([Path(__file__).resolve(), project / 'Program.cs',
                     project / 'observer.c', project / 'PumaDB.LockDiagnostics.csproj',
                     ROOT / 'tools/native/vfs-benchmark.c',
                     ROOT / 'vendor/sqlite/amalgamation/sqlite3.c']), runs=[])
    manifest = ROOT / 'benchmarks/results' / (args.prefix + '-manifest.json')
    assert not manifest.exists()
    base.write(manifest, proof)
    for role in ('baseline', 'current'):
        archive = ROOT / getattr(args, role)
        engine = paired.validate(archive)
        target = directory / role
        shutil.copytree(project / 'bin/Release/net10.0', target)
        for name in ('PumaDB.dll', 'PumaDB.pdb'):
            shutil.copy2(archive / 'PumaDB.VfsBench' / name, target / name)
        report = ROOT / 'benchmarks/results' / (args.prefix + '-' + role + '.json')
        assert not report.exists()
        env = {k: v for k, v in os.environ.items() if not k.startswith('PUMADB_')}
        env['DOTNET_TieredCompilation'] = '0'
        command = ['dotnet', str(target / 'PumaDB.LockDiagnostics.dll'), str(report), str(helper)]
        logpath = directory / (role + '.log')
        with logpath.open('x') as log:
            subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
        data = json.loads(report.read_text())
        assert data['engineSha256'] == engine['engineSha256']
        assert data['nativeHelperSha256'] == proof['nativeHelperSha256']
        assert len(data['measurements']) == 7
        for row in data['measurements']:
            assert len(row['native']) == len(row['managed']) == 7
        proof['runs'].append(dict(role=role, command=command, engineSha256=engine['engineSha256'],
            files=base.files_digest(f for f in target.iterdir() if f.is_file()),
            report=str(report.relative_to(ROOT)), reportSha256=base.digest(report),
            log=str(logpath.relative_to(ROOT)), logSha256=base.digest(logpath)))
        base.write(manifest, proof)
        print(role, 'complete', flush=True)
    assert len({json.loads((ROOT / r['report']).read_text())['harnessSha256'] for r in proof['runs']}) == 1
    proof['completedUtc'] = base.now()
    base.write(manifest, proof)


if __name__ == '__main__':
    main()
