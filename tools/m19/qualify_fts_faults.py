#!/usr/bin/env python3
"""Qualify native allocator and both independent managed resource fault lanes."""
import argparse
import collections
import json
import re
from pathlib import Path

from admission import ROOT, STATE, digest_object, events, require, sha, sha_text
from qualify_fts_schedules import assertions

LEGACY_SOURCES = {'test/'+name+'.test' for name in
    ('fts3malloc','fts3cov','fts3expr','fts3defer','fts3rnd','fts3snippet','e_fts3')}


def fault_events(path):
    # Large original documents are repeated at every resource position in the
    # raw trace. Check every sequence and failure, but retain only the fault
    # protocol/assertion population. Typed SQL remains in the hashed receipt.
    from sql_detail_evidence import SqlDetails
    details = SqlDetails()
    result=[];last=None
    with path.open() as stream:
        for sequence,line in enumerate(stream,1):
            row=json.loads(line)
            details.observe(row)
            require(row['sequence']==sequence and (last is None or last['kind']!='complete'),
                    'Event sequence gap/duplicate or event after completion')
            require(row['kind'] not in ('unsupported','source-error','transport-error'),
                    'Unmapped helper or worker/source failure')
            if row['kind'] not in ('sql-start','sql-end','typed-row','observation'):
                result.append(row)
            last=row
    require(last and last['kind']=='complete' and last['status']=='passed','Incomplete or failed source execution')
    return result


def native_blocks(names,source):
    result=[]
    for name in names:
        if source=='ext/fts5/test/fts5interrupt.test':
            if re.fullmatch(r'fts5interrupt-1\.[12]\.1',name):result.append(name[:-2])
            continue
        if source in LEGACY_SOURCES:
            found=re.fullmatch(r'(.+\.(?:transient|persistent|ridiculous))\.(?:100000\.)?1',name)
            if found:result.append(found[1])
            continue
        found=re.fullmatch(r'(.+-(?:oom|ioerr|shmerr|full|fullerr|cantopen|interrupt)[\w-]*)\.(\d+)',name)
        if not found:continue
        block,position=found[1],int(found[2])
        # The original starts this one allocator search at 803. Managed
        # resources have independent positions and must start at one.
        start=803 if source=='test/fts4merge2.test' and block=='fts4merge2-1.2-oom-transient' else 1
        if position==start:result.append(block)
    return result


def legacy_regular_names(names):
    return [n for n in names if not re.search(r'\.(?:transient|persistent|ridiculous)\.\d+(?:\.\d+)?$',n)]


def regular_names(names,source):
    if source=='ext/fts5/test/fts5interrupt.test':
        return [n for n in names if not re.fullmatch(r'fts5interrupt-1\.[12]\.\d+',n)]
    return legacy_regular_names(names)


def managed_regular_names(rows):
    active=False;result=[]
    for e in rows:
        if e['kind']=='fts-fault-block-start':active=True
        elif e['kind']=='fts-fault-block-end':active=False
        elif e['kind']=='assertion-end' and not active:result.append(e['id'])
    return result


def fault_blocks(rows,expected):
    blocks=[];active=None;position=0;hits=-1;pending=False;stopped=False;profile=None;effect=False;write=False;legacy_io=False;legacy_malloc_c=False
    for e in rows:
        kind,identity,detail=e['kind'],e['id'],e.get('detail','')
        if kind=='fts-fault-block-start':
            require(active is None,'Nested fault block')
            active=identity;blocks.append(identity);position=0;hits=-1;pending=stopped=False;profile=None;effect=False
            write=detail.startswith('legacy-write ')
            legacy_io=detail.startswith('legacy-ioerr ')
            legacy_malloc_c=detail=='legacy-mallocC'
        elif kind=='fts-fault-start':
            require(active is not None and not pending,'Fault outside a block or unfinished position')
            start=detail.split();require(len(start)==3,'Invalid fault start')
            require(start[0] in ('memory','io','shm','open','full','interrupt','temp-read','temp-write','open-io','write-unlock') and start[1] in ('0','1'),
                    'Unknown fault resource profile')
            require(profile is None or profile==start[:2],'Fault resource profile changed within a block')
            profile=start[:2]
            require(int(start[2])==position+1 and (position==0 or hits>0),'Skipped position or execution after terminal success')
            position+=1;pending=True;stopped=False
        elif kind=='fts-fault-stop':
            require(pending and not stopped,'Unexpected fault stop')
            stop=detail.split();require(len(stop)==2,'Invalid fault stop')
            hits,visited=map(int,stop)
            require(hits>=0 and visited>=0 and (hits>0)==(visited>=position),'Fault reachability mismatch')
            stopped=True
        elif kind=='assertion-end' and active is not None and identity==active+'.'+str(position)+('.3' if legacy_io else '.1' if legacy_malloc_c else ''):
            require(pending and stopped and e['status']=='passed','Duplicate, unobserved or failed fault position')
            pending=False
        elif kind=='fts-fault-write-effect':
            values=detail.split()
            require(write and identity==active and stopped and not pending and hits>0 and not effect and
                    len(values)==2 and all(re.fullmatch('[a-f0-9]{32}',v) for v in values) and values[0]!=values[1],
                    'Invalid original write checksum terminal')
            effect=True
        elif kind=='fts-fault-block-end':
            require(identity==active and detail in ('0',0) and position>0 and not pending and (hits==0 or effect),
                    'Fault block did not reach its successful no-fault terminal iteration')
            active=None
    require(active is None and collections.Counter(blocks)==collections.Counter(expected),
            'Missing or extra original fault block occurrence')
    return len(blocks)


def validate(report_path,source):
    report=json.loads(report_path.read_text())
    require(report.get('faultSchedules') and report.get('completed') and not report.get('until'),
            'Incomplete managed fault report')
    owner=next(e for e in json.loads((STATE/'fts-fault-schedules.json').read_text())['files'] if e['path']==source)
    require(sha(ROOT/'vendor/sqlite/source'/source)==owner['sourceSha256'],'Original fault source drift')
    original=(ROOT/'vendor/sqlite/source'/source).read_text().split('\n')
    for patch in reversed(owner['patches']):
        at=patch['startLine']-1;before=patch['old']
        require(original[at:at+len(before)]==before,'Fault source patch drift')
        original[at:at+len(before)]=patch['replacement']
    modern='\n'.join(original)
    require(sha_text(modern)==owner['modernSourceSha256'],'Patched fault source drift')
    native_path=ROOT/owner['nativeReceipt'];native=json.loads(native_path.read_text())
    require(native['completed'] and native.get('observer') is False and
            sha(native_path.parent/'testfixture')==native['nativeSha256'],'Incomplete or observed native fault receipt')
    for name,digest in native['helperHashes'].items():
        require(sha(ROOT/'vendor/sqlite/source'/name)==digest,'Native fault helper drift')
    native_runs=[r for r in native['runs'] if r['path']==source]
    require(len(native_runs)==1,'Missing native original fault run')
    n=native_runs[0]
    require(n['sourceSha256']==owner['sourceSha256'] and n['complete'] and n['exitCode']==0 and
            n['errors']==0 and not n['limit'] and n['tests']>len(owner['faultBlocks']), 'Failed native fault population')
    log=ROOT/n['log'];identities=log.parent/'passing-identities.json'
    require(sha(log)==n['logSha256'] and sha(identities)==n['identitiesSha256'],'Native fault evidence drift')
    names=json.loads(identities.read_text())
    original_blocks=native_blocks(names,source)
    excluded=owner.get('excludedFaultBlocks',[])
    require(all(e.get('reason') for e in excluded),'Unreviewed excluded fault block')
    require(collections.Counter(original_blocks)==collections.Counter(owner['faultBlocks'])+
            collections.Counter(e['id'] for e in excluded), 'Native fault block population drift')
    harness=report_path.parent/'harness'
    for name,digest in report['harnessFiles'].items():
        require(sha(harness/name)==digest,'Frozen fault harness drift: '+name)
    require(sha(harness/'worker/PumaDB.dll')==report['engineSha256'],'Fault engine drift')
    runs=[r for r in report['runs'] if r['path']==source]
    require(len(runs)==2 and {r['durability'] for r in runs}=={'Normal','Full'},'Both unique WAL fault populations are required')
    modes=[]
    for run in runs:
        require(run['sourceSha256']==owner['sourceSha256'] and run['modernSourceSha256']==owner['modernSourceSha256'] and
                sha(ROOT/run['source'])==owner['modernSourceSha256'] and
                run['environment']==dict(M19_FTS_FAULT_MODEL='owned-resource',M19_SCHEDULE_DURABILITY=run['durability']),
                'Managed fault source/profile drift')
        require(len(run['backends'])==1,'Unexpected managed fault backend count')
        b=run['backends'][0]
        require(b['backend']=='puma' and b['complete'] and b['exitCode']==0 and
                b['passed']==b['executed']==b['discovered'] and b['passed']>0 and
                not any(b.get(k) for k in ('failed','excluded','unsupported','limit','protocolError')),
                'Incomplete managed fault population')
        path=ROOT/b['events'];require(sha(path)==b['eventsSha256'],'Managed fault trace drift')
        rows=fault_events(path);count=len(assertions(rows));require(count==b['passed'],'Managed fault assertion loss')
        blocks=fault_blocks(rows,owner['faultBlocks'])
        if source in LEGACY_SOURCES or source=='ext/fts5/test/fts5interrupt.test':
            omitted=owner.get('excludedRegularCases',[])
            require(all(e.get('reason') for e in omitted),'Unreviewed regular-case exclusion')
            require(collections.Counter(managed_regular_names(rows))+collections.Counter(e['id'] for e in omitted)==
                    collections.Counter(regular_names(names,source)), 'Missing or extra original non-fault assertion')
        modes.append(dict(durability=run['durability'],assertions=count,blocks=blocks))
    return dict(path=source,ownerSha256=digest_object(owner),nativeReceipt=owner['nativeReceipt'],
        nativeReceiptSha256=sha(native_path),nativeTests=n['tests'],blocks=len(original_blocks),modes=modes,
        assertions=sum(mode['assertions'] for mode in modes))


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--report',required=True);parser.add_argument('--output',required=True)
    parser.add_argument('sources',nargs='*');args=parser.parse_args()
    path=ROOT/args.report;report=json.loads(path.read_text());output=ROOT/args.output
    require(not output.exists(),'Preserve earlier fault qualification receipts')
    sources=args.sources or sorted({r['path'] for r in report['runs']})
    receipt=dict(kind='fault-qualification',sourceReport=args.report,sourceReportSha256=sha(path),
        engineSha256=report['engineSha256'],qualified=[],pending=[])
    for source in sources:
        try:receipt['qualified'].append(validate(path,source))
        except (ValueError,AssertionError) as error:receipt['pending'].append(dict(path=source,reason=str(error)))
    output.write_text(json.dumps(receipt,indent=2)+'\n');print(json.dumps(receipt,indent=2))


if __name__=='__main__':main()
