#!/usr/bin/env python3
"""Execute complete SLT source files in bounded, deterministic worker shards."""
import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
import hashlib
import json
import os
from pathlib import Path
import shutil
import signal
import subprocess
import time
from host import start as start_process, stop, resident_bytes

from slt_corpus import ROOT, SUITE


def execute(entry, mode, args, corpus):
    name = entry['path'][5:-5].replace('/', '__')
    output = args.output / mode / name
    receipt = output / 'summary.json'
    if args.resume and receipt.exists():
        previous = json.loads(receipt.read_text())
        if previous.get('complete') and previous.get('sourceSha256') == entry['sha256'] and previous.get('engineSha256') == args.engine_hash and previous.get('workerSha256') == args.worker_hash:
            assert hashlib.sha256((output/'records.jsonl.gz').read_bytes()).hexdigest() == previous['eventsSha256']
            return json.loads((output/'supervision.json').read_text())
    if output.exists():
        raise ValueError('Preserve prior/incomplete evidence; choose a new output directory: '+str(output))
    output.mkdir(parents=True, exist_ok=True)
    source = ROOT / corpus['root'] / entry['path']
    if hashlib.sha256(source.read_bytes()).hexdigest() != entry['sha256']:
        raise ValueError('Source drift: '+entry['path'])
    start = time.monotonic()
    peak, minimum_free, stopped = 0, 1, None
    command = ['dotnet', str(args.worker), 'slt-corpus', str(source), mode, str(output)]
    with (output / 'worker.log').open('w') as log:
        process = start_process(command, cwd=ROOT, stdout=log, stderr=subprocess.STDOUT)
        try:
            while process.poll() is None:
                usage = shutil.disk_usage(args.output)
                minimum_free = min(minimum_free, usage.free / usage.total)
                if usage.free < usage.total * .20 + (2 << 30):
                    stopped = 'disk reserve (20% plus 2 GiB headroom)'
                elif time.monotonic()-start > args.timeout:
                    stopped = 'file deadline'
                peak = max(peak, resident_bytes(process.pid))
                if peak > args.memory_mib * 1024**2:
                    stopped = 'worker RSS budget'
                if stopped:
                    break
                time.sleep(.5)
        finally:
            stop(process)
    if receipt.exists():
        report = json.loads(receipt.read_text())
    else:
        report = dict(source=str(source), sourceSha256=entry['sha256'], mode=mode, complete=False)
    report.update(exitCode=process.returncode, stopped=stopped, sampledPeakRss=peak,
                  minimumFreeFraction=minimum_free, wallSeconds=time.monotonic()-start)
    if report.get('complete'):
        assert report['processed'] == entry['counts'].get('records', 0)
        assert report['queries'] == entry['counts'].get('activeQueries', 0)
        assert report['statements'] == entry['counts'].get('activeStatements', 0)
        assert report['inactive'] == entry['counts'].get('sqlite-conditional', 0) + entry['counts'].get('after-halt', 0)
        assert report['coverageSha256'] == entry['coverageSha256']
        assert report['clean'] and process.returncode == 0 and stopped is None
    # Killed runs stay incomplete even after owned temporary databases are removed.
    if (output/'databases').exists():
        shutil.rmtree(output/'databases')
    (output/'supervision.json').write_text(json.dumps(report, indent=2)+'\n', encoding='utf-8', newline='\n')
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--configuration', choices=['Release', 'Debug'], default='Release')
    parser.add_argument('--mode', choices=['NORMAL', 'FULL', 'both'], default='both')
    parser.add_argument('--file', action='append', default=[])
    parser.add_argument('--workers', type=int, default=4)
    parser.add_argument('--shard', type=int, default=0)
    parser.add_argument('--shards', type=int, default=1)
    parser.add_argument('--timeout', type=int, default=3600)
    parser.add_argument('--memory-mib', type=int, default=2048)
    parser.add_argument('--resume', action='store_true')
    args = parser.parse_args()
    if not 0 <= args.shard < args.shards or not 1 <= args.workers <= 16:
        parser.error('Invalid shard/worker count')
    args.output = args.output.resolve()
    if args.output.exists() and not args.resume:
        parser.error('Preserve existing evidence; choose a new output directory or --resume')
    args.output.mkdir(parents=True, exist_ok=True)
    build = SUITE / f'Worker/bin/{args.configuration}/net10.0'
    snapshot = args.output/'bin'
    if not snapshot.exists():
        shutil.copytree(build, snapshot)
    for binary in ['PumaDB.dll', 'PumaDB.SqliteParityWorker.dll']:
        if (build/binary).read_bytes() != (snapshot/binary).read_bytes():
            parser.error('Frozen binary differs from current build; use a new output directory')
    args.worker = snapshot/'PumaDB.SqliteParityWorker.dll'
    args.engine_hash = hashlib.sha256(args.worker.with_name('PumaDB.dll').read_bytes()).hexdigest()
    args.worker_hash = hashlib.sha256(args.worker.read_bytes()).hexdigest()
    corpus = json.loads((SUITE/'UpstreamM19/slt-corpus.json').read_text())
    files = [f for i, f in enumerate(corpus['files']) if i % args.shards == args.shard and (not args.file or f['path'] in args.file)]
    if not files or (args.file and len(files) != len(set(args.file))):
        parser.error('Missing/unknown requested files')
    # Previously sampled files first: quick discovery, same deterministic owners.
    files.sort(key=lambda f: (not bool(f['existingOwners']), f['path']))
    modes = ['NORMAL', 'FULL'] if args.mode == 'both' else [args.mode]
    results = []
    with ThreadPoolExecutor(max_workers=args.workers) as pool:
        jobs = [pool.submit(execute, f, m, args, corpus) for m in modes for f in files]
        for future in as_completed(jobs):
            result = future.result()
            results.append(result)
            print(json.dumps({k: result.get(k) for k in ['source', 'mode', 'complete', 'failed', 'fatal', 'processed', 'queries', 'wallSeconds', 'stopped']}), flush=True)
            report = dict(schemaVersion=1, files=len(files), modes=modes, shard=args.shard, shards=args.shards,
                          requested=len(jobs), finished=len(results), complete=sum(r['complete'] for r in results),
                          runs=sorted(results, key=lambda r: (r['mode'], r['source'])))
            temp = args.output/'report.tmp'
            temp.write_text(json.dumps(report, indent=2)+'\n', encoding='utf-8', newline='\n')
            temp.replace(args.output/'report.json')
    return 0 if all(r['complete'] for r in results) else 1


if __name__ == '__main__':
    raise SystemExit(main())
