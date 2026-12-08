#!/usr/bin/env python3
"""Compare immutable M9/M8 SQL benchmark archives serially, reversing engine order.

Build and archive first. Do not edit code, build or run tests while timing runs.
Both archives must use identical harnesses and the same pinned native helpers.
"""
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
    parser.add_argument('--baseline', default='artifacts/performance/m9-final')
    parser.add_argument('--current', default='artifacts/performance/m9-opt1-verified')
    parser.add_argument('--prefix', default='m9-opt1-verified')
    args = parser.parse_args()
    digest = lambda path: hashlib.sha256(path.read_bytes()).hexdigest()
    archives = {role: ROOT / path / 'PumaDB.SqlBench' for role, path in
                [('baseline', args.baseline), ('current', args.current)]}
    assert digest(archives['baseline'] / 'PumaDB.SqlBench.dll') == digest(archives['current'] / 'PumaDB.SqlBench.dll'), 'Use identical SQL benchmark harnesses.'
    env = dict(os.environ, DOTNET_CLI_HOME='/tmp/pumadb-dotnet', DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_TieredCompilation='0')
    manifest = ROOT / 'benchmarks/results' / f'{args.prefix}-comparison-manifest.json'
    report = dict(schemaVersion=1, kind='m9-optimization-comparison', startedUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(), runs=[])
    for repeat in range(2):
        for case, flag in [('builtins', '--builtins'), ('queries', '--queries')]:
            roles = ['baseline', 'current'] if repeat == 0 else ['current', 'baseline']
            for role in roles:
                directory = archives[role]
                stem = f'{args.prefix}-{role}-{case}-' + ('primary' if repeat == 0 else 'repeat')
                output = ROOT / 'benchmarks/results' / f'{stem}.json'
                log = ROOT / 'artifacts/performance' / f'{stem}.log'
                command = ['dotnet', str(directory / 'PumaDB.SqlBench.dll'), flag, str(output)]
                with log.open('w') as stream:
                    subprocess.run(command, cwd=ROOT, env=env, stdout=stream, stderr=subprocess.STDOUT, check=True)
                rows = json.loads(output.read_text())['measurements']
                assert all(row['status'] == 'measured' for row in rows), f'Incorrect result in {output}'
                report['runs'].append(dict(role=role, case=case, repeat=repeat, command=command,
                    report=str(output.relative_to(ROOT)), reportSha256=digest(output),
                    engineSha256=digest(directory / 'PumaDB.dll'), harnessSha256=digest(directory / 'PumaDB.SqlBench.dll')))
                manifest.write_text(json.dumps(report, indent=2) + '\n')
                print(stem, 'complete', flush=True)
    report['completedUtc'] = datetime.datetime.now(datetime.timezone.utc).isoformat()
    manifest.write_text(json.dumps(report, indent=2) + '\n')


if __name__ == '__main__':
    main()
