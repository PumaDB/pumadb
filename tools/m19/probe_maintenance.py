#!/usr/bin/env python3
"""Isolate an existing frozen maintenance scenario without changing its harness."""
import argparse
import importlib.util
import json
import os
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('foundations', ROOT/'tools/run-m15-foundations.py')
foundations = importlib.util.module_from_spec(spec)
spec.loader.exec_module(foundations)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline', required=True)
    parser.add_argument('--current', required=True)
    parser.add_argument('--output', required=True)
    parser.add_argument('--workload', default='vacuum_into_4096')
    parser.add_argument('--repeats', type=int, default=4)
    args = parser.parse_args()
    assert 2 <= args.repeats <= 8
    output = ROOT/args.output
    assert output.is_relative_to(ROOT/'artifacts') and not output.exists()
    archives = {role: ROOT/getattr(args, role) for role in ('baseline', 'current')}
    proofs = {role: foundations.validate(path, allow_test_observer_drift=True) for role, path in archives.items()}
    project = 'PumaDB.SqlBench'
    digest = foundations.baseline.digest
    binaries = {role: path/project/(project+'.dll') for role, path in archives.items()}
    assert len({digest(path) for path in binaries.values()}) == 1, 'Different benchmark harnesses'
    output.mkdir(parents=True)
    receipt = dict(kind='isolated-frozen-maintenance', workload=args.workload, runtime='untiered',
                   provenance=proofs, runs=[], completed=False)
    environment = {k: v for k, v in os.environ.items() if not k.startswith('PUMADB_')}
    environment.update(DOTNET_TieredCompilation='0', DOTNET_CLI_TELEMETRY_OPTOUT='1',
                       PUMADB_PARITY_MAINTENANCE_ONLY=args.workload)
    for repeat in range(args.repeats):
        for role in (('baseline', 'current') if repeat % 2 == 0 else ('current', 'baseline')):
            path = output/f'{role}-{repeat+1}.json'
            command = ['dotnet', str(binaries[role]), '--parity-maintenance', str(path)]
            with path.with_suffix('.log').open('x') as log:
                subprocess.run(command, cwd=ROOT, env=environment, check=True, stdout=log, stderr=subprocess.STDOUT)
            result = json.loads(path.read_text())
            assert result['managedAssemblySha256'] == proofs[role]['engineSha256']
            assert result['harnessSha256'] == digest(binaries[role])
            assert [row['workload'] for row in result['measurements']] == [args.workload]
            row = result['measurements'][0]
            receipt['runs'].append(dict(role=role, repeat=repeat+1, file=path.name, sha256=digest(path),
                                        command=command, measurement=row))
            (output/'report.json').write_text(json.dumps(receipt, indent=2)+'\n')
            print(role, repeat+1, 'managed', row['managed']['elapsedMs'], 'native', row['native']['elapsedMs'],
                  'slowdown', row['slowdown'], flush=True)
    for role, archive in archives.items():
        assert foundations.validate(archive, allow_test_observer_drift=True) == proofs[role]
    receipt['completed'] = True
    (output/'report.json').write_text(json.dumps(receipt, indent=2)+'\n')


if __name__ == '__main__': main()
