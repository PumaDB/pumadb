#!/usr/bin/env python3
"""Freeze the current Release harnesses and measure the complete native/managed matrix serially."""
import argparse
import datetime
import hashlib
import json
import math
import os
from pathlib import Path
import platform
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]
# Sidecar reports are part of the primitive harness, not additional processes.
CASES = [
    ('m1-codecs', 'PumaDB.PrimitiveBench', [], {'': 1, '-representative': 12, '-records': 16,
        '-values': 27, '-comparisons': 1, '-checksums': 12}),
    ('m2-vfs', 'PumaDB.VfsBench', [], {'': 10}),
    ('m3-pager-basic', 'PumaDB.PagerBench', [], {'': 5}),
    ('m3-savepoints', 'PumaDB.PagerBench', ['--savepoints'], {'': 1}),
    ('m3-pager', 'PumaDB.PagerWorkloads', ['--output'], {'': 13}),
    ('m4-btree', 'PumaDB.BtreeBench', [], {'': 6}),
    ('m4-indexes', 'PumaDB.BtreeBench', ['--indexes'], {'': 1}),
    ('m4-indexes-owned', 'PumaDB.BtreeBench', ['--indexes-owned'], {'': 1}),
    ('m5-prepare', 'PumaDB.SqlBench', ['--prepare'], {'': 44}),
    ('m6-execution', 'PumaDB.SqlBench', ['--execution'], {'': 7}),
    ('m7-dml', 'PumaDB.SqlBench', ['--dml'], {'': 10}),
    ('m7-dml-long', 'PumaDB.SqlBench', ['--dml-long'], {'': 7}),
    ('m7-maintenance', 'PumaDB.SqlBench', ['--maintenance'], {'': 5}),
    ('sql', 'PumaDB.SqlBench', [], {'': 6}),
    ('queries', 'PumaDB.SqlBench', ['--queries'], {'': 38}),
    ('builtins', 'PumaDB.SqlBench', ['--builtins'], {'': 60}),
    ('api', 'PumaDB.SqlBench', ['--api'], {'': 14}),
    ('extensions', 'PumaDB.SqlBench', ['--extensions'], {'': 39}),
    ('fts-maintenance', 'PumaDB.SqlBench', ['--fts-maintenance'], {'': 12}),
    ('fts-lookup', 'PumaDB.SqlBench', ['--fts-lookup'], {'': 49}),
    ('fts-merge', 'PumaDB.SqlBench', ['--fts-merge'], {'': 11}),
    ('parity-functions', 'PumaDB.SqlBench', ['--parity-functions'], {'': 28}),
    ('parity-maintenance', 'PumaDB.SqlBench', ['--parity-maintenance'], {'': 12}),
]


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def now():
    return datetime.datetime.now(datetime.timezone.utc).isoformat()


def write(path, data):
    temporary = path.with_suffix('.json.tmp')
    temporary.write_text(json.dumps(data, indent=2) + '\n')
    temporary.replace(path)


def files_digest(paths):
    return {path.relative_to(ROOT).as_posix(): digest(path) for path in sorted(paths)}


def freeze(archive, harness_archive=None):
    assert not archive.exists(), f'Preserve existing archive: {archive}'
    projects = sorted({case[1] for case in CASES})
    binaries = [ROOT / 'benchmarks' / project / 'bin/Release/net10.0/PumaDB.dll' for project in projects]
    assert len({digest(path) for path in binaries}) == 1, 'Build all Release harnesses before running.'
    archive.mkdir(parents=True)
    for project in projects:
        shutil.copytree(ROOT / 'benchmarks' / project / 'bin/Release/net10.0', archive / project)
        if harness_archive is not None:
            # Roslyn may regenerate an unchanged executable when its project
            # reference changes. Before/after comparisons can retain precisely
            # the original harness while loading the newly built engine.
            for suffix in ('.dll', '.pdb', '.deps.json', '.runtimeconfig.json'):
                name = project + suffix
                source = harness_archive / project / name
                if source.exists():
                    shutil.copy2(source, archive / project / name)
    source = [p for p in (ROOT / 'src/PumaDB').rglob('*') if p.is_file()
              and p.suffix in ('.cs', '.csproj', '.c', '.h') and not {'bin', 'obj'}.intersection(p.parts)]
    native = list((ROOT / 'artifacts/native').glob('*/*.dll' if os.name == 'nt' else '*/*.so' if platform.system() == 'Linux' else '*/*.dylib'))
    native += list((ROOT / 'artifacts/native').glob('*/metadata.json'))
    native += list((ROOT / 'tools/native').glob('*.c'))
    native += list((ROOT / 'tools/native').glob('*.h'))
    native += [ROOT / 'vendor/sqlite/amalgamation/sqlite3.c']
    hardware = (subprocess.run(['lscpu'], text=True, capture_output=True) if platform.system() == 'Linux'
                else None if os.name == 'nt' else subprocess.run(['sysctl', '-n', 'machdep.cpu.brand_string'], text=True, capture_output=True))
    proof = dict(createdUtc=now(), gitCommit=subprocess.check_output(['git', 'rev-parse', 'HEAD'], cwd=ROOT, text=True).strip(),
        initialGitStatus=subprocess.check_output(['git', 'status', '--short'], cwd=ROOT, text=True).splitlines(),
        engineSha256=digest(binaries[0]), sourceFiles=files_digest(source), nativeFiles=files_digest(native),
        archiveFiles={p.relative_to(archive).as_posix(): digest(p) for p in sorted(archive.rglob('*')) if p.is_file()},
        environment=dict(platform=platform.platform(), architecture=platform.machine(),
            dotnet=subprocess.check_output(['dotnet', '--list-runtimes' if os.name == 'nt' else '--info'], cwd=ROOT, text=True),
            sdk=subprocess.check_output(['dotnet', '--version'], cwd=ROOT, text=True).strip(),
            hardware=os.environ.get('PROCESSOR_IDENTIFIER') if hardware is None else hardware.stdout.strip() if hardware.returncode == 0 else None,
            hardwareProbeError=hardware.stderr.strip() if hardware is not None and hardware.returncode else None,
            tieredCompilation='0', telemetryOptOut='1'),
        sqlite=json.loads((ROOT / 'artifacts/native/enabled/metadata.json').read_text()))
    if harness_archive is not None:
        proof['harnessArchive'] = harness_archive.relative_to(ROOT).as_posix()
        proof['harnessProvenanceSha256'] = digest(harness_archive / 'provenance.json')
    write(archive / 'provenance.json', proof)
    return proof


def validate_archive(archive, proof):
    for name, sha in proof['archiveFiles'].items():
        assert digest(archive / name) == sha, f'Archived binary changed: {name}'
    for name, sha in proof['nativeFiles'].items():
        assert digest(ROOT / name) == sha, f'Native reference changed: {name}'
    for name, sha in proof['sourceFiles'].items():
        assert digest(ROOT / name) == sha, f'Production source changed: {name}'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--prefix', default='m15-baseline')
    parser.add_argument('--archive', default='artifacts/performance/m15-baseline')
    parser.add_argument('--reuse-archive', action='store_true',
                        help='Measure an existing, hash-verified frozen engine and harness.')
    parser.add_argument('--only', nargs='+', choices=[case[0] for case in CASES])
    parser.add_argument('--resume', action='store_true')
    args = parser.parse_args()
    archive = ROOT / args.archive
    manifest = ROOT / 'benchmarks/results' / (args.prefix + '-manifest.json')
    if args.resume:
        report = json.loads(manifest.read_text())
        assert report['archive'] == args.archive and report['only'] == args.only
        proof = json.loads((archive / 'provenance.json').read_text())
        assert digest(archive / 'provenance.json') == report['provenanceSha256']
    else:
        assert not manifest.exists(), f'Preserve existing evidence: {manifest}'
        proof = (json.loads((archive / 'provenance.json').read_text())
                 if args.reuse_archive else freeze(archive))
        report = dict(schemaVersion=1, kind='m15-current-versus-native', startedUtc=now(),
            archive=args.archive, only=args.only, independentRuns=2, runs=[],
            provenanceSha256=digest(archive / 'provenance.json'), provenance=proof)
        write(manifest, report)
    validate_archive(archive, proof)
    env = dict(os.environ, DOTNET_TieredCompilation='0', DOTNET_CLI_TELEMETRY_OPTOUT='1')
    if os.name != 'nt':
        env['DOTNET_CLI_HOME'] = '/tmp/pumadb-dotnet'
    for key in list(env):
        if key.startswith('PUMADB_'):
            del env[key]
    selected = [case for case in CASES if not args.only or case[0] in args.only]
    if os.name == 'nt':
        # Keep the original 448 identities. os_win.c has no HAS_MOVED control;
        # retain its explicit absence, rather than inventing a native timing.
        selected = [(family, project, flags, {'': 9} if family == 'm2-vfs' else suffixes)
                    for family, project, flags, suffixes in selected]
        report['unavailable'] = (['m2-vfs/canonical_path_has_moved: SQLite win32 lacks SQLITE_FCNTL_HAS_MOVED']
                                 if any(case[0] == 'm2-vfs' for case in selected) else [])
    for repeat in (1, 2):
        for family, project, flags, suffixes in (selected if repeat == 1 else list(reversed(selected))):
            prior = next((r for r in report['runs'] if r['family'] == family and r['repeat'] == repeat), None)
            if prior:
                for output in prior['reports']:
                    assert digest(ROOT / output['path']) == output['sha256']
                continue
            stem = f'{args.prefix}-{family}-{repeat}'
            outputs = {suffix: ROOT / 'benchmarks/results' / (stem + suffix + '.json') for suffix in suffixes}
            assert not any(path.exists() for path in outputs.values()), f'Preserve existing reports: {stem}'
            log_path = ROOT / 'artifacts/performance' / (stem + '.log')
            command = ['dotnet', str(archive / project / (project + '.dll')), *flags, str(outputs[''])]
            started = now()
            with log_path.open('x') as log:
                subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
            reports = []
            for suffix, output in outputs.items():
                data = json.loads(output.read_text())
                assert data.get('managedAssemblySha256', proof['engineSha256']) == proof['engineSha256'], output
                assert len(data['measurements']) == suffixes[suffix], (output, len(data['measurements']))
                source_id = data.get('nativeSourceId', data.get('sqliteSourceId', data.get('sourceId')))
                if source_id:
                    assert source_id == proof['sqlite']['sourceId'], output
                for row in data['measurements']:
                    assert row.get('status', 'measured') == 'measured', (output, row['workload'])
                    assert row.get('error') is None, (output, row['workload'], row['error'])
                    n, m = row['native']['elapsedMs'], row['managed']['elapsedMs']
                    assert n > 0 and m > 0 and math.isclose(row['slowdown'], m / n, rel_tol=1e-9), output
                reports.append(dict(family=family + suffix, path=output.relative_to(ROOT).as_posix(), sha256=digest(output),
                    measurements=len(data['measurements'])))
            report['runs'].append(dict(family=family, repeat=repeat, startedUtc=started, completedUtc=now(),
                command=command, log=log_path.relative_to(ROOT).as_posix(), reports=reports,
                engineSha256=proof['engineSha256'], harnessSha256=digest(archive / project / (project + '.dll'))))
            write(manifest, report)
            print(stem, 'complete', flush=True)
    validate_archive(archive, proof)
    report['completedUtc'] = now()
    report['scenarios'] = sum(sum(case[3].values()) for case in selected)
    write(manifest, report)
    print(f"Complete: {report['scenarios']} scenarios, two independent runs.", flush=True)


if __name__ == '__main__':
    main()
