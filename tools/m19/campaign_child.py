#!/usr/bin/env python3
"""Execute one selected aggregate child and prove cleanup before worker exit."""
import gzip
from collections import Counter
import hashlib
import json
import os
from pathlib import Path
import shutil
import sys

import run


def main():
    root, campaign, name, ordinal = sys.argv[1:]
    run.ROOT = Path(root)
    folder = Path(campaign)
    selection = json.loads((folder/'selection.json').read_text())
    spec = selection['sources'][name]
    destination = folder/'children'/f'{int(ordinal):06d}-{name}'
    os.environ.update(spec['environment'])
    os.environ['M19_CAMPAIGN_CHILD'] = selection['kind']
    os.environ['M19_SCHEDULE_DURABILITY'] = selection['durability']
    result = run.execute(folder/'sources'/name, 'puma', destination, 'large', folder/'harness')
    events = destination/'events.jsonl'
    cleanup = []
    failed = []
    assertions = []
    occurrences = Counter()
    last = None
    for event in run.read_events(events):
        last = event
        if event['kind'] == 'campaign-cleanup': cleanup.append(json.loads(event['detail']))
        if event['kind'] in ('unsupported', 'source-error'): failed.append(event)
        if event['kind'] == 'assertion-end':
            occurrences[event['id']] += 1
            assertions.append((event['id'], occurrences[event['id']], event.get('status')))
    fields = ('files', 'connections', 'statements', 'blobs', 'backups', 'btrees')
    valid = (result['complete'] and result['exitCode'] == 0 and not result['limit'] and
             not result['protocolError'] and not result['failed'] and not result['unsupported'] and
             not failed and last and last['kind'] == 'complete' and last['status'] == 'passed' and
             len(cleanup) == 1 and all(cleanup[0].get(field) == 0 for field in fields) and
             result['discovered'] == result['executed'] + result['excluded'])
    result.update(qualified=bool(valid), cleanup=cleanup, sourceErrors=failed,
                  source=name, ordinal=int(ordinal), sourceSha256=run.digest(folder/'sources'/name),
                  assertionIdentitiesSha256=hashlib.sha256(json.dumps(assertions).encode()).hexdigest())
    # Preserve every assertion/body/SQL event losslessly without accumulating
    # repeated multi-gigabyte corruption traces during the full-hour soak.
    for path in (events, destination/'run.log'):
        compressed = path.with_suffix(path.suffix+'.gz')
        with path.open('rb') as source, gzip.open(compressed, 'wb', compresslevel=1) as output:
            shutil.copyfileobj(source, output, 1024*1024)
        with gzip.open(compressed, 'rb') as source:
            assert hashlib.file_digest(source, 'sha256').hexdigest() == run.digest(path)
        path.unlink()
    (destination/'report.json').write_text(json.dumps(result, indent=2)+'\n', encoding='utf-8', newline='\n')
    if not valid:
        print('Managed child failed; inspect '+str(destination/'report.json'), file=sys.stderr)
        return 1
    print('passed', result['passed'], cleanup[0]['files'])
    return 0


if __name__ == '__main__': raise SystemExit(main())
