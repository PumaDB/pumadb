#!/usr/bin/env python3
"""Compare live pending/savepoint ownership without modifying timing harnesses."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--baseline', required=True)
    p.add_argument('--current', required=True)
    p.add_argument('--prefix', required=True)
    a = p.parse_args()
    folder = ROOT / 'artifacts/performance' / a.prefix
    assert not folder.exists(), folder
    folder.mkdir()
    results = ROOT / 'benchmarks/results'
    project = ROOT / 'tools/PumaDB.FtsOwnership/PumaDB.FtsOwnership.csproj'
    sources = [project, *sorted(project.parent.glob('*.cs')), Path(__file__).resolve()]
    manifest = dict(kind='m17-fts-live-ownership', timingIsAcceptance=False,
                    sourceFiles={str(f.relative_to(ROOT)): sha(f) for f in sources}, runs=[])
    manifest_path = results / (a.prefix + '-manifest.json')
    assert not manifest_path.exists(), manifest_path
    command = ['dotnet', 'build', str(project), '-c', 'Release', '--ignore-failed-sources', '-m:1', '-nr:false',
               '-p:UseSharedCompilation=false',
               '-p:PumaDBAssembly=' + str(ROOT / a.current / 'PumaDB.SqlBench/PumaDB.dll'),
               '-o', str(folder / 'build'), '-v:q']
    with (folder / 'build.log').open('x') as log:
        subprocess.run(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT, check=True)
    env = {k: v for k, v in os.environ.items() if not k.startswith('PUMADB_')}
    env['DOTNET_TieredCompilation'] = '0'
    raw = {}
    for role in ('baseline', 'current'):
        archive = ROOT / getattr(a, role)
        proof = json.loads((archive / 'provenance.json').read_text())
        target = folder / role
        shutil.copytree(folder / 'build', target)
        for name in ('PumaDB.dll', 'PumaDB.pdb', 'libpumadb_vfs.dylib'):
            shutil.copy2(archive / 'PumaDB.SqlBench' / name, target / name)
        output = results / (a.prefix + '-' + role + '.json')
        command = ['dotnet', str(target / 'PumaDB.FtsOwnership.dll'), str(output)]
        with (folder / (role + '.log')).open('x') as log:
            subprocess.run(command, cwd=ROOT, env=env, stdout=log, stderr=subprocess.STDOUT, check=True)
        data = raw[role] = json.loads(output.read_text())
        assert data['engineSha256'] == proof['engineSha256'] and len(data['measurements']) == 9
        for row in data['measurements']:
            assert len(row['states']) == 9
            assert row['states'][-1]['activeBorrowingTables'] == 0
            assert row['states'][6]['pendingEstimatedBytes'] == row['states'][6]['undoEntries'] == row['states'][6]['savepoints'] == 0
        manifest['runs'].append(dict(role=role, command=command, engineSha256=proof['engineSha256'],
                                     reports={str(output.relative_to(ROOT)): sha(output)},
                                     harnessSha256=sha(target / 'PumaDB.FtsOwnership.dll'),
                                     nativeShimSha256=sha(target / 'libpumadb_vfs.dylib')))
        manifest_path.write_text(json.dumps(manifest, indent=2) + '\n')
        print(role, 'nine ownership histories complete', flush=True)
    lines = ['# M17 FTS live pending and undo ownership', '', raw['current']['method'], '',
             'Values are before → current. Diagnostic charges describe logical ownership,',
             'not managed allocation or native heap equivalence. Every history restores the',
             'same 768 rows and MATCH results after nested replacement, flush and rollback.', '',
             '| Definition / mode / stage | Pending charge B | Undo entries / position payload B | Snapshots / summed charge B | Borrowing tables |',
             '| --- | ---: | ---: | ---: | ---: |']
    for before, current in zip(raw['baseline']['measurements'], raw['current']['measurements']):
        assert (before['module'], before['mode'], before['checksum']) == (current['module'], current['mode'], current['checksum'])
        for b, c in zip(before['states'], current['states']):
            assert b['stage'] == c['stage']
            def change(key): return f'{b[key]:,} → {c[key]:,}'
            lines.append('| ' + current['module'] + ' / ' + current['mode'] + ' / ' + c['stage']
                         + ' | ' + change('pendingEstimatedBytes')
                         + ' | ' + change('undoEntries') + ' / ' + change('undoRetainedPositionPayloadBytes')
                         + ' | ' + change('snapshots') + ' / ' + change('sumSnapshotChargesBytes')
                         + ' | ' + change('activeBorrowingTables') + ' |')
    lines += ['', f'[Raw baseline](../../benchmarks/results/{a.prefix}-baseline.json) · '
              f'[Raw current](../../benchmarks/results/{a.prefix}-current.json) · '
              f'[Manifest](../../benchmarks/results/{manifest_path.name})', '']
    (ROOT / 'docs/performance' / ('performance-' + a.prefix + '.md')).write_text('\n'.join(lines))
    manifest['completedUtc'] = datetime.now(timezone.utc).isoformat()
    manifest_path.write_text(json.dumps(manifest, indent=2) + '\n')


if __name__ == '__main__':
    main()
