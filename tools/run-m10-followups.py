#!/usr/bin/env python3
"""Repeat M10 optimization 1 outliers against frozen, identical control harnesses."""
import datetime
import hashlib
import json
import os
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[1]
ARCHIVES = {'baseline': ROOT / 'artifacts/performance/m10-complete',
            'current': ROOT / 'artifacts/performance/m10-opt1-controls'}
CASES = [(f'builtin-{name}', 'PumaDB.SqlBench', ['--builtins'],
          {'PUMADB_BUILTINS_ONLY': name, 'PUMADB_BUILTINS_SCALE': '32'})
         for name in ['json_text_extract', 'json_operators', 'json_construct']] + [
    ('codecs', 'PumaDB.PrimitiveBench', [], {}),
    ('prepare', 'PumaDB.SqlBench', ['--prepare'],
     {'PUMADB_PREPARE_ONLY': 'table_point_query,first_statement_late_unicode_tail', 'PUMADB_PREPARE_SCALE': '32'}),
    ('maintenance', 'PumaDB.SqlBench', ['--maintenance'], {}),
]


def main():
    digest = lambda p: hashlib.sha256(p.read_bytes()).hexdigest()
    report = dict(schemaVersion=1, kind='m10-optimization-1-followups',
                  startedUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(), runs=[])
    manifest = ROOT / 'benchmarks/results/m10-opt1-followup-manifest.json'
    base_env = dict(os.environ, DOTNET_CLI_HOME='/tmp/pumadb-dotnet', DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_TieredCompilation='0')
    for name in list(base_env):
        if name.startswith('PUMADB_') and (name.endswith('_ONLY') or name.endswith('_SCALE')):
            del base_env[name]
    for repeat in [1, 2]:
        for case, project, flags, environment in CASES:
            filename = project + '.dll'
            assert digest(ARCHIVES['baseline'] / project / filename) == digest(ARCHIVES['current'] / project / filename)
            for role in (['current', 'baseline'] if repeat == 1 else ['baseline', 'current']):
                directory = ARCHIVES[role] / project
                stem = f'm10-opt1-followup-{role}-{case}-{repeat}'
                output = ROOT / 'benchmarks/results' / (stem + '.json')
                command = ['dotnet', str(directory / filename), *flags, str(output)]
                with (ROOT / 'artifacts/performance' / (stem + '.log')).open('w') as log:
                    subprocess.run(command, cwd=ROOT, env=dict(base_env, **environment), stdout=log, stderr=subprocess.STDOUT, check=True)
                data = json.loads(output.read_text())
                assert data['measurements'] and all(r.get('status', 'measured') == 'measured' for r in data['measurements'])
                assert data['managedAssemblySha256'] == digest(directory / 'PumaDB.dll')
                report['runs'].append(dict(role=role, repeat=repeat, case=case, command=command, environment=environment,
                    report=str(output.relative_to(ROOT)), reportSha256=digest(output),
                    engineSha256=digest(directory / 'PumaDB.dll'), harnessSha256=digest(directory / filename)))
                manifest.write_text(json.dumps(report, indent=2) + '\n')
                print(stem, 'complete', flush=True)
    report['completedUtc'] = datetime.datetime.now(datetime.timezone.utc).isoformat()
    manifest.write_text(json.dumps(report, indent=2) + '\n')


if __name__ == '__main__':
    main()
