#!/usr/bin/env python3
"""Case-identity and verdict qualification for retained public Tcl fuzz sources."""
import argparse
from collections import Counter
import gzip
import hashlib
import json
from pathlib import Path

ROOT=Path(__file__).resolve().parents[2]
SUITE=ROOT/'tests/PumaDB.SqliteParityTests/UpstreamM19'
FILES=['test/dbfuzz001.test','test/fuzz-oss1.test','test/fuzz.test','test/fuzz2.test','test/fuzz3.test','test/fuzz4.test']


def sha(data):return hashlib.sha256(data).hexdigest()


def filehash(path):
    with (gzip.open(path.with_suffix(path.suffix+'.gz'),'rb') if not path.exists() else path.open('rb')) as stream:return hashlib.file_digest(stream,'sha256').hexdigest()


def events(path):
    with (gzip.open(path.with_suffix(path.suffix+'.gz'),'rt') if not path.exists() else path.open()) as stream:
        for sequence,line in enumerate(stream,1):
            value=json.loads(line)
            assert value['sequence']==sequence,'Missing event sequence'
            yield value


def assertions(path):
    result=[];occ=Counter()
    for e in events(path):
        if e['kind']!='assertion-start':continue
        d=json.loads(e['detail']);occ[e['id']]+=1
        result.append(dict(id=e['id'],occurrence=occ[e['id']],line=int(d['line']),
                           commandSha256=sha(d['command'].encode()),expectedSha256=sha(d['expected'].encode())))
    return result


def inventory():
    files=[]
    for path in FILES:
        folder=ROOT/'artifacts/m19-public/tcl-discovery'/path/'native'
        trace=folder/'events.jsonl'
        cases=assertions(trace)
        exclusions=json.loads((SUITE/'exclusions.json').read_text())['sources'].get(path,{}).get('cases',[])
        files.append(dict(path=path,sha256=filehash(ROOT/'vendor/sqlite/source'/path),cases=cases,
                          nativeEvidence=str(folder.relative_to(ROOT)),nativeTraceSha256=filehash(trace),exclusions=exclusions))
    content=dict(schemaVersion=1,files=files)
    (SUITE/'public-tcl.json.gz').write_bytes(gzip.compress(json.dumps(content,separators=(',',':')).encode(),mtime=0))
    return {f['path']:len(f['cases']) for f in files}


def qualify(root,configuration,mode,source=None):
    manifest=json.load(gzip.open(SUITE/'public-tcl.json.gz','rt'))
    path=root/configuration/'tcl'/mode
    report=json.loads((path/'report-0-of-1.json').read_text())
    assert report['completed'] and report['configuration']==configuration
    engine=ROOT/f'tests/PumaDB.SqliteParityTests/Worker/bin/{configuration}/net10.0/PumaDB.dll'
    assert report['engineSha256']==filehash(engine),'Stale managed engine'
    assert report['runnerSha256']==filehash(ROOT/'tools/m19/runner.tcl'),'Stale fixture adapter'
    for name,value in report['harnessFiles'].items():assert filehash(path/'harness'/name)==value,'Frozen harness drift'
    results=[]
    for f in manifest['files']:
        if source and f['path']!=source:continue
        assert filehash(ROOT/'vendor/sqlite/source'/f['path'])==f['sha256']
        original=ROOT/f['nativeEvidence']/'events.jsonl'
        assert filehash(original)==f['nativeTraceSha256'],'Original native evidence drift'
        native_count=0;native_complete=False
        for e in events(original):
            if e['kind']=='assertion-end':
                assert e['status']=='passed',e
                native_count+=1
            if e['kind'] in ('source-error','unsupported'):raise AssertionError(e)
            if e['kind']=='complete':assert e['status']=='passed';native_complete=True
        assert native_complete and native_count==len(f['cases']),'Incomplete original native population'
        run=next(r for r in report['runs'] if r['path']==f['path'])
        back=next(b for b in run['backends'] if b['backend']=='puma')
        assert back['complete'] and back['failed']==0 and not back['limit'] and not back.get('protocolError'),back
        trace=path/f['path']/'puma/events.jsonl'
        actual=assertions(trace)
        assert actual==f['cases'],f"Original generated assertion identity drift: {f['path']}"
        excluded={(c['id'],c['occurrence']) for c in f['exclusions']}
        counts=Counter();occ=Counter();diagnostics={};complete=False
        for e in events(trace):
            if e['kind']=='assertion-end':
                occ[e['id']]+=1
                assert e['status']==('excluded' if (e['id'],occ[e['id']]) in excluded else 'passed'),e
                counts[e['status']]+=1
            if e['kind'] in ('source-error','unsupported'):raise AssertionError(e)
            if e['kind']=='complete':assert e['status']=='passed';complete=True
            if f['path']=='test/dbfuzz001.test' and e['id'] in ('dbfuzz001-101a','dbfuzz001-110','dbfuzz001-200','dbfuzz001-320'):
                if e['kind']=='sql-end':
                    d=json.loads(e['detail']);diagnostics.setdefault(e['id'],{})['code']=int(d['extended']);diagnostics[e['id']]['error']=d['error']
                if e['kind']=='typed-row':
                    d=json.loads(e['detail']);diagnostics.setdefault(e['id'],{})['row']=bytes.fromhex(d['row'][0]['Value']).decode()
        assert complete and counts['passed']+counts['excluded']==len(f['cases'])
        if diagnostics:
            assert diagnostics=={
                'dbfuzz001-101a':dict(code=0,error='',row='B-tree fragment count mismatch.'),
                'dbfuzz001-110':dict(code=11,error='database disk image is malformed'),
                'dbfuzz001-200':dict(code=11,error='malformed database schema (t3x)'),
                'dbfuzz001-320':dict(code=0,error='',row='Invalid pointer-map offset.')},diagnostics
        results.append(dict(path=f['path'],counts=counts,traceSha256=filehash(trace),diagnostics=diagnostics))
    return results


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--inventory',action='store_true');parser.add_argument('--root',type=Path,default=ROOT/'artifacts/m19-public/final')
    parser.add_argument('--configuration',choices=['Debug','Release'],default='Release');parser.add_argument('--mode',choices=['NORMAL','FULL'],default='NORMAL');parser.add_argument('--source')
    args=parser.parse_args()
    print(json.dumps(inventory() if args.inventory else qualify(args.root.resolve(),args.configuration,args.mode,args.source),indent=2))
