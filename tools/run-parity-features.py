#!/usr/bin/env python3
"""Compare frozen engines with identical harnesses, serially and in reversed order."""
import argparse
import datetime
import hashlib
import json
import os
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[1]
CASES = [(name, 'PumaDB.SqlBench', '--' + name) for name in
         ('prepare', 'execution', 'dml', 'maintenance', 'queries', 'builtins', 'api', 'extensions')]
CASES += [('indexes', 'PumaDB.BtreeBench', '--indexes'),
          ('indexes-owned', 'PumaDB.BtreeBench', '--indexes-owned')]
DEFAULT_FAMILIES = [case[0] for case in CASES]
CASES += [(name, 'PumaDB.SqlBench', '--' + name) for name in ('parity-functions', 'parity-maintenance')]
CASES += [('pager-workloads', 'PumaDB.PagerWorkloads', '--output')]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline', default='artifacts/performance/parity-features-rechecked-baseline')
    parser.add_argument('--current', default='artifacts/performance/parity-features-rechecked')
    parser.add_argument('--prefix', default='parity-features-rechecked-controls')
    parser.add_argument('--only', nargs='*', choices=[case[0] for case in CASES])
    parser.add_argument('--resume', action='store_true', help='Continue an interrupted manifest after validating its completed runs.')
    args = parser.parse_args()
    digest = lambda path: hashlib.sha256(path.read_bytes()).hexdigest()
    env = dict(os.environ, DOTNET_TieredCompilation='0', DOTNET_CLI_TELEMETRY_OPTOUT='1')
    for key in list(env):
        if key.startswith('PUMADB_'):
            del env[key]
    manifest = ROOT / 'benchmarks/results' / (args.prefix + '-manifest.json')
    assert args.resume or not manifest.exists(), f'Preserve existing evidence: {manifest}'
    report = json.loads(manifest.read_text()) if args.resume else dict(kind='parity-feature-regression-controls', startedUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(), runs=[])
    for repeat in range(2):
        for name, project, flag in CASES:
            if name not in (args.only or DEFAULT_FAMILIES):
                continue
            assert digest(ROOT / args.baseline / project / (project + '.dll')) == digest(ROOT / args.current / project / (project + '.dll')), 'Harnesses must match'
            roles = [('baseline', args.baseline), ('current', args.current)]
            if repeat:
                roles.reverse()
            for role, archive in roles:
                directory = ROOT / archive / project
                stem = f'{args.prefix}-{name}-{role}-{repeat+1}'
                output = ROOT / 'benchmarks/results' / (stem + '.json')
                previous = next((r for r in report['runs'] if (r['family'], r['role'], r['repeat']) == (name, role, repeat+1)), None)
                if previous:
                    assert digest(output) == previous['reportSha256']
                    assert digest(directory / 'PumaDB.dll') == previous['engineSha256']
                    assert digest(directory / (project + '.dll')) == previous['harnessSha256']
                    continue
                assert not output.exists(), f'Preserve existing evidence: {output}'
                command = ['dotnet', str(directory / (project + '.dll')), flag, str(output)]
                with (ROOT / 'artifacts/performance' / (stem + '.log')).open('w') as log:
                    subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
                data = json.loads(output.read_text())
                assert all(row.get('status', 'measured') == 'measured' for row in data['measurements']), output
                report['runs'].append(dict(family=name, role=role, repeat=repeat+1, command=command,
                    report=str(output.relative_to(ROOT)), reportSha256=digest(output),
                    engineSha256=digest(directory / 'PumaDB.dll'), harnessSha256=digest(directory / (project + '.dll'))))
                manifest.write_text(json.dumps(report, indent=2) + '\n')
                print(stem, 'complete', flush=True)
    report['completedUtc'] = datetime.datetime.now(datetime.timezone.utc).isoformat()
    manifest.write_text(json.dumps(report, indent=2) + '\n')


if __name__ == '__main__':
    main()
