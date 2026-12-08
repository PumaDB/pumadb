#!/usr/bin/env python3
"""Independently validate every full companion stage and ordered execution receipt."""
import argparse
import gzip
import hashlib
import json
from pathlib import Path
from admission import ROOT, sha
from speed_schedules import modern_source
from host import native_library


def tcl(folder):
    report=json.loads((folder/'report.json').read_text());assert report['complete'] and not report['original448Changed']
    assert report['sources'] and len({r['path'] for r in report['sources']})==len(report['sources']), 'Missing/duplicate Tcl workload'
    result=[]
    for item in report['sources']:
        source=ROOT/'vendor/sqlite/source'/item['path'];name=source.stem
        assert sha(source)==item['sourceSha256']
        modern=modern_source(name,source.read_text())
        assert hashlib.sha256(modern.encode()).hexdigest()==item['modernSha256']
        assert sha(folder/name/source.name)==item['modernSha256']
        assert {(r['backend'],r['durability']) for r in item['runs']}=={(b,m) for b in ['native','puma'] for m in ['Normal','Full']}
        assert len(item['runs'])==4
        paired={};runs=[]
        for run in item['runs']:
            assert run['qualified'] and run['complete'] and run['exitCode']==0 and not run['limit'] and not run['protocolError']
            assert run['failed']==0 and not run['unsupported'] and run['passed']==run['executed']==run['discovered'] and not run['excluded']
            events=ROOT/run['events'];assert sha(events)==run['eventsSha256']
            sequence=0;last=None;active=None;assertions=0;stages=[];pending=None
            for line in events.open():
                event=json.loads(line);sequence+=1
                assert event['sequence']==sequence
                assert not last or last['kind']!='complete';last=event
                kind=event['kind'];assert kind not in ('unsupported','source-error','transport-error')
                if kind=='assertion-start':assert active is None;active=(event['id'],event['detail'])
                elif kind=='assertion-end':
                    assert active==(event['id'],event['detail']) and event['status']=='passed'
                    active=None;assertions+=1
                elif kind=='speed-start':
                    assert pending is None;pending=event['id'];stages.append((kind,event['id'],event['detail']))
                elif kind=='speed-check':
                    assert pending==event['id'];pending=None;stages.append((kind,event['id'],event['detail']))
            assert stages and pending is None and active is None
            assert last['kind']=='complete' and last['status']=='passed' and assertions==run['passed']
            paired[(run['durability'],run['backend'])]=stages
            runs.append(dict(backend=run['backend'],mode=run['durability'],assertions=assertions,stages=len(stages)//2,
                seconds=run['seconds'],events=run['events'],eventsSha256=run['eventsSha256'],
                stageObservationsSha256=hashlib.sha256(json.dumps(stages).encode()).hexdigest()))
        for mode in ['Normal','Full']:assert paired[(mode,'native')]==paired[(mode,'puma')],name
        result.append(dict(source=item['path'],sourceSha256=item['sourceSha256'],modernSha256=item['modernSha256'],runs=runs))
    return dict(complete=True,kind='tcl',report=str((folder/'report.json').relative_to(ROOT)),reportSha256=sha(folder/'report.json'),
        engineSha256=sha(folder/'harness/worker/PumaDB.dll'),workerSha256=sha(folder/'harness/worker/PumaDB.SqliteParityWorker.dll'),sources=result)


def sql(folder):
    report=json.loads((folder/'report.json').read_text());assert report['complete']
    assert len(report['runs'])==2 and {r['mode'] for r in report['runs']}=={'NORMAL','FULL'}
    assert len({r['source'] for r in report['runs']})==1, 'Different workloads were paired'
    results=[]
    for run in report['runs']:
        assert run['complete'] and run['clean'] and run['exitCode']==0 and not run['stopped'] and not run['fatal']
        assert run['minimumFreeFraction']>=.20
        script=Path(run['script']);assert sha(script)==run['sourceSha256']
        capture=json.loads((script.parent/'capture.json').read_text());assert capture['scriptSha256']==run['sourceSha256']
        if 'nativeSha256' in capture:assert capture['nativeSha256']==run['nativeSha256']
        if 'observerSha256' in capture:
            observed='wordcount-observed.c' if capture.get('name')=='wordcount' else 'speedtest1-observed.c'
            assert sha(script.parent/observed)==capture['observerSha256']
        if 'originalRowsSha256' in capture:assert sha(script.parent/'mix1.rows')==capture['originalRowsSha256']
        if 'logSha256' in capture:assert sha(script.parent/'native.log')==capture['logSha256']
        for item in capture.get('inputs',[]):assert sha(ROOT/'vendor/sqlite/source'/item['path'])==item['sha256']
        if 'source' in capture:assert sha(ROOT/'vendor/sqlite/source'/capture['source'])==capture['sourceSha256']
        if 'document' in capture:assert sha(ROOT/'vendor/sqlite/source'/capture['document'])==capture['documentSha256']
        assert sha(folder/'bin/PumaDB.dll')==run['engineSha256']
        assert sha(folder/'bin/PumaDB.SqliteParityWorker.dll')==run['workerSha256']
        assert sha(native_library(ROOT))==run['nativeSha256']
        records=folder/run['mode']/run['source']/'records.jsonl.gz'
        assert sha(records)==run['recordsSha256']
        coverage=hashlib.sha256();stages=[];statements=0;rows=0;previous_line=0
        with gzip.open(records,'rt') as stream:
            for line in stream:
                record=json.loads(line)
                if record['kind']=='stage':
                    stages.append(record['name']);assert record['ordinal']==len(stages)
                else:
                    assert record['kind']=='sql';statements+=1
                    assert record['ordinal']==statements and record['line']>previous_line
                    previous_line=record['line'];rows+=record['rows']
                    assert len(record['resultSha256'])==64
                    coverage.update((record['sqlSha256']+'\n').encode())
        assert stages==capture['stages'] and len(stages)==run['stages']==run['processed']
        assert statements==run['statements'] and rows==run['rows']
        assert coverage.hexdigest()==run['coverageSha256']
        assert run['opens']==capture['coldOpens']
        results.append(dict(mode=run['mode'],stages=len(stages),statements=statements,rows=rows,opens=run['opens'],
            nativeMs=run['nativeMs'],managedMs=run['managedMs'],diagnosticSlowdown=run['diagnosticSlowdown'],
            recordsSha256=run['recordsSha256'],coverageSha256=run['coverageSha256'],engineSha256=run['engineSha256']))
    assert results[0]['coverageSha256']==results[1]['coverageSha256']
    return dict(complete=True,kind='sql',source=report['runs'][0]['source'],report=str((folder/'report.json').relative_to(ROOT)),reportSha256=sha(folder/'report.json'),runs=results)


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('kind',choices=['tcl','sql']);p.add_argument('folder',type=Path);p.add_argument('--output',type=Path,required=True)
    args=p.parse_args();result=(tcl if args.kind=='tcl' else sql)(args.folder.resolve())
    args.output.write_text(json.dumps(result,indent=2)+'\n');print(json.dumps(result,indent=2))
