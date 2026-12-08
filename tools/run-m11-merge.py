#!/usr/bin/env python3
"""Measure frozen FTS5 maintenance engines serially, with matched harnesses and reversed order."""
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
    parser.add_argument('--baseline', default='artifacts/performance/m11-opt3-baseline')
    parser.add_argument('--current', default='artifacts/performance/m11-opt3-final')
    parser.add_argument('--prefix', default='m11-opt3-final-merge')
    parser.add_argument('--cases', help='Optional comma-separated workload names for follow-up measurements.')
    args = parser.parse_args()
    digest = lambda p: hashlib.sha256(p.read_bytes()).hexdigest()
    archives = {role: ROOT / path / 'PumaDB.SqlBench' for role, path in
                [('baseline', args.baseline), ('current', args.current)]}
    assert digest(archives['baseline'] / 'PumaDB.SqlBench.dll') == digest(archives['current'] / 'PumaDB.SqlBench.dll')
    env = dict(os.environ, DOTNET_CLI_HOME='/tmp/pumadb-dotnet', DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_TieredCompilation='0')
    env.pop('PUMADB_FTS_MERGE_ONLY', None)
    env.pop('PUMADB_FTS_MERGE_SCALE', None)
    env.pop('PUMADB_FTS_MERGE_DIAGNOSTIC_GC', None)
    if args.cases:
        env['PUMADB_FTS_MERGE_ONLY'] = args.cases
    report = dict(schemaVersion=1, kind='m11-merge-comparison', startedUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(), cases=args.cases, runs=[])
    manifest = ROOT / 'benchmarks/results' / f'{args.prefix}-manifest.json'
    assert not manifest.exists(), 'Choose a new prefix to preserve prior evidence.'
    for repeat in ['primary', 'repeat']:
        pair = {}
        for role in (['baseline', 'current'] if repeat == 'primary' else ['current', 'baseline']):
            stem = f'{args.prefix}-{role}-{repeat}'
            output = ROOT / 'benchmarks/results' / f'{stem}.json'
            assert not output.exists()
            command = ['dotnet', str(archives[role] / 'PumaDB.SqlBench.dll'), '--fts-merge', str(output)]
            with (ROOT / 'artifacts/performance' / f'{stem}.log').open('w') as log:
                subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
            data = json.loads(output.read_text())
            assert data['managedAssemblySha256'] == digest(archives[role] / 'PumaDB.dll')
            assert len(data['measurements']) == (len(args.cases.split(',')) if args.cases else 11)
            pair[role] = [(m['workload'], m['checksum']) for m in data['measurements']]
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
