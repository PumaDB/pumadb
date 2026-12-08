#!/usr/bin/env python3
"""Compare frozen FTS5 maintenance engines with reversed order and matched harnesses."""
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
    parser.add_argument('--baseline', default='artifacts/performance/m11-opt1-baseline')
    parser.add_argument('--current', default='artifacts/performance/m11-opt1-verified')
    parser.add_argument('--prefix', default='m11-opt1-verified-maintenance')
    args = parser.parse_args()
    digest = lambda p: hashlib.sha256(p.read_bytes()).hexdigest()
    archives = {role: ROOT / path / 'PumaDB.SqlBench' for role, path in
                [('baseline', args.baseline), ('current', args.current)]}
    assert digest(archives['baseline'] / 'PumaDB.SqlBench.dll') == digest(archives['current'] / 'PumaDB.SqlBench.dll')
    env = dict(os.environ, DOTNET_CLI_HOME='/tmp/pumadb-dotnet', DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_TieredCompilation='0')
    env.pop('PUMADB_FTS_MAINTENANCE_ONLY', None)
    env.pop('PUMADB_FTS_DIAGNOSTIC_GC', None)
    report = dict(schemaVersion=1, kind='m11-maintenance-comparison', startedUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(), runs=[])
    manifest = ROOT / 'benchmarks/results' / f'{args.prefix}-manifest.json'
    assert not manifest.exists(), 'Preserve earlier evidence by choosing a new prefix.'
    for repeat in ['primary', 'repeat']:
        pair = {}
        for role in (['baseline', 'current'] if repeat == 'primary' else ['current', 'baseline']):
            stem = f'{args.prefix}-{role}-{repeat}'
            output = ROOT / 'benchmarks/results' / f'{stem}.json'
            command = ['dotnet', str(archives[role] / 'PumaDB.SqlBench.dll'), '--fts-maintenance', str(output)]
            assert not output.exists()
            with (ROOT / 'artifacts/performance' / f'{stem}.log').open('w') as log:
                subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
            data = json.loads(output.read_text())
            assert data['managedAssemblySha256'] == digest(archives[role] / 'PumaDB.dll')
            assert len(data['measurements']) == 12
            pair[role] = [(m['workload'], m['durability'], m['checksum']) for m in data['measurements']]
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
