#!/usr/bin/env python3
"""Supervise original aggregate drivers; retain compressed stdout and real leak checks."""
import argparse
import gzip
import hashlib
import json
from pathlib import Path
import shutil
import signal
import subprocess
import threading
import time

from run import ROOT, resident_bytes
from host import environment, fixture, freeze_runtime, freeze_supervisor, start, stop


def sha(path):
    with path.open('rb') as stream: return hashlib.file_digest(stream, 'sha256').hexdigest()


def validate_events(kind, events, timeout=None, malloc_names=None):
    errors=[]
    if not events:return ['No campaign events']
    if events[0].get('kind')!='start' or events[0].get('detail','').split()[0:1]!=[kind]:
        errors.append('Missing original driver start')
    if [e.get('sequence') for e in events]!=list(range(1,len(events)+1)):
        errors.append('Missing, duplicate or reordered event')
    active=None;finished=False;last_elapsed=-1
    for event in events:
        if finished:errors.append('Event after completion')
        if event['elapsedMs']<last_elapsed:errors.append('Campaign clock decreased')
        last_elapsed=event['elapsedMs']
        if event['kind']=='child-start':
            if active is not None:errors.append('Overlapping child sources')
            active=event['detail'].split()
        elif event['kind']=='child-end':
            if active!=event['detail'].split()[:2]:errors.append('Child ended without matching start')
            active=None
        elif event['kind']=='complete':finished=True
        elif event['kind'] not in ('start','adaptation','failure'):errors.append('Unknown campaign event')
    if active is not None:errors.append('Unfinished child')
    starts=[e['detail'].split() for e in events if e['kind']=='child-start']
    ends=[e['detail'].split() for e in events if e['kind']=='child-end']
    expected=(['fuzz.test','fuzz_malloc.test','trans.test','corruptC.test']*((len(starts)+3)//4))[:len(starts)] if kind=='soak' else malloc_names
    if not starts or [r[1] for r in starts]!=expected:errors.append('Original child selection/order differs')
    if [r[0] for r in starts]!=[str(i) for i in range(1,len(starts)+1)]:errors.append('Child ordinal gap')
    if [r[:2] for r in ends]!=starts:errors.append('Missing or duplicate completed child')
    previous=-1
    for row in ends:
        if len(row)!=6 or row[2:5]!=['0','0','0']:errors.append('Failed child or live files: '+str(row));continue
        count=int(row[5])
        if count<previous:errors.append('Cumulative assertion count decreased')
        previous=count
    last=events[-1]
    if last['kind']!='complete' or last['detail'].split()!=['0',str(len(ends)),'0','0']:
        errors.append('Unsuccessful final counters')
    if kind=='soak' and last['elapsedMs']<1000*(3600 if timeout is None else timeout):errors.append('Shortened soak')
    if any(e['kind']=='failure' for e in events):errors.append('Campaign failure event')
    return errors


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('kind', choices=['soak', 'mallocAll'])
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--timeout', type=int, help='Explicit original soak override; omitted means the full 3600-second default')
    args = parser.parse_args()
    if args.timeout is not None and (args.kind != 'soak' or args.timeout < 0): parser.error('Invalid original timeout')
    folder = args.output.resolve()
    assert folder.is_relative_to(ROOT/'artifacts') and not folder.exists()
    folder.mkdir(parents=True)
    for source, name in [(ROOT/'artifacts/native/m19-testfixture/testfixture', 'testfixture'),
                         (ROOT/'tools/m19/campaign_native.tcl', 'campaign_native.tcl')]:
        shutil.copy2(source, folder/name)
    freeze_runtime(ROOT/'artifacts/native/m19-testfixture', folder)
    freeze_supervisor(folder)
    command = [str(fixture(folder)), str(folder/'campaign_native.tcl'), str(ROOT), args.kind,
               str(folder/'events.jsonl')]
    # SQLite's Windows Tcl shell glob-expands an explicit empty argument to
    # ".". An absent optional argument preserves the original default hour.
    if args.timeout is not None:
        command.append(str(args.timeout))
    report = dict(complete=False, kind=args.kind, originalTimeout=args.timeout, command=command,
                  nativeSha256=sha(folder/'testfixture'), observerSha256=sha(folder/'campaign_native.tcl'),
                  sourceSha256=sha(ROOT/'vendor/sqlite/source/test'/(args.kind+'.test')))
    started = time.monotonic(); stopped = None; peak = 0; minimum = 1
    process = start(command, cwd=folder, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env=environment(folder))
    drain_error = []
    def drain():
        try:
            with gzip.open(folder/'stdout.log.gz', 'wb', compresslevel=1) as output:
                shutil.copyfileobj(process.stdout, output, 1024*1024)
        except BaseException as error: drain_error.append(str(error))
    reader = threading.Thread(target=drain); reader.start()
    try:
        while process.poll() is None:
            disk = shutil.disk_usage(folder); minimum = min(minimum, disk.free/disk.total)
            peak = max(peak, resident_bytes(process.pid))
            if disk.free < .20*disk.total+(2<<30): stopped = 'disk reserve'
            elif peak > 3*1024**3: stopped = 'process-group RSS'
            elif time.monotonic()-started > max(7200, (args.timeout or 3600)+3600): stopped = 'deadline'
            if stopped or drain_error: break
            time.sleep(.5)
    finally:
        stop(process, descendants=True)
        reader.join(); process.stdout.close()
    events = [json.loads(line) for line in (folder/'events.jsonl').read_text().splitlines()]
    children = [event for event in events if event['kind'] == 'child-end']
    selection=json.loads((ROOT/'tests/PumaDB.SqliteParityTests/UpstreamM19/permutations.json').read_text())
    malloc_names=next(r['value'].split() for r in selection['routes'] if r['kind']=='malloc-selection')
    validation_errors=validate_events(args.kind,events,args.timeout,malloc_names)
    report.update(complete=bool(not stopped and not drain_error and not validation_errors and process.returncode == 0),
                  exitCode=process.returncode, stopped=stopped, drainError=drain_error,
                  validationErrors=validation_errors,
                  wallSeconds=time.monotonic()-started, peakRss=peak, minimumFreeFraction=minimum,
                  childExecutions=len(children), eventSha256=sha(folder/'events.jsonl'), stdoutSha256=sha(folder/'stdout.log.gz'))
    (folder/'report.json').write_text(json.dumps(report, indent=2)+'\n', encoding='utf-8', newline='\n')
    print(json.dumps(report, indent=2))
    return 0 if report['complete'] else 1



if __name__ == '__main__': raise SystemExit(main())
