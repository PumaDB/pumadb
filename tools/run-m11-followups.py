#!/usr/bin/env python3
"""Repeat the M11 prior-layer timing flags with matched frozen harnesses."""
import argparse
import datetime
import hashlib
import json
import os
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[1]
CASES = [
    ('maintenance', '--maintenance', {}),
    ('json-tree', '--builtins', {'PUMADB_BUILTINS_ONLY': 'json_tree', 'PUMADB_BUILTINS_SCALE': '16'}),
    ('jsonb-each', '--builtins', {'PUMADB_BUILTINS_ONLY': 'jsonb_each', 'PUMADB_BUILTINS_SCALE': '16'}),
    ('pragma-tables', '--builtins', {'PUMADB_BUILTINS_ONLY': 'pragma_tables', 'PUMADB_BUILTINS_SCALE': '16'}),
    ('queries', '--queries', {}),
]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--long-prepare', action='store_true')
    parser.add_argument('--extensions', action='store_true')
    parser.add_argument('--final-flags', action='store_true')
    parser.add_argument('--baseline-archive')
    parser.add_argument('--current-archive')
    parser.add_argument('--prefix')
    args = parser.parse_args()
    cases = [('pragma-tables', '--builtins', {'PUMADB_BUILTINS_ONLY': 'pragma_tables', 'PUMADB_BUILTINS_PREPARE_SCALE': '64', 'PUMADB_BUILTINS_SCALE': '16'})] if args.long_prepare else CASES
    prefix = 'm11-long-prepare' if args.long_prepare else 'm11-followup'
    names = [('baseline', 'm11-long-prepare-baseline'), ('current', 'm11-long-prepare-current')] if args.long_prepare else [('baseline', 'm11-baseline'), ('current', 'm11-final-controls')]
    if args.extensions:
        cases = [('fts5', '--extensions', {'PUMADB_EXTENSIONS_ONLY': 'fts5', 'PUMADB_EXTENSION_CASES': 'term,phrase,prefix-indexed'})]
        prefix = 'm11-extension-followup'
        names = [('baseline', 'm11-before-pending-undo'), ('current', 'm11-final')]
    if args.final_flags:
        cases = [(name, '--prepare', {'PUMADB_PREPARE_ONLY': name, 'PUMADB_PREPARE_SCALE': '32'}) for name in ['aliased_expression', 'first_statement_long_tail', 'first_statement_late_unicode_tail', 'first_statement_quoted_semicolon_tail']]
        cases += [('jsonb-tree', '--builtins', {'PUMADB_BUILTINS_ONLY': 'jsonb_tree', 'PUMADB_BUILTINS_SCALE': '64'}), ('union-all', '--queries', {'PUMADB_QUERY_ONLY': 'union_all', 'PUMADB_QUERY_SCALE': '64'})]
        prefix = 'm11-final-followup'
        names = [('baseline', 'm11-noise-baseline'), ('current', 'm11-noise-current')]
    if args.prefix:
        prefix = args.prefix
    digest = lambda p: hashlib.sha256(p.read_bytes()).hexdigest()
    archives = {role: ROOT / (getattr(args, role+'_archive') or 'artifacts/performance/'+name) / 'PumaDB.SqlBench' for role, name in names}
    assert digest(archives['baseline'] / 'PumaDB.SqlBench.dll') == digest(archives['current'] / 'PumaDB.SqlBench.dll')
    manifest = ROOT / 'benchmarks/results' / f'{prefix}-manifest.json'
    report = dict(schemaVersion=1, kind='m11-regression-followups', startedUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(), runs=[])
    for repeat in ['primary', 'repeat']:
        for name, flag, extra in cases:
            for role in (['baseline', 'current'] if repeat == 'primary' else ['current', 'baseline']):
                directory = archives[role]
                stem = f'{prefix}-{role}-{name}-{repeat}'
                output = ROOT / 'benchmarks/results' / f'{stem}.json'
                env = dict(os.environ, DOTNET_CLI_HOME='/tmp/pumadb-dotnet', DOTNET_TieredCompilation='0', DOTNET_CLI_TELEMETRY_OPTOUT='1', **extra)
                command = ['dotnet', str(directory / 'PumaDB.SqlBench.dll'), flag, str(output)]
                with (ROOT / 'artifacts/performance' / f'{stem}.log').open('w') as log:
                    subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
                data = json.loads(output.read_text())
                assert all(m.get('status', 'measured') == 'measured' for m in data['measurements'])
                report['runs'].append(dict(role=role, case=name, repeat=repeat, command=command, environment=extra,
                    report=str(output.relative_to(ROOT)), reportSha256=digest(output),
                    engineSha256=digest(directory / 'PumaDB.dll'), harnessSha256=digest(directory / 'PumaDB.SqlBench.dll')))
                manifest.write_text(json.dumps(report, indent=2) + '\n')
                print(stem, 'complete', flush=True)
    report['completedUtc'] = datetime.datetime.now(datetime.timezone.utc).isoformat()
    manifest.write_text(json.dumps(report, indent=2) + '\n')


if __name__ == '__main__':
    main()
