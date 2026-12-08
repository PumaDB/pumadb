#!/usr/bin/env python3
"""Account for every selected storage source and its actually executed NUnit owners.

Host schedules and orchestration campaigns retain zero execution credit here.
Historical captures stay historical; this does not pretend they ran on one build.
"""
import argparse
import collections
from datetime import datetime
import json
from pathlib import Path
import xml.etree.ElementTree as ET
from admission import ROOT, STATE, sha

LEDGERS=('storage-schedules','storage-resource-faults','storage-dynamic-schedules',
         'storage-reconciliation','storage-host-owners','storage-driver-routes',
         'source-boundaries','source-guards')


def coverage(selection, ledgers):
    paths={r['path']:r for r in selection['files']}
    assert len(paths)==len(selection['files'])==419
    routes=collections.defaultdict(list)
    for name,rows in ledgers.items():
        seen=set()
        for row in rows:
            path=row['path'];assert path not in seen,(name,path);seen.add(path)
            if path not in paths:continue
            assert row['sourceSha256']==paths[path]['sourceSha256'],(name,path,'source drift')
            routes[path].append(name)
    assert routes.keys()==paths.keys(),('Unowned storage sources',sorted(paths.keys()-routes.keys()))
    return [dict(path=path,sourceSha256=row['sourceSha256'],lines=row['lines'],owners=routes[path])
            for path,row in sorted(paths.items())]


def execute(output):
    selection=json.loads((STATE/'storage-selection.json').read_text())
    ledgers={}
    for name in LEDGERS:
        document=json.loads((STATE/(name+'.json')).read_text())
        ledgers[name]=document.get('files',document.get('records',[]))
    sources=coverage(selection,ledgers)
    for row in sources:assert sha(ROOT/'vendor/sqlite/source'/row['path'])==row['sourceSha256']
    names={};ordinary=ledgers['storage-schedules'];faults=ledgers['storage-resource-faults']
    for source in ordinary:
        assert len(source['cases'])==source['retainedCount']
        assert source['originalCount']==source['retainedCount']+len(source['excluded'])
        for case in source['cases']:
            assert [p['durability']for p in case['parameters']]==['Normal','Full']
            for p in case['parameters']:
                name=p['managedTest'];assert name not in names;names[name]=source['path']
        evidence=source['evidence'];assert sha(ROOT/evidence['report'])==evidence['reportSha256']
        assert all((ROOT/p['events']).exists()for p in evidence['populations'])
    for source in faults:
        for mode in('Normal','Full'):names[f'M19StorageResourceFault[{source["path"]}:{mode}]']=source['path']
        assert sha(ROOT/source['nativeReceipt'])==source['nativeReceiptSha256']
        assert sha(ROOT/source['managedReceipt'])==source['managedReceiptSha256']
    for source in ledgers['storage-dynamic-schedules']:
        names[source['namedTest']]=source['path']
        evidence=source['evidence'];assert sha(ROOT/evidence['report'])==evidence['reportSha256']
    # Other API/concurrency/process owners have their own exact validation
    # names and source hashes, checked by reconcile_storage.py --check.
    status={};receipts={};scanned=0
    for path in sorted((ROOT/'artifacts/m19-storage').rglob('*.trx')):
        found=[]
        for _,element in ET.iterparse(path,events=('end',)):
            if element.tag.endswith('}UnitTestResult'):
                name=element.attrib['testName']
                if name in names:
                    ended=datetime.fromisoformat(element.attrib['endTime'].replace('Z','+00:00')).timestamp()
                    found.append((name,element.attrib['outcome'],ended))
            element.clear()
        scanned+=1
        if found:
            relative=path.relative_to(ROOT).as_posix();receipts[relative]=sha(path)
            for name,outcome,ended in found:
                if name not in status or ended>status[name][2]:status[name]=(outcome,relative,ended)
    missing=sorted(set(names)-status.keys())
    failed={name:dict(outcome=value[0],receipt=value[1])for name,value in status.items()if value[0]!='Passed'}
    report=dict(schemaVersion=1,milestone='M19.10',sources=sources,
        ledgers={name:dict(path=(STATE/(name+'.json')).relative_to(ROOT).as_posix(),sha256=sha(STATE/(name+'.json')),
                          selectedSources=sum(r['path']in {s['path']for s in sources}for r in rows))for name,rows in ledgers.items()},
        ordinary=dict(sources=len(ordinary),originalAssertions=sum(r['originalCount']for r in ordinary),
            retainedPerPolicy=sum(r['retainedCount']for r in ordinary),namedPolicyCases=2*sum(r['retainedCount']for r in ordinary),
            excludedOccurrences=sum(len(r['excluded'])for r in ordinary)),
        faults=dict(sources=len(faults),blocks=sum(len(r['faultBlocks'])for r in faults),
            managedAssertions=sum(m['assertions']for r in faults for m in r['modes']),
            nativeAssertions=sum(r['nativeTests']for r in faults),namedPolicyCases=2*len(faults)),
        namedExecution=dict(required=len(names),passed=sum(v[0]=='Passed'for v in status.values()),missing=missing,
            failed=failed,scannedTrx=scanned,receipts=receipts,
            rule='Latest actual named result wins. Historical named owners are not claimed as one fresh engine sweep.'),
        dynamicSources=len(ledgers['storage-dynamic-schedules']),
        reconciledSources=len(ledgers['storage-reconciliation']),
        reconciledNamedCases=sum(r['namedPolicyCases']for r in ledgers['storage-reconciliation']),
        hostExecutionPending=[dict(path=r['path'],host=r['host'],cases=r['implementedCases'],milestone=r['executionMilestone'])for r in ledgers['storage-host-owners']],
        campaignExecutionPending=[dict(path=r['path'],milestone=r['ownerMilestone'])for r in ledgers['storage-driver-routes'] if not r['campaignComplete']],
        campaignExecutionQualified=[dict(path=r['path'],qualification=r['executionQualification'])for r in ledgers['storage-driver-routes'] if r['campaignComplete']],
        completeLocalOwnership=not missing and not failed,
        boundary='All 419 source dispositions are explicit. Native-only/build exclusions are not passes. Actual-host sources await M19.14; aggregate driver execution is linked separately to M19.13 qualification when complete. This storage review itself grants neither host nor campaign execution credit. Case counts from ordinary, dynamic and resource fault schedules describe different populations and must not be added as equivalent native/managed tests.')
    output.write_text(json.dumps(report,indent=2)+'\n')
    print(json.dumps({k:v for k,v in report.items()if k not in('sources','ledgers','namedExecution')}))
    # The report retains every name. Keep console logs bounded even if an
    # interrupted generated schedule leaves tens of thousands of failures.
    summary={k:v for k,v in report['namedExecution'].items()if k not in('receipts','missing','failed')}
    print(json.dumps(dict(summary,missing=len(missing),failed=len(failed))))
    assert not missing and not failed,'Missing or latest non-passing named storage owners; see completion report'
    return report


def main():
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('--output',type=Path,required=True);args=parser.parse_args()
    output=(ROOT/args.output).resolve();assert output.is_relative_to(ROOT/'artifacts')
    execute(output)


if __name__=='__main__':main()
