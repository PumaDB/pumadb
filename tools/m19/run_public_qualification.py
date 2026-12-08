#!/usr/bin/env python3
"""Build, supervise and qualify all local M19.12 inputs in both configurations."""
import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
import json
import os
from pathlib import Path
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[2]


def run(job):
    name,command,environment,log=job
    with log.open('w')as output:
        result=subprocess.run(command,cwd=ROOT,env=os.environ|environment,stdout=output,stderr=subprocess.STDOUT)
    print(name,'exit',result.returncode,flush=True)
    return dict(name=name,command=command,exitCode=result.returncode,log=str(log.relative_to(ROOT)))


def main():
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('--output',type=Path,required=True);args=parser.parse_args()
    root=args.output.resolve();root.mkdir(parents=True,exist_ok=False)
    review=run(('public-review',[sys.executable,'tools/m19/public_review.py','--reproduce'],{},root/'public-review.log'))
    if review['exitCode']:return 1
    for configuration in ['Release','Debug']:
        for project in ['PumaDB.Tests','PumaDB.SqliteParityTests']:
            record=run((f'build-{configuration}-{project}',['dotnet','build',f'tests/{project}','-c',configuration,'--no-restore','-v','quiet'],{},root/f'build-{configuration}-{project}.log'))
            if record['exitCode']:return 1
    jobs=[]
    for configuration in ['Release','Debug']:
        for kind in ['fuzz','sample','seed']:
            jobs.append((f'{configuration}-{kind}',[sys.executable,'tools/m19/run_public_corpus.py','--kind',kind,'--mode','both','--configuration',configuration,
                '--output',str(root/configuration/kind),'--workers','4' if kind=='fuzz' else '2'],{},root/f'{configuration}-{kind}.log'))
        for mode in ['NORMAL','FULL']:
            environment={'M19_SCHEDULE_DURABILITY':'Full' if mode=='FULL' else 'Normal'}
            for kind,files in [('tcl',['test/dbfuzz001.test','test/fuzz-oss1.test','test/fuzz.test','test/fuzz2.test','test/fuzz3.test','test/fuzz4.test']),('fault',['test/fuzz_malloc.test'])]:
                jobs.append((f'{configuration}-{kind}-{mode}',[sys.executable,'tools/m19/run.py',*files,'--lane','stress','--backend','puma',
                    '--configuration',configuration,'--output',str(root/configuration/kind/mode)],
                    environment|({'M19_STORAGE_FAULT_MODEL':'owned-resource'} if kind=='fault' else {}),root/f'{configuration}-{kind}-{mode}.log'))
        jobs.append((f'{configuration}-engine',['dotnet','test','tests/PumaDB.Tests','-c',configuration,'--no-build','--no-restore','--logger','console;verbosity=minimal'],{},root/f'{configuration}-engine.log'))
        jobs.append((f'{configuration}-contracts',['dotnet','test','tests/PumaDB.SqliteParityTests','-c',configuration,'--no-build','--no-restore','--filter','TestCategory=M19PublicContracts','--logger','console;verbosity=minimal'],{},root/f'{configuration}-contracts.log'))
    results=[review]
    with ThreadPoolExecutor(max_workers=4)as pool:
        for future in as_completed([pool.submit(run,job)for job in jobs]):
            results.append(future.result());(root/'execution.json').write_text(json.dumps(results,indent=2)+'\n', encoding='utf-8', newline='\n')
    for configuration in ['Release','Debug']:
        record=run((f'{configuration}-owners',['dotnet','test','tests/PumaDB.SqliteParityTests','-c',configuration,'--no-build','--no-restore',
            '--filter','TestCategory=M19PublicCorpus|TestCategory=M19PublicTcl','--logger','console;verbosity=minimal'],
            {'PUMADB_PUBLIC_CORPUS_EVIDENCE':str(root)},root/f'{configuration}-owners.log'))
        results.append(record)
    (root/'execution.json').write_text(json.dumps(results,indent=2)+'\n', encoding='utf-8', newline='\n')
    return 0 if all(r['exitCode']==0 for r in results)else 1


if __name__=='__main__':raise SystemExit(main())
