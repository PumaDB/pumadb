"""Final full-source concurrency owner and complete selected-source disposition."""
from datetime import datetime
import json
import xml.etree.ElementTree as ET
from admission import ROOT, STATE, sha


def walthread_record(passing_tests):
    source=ROOT/'vendor/sqlite/source/test/walthread.test'
    owner='tests/PumaDB.SqliteParityTests/Cases/M19WalThreadSourceTests.cs'
    worker='tests/PumaDB.SqliteParityTests/Worker/WalThreadSource.cs'
    trx=ROOT/'artifacts/m19-storage/tests-1288/parity.trx'
    names=['CompleteUnchangedNativeWalThreadSourceRetainsAllOriginalRoles']+[
        f'M19WalThreadSource[{stage}:{arrangement}:{engine}:{mode}]'
        for engine in('native','puma')for mode in('Normal','Full')for stage in range(1,6)
        for arrangement in(('threads','processes')if stage in(1,2,4)else('threads',))]
    assert len(names)==33 and set(names)==passing_tests(trx)
    times=ET.parse(trx).find('.//{*}Times').attrib
    start=datetime.fromisoformat(times['start']).timestamp();end=datetime.fromisoformat(times['finish']).timestamp()
    receipts={}
    for path in (ROOT/'artifacts/m19-storage/walthread-source').glob('*/receipt.json'):
        if not start<=path.stat().st_mtime<=end:continue
        value=json.loads(path.read_text())
        assert value['sourceSha256']==sha(source) and value['ownerSha256']==sha(ROOT/owner) and value['workerSha256']==sha(ROOT/worker)
        stage=value['stage'];processes=value['processes']
        key=f'M19WalThreadSource[{stage}:{"processes"if processes else"threads"}:{value["engine"]}:{value["mode"]}]'
        assert key not in receipts and key in names
        results=value['results'];roles=([( 'main',i)for i in range(1,11)]+[('ckpt',1)]if stage==1 else
            [('RB',1),('RB',2),('WAL',1),('WAL',2)]if stage==2 else[('t',i)for i in range(1,11)]if stage==3 else
            [('r',1),('w',1)]if stage==4 else[('T',i)for i in range(1,6)])
        assert [(r['Role'],r['Ordinal'])for r in results]==roles
        assert len({(r['ProcessId'],r['ThreadId'])for r in results})==len(roles)
        assert len({r['ProcessId']for r in results})==(len(roles)if processes else 1)
        assert all(r['Iterations']>0 for r in results)
        if stage==5:
            assert value['walBytes']>=12+(1024+16)*65536 and all(r['Reads']==1 for r in results)
        else:assert all(r['ElapsedMs']>=20000 for r in results)
        receipts[key]=dict(path=path.relative_to(ROOT).as_posix(),sha256=sha(path),stage=stage,processes=processes)
    assert receipts.keys()==set(names[1:]),'Every full role population needs its contemporaneous receipt'
    return dict(path='test/walthread.test',sourceSha256=sha(source),
        reviewedSpan=dict(startLine=1,endLine=len(source.read_bytes().splitlines()),sha256=sha(source)),
        disposition='reconciled-complete-concurrency-owner',
        review='All 532 lines and all 57 unchanged native assertions. Retain 20 seconds for stages 1-4, both thread/process arrangements where present, ten MD5 read/write clients plus the 500 ms checkpoint owner, four full open/close churn roles with distinct 100/110+ordinal payloads, ten ordered recurrence writers with checkpoint hooks, nine-row REPLACE and integrity reader, and five independent recovery opens on the actual 65536-by-900-byte WAL. Dedicated threads/acknowledged processes preserve role identity; full persisted contents and native integrity follow every workload. Original DELETE selectors become WAL; shared-cache/thread helper ABI is not implemented. The original stage-five one-shot workload remains one shot, not a fabricated timed loop. The first complete replay failed only its post-await leader-thread assertion; capture the leader before starting workers and require the complete fresh 33-case rerun. Failed receipt tests-1282 remains retained.',
        owners=[dict(path=p,sha256=sha(ROOT/p))for p in(owner,worker)],
        namedPolicyCases=33,nativeOriginalAssertions=57,passingAssertionsAdded=0,
        validation=dict(path=trx.relative_to(ROOT).as_posix(),sha256=sha(trx),names=names),
        workloadReceipts=[dict(name=k,**v)for k,v in sorted(receipts.items())])
