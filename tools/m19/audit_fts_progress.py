#!/usr/bin/env python3
"""Refresh FTS execution evidence without awarding completion to passing prefixes."""
import argparse
import hashlib
import json
from pathlib import Path

from admission import ROOT, STATE


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', required=True)
    parser.add_argument('--update-review', action='store_true')
    args = parser.parse_args()
    output = ROOT / args.output
    if output.exists(): parser.error('Preserve the earlier audit')
    ledger = json.loads((STATE / 'fts-reviews.json').read_text())
    files = {entry['path']: entry for entry in ledger['files']}
    latest, passing = {}, {}
    for path in sorted((ROOT / 'artifacts/m19-fts').glob('*/report-*-of-*.json'), key=lambda p: p.stat().st_mtime_ns):
        report = json.loads(path.read_text())
        # Modern ports and managed-only resource-fault lanes have separate
        # owners. Neither is an execution of both original source schedules.
        if report.get('manualSchedules'): continue
        for run in report['runs']:
            if run['path'] not in files: continue
            evidence = dict(report=path.relative_to(ROOT).as_posix(),
                reportSha256=hashlib.sha256(path.read_bytes()).hexdigest(),
                engineSha256=report['engineSha256'], until=report.get('until', ''),
                backends=[{key: b.get(key) for key in ('backend', 'complete', 'discovered', 'passed', 'failed',
                    'excluded', 'limit', 'protocolError', 'unsupported', 'events', 'eventsSha256')} for b in run['backends']])
            if {b['backend'] for b in run['backends']} != {'native', 'puma'}: continue
            latest[run['path']] = evidence
            if (not report.get('until') and len(run['backends']) == 2 and all(
                    b['complete'] and b['exitCode'] == 0 and b['passed'] > 0 and not (
                        b['failed'] or b['unsupported'] or b['limit'] or b['protocolError']) for b in run['backends'])):
                # Source-error may follow a passing prefix and even a complete
                # wrapper event. Inspect the stream before calling this golden.
                if all(not any(json.loads(line)['kind'] in ('source-error', 'transport-error')
                    for line in (ROOT / b['events']).open()) for b in run['backends']):
                    passing[run['path']] = evidence
    summary = dict(sourceCount=len(files), attempted=len(latest),
        fullPassingGoldens=len(passing), note='Passing goldens alone are not strict trace qualification or branch reconciliation.',
        sources=[])
    for name, entry in files.items():
        if name in latest: entry['latestExecution'] = latest[name]
        if name in passing: entry['lastFullPassingGoldens'] = passing[name]
        summary['sources'].append(dict(path=name, status=entry['status'],
            latest=latest.get(name), lastFullPassingGoldens=passing.get(name)))
    output.write_text(json.dumps(summary, indent=2)+'\n')
    if args.update_review: (STATE / 'fts-reviews.json').write_text(json.dumps(ledger, indent=2)+'\n')
    print(json.dumps({k:v for k,v in summary.items() if k != 'sources'}, indent=2))


if __name__ == '__main__': main()
