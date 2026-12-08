#!/usr/bin/env python3
"""Full-population RTREE ownership and immutable, exact execution contracts.

Original assertions are not sampled. Backend trace digests retain every input,
row, error, callback observation and physical counter, except the explicitly
bounded overflow-rowid contract. Raw event hashes retain that entropy too.
"""
import argparse
import collections
import gzip
import hashlib
import json
import re
from pathlib import Path
from admission import ROOT, STATE, normalized, require, sha, sha_text
from rtree_schedules import record

LEDGER=STATE/'rtree-schedules.json'
OWNER='tests/PumaDB.SqliteParityTests/Cases/M19RtreeScheduleTests.cs'


def packed(value):
    return json.dumps(value,sort_keys=True,separators=(',',':'),ensure_ascii=True).encode()+b'\n'


def lines(path):
    with path.open() as stream:
        yield from stream


def overflow_rowid(source, identity, detail, previous):
    if source!='ext/rtree/rtreedoc.test' or (identity,detail['call']) not in {
        ('rtreedoc-1-5.3',47),('rtreedoc-1-5.4',48),('rtreedoc-1-5.5',49)}:
        return previous
    value=detail['lastInsertRowId']
    require(isinstance(value,int) and 0<value<9223372036854775807 and value not in (100,101),
            'Invalid generated overflow rowid')
    require(previous is None or previous==value,'Overflow rowid changed across read-only queries')
    detail['lastInsertRowId']='unique-positive-overflow-rowid'
    return value


def inspect(path,source=""):
    """Stream the 112470-case original without retaining its SQL/row trace."""
    hashes={k:hashlib.sha256() for k in ('assertions','trace','inputs','counters','semantics')}
    counts=collections.Counter();row_counts=collections.Counter();active=None;observations=0;calls=[];seen=set();complete=False;population=[];generated_rowid=None
    root=str(path.parent)
    for sequence,line in enumerate(lines(path),1):
        e=json.loads(line);kind=e['kind'];identity=e['id']
        require(e['sequence']==sequence and not complete,'Missing/repeated event or data after completion')
        require(kind not in ('unsupported','source-error','transport-error'),'Unmapped helper or source failure: '+identity)
        if kind=='adaptation':
            # Retain even adaptations in the exact backend trace contract.
            hashes['trace'].update(packed([kind,identity,e['detail']]))
            continue
        if kind=='complete':
            require(e['status']=='passed' and active is None and not calls,'Incomplete RTREE execution')
            complete=True;continue
        d=normalized(json.loads(e['detail']),root)
        d.pop('line',None)
        if kind=='assertion-start':
            require(active is None,'Nested original assertion')
            active=(identity,d);observations=0
        elif kind=='observation':
            require(active is not None and identity==active[0],'Observation has no original owner')
            observations+=1
        elif kind=='assertion-end':
            require(active==(identity,d) and e['status']=='passed' and observations==1,
                    'Failed, missing or duplicated original assertion: '+identity)
            counts[identity]+=1
            case=[identity,counts[identity],sha_text(d['command']),d['expected']]
            population.append(case);hashes['assertions'].update(packed(case));active=None
        elif kind=='sql-start':
            call=d['call'];require(call not in seen,'Duplicate SQL call');seen.add(call)
            calls.append((call,d['connection']))
            hashes['inputs'].update(packed([identity,d]))
        elif kind=='typed-row':
            require(calls and calls[-1][0]==d['call'] and len(d['columns'])==len(d['row']),
                    'Unowned or malformed typed row')
            row_counts[d['call']]+=1
        elif kind=='sql-end':
            require(calls and calls[-1]==(d['call'],d['connection']),'SQL nesting/completion drift')
            calls.pop()
            generated_rowid=overflow_rowid(source,identity,d,generated_rowid)
            hashes['counters'].update(packed([identity,d['call'],*[d[k] for k in ('changes','totalChanges','lastInsertRowId')]]))
        else:raise ValueError('Unreviewed RTREE event: '+kind)
        # Source line positions differ only because of exact reviewed patches.
        d.pop('line',None)
        hashes['trace'].update(packed([kind,identity,d]))
        semantic=dict(d)
        if kind=='sql-end':
            semantic.pop('totalChanges');semantic.pop('lastInsertRowId')
            semantic['extended']=int(semantic['extended'])
        # These immutable damaged inputs have explicitly reviewed earlier
        # rejection contracts. Their *exact* backend traces remain mandatory.
        separate=(source=='ext/rtree/rtreeA.test' and identity=='rtreeA-8.2' and kind in ('typed-row','sql-end'))
        # These originals assert ABORT and the restored database, not the
        # unused partial result buffer after rollback. PumaDB invalidates the
        # cursor immediately; SQLite can emit stale rows before xColumn fails.
        # Retain the first row, exact SQL, terminal error and every final row.
        # The full backend contract also pins all differing partial rows.
        if source=='ext/rtree/rtreeJ.test' and (identity,d.get('call')) in {
            ('rtreeJ-1.2',5),('rtreeJ-1.8',17),('rtreeJ-2.1',26)}:
            if kind=='typed-row' and row_counts[d['call']]>1:separate=True
            if kind=='sql-end':require(d['tclCode']==1 and int(d['extended'])==4 and d['error']=='query aborted',
                                      'Rollback cursor did not abort')
        if source=='ext/rtree/rtreefuzz001.test':
            separate=identity in ('rtreefuzz001-210','rtreefuzz001-300','rtreefuzz001-310','rtreefuzz001-500') and kind!='sql-start'
            if identity in ('rtreefuzz001-200','rtreefuzz001-400') and kind=='sql-end':
                require(semantic['extended'] in (11,267),'Unexpected corrupt-image result')
                semantic['extended']=11
        if not separate:hashes['semantics'].update(packed([kind,identity,semantic]))
    require(complete and population,'Missing complete RTREE assertion population')
    return dict(assertions=len(population),sqlCalls=len(seen),**{k+'Sha256':v.hexdigest() for k,v in hashes.items()}),population


def stable_identity(identity):
    # Only eight original doc VM-counter decorations become stable work names.
    patterns=('rtreedoc-5-1.2.1.','rtreedoc-5-1.2.2.','rtreedoc-5-2.2.',
              'rtreedoc-5-2.3.','rtreedoc-5-2.5.1.','rtreedoc-5-2.6.1.',
              'rtreedoc-8-1.2.','rtreedoc-8-1.3.')
    for prefix in patterns:
        if identity.startswith(prefix) and re.fullmatch(r'\d+|work',identity[len(prefix):]):return prefix+'work'
    return identity


def validate_capture(report_path,sources,modes):
    report=json.loads(report_path.read_text())
    require(report['kind']=='rtree-complete-schedules' and report['completed'],'Incomplete RTREE capture')
    harness=report_path.parent/'harness'
    for name,digest in report['harnessFiles'].items():require(sha(harness/name)==digest,'Frozen harness drift: '+name)
    require(sha(harness/'worker/PumaDB.dll')==report['engineSha256'],'Engine receipt drift')
    result=[]
    for source in sources:
        owner,modern=record(source)
        require([s for s in report['sources'] if s['path']==source]==[owner],'Source/patch review drift')
        runs=[r for r in report['runs'] if r['path']==source]
        require(len(runs)==len(modes)+1 and {r['mode'] for r in runs}=={'original',*modes},'Missing unique original/WAL schedule')
        populations={};profiles={};receipts={}
        for run in runs:
            mode=run['mode'];script=(ROOT/'vendor/sqlite/source'/source).read_text() if mode=='original' else modern
            require(run['sourceSha256']==sha_text(script),'Executed source drift')
            expected=['native'] if mode=='original' else ['native','puma']
            require([b['backend'] for b in run['backends']]==expected,'Missing independent backend')
            for b in run['backends']:
                require(b['complete'] and b['exitCode']==0 and not any(b.get(k) for k in
                    ('failed','excluded','unsupported','limit','protocolError')) and
                    b['passed']==b['executed']==b['discovered']>0,'Failed or partial RTREE backend: '+source+' '+mode+' '+b['backend'])
                path=ROOT/b['events'];require(sha(path)==b['eventsSha256'],'Event receipt drift')
                require(sha(path.parent.parent/Path(source).name)==run['sourceSha256'],'Retained execution source drift')
                key=mode+'/'+b['backend'];profiles[key],populations[key]=inspect(path,source)
                require(profiles[key]['assertions']==b['executed'],'Assertion count drift')
                receipts[key]=dict(events=b['events'],sha256=b['eventsSha256'])
        original=populations['original/native']
        identities=[(stable_identity(c[0]),c[1]) for c in original]
        require(len(set(identities))==len(identities),'Original identity mapping collision')
        for key,population in populations.items():
            require([(stable_identity(c[0]),c[1]) for c in population]==identities,
                    'Missing/reordered original assertion occurrence: '+source+' '+key)
        for mode in modes:
            # Source-bound backend-specific early corruption checks execute
            # the exact same SQL, including all original embedded bytes.
            require(profiles[mode+'/native']['inputsSha256']==profiles[mode+'/puma']['inputsSha256'],
                    'Original SQL/binding population differs: '+source+' '+mode)
            require(profiles[mode+'/native']['semanticsSha256']==profiles[mode+'/puma']['semanticsSha256'],
                    'Unreviewed RTREE semantic trace difference: '+source+' '+mode)
        result.append(owner|dict(owner=OWNER,profiles=profiles,receipts=receipts,
            originalPopulation=original,modernPopulations={k:v for k,v in populations.items() if k!='original/native'}))
    return result,report


def verify(report_path,sources,modes=('Normal','Full'),validated=None):
    captured,report=validated if validated is not None else validate_capture(report_path,sources,modes)
    ledger=json.loads(LEDGER.read_text());approved={r['path']:r for r in ledger['files']}
    for current in captured:
        source=current['path'];expected=approved[source]
        for key in ('sourceSha256','modernSourceSha256','patches','review','owner'):
            require(current[key]==expected[key],'RTREE source owner drift: '+source+' '+key)
        for key,profile in current['profiles'].items():
            require(profile==expected['profiles'][key],
                    'RTREE exact execution contract changed: '+source+' '+key+' '+str({k:(expected['profiles'][key][k],v) for k,v in profile.items() if expected['profiles'][key][k]!=v}))
        data=STATE/expected['populationFile'];require(sha(data)==expected['populationSha256'],'RTREE population file drift')
        with gzip.open(data,'rt') as f:population=json.load(f)
        require(population['original']==current['originalPopulation'],'Original identity/golden ownership drift')
        for key,value in current['modernPopulations'].items():require(population['modern'][key]==value,'Modern assertion ownership drift')
    return dict(kind='rtree-qualification',complete=True,engineSha256=report['engineSha256'],
        sourceReport=report_path.relative_to(ROOT).as_posix(),sourceReportSha256=sha(report_path),
        sources=[dict(path=s['path'],assertions=s['profiles']['original/native']['assertions'],modes=list(modes)) for s in captured])


def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--report',required=True)
    p.add_argument('--source');p.add_argument('--output',required=True);p.add_argument('--register',action='store_true');a=p.parse_args()
    report_path=ROOT/a.report;report=json.loads(report_path.read_text());sources=[a.source] if a.source else [s['path'] for s in report['sources']]
    output=ROOT/a.output;require(not output.exists(),'Preserve qualification receipts')
    validated=None
    if a.register:
        validated=validate_capture(report_path,sources,['Normal','Full'])
        captured,_=validated
        folder=STATE/'rtree-populations';folder.mkdir(exist_ok=True)
        entries=[]
        for current in captured:
            source=dict(current)
            population=dict(original=source.pop('originalPopulation'),modern=source.pop('modernPopulations'))
            data=gzip.compress(packed(population),mtime=0)
            name=Path(source['path']).stem+'-'+hashlib.sha256(data).hexdigest()[:16]+'.json.gz'
            path=folder/name
            if path.exists():require(path.read_bytes()==data,'Population collision')
            else:path.write_bytes(data)
            source.update(populationFile=path.relative_to(STATE).as_posix(),populationSha256=sha(path))
            entries.append(source)
        LEDGER.write_text(json.dumps(dict(version=1,files=entries),indent=2)+'\n')
    receipt=verify(report_path,sources,validated=validated)
    output.write_text(json.dumps(receipt,indent=2)+'\n');print(json.dumps(receipt,indent=2))


if __name__=='__main__':main()
