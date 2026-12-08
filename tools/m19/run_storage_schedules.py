#!/usr/bin/env python3
"""Run complete original and retained storage schedules in bounded processes."""
import argparse
import json
import os
from pathlib import Path

from admission import ROOT, STATE, sha
from run import execute, LANES
from run_rtree_schedules import freeze
from storage_schedules import modern_source
from storage_host import adapt, CONTRACT


def capture(destination, sources, modes, lane, worker=None):
    harness = freeze(destination, worker)
    if os.name == 'nt':
        import shutil
        shutil.copy2(CONTRACT, harness/'storage-windows-contracts.json')
    report = dict(kind='storage-complete-schedules', completed=False,
        lane=lane, timeoutSeconds=LANES[lane][0],
        engineSha256=sha(harness/'worker/PumaDB.dll'),
        harnessFiles={p.relative_to(harness).as_posix(): sha(p) for p in harness.rglob('*') if p.is_file()},
        sources=[], runs=[])
    receipt = destination/'report.json'
    for path in sources:
        original = ROOT/'vendor/sqlite/source'/path
        modern, note, excluded = modern_source(original.stem, original.read_text())
        modern = adapt(modern, path, os.name == 'nt')
        report['sources'].append(dict(path=path, sourceSha256=sha(original),
            adaptation=note, exclusions=excluded))
        for mode in ['original'] + modes:
            folder = destination/path/mode
            folder.mkdir(parents=True)
            source = folder/original.name
            source.write_text(original.read_text() if mode == 'original' else modern, encoding='utf-8', newline='\n')
            (folder/'tester.tcl').write_text('set testdir {'+str(ROOT/'vendor/sqlite/source/test')+'}\nsource $testdir/tester.tcl\n', encoding='utf-8', newline='\n')
            run = dict(path=path, mode=mode, sourceSha256=sha(source), backends=[])
            previous = {key: os.environ.get(key) for key in ('M19_SCHEDULE_DURABILITY', 'M19_NATIVE_ORIGINAL')}
            if mode == 'original':
                os.environ.pop('M19_SCHEDULE_DURABILITY', None)
                os.environ['M19_NATIVE_ORIGINAL'] = 'sqlite-default'
            else:
                os.environ['M19_SCHEDULE_DURABILITY'] = mode
                os.environ.pop('M19_NATIVE_ORIGINAL', None)
            try:
                for backend in ['native'] if mode == 'original' else ['native', 'puma']:
                    result = execute(source, backend, folder/backend, lane, harness)
                    run['backends'].append(result)
                    print(path, mode, backend, result['passed'], '/', result['executed'], result.get('limit') or '', flush=True)
            finally:
                for key, value in previous.items():
                    if value is None:
                        os.environ.pop(key, None)
                    else:
                        os.environ[key] = value
            report['runs'].append(run)
            receipt.write_text(json.dumps(report, indent=2)+'\n', encoding='utf-8', newline='\n')
    report['completed'] = True
    receipt.write_text(json.dumps(report, indent=2)+'\n', encoding='utf-8', newline='\n')
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('sources', nargs='+')
    parser.add_argument('--output', required=True)
    parser.add_argument('--modes', nargs='+', choices=['Normal', 'Full'], default=['Normal', 'Full'])
    parser.add_argument('--lane', choices=['fast', 'slow', 'stress', 'large'], default='slow')
    parser.add_argument('--worker-dir', type=Path, help='Freeze an isolated built worker without modifying a live NUnit worker directory')
    args = parser.parse_args()
    selected = {row['path'] for row in json.loads((STATE/'storage-selection.json').read_text())['files']}
    assert len(args.sources) == len(set(args.sources)) and set(args.sources) <= selected
    assert all(Path(path).suffix == '.test' for path in args.sources)
    destination = (ROOT/args.output).resolve()
    assert destination.is_relative_to(ROOT/'artifacts')
    report = capture(destination, args.sources, args.modes, args.lane, args.worker_dir)
    if any(not b['complete'] or b['exitCode'] or b['failed'] or b['unsupported'] or b['limit']
           for run in report['runs'] for b in run['backends']):
        raise SystemExit(1)


if __name__ == '__main__':
    main()
