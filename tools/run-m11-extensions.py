#!/usr/bin/env python3
"""Compare archived M11 engines with the same extension harness, serially."""
import argparse
import datetime
import hashlib
import json
import os
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[1]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline', default='artifacts/performance/m11-before-pending-undo')
    parser.add_argument('--current', default='artifacts/performance/m11-final')
    parser.add_argument('--prefix', default='m11-extensions')
    parser.add_argument('--current-only', action='store_true', help='Refresh only the final engine; retain the existing baseline reports.')
    args = parser.parse_args()
    digest = lambda p: hashlib.sha256(p.read_bytes()).hexdigest()
    archives = {role: ROOT / path / 'PumaDB.SqlBench' for role, path in
                [('baseline', args.baseline), ('current', args.current)]}
    assert digest(archives['baseline'] / 'PumaDB.SqlBench.dll') == digest(archives['current'] / 'PumaDB.SqlBench.dll')
    env = dict(os.environ, DOTNET_CLI_HOME='/tmp/pumadb-dotnet', DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_TieredCompilation='0')
    env.pop('PUMADB_EXTENSIONS_ONLY', None)
    env.pop('PUMADB_EXTENSION_CASES', None)
    manifest = ROOT / 'benchmarks/results' / f'{args.prefix}-comparison-manifest.json'
    report = dict(schemaVersion=1, kind='m11-extension-comparison', startedUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(), runs=[])
    if args.current_only:
        report['runs'] = [r for r in json.loads(manifest.read_text())['runs'] if r['role'] == 'baseline']
    for repeat in ['primary', 'repeat']:
        roles = ['baseline', 'current'] if repeat == 'primary' else ['current', 'baseline']
        pair = {}
        if args.current_only:
            data = json.loads((ROOT / 'benchmarks/results' / f'{args.prefix}-baseline-{repeat}.json').read_text())
            pair['baseline'] = [(m['module'], m['workload'], m['durability'], m['checksum'], m['stateChecksum']) for m in data['measurements']]
        for role in roles:
            if args.current_only and role == 'baseline':
                continue
            directory = archives[role]
            stem = f'{args.prefix}-{role}-{repeat}'
            output = ROOT / 'benchmarks/results' / f'{stem}.json'
            command = ['dotnet', str(directory / 'PumaDB.SqlBench.dll'), '--extensions', str(output)]
            with (ROOT / 'artifacts/performance' / f'{stem}.log').open('w') as log:
                subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
            data = json.loads(output.read_text())
            assert data['managedAssemblySha256'] == digest(directory / 'PumaDB.dll')
            assert len(data['measurements']) == 39
            pair[role] = [(m['module'], m['workload'], m['durability'], m['checksum'], m['stateChecksum']) for m in data['measurements']]
            report['runs'].append(dict(role=role, repeat=repeat, command=command, report=str(output.relative_to(ROOT)),
                reportSha256=digest(output), engineSha256=data['managedAssemblySha256'],
                harnessSha256=data['harnessSha256'], nativeHelperSha256=data['nativeHelperSha256']))
            manifest.write_text(json.dumps(report, indent=2) + '\n')
            print(stem, 'complete', flush=True)
        assert pair['baseline'] == pair['current']
    report['completedUtc'] = datetime.datetime.now(datetime.timezone.utc).isoformat()
    manifest.write_text(json.dumps(report, indent=2) + '\n')


if __name__ == '__main__':
    main()
