#!/usr/bin/env python3
"""Whole-source owners whose native/WAL resource loops have different lengths."""
import argparse
import json
from admission import ROOT,STATE,sha,sha_text
from port_reopened_schedules import patches
from qualify_storage import assertions
from storage_schedules import modern_source
from crash_storage_schedule import population,evidence

OWNER='tests/PumaDB.SqliteParityTests/Cases/M19DynamicStorageTests.cs'


def qualify(path):
    report=json.loads(path.read_text());assert report['completed']and report['kind']=='storage-complete-schedules'
    assert len(report['sources'])==1 and report['sources'][0]['path']=='test/crash.test'
    harness=path.parent/'harness'
    for name,digest in report['harnessFiles'].items():assert sha(harness/name)==digest
    profile=harness/'native-profile.json'
    windows=profile.is_file() and json.loads(profile.read_text()).get('platform')=='Windows'
    if windows:assert 'native-profile.json' in report['harnessFiles']
    original=(ROOT/'vendor/sqlite/source/test/crash.test').read_text()
    modern,note,excluded=modern_source('crash',original);assert not excluded
    runs=report['runs'];assert [r['mode']for r in runs]==['original','Normal','Full']
    receipts=[]
    for run in runs:
        mode=run['mode'];script=original if mode=='original'else modern
        assert run['sourceSha256']==sha_text(script)
        assert [b['backend']for b in run['backends']]==(['native']if mode=='original'else['native','puma'])
        for b in run['backends']:
            assert b['complete']and b['exitCode']==0 and not any(b.get(k)for k in('failed','unsupported','limit','protocolError','excluded'))
            events=ROOT/b['events'];assert sha(events)==b['eventsSha256']
            cases=assertions(events)
            assert len(cases)==b['executed']==b['passed']==b['discovered']
            with events.open()as stream:rows=[r for r in map(json.loads,stream)if r['kind']!='sql']
            if windows and mode!='original' and b['backend']=='native':
                from build_crash_fixture import host_evidence
                host_evidence(rows,harness)
            proof=population(rows,True)if mode=='original'else evidence(rows,b['backend']=='puma')
            receipts.append(dict(profile=mode+'/'+b['backend'],events=b['events'],sha256=b['eventsSha256'],assertions=len(cases),proof=proof,
                cases=[dict(id=k[0],occurrence=k[1],line=v['line'],commandSha256=sha_text(v['command']),expected=v['expected'])for k,v in cases.items()]))
    helpers=['src/test6.c','test/tester.tcl']
    return dict(path='test/crash.test',sourceSha256=sha_text(original),owner=OWNER,
        reviewedSpan=dict(startLine=1,endLine=len(original.splitlines()),sha256=sha_text(original)),
        patches=patches(original,modern),modernSourceSha256=sha_text(modern),adaptation=note,
        timeoutSeconds=report['timeoutSeconds'],helpers=[dict(path=n,sha256=sha(ROOT/'vendor/sqlite/source'/n))for n in helpers],
        evidence=dict(report=path.relative_to(ROOT).as_posix(),reportSha256=sha(path),engineSha256=report['engineSha256'],populations=receipts),
        namedTest='M19DynamicStorage[crash:complete-original-NORMAL-FULL]')


def main():
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('report');parser.add_argument('--admit',action='store_true');args=parser.parse_args()
    owner=qualify(ROOT/args.report)
    if args.admit:
        path=STATE/'storage-dynamic-schedules.json'
        ledger=json.loads(path.read_text())if path.exists()else dict(schemaVersion=1,files=[])
        ledger['files']=[r for r in ledger['files']if r['path']!=owner['path']]+[owner]
        path.write_text(json.dumps(ledger,indent=2)+'\n')
    print(json.dumps(dict(source=owner['path'],profiles=[dict(profile=r['profile'],assertions=r['assertions'],proof=r['proof'])for r in owner['evidence']['populations']])))


if __name__=='__main__':main()
