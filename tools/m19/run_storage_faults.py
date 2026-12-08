#!/usr/bin/env python3
"""Capture full storage SQL schedules using actual managed resource faults."""
import argparse
import json
import os
from pathlib import Path

from admission import ROOT, sha
from run import execute, LANES
from run_rtree_schedules import freeze
from storage_fault_sources import SOURCES, modern_fault_source


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('sources', nargs='+', choices=SOURCES)
    parser.add_argument('--output', required=True)
    parser.add_argument('--lane', choices=('slow', 'stress', 'large'), default='slow')
    parser.add_argument('--worker-dir', type=Path, help='Freeze an isolated built worker without modifying live test outputs')
    args = parser.parse_args()
    destination = (ROOT/args.output).resolve()
    assert destination.is_relative_to(ROOT/'artifacts') and not destination.exists()
    harness = freeze(destination, args.worker_dir)
    report = dict(kind='storage-resource-faults', completed=False,
        lane=args.lane, timeoutSeconds=LANES[args.lane][0],
        engineSha256=sha(harness/'worker/PumaDB.dll'),
        harnessFiles={p.relative_to(harness).as_posix(): sha(p) for p in harness.rglob('*') if p.is_file()}, runs=[])
    manifest = destination/'report.json'
    for path in args.sources:
        original = ROOT/'vendor/sqlite/source'/path
        modern, note = modern_fault_source(path, original.read_text())
        for mode in ('Normal', 'Full'):
            folder = destination/path/mode
            folder.mkdir(parents=True)
            source = folder/original.name
            source.write_text(modern, encoding='utf-8', newline='\n')
            (folder/'tester.tcl').write_text('set testdir {'+str(ROOT/'vendor/sqlite/source/test')+'}\nsource $testdir/tester.tcl\n', encoding='utf-8', newline='\n')
            environment = dict(M19_STORAGE_FAULT_MODEL='owned-resource', M19_SCHEDULE_DURABILITY=mode)
            previous = {key: os.environ.get(key) for key in environment}
            os.environ.update(environment)
            try:
                backend = execute(source, 'puma', folder/'puma', args.lane, harness)
            finally:
                for key, value in previous.items():
                    if value is None: os.environ.pop(key, None)
                    else: os.environ[key] = value
            report['runs'].append(dict(path=path, sourceSha256=sha(original), modernSourceSha256=sha(source), adaptation=note, durability=mode,
                environment=environment, backend=backend))
            manifest.write_text(json.dumps(report, indent=2)+'\n', encoding='utf-8', newline='\n')
            print(path, mode, backend['passed'], '/', backend['executed'], backend['limit'] or '', flush=True)
    report['completed'] = True
    manifest.write_text(json.dumps(report, indent=2)+'\n', encoding='utf-8', newline='\n')


if __name__ == '__main__': main()
