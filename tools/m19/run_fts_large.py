#!/usr/bin/env python3
"""Budgeted original fts5bigtok2 schedule and its 1.08 GB API boundary owner."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import signal
import subprocess
import time
import sys

from run import ROOT, resident_bytes
from host import start, stop


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', required=True)
    parser.add_argument('--boundary-only', action='store_true')
    parser.add_argument('--configuration', choices=('Release', 'Debug'), default='Release')
    args = parser.parse_args()
    destination = (ROOT / args.output).resolve()
    if not destination.is_relative_to(ROOT / 'artifacts') or destination.exists():
        parser.error('Use a new owned directory under artifacts/')
    destination.mkdir(parents=True)
    if not args.boundary_only:
        subprocess.run([sys.executable, str(ROOT / 'tools/m19/run.py'), 'ext/fts5/test/fts5bigtok2.test',
                        '--lane', 'large', '--configuration', args.configuration,
                        '--output', str(destination / 'original')], check=True, cwd=ROOT)
        report = json.loads((destination / 'original/report-0-of-1.json').read_text())
        for backend in report['runs'][0]['backends']:
            if not (backend['complete'] and backend['exitCode'] == 0 and backend['passed'] == 2
                    and backend['failed'] == 0 and not backend['unsupported']
                    and not backend['limit'] and not backend['protocolError']):
                raise RuntimeError('The original large schedule did not complete all assertions')

    worker = ROOT / f'tests/PumaDB.SqliteParityTests/Worker/bin/{args.configuration}/net10.0/PumaDB.SqliteParityWorker.dll'
    started = time.monotonic()
    limit, peak = None, 0
    with (destination / 'stdout.log').open('w') as stdout, (destination / 'stderr.log').open('w') as stderr:
        process = start(['dotnet', str(worker), 'fts-large-boundary'], cwd=ROOT,
            stdout=stdout, stderr=stderr,
            env=os.environ | {'DOTNET_GCHeapHardLimit': 'c0000000'})
        try:
            while process.poll() is None:
                peak = max(peak, resident_bytes(process.pid))
                if peak > 6 * 1024**3: limit = 'resident-memory-budget'
                if time.monotonic() - started > 600: limit = 'timeout'
                if limit: break
                time.sleep(0.1)
        finally:
            stop(process)
    result = json.loads((destination / 'stdout.log').read_text()) if process.returncode == 0 else None
    receipt = dict(originalLength=1_080_000_000, seconds=time.monotonic()-started,
        peakResidentBytes=peak, budgetResidentBytes=6*1024**3, budgetSeconds=600,
        sourceSha256=digest(ROOT / 'vendor/sqlite/source/ext/fts5/test/fts5bigtok2.test'),
        engineSha256=digest(worker.parent / 'PumaDB.dll'), workerSha256=digest(worker),
        nativeSha256=digest(ROOT / 'artifacts/native/enabled' / ('sqlite3.dll' if os.name == 'nt' else 'libsqlite3.dylib' if sys.platform == 'darwin' else 'libsqlite3.so')),
        nativeSourceSha256=digest(ROOT / 'vendor/sqlite/amalgamation/sqlite3.c'),
        fixtureSha256=digest(ROOT / 'tests/PumaDB.SqliteParityTests/Worker/FtsLargeBoundary.cs'),
        launcherSha256=digest(Path(__file__)), exitCode=process.returncode, limit=limit, result=result)
    (destination / 'boundary.json').write_text(json.dumps(receipt, indent=2)+'\n', encoding='utf-8', newline='\n')
    if process.returncode or limit or result['length'] != 1_080_000_000:
        raise RuntimeError('Original-size API boundary failed; inspect the preserved receipt')
    print(json.dumps(receipt, indent=2))


if __name__ == '__main__':
    main()
