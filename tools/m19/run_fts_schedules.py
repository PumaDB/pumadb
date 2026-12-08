#!/usr/bin/env python3
"""Capture complete registered FTS schedule ports with a frozen paired harness."""
import argparse
import json
import os
import shutil
from pathlib import Path

from admission import ROOT, STATE, sha
from run import execute
from host import freeze_runtime, freeze_supervisor


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('sources', nargs='+')
    parser.add_argument('--output', required=True)
    args = parser.parse_args()
    destination = ROOT / args.output
    destination.mkdir(parents=True, exist_ok=False)
    entries = json.loads((STATE / 'manual-equivalents.json').read_text())['files']
    selected = [next(e for e in entries if e['path'] == path and e['owner'].endswith('/M19FtsScheduleTests.cs')) for path in args.sources]
    harness = destination / 'harness'
    harness.mkdir()
    for filename in ('runner.tcl', 'typed-observer.c', 'fts_faults.tcl'):
        shutil.copy2(ROOT / 'tools/m19' / filename, harness / filename)
    shutil.copy2(STATE / 'exclusions.json', harness / 'exclusions.json')
    shutil.copy2(STATE / 'fts-corruption-cases.json', harness / 'fts-corruption-cases.json')
    for filename in ('testfixture', 'm19observer.dylib'):
        shutil.copy2(ROOT / 'artifacts/native/m19-testfixture' / filename, harness / filename)
    freeze_runtime(ROOT/'artifacts/native/m19-testfixture', harness)
    freeze_supervisor(harness)
    worker = Path(os.environ['PUMADB_CORPUS_WORKER']).resolve().parent if os.environ.get('PUMADB_CORPUS_WORKER') else ROOT / 'tests/PumaDB.SqliteParityTests/Worker/bin/Release/net10.0'
    shutil.copytree(worker, harness / 'worker')
    report = dict(manualSchedules=True, completed=False, until='', engineSha256=sha(harness/'worker/PumaDB.dll'),
        harnessFiles={p.relative_to(harness).as_posix(): sha(p) for p in harness.rglob('*') if p.is_file()}, runs=[])
    manifest = destination / 'report-0-of-1.json'
    for entry in selected:
        path = entry['path']
        original = ROOT / 'vendor/sqlite/source' / path
        assert sha(original) == entry['sourceSha256']
        lines = original.read_text().split('\n')
        for patch in reversed(entry['patches']):
            start, before = patch['startLine'] - 1, patch['old']
            assert lines[start:start+len(before)] == before
            lines[start:start+len(before)] = patch['replacement']
        modern = '\n'.join(lines)
        import hashlib
        assert hashlib.sha256(modern.encode()).hexdigest() == entry['modernSourceSha256']
        for mode in ('Normal', 'Full'):
            directory = destination / path / mode
            directory.mkdir(parents=True)
            script = modern.replace('source $testdir/tester.tcl', 'source $testdir/tester.tcl\ndb eval {PRAGMA synchronous='+mode.upper()+'}')
            source = directory / original.name
            source.write_text(script, encoding='utf-8', newline='\n')
            (directory/'tester.tcl').write_text('set testdir {'+str(ROOT/'vendor/sqlite/source/test')+'}\nsource $testdir/tester.tcl\n', encoding='utf-8', newline='\n')
            (directory/'fts5_common.tcl').write_text('source {'+str(ROOT/'vendor/sqlite/source/ext/fts5/test/fts5_common.tcl')+'}\n', encoding='utf-8', newline='\n')
            record = dict(path=path, sha256=entry['sourceSha256'], modernSourceSha256=entry['modernSourceSha256'],
                executionSourceSha256=sha(source), durability=mode, expectedAssertions=entry['retainedCount'], backends=[])
            previous = os.environ.get('M19_SCHEDULE_DURABILITY')
            os.environ['M19_SCHEDULE_DURABILITY'] = mode
            try:
                for backend in ('native', 'puma'):
                    result = execute(source, backend, directory/backend, 'slow', harness)
                    record['backends'].append(result)
                    print(path, mode, backend, result['passed'], '/', result['executed'], result['limit'] or '', flush=True)
            finally:
                if previous is None: os.environ.pop('M19_SCHEDULE_DURABILITY', None)
                else: os.environ['M19_SCHEDULE_DURABILITY'] = previous
            report['runs'].append(record)
            manifest.write_text(json.dumps(report, indent=2)+'\n', encoding='utf-8', newline='\n')
    report['completed'] = True
    manifest.write_text(json.dumps(report, indent=2)+'\n', encoding='utf-8', newline='\n')


if __name__ == '__main__': main()
