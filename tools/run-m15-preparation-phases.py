#!/usr/bin/env python3
"""Freeze and run an opt-in preparation diagnostic build, separately from timing gates."""
import argparse
import importlib.util
import os
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('baseline', ROOT / 'tools/run-m15-baseline.py')
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--engine', type=Path, required=True, help='Directory built with PUMADB_PREPARATION_DIAGNOSTICS.')
    parser.add_argument('--harness', default='artifacts/performance/m15-revisit-baseline/PumaDB.SqlBench')
    parser.add_argument('--prefix', required=True)
    parser.add_argument('--all-preparation-families', action='store_true', help='M17: retain all query/builtin/parity preparation phases and their execution controls.')
    args = parser.parse_args()
    target = ROOT / 'artifacts/performance' / args.prefix
    manifest = ROOT / 'benchmarks/results' / (args.prefix + '-manifest.json')
    assert not target.exists() and not manifest.exists(), 'Preserve existing evidence.'
    shutil.copytree(ROOT / args.harness, target)
    for name in ('PumaDB.dll', 'PumaDB.pdb'):
        shutil.copy2(args.engine / name, target / name)
    proof = base.files_digest(p for p in target.iterdir() if p.is_file())
    source = base.files_digest(p for p in (ROOT / 'src/PumaDB').rglob('*.cs') if not {'bin', 'obj'}.intersection(p.parts))
    report = dict(kind='instrumented-preparation-phases', sourceFiles=source, files=proof, runs=[],
        caveat='Build-only counters and elapsed/allocation phases include instrumentation and warmups. Not CPU samples or acceptance timings. Resolver and loop-planner phases are distinct; nested prepares have independent frames.')
    base.write(manifest, report)
    cases = [
        ('join', '--queries', dict(PUMADB_QUERY_ONLY='join')),
        ('json-each', '--builtins', dict(PUMADB_BUILTINS_ONLY='json_each')),
        ('json-tree', '--builtins', dict(PUMADB_BUILTINS_ONLY='json_tree')),
        ('core-text', '--builtins', dict(PUMADB_BUILTINS_ONLY='core_text')),
        ('point-wide-tail', '--prepare', dict(PUMADB_PREPARE_ONLY='table_point_query,named_projection_64,first_statement_long_tail_read_sql')),
    ]
    if args.all_preparation_families:
        cases = [(name, '--'+name, {}) for name in ('queries', 'builtins', 'parity-functions', 'prepare')]
    for name, flag, settings in cases:
        output = ROOT / 'benchmarks/results' / (args.prefix + '-' + name + '.json')
        phases = ROOT / 'benchmarks/results' / (args.prefix + '-' + name + '-phases.json')
        assert not output.exists() and not phases.exists()
        env = {k: v for k, v in os.environ.items() if not k.startswith('PUMADB_')}
        env.update(DOTNET_TieredCompilation='0', PUMADB_PREPARATION_DIAGNOSTICS=str(phases), **settings)
        command = ['dotnet', str(target / 'PumaDB.SqlBench.dll'), flag, str(output)]
        with (target / (name + '.log')).open('x') as log:
            subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
        assert phases.exists(), 'Engine was not compiled with diagnostics enabled.'
        report['runs'].append(dict(case=name, command=command, environment=settings,
            reports={str(p.relative_to(ROOT)): base.digest(p) for p in (output, phases)}))
        base.write(manifest, report)
        print(name, 'complete', flush=True)
    for file, sha in proof.items():
        assert base.digest(ROOT / file) == sha
    report['completedUtc'] = base.now()
    base.write(manifest, report)


if __name__ == '__main__':
    main()
