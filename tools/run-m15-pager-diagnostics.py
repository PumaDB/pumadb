#!/usr/bin/env python3
"""Collect pager I/O counts and instrumented phases with identical harnesses."""
import argparse
import importlib.util
import json
import os
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('runner', ROOT / 'tools/run-m15-foundations.py')
runner = importlib.util.module_from_spec(spec)
spec.loader.exec_module(runner)
base = runner.baseline


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--current', required=True)
    parser.add_argument('--prefix', required=True)
    parser.add_argument('--baseline', default='artifacts/performance/m15-foundation-baseline')
    args = parser.parse_args()
    project = 'PumaDB.PagerWorkloads'
    report = dict(kind='m15-pager-counts-and-phases', startedUtc=base.now(), runs=[],
        caveat='Separate instrumented managed diagnostics; not acceptance timings or native syscall counts.')
    path = ROOT / 'benchmarks/results' / (args.prefix + '-manifest.json')
    assert not path.exists(), path
    base.write(path, report)
    for role in ('baseline', 'current'):
        archive = ROOT / getattr(args, role)
        proof = runner.validate(archive)
        target = ROOT / 'artifacts/performance' / (args.prefix + '-' + role)
        assert not target.exists(), target
        shutil.copytree(ROOT / 'benchmarks' / project / 'bin/Release/net10.0', target)
        for name in ('PumaDB.dll', 'PumaDB.pdb'):
            shutil.copy2(archive / project / name, target / name)
        files = {str(p.relative_to(ROOT)): base.digest(p) for p in target.iterdir() if p.is_file()}
        harness = base.digest(target / (project + '.dll'))
        if report['runs']:
            assert harness == report['runs'][0]['harnessSha256']
        output = ROOT / 'benchmarks/results' / (args.prefix + '-' + role + '.json')
        assert not output.exists(), output
        command = ['dotnet', str(target / (project + '.dll')), '--io-diagnostics', '--output', str(output)]
        env = {k: v for k, v in os.environ.items() if not k.startswith('PUMADB_')}
        env['DOTNET_TieredCompilation'] = '0'
        with (target / 'run.log').open('x') as log:
            subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
        data = json.loads(output.read_text())
        assert len(data['measurements']) == 8 and data['engineSha256'] == proof['engineSha256']
        assert data['harnessSha256'] == harness
        for file, sha in files.items():
            assert base.digest(ROOT / file) == sha
        runner.validate(archive)
        report['runs'].append(dict(role=role, archive=str(archive.relative_to(ROOT)),
            provenanceSha256=base.digest(archive / 'provenance.json'), engineSha256=proof['engineSha256'],
            harnessSha256=harness, files=files, command=command,
            report=str(output.relative_to(ROOT)), reportSha256=base.digest(output)))
        base.write(path, report)
        print(role, 'complete', flush=True)
    report['completedUtc'] = base.now()
    base.write(path, report)


if __name__ == '__main__':
    main()
