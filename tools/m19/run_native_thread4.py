#!/usr/bin/env python3
"""Execute the unmodified threadtest4 shared-cache attachment driver."""
import argparse
import json
import re
import subprocess
import sys
import time
from admission import ROOT, sha


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', required=True)
    args = parser.parse_args()
    destination = (ROOT / args.output).resolve()
    assert destination.is_relative_to(ROOT / 'artifacts') and not destination.exists()
    destination.mkdir(parents=True)
    source = ROOT / 'vendor/sqlite/source/test/threadtest4.c'
    library = ROOT / 'artifacts/native/enabled' / ('libsqlite3.dylib' if sys.platform == 'darwin' else 'libsqlite3.so')
    binary = destination / 'threadtest4'
    command = ['cc', '-O2', '-I'+str(ROOT/'vendor/sqlite/amalgamation'), str(source),
               str(library), '-lpthread', '-o', str(binary)]
    with (destination/'build.log').open('w') as log:
        subprocess.run(command, stdout=log, stderr=subprocess.STDOUT, check=True)
    report = dict(kind='original-native-threadtest4', completed=False,
                  sourceSha256=sha(source), nativeSha256=sha(library), binarySha256=sha(binary),
                  compileCommand=command, runs=[])
    for workers in (2, 10):
        for threading in ('multithread', 'serialized'):
            folder = destination / f'{workers}-{threading}'
            folder.mkdir()
            start = time.monotonic()
            with (folder/'run.log').open('w') as log:
                result = subprocess.run([str(binary), str(workers), '-wal', '-'+threading], cwd=folder,
                                        stdout=log, stderr=subprocess.STDOUT, timeout=300)
            output = (folder/'run.log').read_text()
            total = re.findall(r'Total (\d+) errors in (\d+) tests', output)
            complete = result.returncode == 0 and len(total) == 1 and int(total[0][0]) == 0 and int(total[0][1]) > 0
            report['runs'].append(dict(workers=workers, threading=threading, exitCode=result.returncode,
                                      complete=complete, seconds=time.monotonic()-start,
                                      totals=total, logSha256=sha(folder/'run.log')))
            (destination/'report.json').write_text(json.dumps(report, indent=2)+'\n', encoding='utf-8', newline='\n')
            print(workers, threading, complete, total, flush=True)
    report['completed'] = all(run['complete'] for run in report['runs'])
    (destination/'report.json').write_text(json.dumps(report, indent=2)+'\n', encoding='utf-8', newline='\n')
    if not report['completed']: raise SystemExit(1)


if __name__ == '__main__': main()
