#!/usr/bin/env python3
"""Compare frozen M10 API engines serially with identical harnesses and reversed order."""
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
    parser.add_argument('--baseline', default='artifacts/performance/m10-opt1-final-baseline')
    parser.add_argument('--current', default='artifacts/performance/m10-opt1-final')
    parser.add_argument('--prefix', default='m10-opt1')
    args = parser.parse_args()
    digest = lambda path: hashlib.sha256(path.read_bytes()).hexdigest()
    archives = {role: ROOT / path / 'PumaDB.SqlBench' for role, path in
                [('baseline', args.baseline), ('current', args.current)]}
    assert digest(archives['baseline'] / 'PumaDB.SqlBench.dll') == digest(archives['current'] / 'PumaDB.SqlBench.dll'), 'Use identical API harnesses.'
    env = dict(os.environ, DOTNET_CLI_HOME='/tmp/pumadb-dotnet', DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_TieredCompilation='0')
    env.pop('PUMADB_API_ONLY', None)
    output_dir = ROOT / 'benchmarks/results'
    manifest = output_dir / f'{args.prefix}-api-comparison-manifest.json'
    report = dict(schemaVersion=1, kind='m10-api-optimization-comparison', startedUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(), runs=[])
    for repeat in ['primary', 'repeat']:
        roles = ['baseline', 'current'] if repeat == 'primary' else ['current', 'baseline']
        pair = {}
        for role in roles:
            directory = archives[role]
            stem = f'{args.prefix}-{role}-api-{repeat}'
            output = output_dir / f'{stem}.json'
            command = ['dotnet', str(directory / 'PumaDB.SqlBench.dll'), '--api', str(output)]
            with (ROOT / 'artifacts/performance' / f'{stem}.log').open('w') as stream:
                subprocess.run(command, cwd=ROOT, env=env, stdout=stream, stderr=subprocess.STDOUT, check=True)
            data = json.loads(output.read_text())
            assert data['managedAssemblySha256'] == digest(directory / 'PumaDB.dll')
            rows = data['measurements']
            assert len(rows) == 14 and all(row['status'] == 'measured' for row in rows)
            pair[role] = [(row['workload'], row['checksum']) for row in rows]
            report['runs'].append(dict(role=role, repeat=repeat, command=command,
                report=str(output.relative_to(ROOT)), reportSha256=digest(output),
                engineSha256=data['managedAssemblySha256'], harnessSha256=data['harnessSha256'],
                nativeHelperSha256=data['nativeHelperSha256']))
            manifest.write_text(json.dumps(report, indent=2) + '\n')
            print(stem, 'complete', flush=True)
        assert pair['baseline'] == pair['current'], 'Result changed between engines.'
    report['completedUtc'] = datetime.datetime.now(datetime.timezone.utc).isoformat()
    manifest.write_text(json.dumps(report, indent=2) + '\n')


if __name__ == '__main__':
    main()
