#!/usr/bin/env python3
"""Run archived M1–M7 harnesses serially, pairing current and baseline engines.

Build/archive all harnesses before calling this script. Each archive contains one
subdirectory per project. Do not build or run tests while measurements execute.
"""
import argparse
import datetime
import hashlib
import json
import os
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[1]
CASES = [
    ('m5-prepare', 'PumaDB.SqlBench', ['--prepare']),
    ('m6-execution', 'PumaDB.SqlBench', ['--execution']),
    ('m7-dml', 'PumaDB.SqlBench', ['--dml']),
    ('m7-maintenance', 'PumaDB.SqlBench', ['--maintenance']),
    ('sql', 'PumaDB.SqlBench', []),
    ('m1-codecs', 'PumaDB.PrimitiveBench', []),
    ('m2-vfs', 'PumaDB.VfsBench', []),
    ('m3-pager', 'PumaDB.PagerWorkloads', ['--output']),
    ('m4-btree', 'PumaDB.BtreeBench', []),
    ('m4-indexes', 'PumaDB.BtreeBench', ['--indexes']),
    ('m4-indexes-owned', 'PumaDB.BtreeBench', ['--indexes-owned']),
    ('m7-dml-long', 'PumaDB.SqlBench', ['--dml-long']),
]

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--current', default='artifacts/performance/m8-final')
    parser.add_argument('--baseline', default='artifacts/performance/m8-final-control')
    parser.add_argument('--prefix', default='m8-controls')
    parser.add_argument('--only', nargs='*', choices=[case[0] for case in CASES])
    args = parser.parse_args()
    env = dict(os.environ, DOTNET_CLI_HOME='/tmp/pumadb-dotnet', DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_TieredCompilation='0')
    for name in list(env):
        if name.startswith('PUMADB_') and name.endswith('_ONLY'):
            del env[name]
    report = dict(schemaVersion=1, kind='m8-controls-run', startedUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(), runs=[])
    manifest = ROOT / 'benchmarks/results' / f'{args.prefix}-manifest.json'
    digest = lambda path: hashlib.sha256(path.read_bytes()).hexdigest()
    for i, (name, project, flags) in enumerate(CASES):
        if args.only and name not in args.only:
            continue
        versions = [('baseline', args.baseline), ('current', args.current)]
        if i % 2:
            versions.reverse()
        for role, archive in versions:
            directory = ROOT / archive / project
            output = ROOT / 'benchmarks/results' / f'{args.prefix}-{role}-{name}.json'
            log = ROOT / 'artifacts/performance' / f'{args.prefix}-{role}-{name}.log'
            command = ['dotnet', str(directory / f'{project}.dll'), *flags, str(output)]
            with log.open('w') as stream:
                subprocess.run(command, cwd=ROOT, env=env, stdout=stream, stderr=subprocess.STDOUT, check=True)
            report['runs'].append(dict(workload=name, role=role, command=command, report=str(output.relative_to(ROOT)),
                engineSha256=digest(directory / 'PumaDB.dll'), harnessSha256=digest(directory / f'{project}.dll')))
            manifest.write_text(json.dumps(report, indent=2) + '\n')
            print(role, name, 'complete', flush=True)
    report['completedUtc'] = datetime.datetime.now(datetime.timezone.utc).isoformat()
    manifest.write_text(json.dumps(report, indent=2) + '\n')

if __name__ == '__main__':
    main()
