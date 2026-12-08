#!/usr/bin/env python3
"""Run original native extension fault schedules without observer allocations."""
import argparse
import hashlib
import json
import os
import re
import shutil
import signal
import subprocess
import time
import sys

from run import ROOT, owned_bytes, resident_bytes
from host import environment as host_environment, fixture as host_fixture, freeze_runtime, freeze_supervisor, start, stop


def digest(path):
    with path.open('rb') as stream: return hashlib.file_digest(stream, 'sha256').hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('sources', nargs='+')
    parser.add_argument('--output', required=True)
    parser.add_argument('--seconds', type=int, default=600)
    parser.add_argument('--rtree-auxiliary', action='store_true',
                        help='Run the separately owned auxiliary-column RTREE supplement')
    parser.add_argument('--durability', choices=('Normal','Full'))
    parser.add_argument('--storage', action='store_true', help='Use the independently reviewed storage fault source selection')
    parser.add_argument('--storage-allocation-neutral', action='store_true',
                        help='Retain the unchanged original TEMP-trigger control, then count actual successful inserts')
    parser.add_argument('--storage-assertion-repair', action='store_true',
                        help='Retain the indexfault original, then run its verdicts in the post-fault callback')
    args = parser.parse_args()
    if args.storage_allocation_neutral and (not args.storage or args.sources != ['test/temptrigfault.tes']):
        parser.error('Allocation-neutral native adaptation is reviewed only for temptrigfault.tes')
    if args.storage_assertion_repair and (not args.storage or args.sources != ['test/indexfault.test']):
        parser.error('Native verdict repair is reviewed only for indexfault.test')
    if args.storage:
        from storage_fault_sources import SOURCES
        if args.rtree_auxiliary or not set(args.sources) <= set(SOURCES):
            parser.error('Outside reviewed storage fault source selection')
    if bool(args.durability) != bool(args.rtree_auxiliary):
        parser.error('The RTREE auxiliary supplement requires an explicit WAL durability; originals retain their profile')
    output = (ROOT / args.output).resolve()
    if not output.is_relative_to(ROOT/'artifacts') or output.exists(): parser.error('Use a new owned receipt directory')
    output.mkdir(parents=True)
    fixture = output/'testfixture'
    shutil.copy2(ROOT/'artifacts/native/m19-testfixture/testfixture', fixture)
    shutil.copy2(ROOT/'artifacts/native/m19-testfixture/metadata.json', output/'native-profile.json')
    freeze_runtime(ROOT/'artifacts/native/m19-testfixture', output)
    freeze_supervisor(output)
    fixture = host_fixture(output)
    report = dict(completed=False, nativeSha256=digest(fixture),
        nativeProfileSha256=digest(output/'native-profile.json'), observer=False, runs=[],
        budgets=dict(wallSeconds=args.seconds, residentMb=3072, ownedMb=1024),
        helperHashes={name:digest(ROOT/'vendor/sqlite/source'/name) for name in (
            'test/tester.tcl', 'test/malloc_common.tcl', 'test/fts3_common.tcl', 'ext/fts5/test/fts5_common.tcl',
            'ext/rtree/rtree_util.tcl', 'src/test_rtree.c')})
    manifest = output/'report.json'
    for name in args.sources:
        source = (ROOT/'vendor/sqlite/source'/name).resolve()
        if args.rtree_auxiliary:
            if args.sources != ['ext/rtree/rtree3.test']:
                parser.error('The auxiliary supplement belongs only to rtree3.test')
            source = ROOT/'tests/PumaDB.SqliteParityTests/UpstreamM19/rtree-auxiliary-faults.tcl'
        if not args.rtree_auxiliary and not args.storage and (not source.is_relative_to(ROOT/'vendor/sqlite/source') or not (
                re.fullmatch(r'fts[345].*(fault|malloc).*\.test',source.name) or
                name in ('test/fuzz_malloc.test','ext/rtree/rtree3.test','test/fts3tok_err.test','test/fts4merge2.test',
                         'test/fts3cov.test','test/fts3defer.test','test/fts3expr.test','test/fts3expr3.test',
                         'test/fts3rnd.test','test/fts3snippet.test','test/e_fts3.test','ext/fts5/test/fts5interrupt.test'))):
            parser.error('Outside reviewed original extension fault scope: '+name)
        folder = output/name
        folder.mkdir(parents=True)
        executed = source
        if args.rtree_auxiliary:
            executed = folder/'rtree3.test'
            executed.write_text('set testdir {'+str(ROOT/'vendor/sqlite/source/test')+'}\n'+source.read_text(), encoding='utf-8', newline='\n')
        original_control = None
        if args.storage_allocation_neutral or args.storage_assertion_repair:
            from storage_fault_sources import modern_fault_source, checked_native_fault_source, check_temp_trigger_original
            original_output = output/'original-control'
            subprocess.run([sys.executable, str(ROOT/'tools/m19/run_fts_native_faults.py'), '--storage',
                '--seconds', str(args.seconds), '--output', str(original_output), name], check=True)
            original_control = json.loads((original_output/'report.json').read_text())
            control = original_control['runs'][0]
            control_text = (ROOT/control['log']).read_text()
            if args.storage_allocation_neutral:
                check_temp_trigger_original(control, control_text, os.name == 'nt')
            elif (not control['complete'] or control['limit'] or control['exitCode'] != 0 or
                  control['errors'] != 0 or re.findall(r'^! ([^ ]+) expected:', control_text, re.MULTILINE)):
                raise ValueError('Original native index fault control changed')
            executed = folder/source.name
            modern = checked_native_fault_source(name, source.read_text()) if args.storage_assertion_repair else modern_fault_source(name, source.read_text())[0]
            executed.write_text(modern, encoding='utf-8', newline='\n')
            (folder/'tester.tcl').write_text('set testdir {'+str(ROOT/'vendor/sqlite/source/test')+'}\nsource $testdir/tester.tcl\n', encoding='utf-8', newline='\n')
        logpath = folder/'run.log'
        started, peak, limit = time.monotonic(), 0, None
        with logpath.open('w') as log:
            environment = host_environment(output)
            if args.durability: environment['M19_SCHEDULE_DURABILITY'] = args.durability
            descriptor_budget = 256 if name == 'test/misc7.test' and os.name == 'posix' else None
            def bound_descriptors():
                import resource
                soft, hard = resource.getrlimit(resource.RLIMIT_NOFILE)
                resource.setrlimit(resource.RLIMIT_NOFILE, (min(soft, descriptor_budget), hard))
            process = start([str(fixture),str(executed)],cwd=folder,env=environment,stdout=log,stderr=subprocess.STDOUT,start_new_session=True,
                preexec_fn=bound_descriptors if descriptor_budget else None)
            try:
                while process.poll() is None:
                    peak=max(peak,resident_bytes(process.pid))
                    if peak>3072*1024**2: limit='resident-memory-budget'
                    if time.monotonic()-started>args.seconds: limit='timeout'
                    if owned_bytes(folder)>1024**3: limit='owned-file-budget'
                    disk=shutil.disk_usage(folder)
                    if disk.free < .20*disk.total+(2<<30): limit='disk-reserve'
                    if limit: break
                    time.sleep(.1)
            finally:
                stop(process)
        text=logpath.read_text(errors='replace')
        counts=re.findall(r'(?m)^(\d+) errors out of (\d+) tests on ',text)
        assertions=re.findall(r'(?m)^([^\n]+?)\.\.\. Ok$',text)
        record=dict(path=name,sourceSha256=digest(source),exitCode=process.returncode,limit=limit,
            seconds=time.monotonic()-started,peakResidentBytes=peak,complete=len(counts)==1 and not limit,
            errors=int(counts[0][0]) if len(counts)==1 else None,tests=int(counts[0][1]) if len(counts)==1 else None,
            namedPassingExecutions=len(assertions),log=logpath.relative_to(ROOT).as_posix(),logSha256=digest(logpath))
        if descriptor_budget: record['descriptorBudget'] = descriptor_budget
        if original_control is not None:
            record.update(allocationNeutral=args.storage_allocation_neutral, assertionRepair=args.storage_assertion_repair,
                executionSourceSha256=digest(executed),
                originalControl=(original_output/'report.json').relative_to(ROOT).as_posix(),
                originalControlSha256=digest(original_output/'report.json'))
        if args.rtree_auxiliary:
            record.update(supplement=True,durability=args.durability,executionSourceSha256=digest(executed))
        (folder/'passing-identities.json').write_text(json.dumps(assertions,indent=2)+'\n', encoding='utf-8', newline='\n')
        record['identitiesSha256']=digest(folder/'passing-identities.json')
        report['runs'].append(record)
        manifest.write_text(json.dumps(report,indent=2)+'\n', encoding='utf-8', newline='\n')
        print(name,record['errors'],record['tests'],limit or '',flush=True)
    report['completed']=True
    manifest.write_text(json.dumps(report,indent=2)+'\n', encoding='utf-8', newline='\n')


if __name__ == '__main__': main()
