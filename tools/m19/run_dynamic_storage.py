#!/usr/bin/env python3
"""Re-execute an admitted dynamic source and verify its full fresh evidence."""
import argparse
import json
from pathlib import Path
from admission import ROOT,STATE,sha,sha_text
from run_storage_schedules import capture
from storage_schedules import modern_source
from qualify_dynamic_storage import qualify


def main():
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('--output',required=True);args=parser.parse_args()
    ledger=json.loads((STATE/'storage-dynamic-schedules.json').read_text())
    owner,=[r for r in ledger['files']if r['path']=='test/crash.test']
    original=(ROOT/'vendor/sqlite/source'/owner['path']).read_text()
    modern,_,_=modern_source('crash',original)
    assert sha_text(original)==owner['sourceSha256']and sha_text(modern)==owner['modernSourceSha256']
    for helper in owner['helpers']:assert sha(ROOT/'vendor/sqlite/source'/helper['path'])==helper['sha256']
    destination=(ROOT/args.output).resolve();assert destination.is_relative_to(ROOT/'artifacts')
    capture(destination,[owner['path']],['Normal','Full'],'stress')
    fresh=qualify(destination/'report.json')
    assert fresh['sourceSha256']==owner['sourceSha256']and fresh['modernSourceSha256']==owner['modernSourceSha256']
    (destination/'validation.json').write_text(json.dumps(fresh,indent=2)+'\n', encoding='utf-8', newline='\n')
    print(json.dumps([dict(profile=r['profile'],assertions=r['assertions'],proof=r['proof'])for r in fresh['evidence']['populations']]))


if __name__=='__main__':main()
