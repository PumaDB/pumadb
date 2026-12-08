#!/usr/bin/env python3
"""Qualify complete speed sources as correctness companions, separate from 448."""
import argparse
import json
import os
from pathlib import Path
from admission import ROOT, sha
from run import execute, read_events
from run_rtree_schedules import freeze
from speed_schedules import NAMES, modern_source


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('sources', nargs='*', choices=NAMES)
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--configuration',choices=['Debug','Release'],default='Release')
    args = parser.parse_args()
    folder = args.output.resolve()
    assert folder.is_relative_to(ROOT/'artifacts') and not folder.exists()
    harness = freeze(folder,ROOT/f'tests/PumaDB.SqliteParityTests/Worker/bin/{args.configuration}/net10.0')
    report = dict(complete=False, kind='public-speed-correctness-companions', original448Changed=False, sources=[])
    for name in args.sources or NAMES:
        original = ROOT/'vendor/sqlite/source/test'/(name+'.test')
        destination = folder/name
        destination.mkdir()
        source = destination/original.name
        source.write_text(modern_source(name, original.read_text()), encoding='utf-8', newline='\n')
        (destination/'tester.tcl').write_text('set testdir {'+str(ROOT/'vendor/sqlite/source/test')+'}\nsource $testdir/tester.tcl\n', encoding='utf-8', newline='\n')
        row = dict(path='test/'+original.name, sourceSha256=sha(original), modernSha256=sha(source), runs=[])
        report['sources'].append(row)
        for mode in ('Normal','Full'):
            os.environ['M19_SCHEDULE_DURABILITY'] = mode
            observed = {}
            for backend in ('native','puma'):
                result = execute(source, backend, destination/mode/backend, 'large', harness)
                events = list(read_events(ROOT/result['events']))
                observed[backend] = [(e['kind'],e['id'],e['detail']) for e in events if e['kind'] in ('speed-start','speed-check')]
                valid = (result['complete'] and result['exitCode']==0 and not result['failed'] and not result['unsupported'] and
                         not result['limit'] and events[-1]['status']=='passed' and bool(observed[backend]))
                row['runs'].append(dict(durability=mode, qualified=valid, **result))
                (folder/'report.json').write_text(json.dumps(report,indent=2)+'\n', encoding='utf-8', newline='\n')
                print(name,mode,backend,result['passed'],result['seconds'],'qualified',valid,flush=True)
                if not valid: return 1
            assert observed['native'] == observed['puma'], (name,mode,'Full-stage content or workload mismatch')
    report['complete'] = True
    (folder/'report.json').write_text(json.dumps(report,indent=2)+'\n', encoding='utf-8', newline='\n')
    return 0


if __name__ == '__main__': raise SystemExit(main())
