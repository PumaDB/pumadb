#!/usr/bin/env python3
"""Run whole source-owner cohorts missing from the final named-execution census."""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import xml.etree.ElementTree as ET
from admission import ROOT,sha


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--audit',required=True)
    parser.add_argument('--cohort',choices=('ordinary','walcrash3','faults'),required=True)
    parser.add_argument('--output',required=True)
    parser.add_argument('--harness',required=True)
    parser.add_argument('--assembly',help='Optional isolated test assembly; avoids rebuilding binaries used by another cohort')
    parser.add_argument('--minimum-free-gib',type=int,default=50,
        help='Required scratch-space headroom before starting a complete source cohort')
    args=parser.parse_args()
    audit=ROOT/args.audit;report=json.loads(audit.read_text())
    missing=sorted(set(report['namedExecution']['missing'])|set(report['namedExecution']['failed']))
    if args.cohort=='faults':
        selected=[n for n in missing if n.startswith('M19StorageResourceFault[')]
        prefixes=sorted({n.rsplit(':',1)[0]+':'for n in selected})
    else:
        selected=[n for n in missing if n.startswith('M19Storage[')and (n.startswith('M19Storage[walcrash3/')==(args.cohort=='walcrash3'))]
        prefixes=sorted({n.split('/',1)[0]+'/'for n in selected})
    assert selected and prefixes
    assert args.minimum_free_gib>=0
    free=shutil.disk_usage(ROOT).free
    assert free>=args.minimum_free_gib*1024**3,(
        f'Only {free/1024**3:.1f} GiB available; complete source captures require '
        f'at least {args.minimum_free_gib} GiB before launch')
    destination=(ROOT/args.output).resolve();assert destination.is_relative_to(ROOT/'artifacts')
    destination.mkdir(exist_ok=False,parents=True)
    harness=(ROOT/args.harness).resolve();proof=json.loads((harness.parent/'receipt.json').read_text())
    for relative,digest in proof['harnessFiles'].items():assert sha(harness/relative)==digest
    if args.assembly:
        assembly=(ROOT/args.assembly).resolve()
        assert assembly.is_relative_to(ROOT/'artifacts')and assembly.is_file()
        command=['dotnet','test',str(assembly),'--settings',str(ROOT/'tests/PumaDB.SqliteParityTests/parity.runsettings')]
    else:
        assembly=ROOT/'tests/PumaDB.SqliteParityTests/bin/Release/net10.0/PumaDB.SqliteParityTests.dll'
        command=['dotnet','test','tests/PumaDB.SqliteParityTests/PumaDB.SqliteParityTests.csproj','-c','Release','--no-build','--no-restore']
    command+=['--filter','|'.join('Name~'+prefix for prefix in prefixes),
        '--logger','trx;LogFileName=parity.trx','--results-directory',str(destination)]
    receipt=dict(audit=args.audit,auditSha256=sha(audit),cohort=args.cohort,expectedNamedCases=len(selected),
        sourcePrefixes=prefixes,harness=str(harness.relative_to(ROOT)),harnessReceiptSha256=sha(harness.parent/'receipt.json'),
        assembly=str(assembly.relative_to(ROOT)),assemblySha256=sha(assembly),
        freeBytesAtStart=free,minimumFreeGiB=args.minimum_free_gib,command=command,completed=False)
    path=destination/'invocation.json';path.write_text(json.dumps(receipt,indent=2)+'\n', encoding='utf-8', newline='\n')
    environment=os.environ.copy();environment['PUMADB_M19_FROZEN_HARNESS']=str(harness)
    with (destination/'run.log').open('x')as log:
        result=subprocess.run(command,cwd=ROOT,env=environment,stdout=log,stderr=subprocess.STDOUT)
    receipt.update(completed=True,exitCode=result.returncode)
    observed={}
    if (destination/'parity.trx').exists():
        receipt['trxSha256']=sha(destination/'parity.trx')
        for _,element in ET.iterparse(destination/'parity.trx',events=('end',)):
            if element.tag.endswith('}UnitTestResult'):
                observed[element.attrib['testName']]=element.attrib['outcome']
            element.clear()
    absent=sorted(set(selected)-observed.keys())
    failed={name:observed[name]for name in selected if name in observed and observed[name]!='Passed'}
    receipt.update(missingRequiredNames=absent,failedRequiredNames=failed,
        passedRequiredNames=sum(observed.get(name)=='Passed'for name in selected),
        freeBytesAtEnd=shutil.disk_usage(ROOT).free)
    path.write_text(json.dumps(receipt,indent=2)+'\n', encoding='utf-8', newline='\n')
    print(json.dumps({k:v for k,v in receipt.items()if k not in('missingRequiredNames','failedRequiredNames')},indent=2))
    raise SystemExit(result.returncode or int(bool(absent or failed)))


if __name__=='__main__':main()
