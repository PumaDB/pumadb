#!/usr/bin/env python3
"""Supplemental isolated/scaled query control; never replaces original-family evidence."""
import argparse
import importlib.util
import json
import os
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('paired', ROOT/'tools/run-m15-foundations.py')
paired = importlib.util.module_from_spec(spec)
spec.loader.exec_module(paired)
base = paired.baseline


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline', required=True)
    parser.add_argument('--current', required=True)
    parser.add_argument('--prefix', required=True)
    parser.add_argument('--case', required=True)
    parser.add_argument('--scale', type=int, default=32)
    parser.add_argument('--runtime', choices=('untiered', 'default'), default='untiered')
    args = parser.parse_args()
    assert 1 <= args.scale <= 10000
    archives = {role:ROOT/getattr(args, role) for role in ('baseline', 'current')}
    proofs = {role:paired.validate(folder) for role,folder in archives.items()}
    harnesses = {role:folder/'PumaDB.SqlBench/PumaDB.SqlBench.dll' for role,folder in archives.items()}
    assert len({base.digest(p) for p in harnesses.values()}) == 1
    path = ROOT/'benchmarks/results'/(args.prefix+'-manifest.json')
    assert not path.exists(), path
    report = dict(kind='m18-query-control', configuration=vars(args), startedUtc=base.now(),
        provenance=proofs, scriptSha256=base.digest(Path(__file__)), runs=[],
        caveat='Isolated original query/fixture with increased executions per sample. Same three warmups/seven alternating measured pairs, AB/BA process order. Separates recurring cost from earlier-family allocation/GC history. Supplemental, not an original threshold count; retained full-family flags remain authoritative.')
    base.write(path, report)
    env = {k:v for k,v in os.environ.items() if not k.startswith('PUMADB_')}
    if args.runtime == 'untiered': env['DOTNET_TieredCompilation'] = '0'
    else: env.pop('DOTNET_TieredCompilation', None)
    env.update(PUMADB_QUERY_ONLY=args.case, PUMADB_QUERY_SCALE=str(args.scale))
    results = {}
    for repeat in (1, 2):
        for role in ('baseline', 'current') if repeat == 1 else ('current', 'baseline'):
            stem = args.prefix+'-'+role+'-'+str(repeat)
            output = ROOT/'benchmarks/results'/(stem+'.json')
            assert not output.exists(), output
            command = ['dotnet', str(harnesses[role]), '--queries', str(output)]
            with (ROOT/'artifacts/performance'/(stem+'.log')).open('x') as log:
                subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
            data = json.loads(output.read_text())
            assert data['managedAssemblySha256'] == proofs[role]['engineSha256']
            assert len(data['measurements']) == 2
            for row in data['measurements']:
                assert row['workload'] == args.case and row['status'] == 'measured' and row['error'] is None
                results[role, repeat, row['phase']] = row
            report['runs'].append(dict(role=role, repeat=repeat, command=command,
                report=str(output.relative_to(ROOT)), sha256=base.digest(output)))
            base.write(path, report)
            print(stem, 'complete', flush=True)
    comparisons = []
    for phase in ('prepare', 'execute'):
        before = [results['baseline',r,phase] for r in (1,2)]
        after = [results['current',r,phase] for r in (1,2)]
        for row in before+after:
            for key in ('sql', 'expectedRows', 'expectedHash', 'operationsPerRepeat', 'nativePlan', 'managedPlan'):
                assert row[key] == before[0][key], key
        comparisons.append(dict(phase=phase, baselineSlowdown=[r['slowdown'] for r in before],
            slowdown=[r['slowdown'] for r in after],
            managedChangePercent=[100*(c['managed']['elapsedMs']/b['managed']['elapsedMs']-1) for b,c in zip(before,after)],
            ratioChangePercent=[100*(c['slowdown']/b['slowdown']-1) for b,c in zip(before,after)]))
    for role,archive in archives.items(): assert paired.validate(archive) == proofs[role]
    report.update(completedUtc=base.now(), comparisons=comparisons)
    base.write(path, report)
    print(json.dumps(comparisons, indent=2))


if __name__ == '__main__':
    main()
