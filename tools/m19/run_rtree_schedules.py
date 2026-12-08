#!/usr/bin/env python3
"""Execute complete RTREE originals and reviewed WAL schedules, without sampling."""
import argparse
import json
import os
import shutil
from pathlib import Path
from admission import ROOT, STATE, sha
from run import execute
from rtree_schedules import record
from host import freeze_runtime, freeze_supervisor


def freeze(destination, worker=None):
    destination.mkdir(parents=True,exist_ok=False)
    harness=destination/'harness';harness.mkdir()
    for name in ('runner.tcl','typed-observer.c','fts_faults.tcl','crash_child.tcl','native_mutex_original.tcl'):
        shutil.copy2(ROOT/'tools/m19'/name,harness/name)
    for name in ('exclusions.json','fts-corruption-cases.json'):
        shutil.copy2(STATE/name,harness/name)
    for name in ('testfixture','m19observer.dylib','sqlite3'):
        shutil.copy2(ROOT/'artifacts/native/m19-testfixture'/name,harness/name)
    shutil.copy2(ROOT/'artifacts/native/m19-testfixture/metadata.json',harness/'native-profile.json')
    repair=ROOT/'artifacts/native/m19-crash-helper'
    if repair.exists():
        shutil.copy2(repair/'testfixture',harness/'testfixture-empty-crash-list')
        shutil.copy2(repair/'receipt.json',harness/'empty-crash-list-receipt.json')
    freeze_runtime(ROOT/'artifacts/native/m19-testfixture', harness)
    freeze_supervisor(harness)
    selected_worker = worker or (Path(os.environ['PUMADB_CORPUS_WORKER']).resolve().parent
        if os.environ.get('PUMADB_CORPUS_WORKER') else ROOT/'tests/PumaDB.SqliteParityTests/Worker/bin/Release/net10.0')
    shutil.copytree(selected_worker,harness/'worker')
    return harness


def capture(destination, sources, modes, originals=True):
    harness=freeze(destination)
    report=dict(kind='rtree-complete-schedules',completed=False,engineSha256=sha(harness/'worker/PumaDB.dll'),
        harnessFiles={p.relative_to(harness).as_posix():sha(p) for p in harness.rglob('*') if p.is_file()},sources=[],runs=[])
    receipt=destination/'report.json'
    for path in sources:
        owner,modern=record(path);report['sources'].append(owner)
        original=ROOT/'vendor/sqlite/source'/path
        for mode in (['original'] if originals else [])+modes:
            folder=destination/path/mode;folder.mkdir(parents=True)
            script=original.read_text() if mode=='original' else modern
            source=folder/original.name;source.write_text(script, encoding='utf-8', newline='\n')
            (folder/'tester.tcl').write_text('set testdir {'+str(ROOT/'vendor/sqlite/source/test')+'}\nsource $testdir/tester.tcl\n', encoding='utf-8', newline='\n')
            (folder/'rtree_util.tcl').write_text('source {'+str(ROOT/'vendor/sqlite/source/ext/rtree/rtree_util.tcl')+'}\n', encoding='utf-8', newline='\n')
            run=dict(path=path,mode=mode,sourceSha256=sha(source),backends=[])
            previous={key:os.environ.get(key) for key in ('M19_SCHEDULE_DURABILITY','M19_NATIVE_ORIGINAL')}
            if mode!='original':
                os.environ['M19_SCHEDULE_DURABILITY']=mode
                os.environ.pop('M19_NATIVE_ORIGINAL',None)
            else:
                os.environ.pop('M19_SCHEDULE_DURABILITY',None)
                os.environ['M19_NATIVE_ORIGINAL']='sqlite-default'
            try:
                for backend in (['native'] if mode=='original' else ['native','puma']):
                    result=execute(source,backend,folder/backend,'large',harness)
                    run['backends'].append(result)
                    print(path,mode,backend,result['passed'],'/',result['executed'],result.get('limit') or '',flush=True)
            finally:
                for key,value in previous.items():
                    if value is None:os.environ.pop(key,None)
                    else:os.environ[key]=value
            report['runs'].append(run);receipt.write_text(json.dumps(report,indent=2)+'\n', encoding='utf-8', newline='\n')
    report['completed']=True;receipt.write_text(json.dumps(report,indent=2)+'\n', encoding='utf-8', newline='\n')
    return report


def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('sources',nargs='*')
    p.add_argument('--output',required=True);p.add_argument('--modes',nargs='+',choices=['Normal','Full'],default=['Normal','Full'])
    p.add_argument('--no-original',action='store_true');p.add_argument('--verify',action='store_true')
    a=p.parse_args();sources=a.sources or ['ext/rtree/'+s.name for s in sorted((ROOT/'vendor/sqlite/source/ext/rtree').glob('*.test')) if s.stem!='rtree3']
    assert sources and len(set(sources))==len(sources)
    assert all(s.startswith('ext/rtree/') and Path(s).suffix=='.test' and Path(s).stem!='rtree3' for s in sources)
    destination=ROOT/a.output
    report=capture(destination,sources,a.modes,not a.no_original)
    if a.verify:
        from qualify_rtree import verify
        receipt=verify(destination/'report.json',sources,modes=a.modes)
        (destination/'qualification.json').write_text(json.dumps(receipt,indent=2)+'\n', encoding='utf-8', newline='\n')
    elif any(not b['complete'] or b['exitCode'] or b['failed'] or b['unsupported'] or b['limit'] for r in report['runs'] for b in r['backends']):
        raise SystemExit(1)


if __name__=='__main__':main()
