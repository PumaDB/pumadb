#!/usr/bin/env python3
"""Record exact physical counter contracts after an explicit source/code review.

This does not admit a source. Qualification must still reconcile every original
assertion, input, callback, typed row, error and all other counters afterward.
"""
import argparse
import json
from pathlib import Path

from admission import ROOT, STATE, sha
from fts_contracts import physical_changes_owner


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--report', required=True)
    parser.add_argument('--source', required=True)
    parser.add_argument('--reason', required=True)
    parser.add_argument('--output', required=True)
    parser.add_argument('--include-shadow-rowid', action='store_true')
    parser.add_argument('--include-shadow-changes', action='store_true')
    parser.add_argument('--revise', action='store_true', help='Preserve and explicitly supersede a previous exact contract')
    args = parser.parse_args()
    if not (args.source.startswith('ext/fts5/test/fts5') or args.source.startswith('test/fts')):
        parser.error('Only reviewed FTS sources are supported')
    output = ROOT / args.output
    if output.exists(): parser.error('Preserve the earlier review receipt')
    report_path = ROOT / args.report
    report = json.loads(report_path.read_text())
    assert report['completed'] and not report.get('until')
    run = next(r for r in report['runs'] if r['path'] == args.source)
    assert sha(ROOT / 'vendor/sqlite/source' / args.source) == run['sha256']
    parsed, evidence = {}, {}
    for record in run['backends']:
        assert record['complete'] and record['exitCode'] == 0 and record['passed'] > 0
        assert not (record['failed'] or record['unsupported'] or record['limit'] or record['protocolError'])
        events = ROOT / record['events']
        assert sha(events) == record['eventsSha256']
        starts, ends = {}, {}
        for line in events.open():
            event = json.loads(line)
            assert event['kind'] not in ('source-error', 'transport-error'), 'A passing prefix cannot own a physical counter contract'
            if event['kind'] in ('sql-start', 'sql-end'):
                value = json.loads(event['detail'])
                target = starts if event['kind'] == 'sql-start' else ends
                assert value['call'] not in target
                target[value['call']] = (event['id'], value)
        parsed[record['backend']] = starts, ends
        if 'expectedAssertions' in run:
            assert record['passed'] == run['expectedAssertions'], 'Incomplete retained schedule'
        evidence[record['backend']] = dict(events=record['events'], sha256=sha(events))
    ns, ne = parsed['native']; ps, pe = parsed['puma']
    assert ns.keys() == ps.keys() and ne.keys() == pe.keys()
    if args.include_shadow_changes:
        assert args.source in ('ext/fts5/test/fts5rowid.test','ext/fts5/test/fts5corrupt2.test','ext/fts5/test/fts5corruptA.test','test/fts4merge4.test','test/fts3corrupt4.test','ext/fts5/test/fts5corrupt3.test','ext/fts5/test/fts5corrupt5.test'), 'Unreviewed physical Changes owner'
    fields = ['totalChanges'] + (['lastInsertRowId'] if args.include_shadow_rowid else []) + (['changes'] if args.include_shadow_changes else [])
    calls, transitions, previous = [], [], None
    for call in ne:
        nid, native = ne[call]; pid, managed = pe[call]
        assert nid == pid and ns[call][0] == ps[call][0]
        for field in ('sql', 'parameters', 'connection'):
            assert ns[call][1][field] == ps[call][1][field], (call, field)
        values = {field: dict(native=native[field], puma=managed[field]) for field in fields if native[field] != managed[field]}
        if 'changes' in values:
            assert physical_changes_owner(args.source,nid,call,ns[call][1]['sql'])
        if values:
            calls.append(dict(call=call, id=nid, **{k: ns[call][1][k] for k in ('sql', 'parameters', 'connection')}, values=values))
        delta = native['totalChanges'] - managed['totalChanges']
        if delta != previous:
            transitions.append(dict(call=call, id=nid, totalChangesDifference=delta, sql=ns[call][1]['sql']))
            previous = delta
    state = STATE / 'fts-counter-contracts.json'
    ledger = json.loads(state.read_text())
    previous = ledger['sources'].get(args.source)
    assert (previous is not None) == args.revise, 'Use --revise only for an existing, explicitly reviewed contract'
    assert calls or previous is not None, 'No physical counter differences to review'
    prior = None
    if previous is not None:
        prior_path = output.with_suffix('.previous-contract.json')
        assert not prior_path.exists()
        prior_path.write_text(json.dumps(previous, indent=2)+'\n')
        prior = dict(path=prior_path.relative_to(ROOT).as_posix(), sha256=sha(prior_path))
    receipt = dict(source=args.source, sourceSha256=run['sha256'], reason=args.reason,
        fields=fields, report=args.report, reportSha256=sha(report_path), evidence=evidence,
        transitions=transitions, calls=len(calls), supersedes=prior, removed=not calls)
    output.write_text(json.dumps(receipt, indent=2)+'\n')
    if not calls:
        # A corrected engine no longer needs the old representation exception.
        # Preserve its exact evidence while restoring strict comparison.
        del ledger['sources'][args.source]
        state.write_text(json.dumps(ledger, indent=2)+'\n')
        print(args.source, 'obsolete counter contract retired; all counters compare exactly')
        return
    # One immutable line per exact call keeps large generated schedules
    # readable without making every source load the entire FTS population.
    raw = ''.join(json.dumps(call, separators=(',', ':'))+'\n' for call in calls)
    import hashlib
    calls_sha = hashlib.sha256(raw.encode()).hexdigest()
    calls_name = 'fts-counter-contracts/'+Path(args.source).stem+'-'+calls_sha[:16]+'.jsonl'
    calls_path = STATE / calls_name
    calls_path.parent.mkdir(exist_ok=True)
    if calls_path.exists(): assert sha(calls_path) == calls_sha
    else: calls_path.write_text(raw)
    ledger['sources'][args.source] = dict(sourceSha256=run['sha256'], reason=args.reason, evidence=evidence,
        review=args.output, reviewSha256=sha(output), callsFile=calls_name, callsSha256=calls_sha, callCount=len(calls))
    state.write_text(json.dumps(ledger, indent=2)+'\n')
    print(args.source, len(calls), 'exact counter owners; source still requires qualification')


if __name__ == '__main__':
    main()
