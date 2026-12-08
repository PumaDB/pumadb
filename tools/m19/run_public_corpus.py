#!/usr/bin/env python3
"""Frozen-worker, disk/RSS/deadline supervised public sample and fuzz inputs."""
import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
import hashlib
import gzip
import json
import os
from pathlib import Path
import shutil
import signal
import subprocess
import time
from host import start, stop, resident_bytes

ROOT = Path(__file__).resolve().parents[2]
SUITE = ROOT / 'tests/PumaDB.SqliteParityTests'


def execute(job, args):
    source, mode, command, expected = job
    output = args.output / mode / source.replace('/', '__')
    if output.exists():
        raise ValueError('Existing evidence: ' + str(output))
    output.mkdir(parents=True)
    started = time.monotonic()
    peak, minimum, stopped = 0, 1, None
    with (output / 'worker.log').open('w') as log:
        process = start(['dotnet', str(args.worker), *command, mode, str(output)],
                                   cwd=ROOT, stdout=log, stderr=subprocess.STDOUT)
        try:
            while process.poll() is None:
                disk = shutil.disk_usage(output)
                minimum = min(minimum, disk.free / disk.total)
                if disk.free < .20 * disk.total + (2 << 30):
                    stopped = 'disk reserve (20% plus 2 GiB headroom)'
                elif time.monotonic() - started > args.timeout:
                    stopped = 'worker deadline'
                peak = max(peak, resident_bytes(process.pid))
                if peak > args.memory_mib * 1024**2:
                    stopped = 'worker RSS budget'
                if stopped:
                    break
                time.sleep(.25)
        finally:
            stop(process)
    report = dict(source=source, mode=mode, complete=False)
    receipt = output / 'summary.json'
    if receipt.exists(): report.update(json.loads(receipt.read_text()))
    report.update(exitCode=process.returncode, stopped=stopped, sampledPeakRss=peak,
                  minimumFreeFraction=minimum, wallSeconds=time.monotonic() - started)
    report['complete'] = bool(report['complete'] and not stopped and process.returncode == 0
                              and report['processed'] == expected and report.get('clean'))
    if (output / 'databases').exists(): shutil.rmtree(output / 'databases')
    (output / 'supervision.json').write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8', newline='\n')
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--kind', choices=['sample', 'fuzz', 'seed'], default='sample')
    parser.add_argument('--file', action='append', default=[])
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--configuration', choices=['Debug', 'Release'], default='Release')
    parser.add_argument('--mode', choices=['NORMAL', 'FULL', 'both'], default='both')
    parser.add_argument('--workers', type=int, default=2)
    parser.add_argument('--timeout', type=int, default=3600)
    parser.add_argument('--memory-mib', type=int, default=2048)
    parser.add_argument('--batch-size', type=int, default=100)
    parser.add_argument('--batch', type=int)
    args = parser.parse_args()
    if args.workers < 1 or args.batch_size < 1 or args.timeout <= 0 or args.memory_mib <= 0 or args.batch is not None and args.batch < 0:
        parser.error('Positive supervisor budgets and nonnegative batch required')
    args.output = args.output.resolve()
    args.output.mkdir(parents=True, exist_ok=False)
    shutil.copytree(SUITE / f'Worker/bin/{args.configuration}/net10.0', args.output / 'bin')
    args.worker = args.output / 'bin/PumaDB.SqliteParityWorker.dll'
    corpus = json.load(gzip.open(SUITE / 'UpstreamM19/fuzz-corpus.json.gz', 'rt')) if args.kind == 'fuzz' else json.loads((SUITE / ('UpstreamM19/public-seeds.json' if args.kind == 'seed' else 'UpstreamM19/sample-corpus.json')).read_text())
    selected = [f for f in corpus['files'] if f['disposition'] == 'execute' and (not args.file or f['path'] in args.file)]
    if not selected or (args.file and len(selected) != len(set(args.file))): parser.error('Missing/unknown files')
    modes = ['NORMAL', 'FULL'] if args.mode == 'both' else [args.mode]
    jobs = [(f['path'], mode, [args.kind + '-corpus', f['path']], len(f['cases'])) for f in selected for mode in modes]
    if args.kind == 'fuzz':
        jobs = [(f['path'] + f'__{start:06d}', mode, ['fuzz-corpus', f['path'], str(start), str(min(args.batch_size, len(f['cases'])-start))], min(args.batch_size, len(f['cases'])-start))
                for f in selected for mode in modes for start in range(0, len(f['cases']), args.batch_size)
                if args.batch is None or start // args.batch_size == args.batch]
    if not jobs: parser.error("Selection contains no cases")
    results = []
    with ThreadPoolExecutor(max_workers=args.workers) as pool:
        for future in as_completed([pool.submit(execute, job, args) for job in jobs]):
            result = future.result(); results.append(result)
            print(json.dumps({k: result.get(k) for k in ['source', 'mode', 'complete', 'processed', 'failed', 'fatal', 'stopped', 'wallSeconds']}), flush=True)
            report = dict(kind=args.kind, requested=len(jobs), finished=len(results),
                          complete=sum(r['complete'] for r in results), runs=results)
            (args.output / 'report.json').write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8', newline='\n')
    return 0 if all(r['complete'] for r in results) else 1


if __name__ == '__main__': raise SystemExit(main())
