#!/usr/bin/env python3
"""Measure SQL ownership, changing inputs and deferred consumption separately from the 448."""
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
paired = importlib.util.module_from_spec(spec); spec.loader.exec_module(paired)
base = paired.baseline


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline', default='artifacts/performance/m17-c12')
    parser.add_argument('--current', required=True)
    parser.add_argument('--prefix', required=True)
    parser.add_argument('--runtime', choices=['untiered', 'default'], default='untiered')
    args = parser.parse_args()
    archives = {role: ROOT/getattr(args, role) for role in ('baseline', 'current')}
    proofs = {role: paired.validate(archive) for role, archive in archives.items()}
    manifest_path = ROOT/'benchmarks/results'/(args.prefix+'-manifest.json')
    assert not manifest_path.exists(), manifest_path
    copies, files = {}, {}
    for role, archive in archives.items():
        target = ROOT/'artifacts/performance'/(args.prefix+'-'+role)
        assert not target.exists(), target
        shutil.copytree(ROOT/'benchmarks/PumaDB.SqlBench/bin/Release/net10.0', target)
        for name in ('PumaDB.dll', 'PumaDB.pdb'):
            shutil.copy2(archive/'PumaDB.SqlBench'/name, target/name)
        copies[role] = target
        files.update(base.files_digest(f for f in target.iterdir() if f.is_file()))
    assert base.digest(copies['baseline']/'PumaDB.SqlBench.dll') == base.digest(copies['current']/'PumaDB.SqlBench.dll')
    manifest = dict(kind='m17-source-ownership', configuration=vars(args), startedUtc=base.now(),
        provenance=proofs, files=files,
        sourceFiles=base.files_digest([ROOT/'benchmarks/PumaDB.SqlBench/M17SourceBench.cs',
            ROOT/'benchmarks/PumaDB.SqlBench/Program.cs', Path(__file__).resolve()]), runs=[])
    base.write(manifest_path, manifest)
    env = {k:v for k,v in os.environ.items() if not k.startswith('PUMADB_')}
    if args.runtime == 'untiered': env['DOTNET_TieredCompilation'] = '0'
    else: env.pop('DOTNET_TieredCompilation', None)
    observed = {}
    for repeat in (1, 2):
        for role in ('baseline', 'current') if repeat == 1 else ('current', 'baseline'):
            stem = f'{args.prefix}-{role}-{repeat}'
            output = ROOT/'benchmarks/results'/(stem+'.json'); assert not output.exists(), output
            command = ['dotnet', str(copies[role]/'PumaDB.SqlBench.dll'), '--m17-source-diagnostics', str(output)]
            with (ROOT/'artifacts/performance'/(stem+'.log')).open('x') as log:
                subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
            data = json.loads(output.read_text())
            assert data['managedAssemblySha256'] == proofs[role]['engineSha256']
            assert len(data['measurements']) == 12
            for row in data['measurements']:
                assert row['status'] == 'measured'
                assert len(row['managed']['samplesMs']) == len(row['native']['samplesMs']) == 7
                assert math.isclose(row['slowdown'], row['managed']['elapsedMs']/row['native']['elapsedMs'], rel_tol=1e-9)
                observed.setdefault((row['workload'],row['phase']), {})[role,repeat] = row
            manifest['runs'].append(dict(role=role, repeat=repeat, command=command,
                path=str(output.relative_to(ROOT)), sha256=base.digest(output),
                engineSha256=proofs[role]['engineSha256'], harnessSha256=data['harnessSha256']))
            base.write(manifest_path, manifest); print(stem, 'complete', flush=True)
    for path, sha in files.items(): assert base.digest(ROOT/path) == sha, path
    for archive in archives.values(): paired.validate(archive)
    manifest['completedUtc'] = base.now(); base.write(manifest_path, manifest)
    rows = []
    for (workload, phase), pairs in observed.items():
        before = [pairs['baseline',i] for i in (1,2)]; after = [pairs['current',i] for i in (1,2)]
        for row in before+after:
            for field in ('checksum','operationsPerRepeat','statementsPerOperation','inputUtf8Bytes'):
                assert row[field] == before[0][field], (workload,phase,field)
        rows.append(dict(workload=workload, phase=phase, baseline=before, current=after,
            managedChangePercent=[100*(c['managed']['elapsedMs']/b['managed']['elapsedMs']-1) for b,c in zip(before,after)]))
    base.write(ROOT/'benchmarks/results'/(args.prefix+'-summary.json'),dict(kind='m17-source-ownership-summary',
        manifest=str(manifest_path.relative_to(ROOT)), manifestSha256=base.digest(manifest_path),
        scenarios=12, runtime=args.runtime, method=data['method'], measurements=rows))


if __name__ == '__main__': main()
