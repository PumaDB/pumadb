#!/usr/bin/env python3
"""Run the full 20,000-open OS boundary in an isolated, budgeted managed child."""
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
    parser.add_argument('--mode', choices=('Normal', 'Full'), required=True)
    parser.add_argument('--configuration', choices=('Release', 'Debug'), default='Release')
    args = parser.parse_args()
    output = (ROOT / args.output).resolve()
    if not output.is_relative_to(ROOT / 'artifacts') or output.exists():
        parser.error('Use a new owned directory under artifacts/')
    output.mkdir(parents=True)
    worker = ROOT / f'tests/PumaDB.SqliteParityTests/Worker/bin/{args.configuration}/net10.0/PumaDB.SqliteParityWorker.dll'
    started, peak, limit = time.monotonic(), 0, None
    with (output / 'stdout.log').open('w') as stdout, (output / 'stderr.log').open('w') as stderr:
        process = start(['dotnet', str(worker), 'os-error-open-loop', str(output / 'fixture'), args.mode],
            cwd=ROOT, stdout=stdout, stderr=stderr,
            env=os.environ | {'DOTNET_GCHeapHardLimit': '80000000'})
        try:
            while process.poll() is None:
                peak = max(peak, resident_bytes(process.pid))
                if peak > 3 * 1024**3: limit = 'resident-memory-budget'
                if time.monotonic() - started > 600: limit = 'timeout'
                if limit: break
                time.sleep(0.1)
        finally:
            stop(process)
    result = json.loads((output / 'stdout.log').read_text()) if process.returncode == 0 else None
    receipt = dict(seconds=time.monotonic()-started, peakResidentBytes=peak, limit=limit,
        budgetResidentBytes=3*1024**3, budgetSeconds=600, exitCode=process.returncode, result=result,
        sourceSha256=digest(ROOT / 'vendor/sqlite/source/test/oserror.test'),
        engineSha256=digest(worker.parent / 'PumaDB.dll'), workerSha256=digest(worker),
        ownerSha256=digest(ROOT / 'tests/PumaDB.SqliteParityTests/Worker/OsErrorOpenLoop.cs'),
        launcherSha256=digest(Path(__file__)))
    (output / 'receipt.json').write_text(json.dumps(receipt, indent=2)+'\n', encoding='utf-8', newline='\n')
    if limit or process.returncode: raise RuntimeError('OS boundary failed; inspect the preserved receipt and stderr')
    print(json.dumps(receipt))


if __name__ == '__main__': main()
