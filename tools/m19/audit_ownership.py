#!/usr/bin/env python3
"""Match every admitted assertion to both complete, hash-pinned execution receipts.

This independently checks the admission denominator, including assertions removed
from a ledger. It streams large receipts and does not requalify typed SQL traces;
admission.py and fresh NUnit execution retain that separate responsibility.
"""
import argparse
import collections
import hashlib
import json
from pathlib import Path

from admission import ROOT, STATE, require, validate_selection


def digest(path):
    value = hashlib.sha256()
    with path.open('rb') as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b''):
            value.update(block)
    return value.hexdigest()


def validate_review_hashes(ledger, state=STATE):
    # These reviews are part of admission, not optional documentation. Check
    # them before streaming the expensive original execution populations.
    for field, filename in (('comparisonProfilesSha256', 'comparison-profiles.json'),
                            ('exclusionsSha256', 'exclusions.json')):
        require(ledger.get(field) == digest(state / filename), 'Admission review hash drift: ' + filename)


def assertion_evidence(path, backend, cases, expected_hash):
    """Compare the complete ordered assertion population, not just requested IDs."""
    require(backend in ('native', 'puma'), 'Unknown backend')
    require(cases, 'Empty admission population')
    occurrences = collections.Counter()
    counts = collections.Counter()
    checksum = hashlib.sha256()
    active = None
    last = None
    sequence = 0
    ordinal = 0
    with path.open('rb') as stream:
        for raw in stream:
            checksum.update(raw)
            if not raw.strip():
                continue
            require(last is None or last['kind'] != 'complete', 'Events after completion')
            event = json.loads(raw)
            sequence += 1
            require(event['sequence'] == sequence, 'Event sequence gap or duplicate')
            last = event
            kind = event['kind']
            require(kind not in ('unsupported', 'source-error', 'transport-error'), 'Failed or unsupported execution')
            if kind == 'assertion-start':
                require(active is None, 'Nested or unfinished assertion')
                active = (event['id'], event['detail'])
                counts['discovered'] += 1
            elif kind == 'assertion-end':
                require(active == (event['id'], event['detail']), 'Unpaired assertion end')
                active = None
                require(ordinal < len(cases), 'Unowned original assertion')
                case = cases[ordinal]
                ordinal += 1
                occurrences[event['id']] += 1
                require((case['id'], case['occurrence']) == (event['id'], occurrences[event['id']]),
                        'Missing, unowned, reordered or duplicated original parameter')
                detail = json.loads(event['detail'])
                require(detail['line'] == case['line'], 'Original source location drift')
                excluded = case.get('disposition') == 'excluded'
                require(case.get('disposition') in (None, 'retained', 'excluded'), 'Unqualified disposition')
                require(not excluded or str(case.get('reason') or '').strip(), 'Exclusion has no named reason')
                expected_status = 'excluded' if excluded and backend == 'puma' else 'passed'
                require(event['status'] == expected_status, 'Original golden failed or exclusion outcome changed')
                counts[expected_status] += 1
                for field in ('command', 'expected'):
                    key = 'backend' + field.capitalize() + 'Sha256'
                    expected = case[key][backend] if key in case else case[field + 'Sha256']
                    actual = hashlib.sha256(str(detail[field]).encode()).hexdigest()
                    require(actual == expected, 'Original assertion body/golden drift: ' + case['id'])
    require(checksum.hexdigest() == expected_hash, 'Execution receipt hash drift')
    require(active is None and last is not None and last['kind'] == 'complete'
            and last['status'] == 'passed', 'Incomplete or failed execution')
    require(ordinal == len(cases), 'Unexecuted admitted assertions')
    return dict(discovered=counts['discovered'], executed=counts['passed'],
                passed=counts['passed'], excluded=counts['excluded'])


def audit(ledger):
    validate_review_hashes(ledger)
    reports = {}
    names = set()
    identities = set()
    sources = set()
    result = []
    for source in ledger['files']:
        name = source['path']
        require(name not in sources, 'Duplicate admitted source')
        sources.add(name)
        original = (ROOT / 'vendor/sqlite/source' / name).resolve()
        require(original.is_relative_to(ROOT / 'vendor/sqlite/source'), 'Invalid original source path')
        require(digest(original) == source['sourceSha256'], 'Pinned source changed: ' + name)
        require((ROOT / source['owner']).is_file() and source.get('setup'), 'Missing owner or setup')
        for case in source['cases']:
            owner = f'M19Source[{name}:{case["id"]}:{case["occurrence"]}]'
            require(case['managedTest'] == owner and owner not in names, 'Invalid or duplicate managed owner')
            require(case['identity'] not in identities, 'Duplicate source identity')
            names.add(owner)
            identities.add(case['identity'])
        path = (ROOT / source['executionReport']).resolve()
        require(path.is_relative_to(ROOT / 'artifacts'), 'Invalid execution receipt path')
        if path not in reports:
            report = json.loads(path.read_text())
            validate_selection(report, path)
            reports[path] = (digest(path), report)
        report_hash, report = reports[path]
        require(report_hash == source['executionReportSha256'], 'Admission report hash drift')
        for field in ('runnerSha256', 'engineSha256', 'nativeSha256'):
            require(source[field] == report[field], 'Admission provenance drift: ' + field)
        require(source['lane'] == report['lane'] and source.get('until', '') == report.get('until', ''),
                'Admission lane or prefix changed')
        runs = [run for run in report['runs'] if run['path'] == name]
        require(len(runs) == 1 and runs[0]['sha256'] == source['sourceSha256'], 'Missing or changed source execution')
        backends = runs[0]['backends']
        require(len(backends) == 2 and {b['backend'] for b in backends} == {'native', 'puma'}, 'Missing independent backend')
        observed = {}
        for backend in backends:
            require(backend['complete'] and backend['exitCode'] == 0 and not backend['limit']
                    and not backend.get('protocolError') and not backend['unsupported'] and not backend['failed'],
                    'Incomplete, budget-limited or failed worker')
            events = (ROOT / backend['events']).resolve()
            require(events.is_relative_to(path.parent), 'Receipt outside the frozen execution directory')
            counts = assertion_evidence(events, backend['backend'], source['cases'], backend['eventsSha256'])
            require(all(count == backend.get(key, 0) for key, count in counts.items()), 'Report counters differ from actual execution')
            observed[backend['backend']] = counts
        result.append(dict(path=name, assertions=len(source['cases']), until=source.get('until', ''), backends=observed))
        if len(result) % 50 == 0:
            print(f'Verified {len(result)} sources', flush=True)
    require(result, 'Empty ownership ledger')
    return dict(complete=True, sources=len(result), executionReports=len(reports), owners=len(names),
                retained=sum(r['backends']['puma']['passed'] for r in result),
                excluded=sum(r['backends']['puma']['excluded'] for r in result),
                sourceResults=result,
                boundary='Every admitted default-profile assertion/prefix has both original execution receipts. '
                         'Unadmitted sources, other feature guards/permutations and later milestones remain open. '
                         'This audit does not replace differential trace qualification or fresh execution.')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args()
    if args.output.exists():
        raise SystemExit('Preserve the previous receipt; choose a new --output')
    ledger = STATE / 'admission.json'
    result = audit(json.loads(ledger.read_text()))
    result['inputs'] = {str(p.relative_to(ROOT)): digest(p) for p in
        (ledger, STATE / 'corpus.json', STATE / 'comparison-profiles.json', STATE / 'exclusions.json', Path(__file__))}
    args.output.write_text(json.dumps(result, indent=2) + '\n')
    print(json.dumps({key: value for key, value in result.items() if key != 'sourceResults'}, indent=2))


if __name__ == '__main__':
    main()
