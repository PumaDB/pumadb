#!/usr/bin/env python3
"""Measure supplemental secure-delete cases without changing the 448-case suite."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
from datetime import datetime, timezone

ROOT = Path(__file__).resolve().parents[2]


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline', required=True)
    parser.add_argument('--current', required=True)
    parser.add_argument('--output', required=True)
    args = parser.parse_args()
    output = ROOT / args.output
    output.mkdir(parents=True, exist_ok=False)
    harness = ROOT / 'benchmarks/PumaDB.SqlBench/bin/Release/net10.0'
    report = dict(kind='supplemental-fts5-secure-delete', startedUtc=datetime.now(timezone.utc).isoformat(),
                  runtime='default', configuration=vars(args), sources={}, archives={}, runs=[])
    for name in ('benchmarks/PumaDB.SqlBench/FtsMaintenanceBench.cs', 'benchmarks/PumaDB.SqlBench/Program.cs',
                 'tools/m19/benchmark_fts_secure.py'):
        target = output / 'source' / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(ROOT / name, target)
        report['sources'][name] = digest(target)
    for role in ('baseline', 'current'):
        source = ROOT / getattr(args, role) / 'PumaDB.SqlBench'
        target = output / role
        shutil.copytree(harness, target)
        for name in ('PumaDB.dll', 'PumaDB.pdb'):
            shutil.copy2(source / name, target / name)
        report['archives'][role] = {str(p.relative_to(target)): digest(p) for p in target.rglob('*') if p.is_file()}
    env = {k: v for k, v in os.environ.items() if not k.startswith('PUMADB_') and k != 'DOTNET_TieredCompilation'}
    env['DOTNET_CLI_TELEMETRY_OPTOUT'] = '1'
    manifest = output / 'manifest.json'
    save = lambda: manifest.write_text(json.dumps(report, indent=2) + '\n')
    save()
    for repeat, roles in enumerate((('baseline', 'current'), ('current', 'baseline')), 1):
        for role in roles:
            result = output / f'{role}-{repeat}.json'
            command = ['dotnet', str(output / role / 'PumaDB.SqlBench.dll'), '--fts-secure-maintenance', str(result)]
            with (output / f'{role}-{repeat}.log').open('x') as log:
                subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
            data = json.loads(result.read_text())
            assert data['kind'] == 'fts5-secure-maintenance' and len(data['measurements']) == 8
            assert data['managedAssemblySha256'] == report['archives'][role]['PumaDB.dll']
            assert data['harnessSha256'] == report['archives'][role]['PumaDB.SqlBench.dll']
            report['runs'].append(dict(role=role, repeat=repeat, command=command, output=result.name, sha256=digest(result)))
            save()
            print(role, repeat, 'complete', flush=True)
    for role, files in report['archives'].items():
        assert all(digest(output / role / name) == sha for name, sha in files.items())
    results = {(r['role'], r['repeat']): json.loads((output / r['output']).read_text()) for r in report['runs']}
    assert len({d['nativeHelperSha256'] for d in results.values()}) == 1
    rows = []
    for index in range(8):
        samples = {(role, repeat): data['measurements'][index] for (role, repeat), data in results.items()}
        assert len({(r['workload'], r['durability'], r['checksum']) for r in samples.values()}) == 1
        a = samples['current', 1]
        rows.append(dict(workload=a['workload'], durability=a['durability'],
            baselineRatios=[samples['baseline', n]['slowdown'] for n in (1, 2)],
            currentRatios=[samples['current', n]['slowdown'] for n in (1, 2)],
            managedChangePercent=[100 * (samples['current', n]['managed']['elapsedMs'] /
                samples['baseline', n]['managed']['elapsedMs'] - 1) for n in (1, 2)],
            baselineBytesPerOperation=[samples['baseline', n]['allocatedBytesPerOperation'] for n in (1, 2)],
            currentBytesPerOperation=[samples['current', n]['allocatedBytesPerOperation'] for n in (1, 2)]))
    report['summary'] = rows
    report['completedUtc'] = datetime.now(timezone.utc).isoformat()
    save()
    print(json.dumps(rows, indent=2))


if __name__ == '__main__':
    main()
