#!/usr/bin/env python3
"""Run the original aggregate clock/selection against supervised managed children."""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

from admission import ROOT, sha
from run_rtree_schedules import freeze
from campaign_sources import prepare as prepare_source


def prepare(folder, kind, durability, configuration='Release'):
    harness = freeze(folder,ROOT/f'tests/PumaDB.SqliteParityTests/Worker/bin/{configuration}/net10.0')
    for name in ('campaign_native.tcl', 'campaign_child.py', 'run.py'):
        shutil.copy2(ROOT/'tools/m19'/name, harness/name)
    sources = folder/'sources'
    sources.mkdir()
    (sources/'tester.tcl').write_text('set testdir {'+str(ROOT/'vendor/sqlite/source/test')+'}\nsource $testdir/tester.tcl\n', encoding='utf-8', newline='\n')
    result = dict(kind=kind, durability=durability, sources={})
    names = (['fuzz.test', 'fuzz_malloc.test', 'trans.test', 'corruptC.test'] if kind == 'soak' else
             sorted(p.name for p in (ROOT/'vendor/sqlite/source/test').glob('*malloc*.test') if p.name != 'mallocAll.test')+['misuse.test'])
    for name in names:
        original = ROOT/'vendor/sqlite/source/test'/name
        text, note, excluded, environment = prepare_source(name, original.read_text())
        (sources/name).write_text(text, encoding='utf-8', newline='\n')
        result['sources'][name] = dict(sourceSha256=sha(original), modernSha256=sha(sources/name),
                                     adaptation=note, exclusions=excluded, environment=environment)
    result['harnessFiles'] = {p.relative_to(harness).as_posix():sha(p) for p in harness.rglob('*') if p.is_file()}
    (folder/'selection.json').write_text(json.dumps(result, indent=2)+'\n', encoding='utf-8', newline='\n')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('kind', choices=['soak', 'mallocAll'])
    parser.add_argument('--durability', choices=['Normal', 'Full'], required=True)
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--timeout', type=int)
    parser.add_argument('--configuration', choices=['Debug','Release'], default='Release')
    args = parser.parse_args()
    folder = args.output.resolve()
    assert folder.is_relative_to(ROOT/'artifacts') and not folder.exists()
    prepare(folder, args.kind, args.durability, args.configuration)
    # Tcl list quoting (not shell quoting): exec receives an argument vector.
    command = [Path(sys.executable).as_posix(), (folder/'harness/campaign_child.py').as_posix(), ROOT.as_posix(), folder.as_posix()]
    assert all('}' not in item and '\\' not in item for item in command)
    environment = os.environ | {'M19_CAMPAIGN_DISPATCH': ' '.join('{'+item+'}' for item in command)}
    supervisor = [sys.executable, str(ROOT/'tools/m19/run_native_campaign.py'), args.kind,
                  '--output', str(folder/'orchestration')]
    if args.timeout is not None: supervisor.extend(['--timeout', str(args.timeout)])
    return subprocess.call(supervisor, env=environment)


if __name__ == '__main__': raise SystemExit(main())
