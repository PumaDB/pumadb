#!/usr/bin/env python3
"""Requalify aggregate receipts, including every lossless managed child trace."""
import argparse
from collections import Counter
import gzip
import hashlib
import json
from pathlib import Path
from admission import ROOT, STATE, sha
from run_native_campaign import validate_events


def trace(path):
    digest=hashlib.sha256(); identities=[]; occurrences=Counter(); cleanup=[]
    active=None; last=None; sequence=0
    with gzip.open(path,'rb') as source:
        for raw in source:
            digest.update(raw)
            event=json.loads(raw); sequence+=1
            assert event['sequence']==sequence, 'Missing/duplicate trace event'
            assert not last or last['kind']!='complete', 'Event after completion'
            last=event; kind=event['kind']
            assert kind not in ('unsupported','source-error','transport-error'), event
            if kind=='assertion-start':
                assert active is None
                active=(event['id'],event['detail'])
            elif kind=='assertion-end':
                assert active==(event['id'],event['detail']), 'Unpaired assertion'
                active=None
                assert event['status'] in ('passed','excluded'), event
                occurrences[event['id']]+=1
                identities.append((event['id'],occurrences[event['id']],event['status']))
            elif kind=='campaign-cleanup':cleanup.append(json.loads(event['detail']))
    assert active is None and last and last['kind']=='complete' and last['status']=='passed'
    assert len(cleanup)==1
    assert all(cleanup[0].get(key)==0 for key in ('files','connections','statements','blobs','backups','btrees')), cleanup
    return dict(eventsSha256=digest.hexdigest(),assertions=len(identities),
        passed=sum(r[2]=='passed' for r in identities),excluded=sum(r[2]=='excluded' for r in identities),
        assertionIdentitiesSha256=hashlib.sha256(json.dumps(identities).encode()).hexdigest(),cleanup=cleanup[0])


def qualify(folder, engine=None):
    folder=folder.resolve()
    managed=(folder/'selection.json').exists()
    base=folder/'orchestration' if managed else folder
    report=json.loads((base/'report.json').read_text())
    assert report['complete'] and report['exitCode']==0 and not report['stopped'] and not report['drainError']
    assert report['originalTimeout'] is None, 'Reduced campaign is not the default campaign'
    assert report['minimumFreeFraction']>=.20
    assert sha(base/'events.jsonl')==report['eventSha256']
    assert sha(base/'stdout.log.gz')==report['stdoutSha256']
    assert sha(base/'testfixture')==report['nativeSha256']
    assert sha(base/'campaign_native.tcl')==report['observerSha256']
    assert sha(ROOT/'vendor/sqlite/source/test'/(report['kind']+'.test'))==report['sourceSha256']
    events=[json.loads(line) for line in (base/'events.jsonl').read_text().splitlines()]
    permutations=json.loads((STATE/'permutations.json').read_text())
    names=next(r['value'].split() for r in permutations['routes'] if r['kind']=='malloc-selection')
    assert not validate_events(report['kind'],events,malloc_names=names)
    ends=[e['detail'].split() for e in events if e['kind']=='child-end']
    assert len(ends)==report['childExecutions']
    children=[]; corrections=[]
    if managed:
        selection=json.loads((folder/'selection.json').read_text())
        assert selection['kind']==report['kind']
        for name,digest in selection['harnessFiles'].items():assert sha(folder/'harness'/name)==digest,name
        if engine: assert sha(folder/'harness/worker/PumaDB.dll')==sha(engine), 'Engine differs from executed campaign'
        for name,spec in selection['sources'].items():
            assert sha(ROOT/'vendor/sqlite/source/test'/name)==spec['sourceSha256']
            assert sha(folder/'sources'/name)==spec['modernSha256']
        actual=sorted((folder/'children').glob('*/report.json'))
        assert len(actual)==len(ends), 'Extra/missing child receipts'
        previous=0
        for ordinal,(path,end) in enumerate(zip(actual,ends),1):
            row=json.loads(path.read_text()); spec=selection['sources'][end[1]]
            assert row['source']==end[1] and row['ordinal']==ordinal
            assert row['qualified'] and row['exitCode']==0 and not row['limit'] and not row['protocolError']
            assert not row['unsupported'] and not row['failed'] and not row['sourceErrors']
            assert row['sourceSha256']==spec['modernSha256']
            checked=trace(path.parent/'events.jsonl.gz')
            assert checked['eventsSha256']==row['eventsSha256']
            assert checked['passed']==row['passed']==int(end[5])-previous
            assert checked['excluded']==row['excluded'] and checked['assertions']==row['discovered']
            assert checked['passed']+checked['excluded']==row['discovered']
            previous=int(end[5])
            if checked['assertionIdentitiesSha256']!=row['assertionIdentitiesSha256']:
                # The first frozen campaign summarized obsolete event keys.
                # Its complete raw events are correct. Preserve the erroneous
                # receipt and publish a separately recomputed identity digest.
                old=[(None,None,'passed')]*checked['passed']
                assert not checked['excluded'] and hashlib.sha256(json.dumps(old).encode()).hexdigest()==row['assertionIdentitiesSha256'], 'Unknown identity digest mismatch'
                corrections.append(ordinal)
            children.append(dict(ordinal=ordinal,source=end[1],reportSha256=sha(path),
                compressedEventsSha256=sha(path.parent/'events.jsonl.gz'),**checked))
            if ordinal%20==0: print('Qualified',folder.name,ordinal,'children',flush=True)
    return dict(complete=True,kind=report['kind'],backend=selection['durability'] if managed else 'native',
        sourceSha256=report['sourceSha256'],report=str((base/'report.json').relative_to(ROOT)),reportSha256=sha(base/'report.json'),
        elapsedMs=events[-1]['elapsedMs'],wallSeconds=report['wallSeconds'],childExecutions=len(ends),
        assertions=int(ends[-1][5]),minimumFreeFraction=report['minimumFreeFraction'],
        engineSha256=sha(folder/'harness/worker/PumaDB.dll') if managed else None,
        correctedHistoricalIdentitySummaries=corrections,children=children)


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('folder',type=Path);parser.add_argument('--engine',type=Path);parser.add_argument('--output',type=Path,required=True)
    args=parser.parse_args();result=qualify(args.folder,args.engine)
    args.output.write_text(json.dumps(result,indent=2)+'\n')
    print(json.dumps({k:v for k,v in result.items() if k not in ('children','correctedHistoricalIdentitySummaries')}))
