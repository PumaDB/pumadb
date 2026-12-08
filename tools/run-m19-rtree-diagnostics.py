#!/usr/bin/env python3
"""Freeze one supplemental RTREE harness and compare two immutable engines."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline', required=True)
    parser.add_argument('--current', required=True)
    parser.add_argument('--output', required=True)
    args = parser.parse_args()
    folder = ROOT / args.output
    folder.mkdir(parents=True, exist_ok=False)
    report = dict(complete=False, engines={}, runs=[], archiveFiles={})
    for role in ('baseline', 'current'):
        archive = ROOT / getattr(args, role)
        proof = json.loads((archive / 'provenance.json').read_text())
        target = folder / role
        shutil.copytree(ROOT / 'benchmarks/PumaDB.SqlBench/bin/Release/net10.0', target)
        for name in ('PumaDB.dll', 'PumaDB.pdb'):
            shutil.copy2(archive / 'PumaDB.SqlBench' / name, target / name)
        assert sha(target / 'PumaDB.dll') == proof['engineSha256']
        report['engines'][role] = proof['engineSha256']
    assert sha(folder / 'baseline/PumaDB.SqlBench.dll') == sha(folder / 'current/PumaDB.SqlBench.dll')
    report['archiveFiles'] = {p.relative_to(folder).as_posix(): sha(p) for p in folder.rglob('*') if p.is_file()}
    output = folder / 'report.json'
    output.write_text(json.dumps(report, indent=2)+'\n')
    env = {k:v for k,v in os.environ.items() if not k.startswith('PUMADB_')}
    env['DOTNET_TieredCompilation'] = '0'
    for repeat in (1, 2):
        for instrumented in (False, True):
            for role in (('baseline', 'current') if repeat == 1 else ('current', 'baseline')):
                name = f'{role}-{repeat}-' + ('prepare-io' if instrumented else 'query')
                path = folder / (name+'.json')
                environment = env | ({'PUMADB_M17_EXTENSION_IO':'1'} if instrumented else {})
                with (folder / (name+'.log')).open('x') as log:
                    subprocess.run(['dotnet', str(folder / role / 'PumaDB.SqlBench.dll'),
                                    '--m19-rtree-diagnostics', str(path)], cwd=ROOT, env=environment,
                                   stdout=log, stderr=subprocess.STDOUT, check=True)
                data = json.loads(path.read_text())
                assert data['managedAssemblySha256'] == report['engines'][role]
                assert len(data['measurements']) == 5
                report['runs'].append(dict(role=role, repeat=repeat, instrumented=instrumented,
                                          path=path.relative_to(ROOT).as_posix(), sha256=sha(path)))
                output.write_text(json.dumps(report, indent=2)+'\n')
                print(name, 'complete', flush=True)
    for name, digest in report['archiveFiles'].items():
        assert sha(folder / name) == digest
    report['complete'] = True
    output.write_text(json.dumps(report, indent=2)+'\n')


if __name__ == '__main__':main()
