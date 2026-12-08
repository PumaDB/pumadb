#!/usr/bin/env python3
"""Run identical frozen M15 harnesses against before/after engines, serially."""
import argparse
import importlib.util
import json
import math
import os
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('baseline', ROOT / 'tools/run-m15-baseline.py')
baseline = importlib.util.module_from_spec(spec)
spec.loader.exec_module(baseline)


def validate(archive, allow_native_source_drift=False, allow_test_observer_drift=False):
    proof = json.loads((archive / 'provenance.json').read_text())
    for path, sha in proof['archiveFiles'].items():
        assert baseline.digest(archive / path) == sha, f'Archive changed: {archive / path}'
    drift = {}
    observer_drift = {}
    for path, sha in proof['nativeFiles'].items():
        actual = baseline.digest(ROOT / path)
        if actual != sha and allow_test_observer_drift and path == 'artifacts/native/m19-testfixture/m19observer.dylib':
            # This Tcl-only observer supplies test input/trace helpers. None of
            # the six frozen benchmark executables loads it. Keep every native
            # benchmark library, binary, source and metadata check strict.
            observer_drift[path] = dict(archived=sha, current=actual)
        elif actual != sha and allow_native_source_drift and Path(path).suffix in ('.c', '.h'):
            # Platform-only source edits can leave the already compiled oracle
            # byte-identical. Never relax DLL/library or metadata validation.
            drift[path] = dict(archived=sha, current=actual)
        else:
            assert actual == sha, f'Native reference changed: {path}'
    if drift: proof['nativeSourceDrift'] = drift
    if observer_drift: proof['testObserverDrift'] = observer_drift
    return proof


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline', default='artifacts/performance/m15-foundation-baseline')
    parser.add_argument('--current', required=True)
    parser.add_argument('--prefix', required=True)
    parser.add_argument('--only', nargs='+', choices=[c[0] for c in baseline.CASES])
    parser.add_argument('--repeats', type=int, choices=[1, 2], default=2)
    parser.add_argument('--runtime', choices=['untiered', 'default'], default='untiered',
                        help='Default runtime is a separate history control, never pooled into the original untiered 448.')
    parser.add_argument('--resume', action='store_true')
    parser.add_argument('--allow-native-source-drift', action='store_true',
                        help='Record changed C/header inputs while still requiring identical native binaries and build metadata.')
    parser.add_argument('--allow-test-observer-drift', action='store_true',
                        help='Record changes only to the Tcl parity observer, which no benchmark loads; all benchmark native dependencies stay strict.')
    args = parser.parse_args()
    archives = {role: ROOT / getattr(args, role) for role in ('baseline', 'current')}
    proofs = {role: validate(path, args.allow_native_source_drift, args.allow_test_observer_drift) for role, path in archives.items()}
    selected = [c for c in baseline.CASES if not args.only or c[0] in args.only]
    unavailable = []
    if os.name == 'nt':
        selected = [(family, project, flags, {'': 9} if family == 'm2-vfs' else suffixes)
                    for family, project, flags, suffixes in selected]
        if any(c[0] == 'm2-vfs' for c in selected):
            unavailable = ['m2-vfs/canonical_path_has_moved: SQLite win32 lacks SQLITE_FCNTL_HAS_MOVED']
    for _, project, _, _ in selected:
        hashes = [baseline.digest(path / project / (project + '.dll')) for path in archives.values()]
        assert len(set(hashes)) == 1, f'Harnesses differ: {project}'
    path = ROOT / 'benchmarks/results' / (args.prefix + '-manifest.json')
    config = dict(baseline=args.baseline, current=args.current, only=args.only, repeats=args.repeats)
    if args.runtime != 'untiered': config['runtime'] = args.runtime
    if args.allow_native_source_drift: config['allowNativeSourceDrift'] = True
    if args.allow_test_observer_drift: config['allowTestObserverDrift'] = True
    if args.resume:
        report = json.loads(path.read_text())
        assert not report.get('invalidated'), 'Cannot resume an invalid timing receipt'
        assert report['configuration'] == config
    else:
        assert not path.exists(), f'Preserve existing evidence: {path}'
        report = dict(kind='m15-before-after-native', startedUtc=baseline.now(), configuration=config,
                      provenance=proofs, runs=[])
        baseline.write(path, report)
    if unavailable:
        report['unavailable'] = unavailable
    env = {k: v for k, v in os.environ.items() if not k.startswith('PUMADB_')}
    env['DOTNET_CLI_TELEMETRY_OPTOUT'] = '1'
    if args.runtime == 'untiered': env['DOTNET_TieredCompilation'] = '0'
    else: env.pop('DOTNET_TieredCompilation', None)
    for repeat in range(1, args.repeats + 1):
        for family, project, flags, suffixes in selected if repeat == 1 else reversed(selected):
            for role in ('baseline', 'current') if repeat == 1 else ('current', 'baseline'):
                prior = next((r for r in report['runs'] if (r['family'], r['role'], r['repeat']) == (family, role, repeat)), None)
                if prior:
                    for output in prior['reports']:
                        assert baseline.digest(ROOT / output['path']) == output['sha256']
                    continue
                stem = f'{args.prefix}-{family}-{role}-{repeat}'
                outputs = {suffix: ROOT / 'benchmarks/results' / (stem + suffix + '.json') for suffix in suffixes}
                assert not any(p.exists() for p in outputs.values()), f'Preserve reports: {stem}'
                command = ['dotnet', str(archives[role] / project / (project + '.dll')), *flags, str(outputs[''])]
                started = baseline.now()
                with (ROOT / 'artifacts/performance' / (stem + '.log')).open('x') as log:
                    subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
                reports = []
                for suffix, output in outputs.items():
                    data = json.loads(output.read_text())
                    assert len(data['measurements']) == suffixes[suffix]
                    assert data.get('managedAssemblySha256', proofs[role]['engineSha256']) == proofs[role]['engineSha256']
                    for row in data['measurements']:
                        assert row.get('status', 'measured') == 'measured' and row.get('error') is None
                        n, m = row['native']['elapsedMs'], row['managed']['elapsedMs']
                        assert n > 0 and m > 0 and math.isclose(row['slowdown'], m / n, rel_tol=1e-9)
                    reports.append(dict(family=family + suffix, path=str(output.relative_to(ROOT)), sha256=baseline.digest(output)))
                report['runs'].append(dict(family=family, role=role, repeat=repeat, command=command,
                    startedUtc=started, completedUtc=baseline.now(), reports=reports,
                    engineSha256=proofs[role]['engineSha256'], harnessSha256=baseline.digest(archives[role] / project / (project + '.dll'))))
                baseline.write(path, report)
                print(stem, 'complete', flush=True)
    for role, archive in archives.items():
        assert validate(archive, args.allow_native_source_drift, args.allow_test_observer_drift) == proofs[role], 'Provenance changed during measurement'
    report['completedUtc'] = baseline.now()
    baseline.write(path, report)


if __name__ == '__main__':
    main()
