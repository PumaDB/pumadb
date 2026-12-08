#!/usr/bin/env python3
"""Capture unchanged public threadtest3 schedules, including native-only controls."""
import argparse
import json
import re
import subprocess
import sys
import time

from admission import ROOT, sha


def main():
    source_root = ROOT / 'vendor/sqlite/source'
    source = source_root / 'test/threadtest3.c'
    schedules = dict((name, int(duration)) for name, duration in re.findall(
        r'\{\s*\w+,\s*"(\w+)",\s*(\d+)\s*\}', source.read_text()))
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('schedules', nargs='+', choices=sorted(schedules))
    parser.add_argument('--output', required=True)
    args = parser.parse_args()
    assert len(set(args.schedules)) == len(args.schedules)
    destination = (ROOT / args.output).resolve()
    assert destination.is_relative_to(ROOT / 'artifacts') and not destination.exists()
    destination.mkdir(parents=True)
    library = ROOT / 'artifacts/native/enabled' / ('libsqlite3.dylib' if sys.platform == 'darwin' else 'libsqlite3.so')
    binary = destination / 'threadtest3'
    sources = [source, source_root / 'src/test_multiplex.c', source_root / 'src/test_multiplex.h',
               *sorted(source_root.glob('test/tt3_*.c'))]
    command = ['cc', '-O2', '-DSQLITE_CORE', '-I'+str(ROOT/'vendor/sqlite/amalgamation'),
               '-I'+str(source_root/'src'), str(source), str(sources[1]), str(library), '-lpthread', '-o', str(binary)]
    with (destination/'build.log').open('w') as log:
        subprocess.run(command, stdout=log, stderr=subprocess.STDOUT, check=True)
    selected = args.schedules
    report = dict(kind='original-native-threadtest3', completed=False,
        sourceHashes={path.relative_to(source_root).as_posix():sha(path) for path in sources},
        nativeSha256=sha(library), binarySha256=sha(binary), compileCommand=command,
        durationsMs={name:schedules[name] for name in selected}, schedules=selected,
        boundary='Unmodified C workloads and durations, including original synchronous=OFF, shared-cache and journal transitions. Linked multiplex helper is not enabled.')
    path = destination/'report.json'
    path.write_text(json.dumps(report, indent=2)+'\n', encoding='utf-8', newline='\n')
    start = time.monotonic()
    with (destination/'run.log').open('w') as log:
        try:
            result = subprocess.run([str(binary), *selected], cwd=destination, stdout=log,
                stderr=subprocess.STDOUT, timeout=sum(schedules[name] for name in selected)/1000+180)
            report['exitCode'] = result.returncode
        except subprocess.TimeoutExpired:
            report['limit'] = 'timeout'
    report['seconds'] = time.monotonic()-start
    report['logSha256'] = sha(destination/'run.log')
    output = (destination/'run.log').read_text()
    executed = re.findall(r'Running (\w+) for \d+ seconds', output)
    report['executed'] = executed
    report['completed'] = (report.get('exitCode') == 0 and executed == selected and
        re.search(r'\b0 errors out of '+str(len(selected))+r' tests\b', output) is not None)
    path.write_text(json.dumps(report, indent=2)+'\n', encoding='utf-8', newline='\n')
    print(json.dumps({key:report[key] for key in ('completed','schedules','seconds')}))
    if not report['completed']: raise SystemExit(1)


if __name__ == '__main__': main()
