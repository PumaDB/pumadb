#!/usr/bin/env python3
"""Isolate one original built-in's lifecycle without preceding family allocations."""
import argparse
import importlib.util
import json
import math
import os
from pathlib import Path
import shutil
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
    parser.add_argument('--harness', required=True, type=Path)
    parser.add_argument('--case', required=True)
    parser.add_argument('--family', choices=('builtins','queries','parity-functions'), default='builtins')
    parser.add_argument('--runtime', choices=('untiered', 'default'), default='default')
    args = parser.parse_args()
    archives = {r: ROOT/getattr(args, r) for r in ('baseline', 'current')}
    proofs = {r: paired.validate(p) for r, p in archives.items()}
    copies, files = {}, {}
    for role, archive in archives.items():
        target = ROOT/'artifacts/performance'/(args.prefix+'-'+role)
        assert not target.exists(), target
        shutil.copytree(args.harness, target)
        for name in ('PumaDB.dll', 'PumaDB.pdb'):
            shutil.copy2(archive/'PumaDB.SqlBench'/name, target/name)
        # The lifecycle driver is portable IL, but its VFS shim must come from
        # the qualified host archive, just as in the full lifecycle runner.
        for name in ('libpumadb_vfs.dylib', 'libpumadb_vfs.so'):
            if (archive/'PumaDB.SqlBench'/name).exists():
                shutil.copy2(archive/'PumaDB.SqlBench'/name, target/name)
        copies[role] = target
        files.update(base.files_digest(p for p in target.iterdir() if p.is_file()))
    assert base.digest(copies['baseline']/'PumaDB.SqlBench.dll') == base.digest(copies['current']/'PumaDB.SqlBench.dll')
    path = ROOT/'benchmarks/results'/(args.prefix+'-manifest.json')
    assert not path.exists(), path
    report = dict(kind='m18-isolated-lifecycle', configuration=dict(vars(args), harness=str(args.harness), repeats=2),
        startedUtc=base.now(), provenance=proofs, files=files, scriptSha256=base.digest(Path(__file__)), runs=[],
        caveat='Original SQL, fixture, first prepare/first complete execution and repeated work, but filtered to one workload in a new process. No forced GC, extra warmups or JIT changes. Removes preceding-family allocation history; does not replace original cold observations or count toward 448.')
    base.write(path, report)
    env = {k: v for k, v in os.environ.items() if not k.startswith('PUMADB_')}
    if args.runtime == 'untiered': env['DOTNET_TieredCompilation'] = '0'
    else: env.pop('DOTNET_TieredCompilation', None)
    env.update({('PUMADB_QUERY_ONLY' if args.family == 'queries' else 'PUMADB_BUILTINS_ONLY'):args.case,
                'PUMADB_M17_FIRST_EXECUTION':'1'})
    results = {}
    for repeat in (1, 2):
        for role in ('baseline', 'current') if repeat == 1 else ('current', 'baseline'):
            stem = args.prefix+'-'+role+'-'+str(repeat)
            output = ROOT/'benchmarks/results'/(stem+'.json')
            assert not output.exists(), output
            command = ['dotnet', str(copies[role]/'PumaDB.SqlBench.dll'), '--'+args.family, str(output)]
            with (ROOT/'artifacts/performance'/(stem+'.log')).open('x') as log:
                subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
            data = json.loads(output.read_text())
            assert data['managedAssemblySha256'] == proofs[role]['engineSha256']
            assert len(data['measurements']) == 2
            for row in data['measurements']:
                assert row['workload'] == args.case and row['status'] == 'measured' and row['error'] is None
                for field in ('native', 'managed'): assert row[field]['elapsedMs'] > 0
                assert math.isclose(row['slowdown'], row['managed']['elapsedMs']/row['native']['elapsedMs'], rel_tol=1e-9)
                results[role, repeat, row['phase']] = row
            report['runs'].append(dict(family=args.family, role=role, repeat=repeat, command=command,
                reports=[dict(family=args.family, path=str(output.relative_to(ROOT)), sha256=base.digest(output))]))
            base.write(path, report)
            print(stem, 'complete', flush=True)
    before = [results['baseline', r, 'prepare'] for r in (1, 2)]
    after = [results['current', r, 'prepare'] for r in (1, 2)]
    for row in before+after:
        for key in ('sql', 'expectedRows', 'expectedHash', 'nativePlan', 'managedPlan'):
            assert row[key] == before[0][key], key
    comparisons = {}
    for phase in ('firstPrepare', 'cold'):
        comparisons[phase] = dict(baseline=[r[phase] for r in before], current=[r[phase] for r in after],
            managedChangePercent=[100*(c[phase]['managedMs']/b[phase]['managedMs']-1) for b, c in zip(before, after)])
    for file, sha in files.items(): assert base.digest(ROOT/file) == sha, file
    for role, archive in archives.items(): assert paired.validate(archive) == proofs[role]
    report.update(completedUtc=base.now(), comparisons=comparisons)
    base.write(path, report)
    print(json.dumps(comparisons, indent=2))


if __name__ == '__main__':
    main()
