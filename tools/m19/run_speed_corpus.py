#!/usr/bin/env python3
"""Run the complete C-generated speed companion under the corpus supervisor."""
import argparse
import json
from pathlib import Path
import shutil
from run_public_corpus import ROOT, SUITE, execute
from admission import sha


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--capture',type=Path,required=True)
    parser.add_argument('--output',type=Path,required=True)
    parser.add_argument('--configuration',choices=['Debug','Release'],default='Release')
    parser.add_argument('--mode',choices=['NORMAL','FULL','both'],default='both')
    parser.add_argument('--timeout',type=int,default=7200)
    parser.add_argument('--memory-mib',type=int,default=4096)
    args=parser.parse_args()
    args.output=args.output.resolve(); args.output.mkdir(parents=True,exist_ok=False)
    args.capture=args.capture.resolve()
    capture=json.loads((args.capture/'capture.json').read_text())
    source=args.capture/capture.get('script','mix1.sql')
    assert capture['scriptSha256']==sha(source)
    shutil.copytree(SUITE/f'Worker/bin/{args.configuration}/net10.0',args.output/'bin')
    args.worker=args.output/'bin/PumaDB.SqliteParityWorker.dll'
    results=[]
    for mode in ['NORMAL','FULL'] if args.mode=='both' else [args.mode]:
        result=execute((capture.get('name','speedtest1-mix1'),mode,['speed-corpus',str(source)],len(capture['stages'])),args)
        results.append(result)
        (args.output/'report.json').write_text(json.dumps(dict(complete=all(r['complete'] for r in results),runs=results),indent=2)+'\n', encoding='utf-8', newline='\n')
        print(json.dumps(result),flush=True)
        if not result['complete']:return 1
    return 0


if __name__=='__main__':raise SystemExit(main())
