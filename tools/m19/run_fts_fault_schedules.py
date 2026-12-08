#!/usr/bin/env python3
"""Capture complete owned-resource FTS fault schedules with a frozen harness."""
import argparse
import json
import os
import shutil

from admission import ROOT, STATE, sha, sha_text
from run import execute
from host import freeze_runtime, freeze_supervisor


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('sources',nargs='*')
    parser.add_argument('--output',required=True)
    args=parser.parse_args()
    entries=json.loads((STATE/'fts-fault-schedules.json').read_text())['files']
    if args.sources:
        selected=[e for e in entries if e['path'] in args.sources]
        assert {e['path'] for e in selected}==set(args.sources), 'Unknown fault owner'
    else:selected=entries
    destination=(ROOT/args.output).resolve()
    assert destination.is_relative_to(ROOT/'artifacts')
    destination.mkdir(parents=True,exist_ok=False)
    harness=destination/'harness';harness.mkdir()
    for name in ('runner.tcl','typed-observer.c','fts_faults.tcl'):
        shutil.copy2(ROOT/'tools/m19'/name,harness/name)
    shutil.copy2(STATE/'exclusions.json',harness/'exclusions.json')
    for name in ('testfixture','m19observer.dylib'):
        shutil.copy2(ROOT/'artifacts/native/m19-testfixture'/name,harness/name)
    freeze_runtime(ROOT/'artifacts/native/m19-testfixture', harness)
    freeze_supervisor(harness)
    shutil.copytree(ROOT/'tests/PumaDB.SqliteParityTests/Worker/bin/Release/net10.0',harness/'worker')
    report=dict(faultSchedules=True,completed=False,until='',engineSha256=sha(harness/'worker/PumaDB.dll'),
        harnessFiles={p.relative_to(harness).as_posix():sha(p) for p in harness.rglob('*') if p.is_file()},runs=[])
    manifest=destination/'report.json'
    for entry in selected:
        original=ROOT/'vendor/sqlite/source'/entry['path']
        assert sha(original)==entry['sourceSha256']
        lines=original.read_text().split('\n')
        for patch in reversed(entry['patches']):
            start=patch['startLine']-1;before=patch['old']
            assert lines[start:start+len(before)]==before
            lines[start:start+len(before)]=patch['replacement']
        modern='\n'.join(lines)
        assert sha_text(modern)==entry['modernSourceSha256']
        for mode in ('Normal','Full'):
            folder=destination/entry['path']/mode;folder.mkdir(parents=True)
            source=folder/original.name;source.write_text(modern, encoding='utf-8', newline='\n')
            (folder/'tester.tcl').write_text('set testdir {'+str(ROOT/'vendor/sqlite/source/test')+'}\nsource $testdir/tester.tcl\n', encoding='utf-8', newline='\n')
            (folder/'fts5_common.tcl').write_text('source {'+str(ROOT/'vendor/sqlite/source/ext/fts5/test/fts5_common.tcl')+'}\n', encoding='utf-8', newline='\n')
            environment=dict(M19_FTS_FAULT_MODEL='owned-resource',M19_SCHEDULE_DURABILITY=mode)
            previous={k:os.environ.get(k) for k in environment}
            os.environ.update(environment)
            try:result=execute(source,'puma',folder/'puma',entry.get('lane','slow'),harness)
            finally:
                for key,value in previous.items():
                    if value is None:os.environ.pop(key,None)
                    else:os.environ[key]=value
            report['runs'].append(dict(path=entry['path'],sourceSha256=entry['sourceSha256'],
                modernSourceSha256=entry['modernSourceSha256'],durability=mode,environment=environment,
                source=source.relative_to(ROOT).as_posix(),backends=[result]))
            manifest.write_text(json.dumps(report,indent=2)+'\n', encoding='utf-8', newline='\n')
            print(entry['path'],mode,result['passed'],'/',result['executed'],result['limit'] or '',flush=True)
    report['completed']=True
    manifest.write_text(json.dumps(report,indent=2)+'\n', encoding='utf-8', newline='\n')


if __name__=='__main__':main()
