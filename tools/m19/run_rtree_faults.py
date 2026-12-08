#!/usr/bin/env python3
"""Original allocator faults plus independent RTREE owned-resource schedules."""
import argparse
import json
import sys
import os
import re
import subprocess
from pathlib import Path
from admission import ROOT, STATE, require, sha
from run import execute
from run_rtree_schedules import freeze
from qualify_fts_faults import fault_events, fault_blocks, native_blocks, managed_regular_names

SOURCE='ext/rtree/rtree3.test'
AUXILIARY=STATE/'rtree-auxiliary-faults.tcl'
BLOCKS=[f'rtree3-{name}-oom-{kind}' for name in ('1','2','3a','3b','4a','4b','5','6','7','8','9','10','10.1','10.2')
        for kind in ('persistent','transient') if not (name=='4b' and kind=='persistent')]
EMPTY=['rtree3-3.prep.transient','rtree3-3.prep.persistent']
AUX=[f'rtree3-aux{operation}-oom-{kind}' for operation in ('','-delete-rollback','-delete-commit')
     for kind in ('persistent','transient')]


def native_receipt(path,auxiliary,mode=None):
    report=json.loads(path.read_text());require(report['completed'] and report['observer'] is False,'Incomplete/observed native fault run')
    require(sha(path.parent/'testfixture')==report['nativeSha256'],'Native binary drift')
    for name,digest in report['helperHashes'].items():require(sha(ROOT/'vendor/sqlite/source'/name)==digest,'Native helper drift')
    require(len(report['runs'])==1,'Native fault population drift')
    run=report['runs'][0]
    require(run['path']==SOURCE and run['sourceSha256']==sha(AUXILIARY if auxiliary else ROOT/'vendor/sqlite/source'/SOURCE)
        and run['complete'] and run['exitCode']==0 and run['errors']==0 and not run['limit'],'Failed/partial native RTREE fault schedule')
    log=ROOT/run['log'];names_path=log.parent/'passing-identities.json'
    require(sha(log)==run['logSha256'] and sha(names_path)==run['identitiesSha256'],'Native fault evidence drift')
    if auxiliary:
        require(mode in ('Normal','Full') and run.get('durability')==mode and run.get('supplement') is True and sha(log.parent/'rtree3.test')==run['executionSourceSha256'],
                'Native auxiliary execution source drift')
    names=json.loads(names_path.read_text())
    require(sorted(native_blocks(names,SOURCE))==sorted(AUX if auxiliary else BLOCKS),'Missing native RTREE fault block')
    regular=[n for n in names if not re.search(r'-oom-(?:persistent|transient)\.\d+$',n)]
    if not auxiliary:
        for name in EMPTY:require(regular.count(name+'.0')==1,'Original inert allocator block changed')
        regular=[n for n in regular if n not in [b+'.0' for b in EMPTY]]
    require(regular==(['rtree3-aux.prep','rtree3-aux.reopen','rtree3-aux-delete.prep','rtree3-aux-delete.reopen'] if auxiliary else
        ['rtree3-2.prep','rtree3-4.prep','rtree3-5.prep','rtree3-6.prep','rtree3-7.prep','rtree3-10.prep','rtree3-11.prep']),
        'Original ordinary fault-schedule assertion missing')
    return run,regular


def verify(path):
    report=json.loads(path.read_text());require(report['completed'],'Incomplete managed RTREE faults')
    for name,digest in report['harnessFiles'].items():require(sha(path.parent/'harness'/name)==digest,'Frozen fault harness drift')
    require(sha(path.parent/'harness/worker/PumaDB.dll')==report['engineSha256'],'Fault engine drift')
    require(report['sourceSha256']==sha(ROOT/'vendor/sqlite/source'/SOURCE) and report['auxiliarySha256']==sha(AUXILIARY),'Fault source drift')
    native={}
    for label in ('original','auxiliary-Normal','auxiliary-Full'):
        item=report['native'][label];p=ROOT/item['report'];require(sha(p)==item['sha256'],'Native fault receipt changed')
        native[label]=native_receipt(p,label!='original',label.split('-')[-1] if label!='original' else None)
    require(len(report['runs'])==4 and {(r['mode'],r['schedule']) for r in report['runs']}==
        {(m,s) for m in ('Normal','Full') for s in ('original','auxiliary')},'Missing unique WAL fault schedule')
    populations=[]
    for run in report['runs']:
        b=run['backend'];p=ROOT/b['events'];label=run['schedule']
        require(b['backend']=='puma' and b['complete'] and b['exitCode']==0 and not any(b.get(k) for k in
            ('failed','excluded','unsupported','limit','protocolError')) and b['passed']==b['executed']==b['discovered'],
            'Failed managed RTREE fault position')
        require(sha(p)==b['eventsSha256'],'Managed fault receipt changed')
        require(sha(p.parent.parent/'rtree3.test')==report['auxiliarySha256' if label=='auxiliary' else 'sourceSha256'],
                'Executed fault source drift')
        rows=fault_events(p);fault_blocks(rows,AUX if label=='auxiliary' else BLOCKS+EMPTY)
        require(managed_regular_names(rows)==native[label if label=='original' else label+'-'+run['mode']][1],'Ordinary original fault assertions missing')
        # The inert upstream block must not be credited as injected failures.
        for block in EMPTY if label=='original' else []:
            stops=[];active=False
            for e in rows:
                if e['kind']=='fts-fault-block-start':active=e['id']==block
                elif e['kind']=='fts-fault-stop' and active:stops.append(e['detail'])
                elif e['kind']=='fts-fault-block-end':active=False
            require(stops==['0 0'],'An inert original prep unexpectedly acquired fault coverage')
        populations.append(dict(mode=run['mode'],schedule=label,assertions=b['executed'],blocks=len(AUX if label=='auxiliary' else BLOCKS),inertBlocks=len(EMPTY) if label=='original' else 0))
    return dict(kind='rtree-fault-qualification',complete=True,sourceReport=path.relative_to(ROOT).as_posix(),
        sourceReportSha256=sha(path),engineSha256=report['engineSha256'],nativeTests={k:v[0]['tests'] for k,v in native.items()},managed=populations)


def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--output',required=True);p.add_argument('--verify-report')
    p.add_argument('--native-original');p.add_argument('--native-auxiliary-normal');p.add_argument('--native-auxiliary-full');a=p.parse_args();destination=ROOT/a.output
    if a.verify_report:
        destination.mkdir(parents=True,exist_ok=False)
        receipt=verify(ROOT/a.verify_report)
    else:
        harness=freeze(destination)
        report=dict(completed=False,sourceSha256=sha(ROOT/'vendor/sqlite/source'/SOURCE),auxiliarySha256=sha(AUXILIARY),
            engineSha256=sha(harness/'worker/PumaDB.dll'),harnessFiles={p.relative_to(harness).as_posix():sha(p) for p in harness.rglob('*') if p.is_file()},native={},runs=[])
        for label,existing in [('original',a.native_original),('auxiliary-Normal',a.native_auxiliary_normal),('auxiliary-Full',a.native_auxiliary_full)]:
            if existing:path=ROOT/existing
            else:
                folder=destination/('native-'+label)
                command=[sys.executable,'tools/m19/run_fts_native_faults.py','--seconds','1800','--output',folder.relative_to(ROOT).as_posix(),SOURCE]
                if label!='original':command.extend(['--rtree-auxiliary','--durability',label.split('-')[-1]])
                subprocess.run(command,cwd=ROOT,check=True);path=folder/'report.json'
            native_receipt(path,label!='original',label.split('-')[-1] if label!='original' else None)
            report['native'][label]=dict(report=path.relative_to(ROOT).as_posix(),sha256=sha(path))
        for mode in ('Normal','Full'):
            for label,source in [('original',ROOT/'vendor/sqlite/source'/SOURCE),('auxiliary',AUXILIARY)]:
                folder=destination/label/mode;folder.mkdir(parents=True)
                script=folder/'rtree3.test';script.write_text(source.read_text(), encoding='utf-8', newline='\n')
                (folder/'tester.tcl').write_text('set testdir {'+str(ROOT/'vendor/sqlite/source/test')+'}\nsource $testdir/tester.tcl\n', encoding='utf-8', newline='\n')
                os.environ['M19_RTREE_FAULT_MODEL']='owned-resource';os.environ['M19_SCHEDULE_DURABILITY']=mode
                result=execute(script,'puma',folder/'puma','large',harness)
                report['runs'].append(dict(mode=mode,schedule=label,backend=result))
                (destination/'report.json').write_text(json.dumps(report,indent=2)+'\n', encoding='utf-8', newline='\n')
                print(mode,label,result['passed'],'/',result['executed'],result['limit'] or '',flush=True)
        report['completed']=True;(destination/'report.json').write_text(json.dumps(report,indent=2)+'\n', encoding='utf-8', newline='\n')
        receipt=verify(destination/'report.json')
    (destination/'qualification.json').write_text(json.dumps(receipt,indent=2)+'\n', encoding='utf-8', newline='\n');print(json.dumps(receipt,indent=2))


if __name__=='__main__':main()
