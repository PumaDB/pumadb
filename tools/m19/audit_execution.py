#!/usr/bin/env python3
"""Reconcile a complete NUnit TRX with every current M19 source/parameter owner."""
import argparse
import collections
import hashlib
import json
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
STATE = ROOT / 'tests/PumaDB.SqliteParityTests/UpstreamM19'
NS = '{http://microsoft.com/schemas/VisualStudio/TeamTest/2010}'


def expected_owners(admission, manual):
    expected = {}
    def add(name, outcome):
        if not name or name in expected:
            raise ValueError('Empty or duplicate ledger owner: ' + str(name))
        expected[name] = outcome
    for source in admission['files']:
        if not source['cases']:
            raise ValueError('Empty admitted source')
        for case in source['cases']:
            if case.get('disposition') not in (None, 'retained', 'excluded'):
                raise ValueError('Unqualified source assertion: ' + case['managedTest'])
            if case.get('disposition') == 'excluded' and not str(case.get('reason') or '').strip():
                raise ValueError('Excluded assertion has no named reason: ' + case['managedTest'])
            add(case['managedTest'], 'NotExecuted' if case.get('disposition') == 'excluded' else 'Passed')
    for source in manual['files']:
        if not source['cases']:
            raise ValueError('Empty manual source')
        for case in source['cases']:
            if not case['parameters']:
                raise ValueError('Manual assertion has no parameter owners')
            for parameter in case['parameters']:
                add(parameter['managedTest'], 'Passed')
    if not expected:
        raise ValueError('Empty ownership ledger')
    return expected


def audit(path, expected):
    observed = collections.defaultdict(list)
    counts = collections.Counter()
    skips = []
    orphaned = []
    summary = None
    counters = None
    for _, element in ET.iterparse(path, events=('end',)):
        if element.tag == NS + 'UnitTestResult':
            name, outcome = element.get('testName'), element.get('outcome')
            counts[outcome] += 1
            if name in expected:
                observed[name].append(outcome)
            elif name and name.startswith(('M19Source[', 'M19Equivalent[', 'SQLiteM19')):
                orphaned.append(name)
            if outcome == 'NotExecuted':
                message = element.find('.//' + NS + 'Message')
                skips.append(dict(name=name, reason=message.text if message is not None else None))
            element.clear()
        elif element.tag == NS + 'Counters':
            counters = dict(element.attrib)
        elif element.tag == NS + 'ResultSummary':
            summary = element.get('outcome')
        elif element.tag in (NS + 'UnitTest', NS + 'TestEntry'):
            element.clear()
    missing = [name for name in expected if name not in observed]
    duplicates = [name for name, outcomes in observed.items() if len(outcomes) != 1]
    mismatched = [dict(name=name, expected=expected[name], observed=outcomes)
                  for name, outcomes in observed.items() if outcomes != [expected[name]]]
    errors = []
    if summary not in ('Completed', 'Passed'):
        errors.append('Missing or unsuccessful final TRX summary: ' + str(summary))
    unexpected = {name: count for name, count in counts.items() if name not in ('Passed', 'NotExecuted')}
    if unexpected:
        errors.append('Failed or incomplete test outcomes: ' + str(unexpected))
    actual_counters = dict(total=sum(counts.values()), passed=counts['Passed'],
                           failed=counts['Failed'], notExecuted=counts['NotExecuted'])
    # VSTest records ignored NUnit cases as NotExecuted results but may leave
    # its notExecuted counter at zero. Derive skips from the actual results
    # and reconcile them through total minus executed instead.
    compared = {key: actual_counters[key] for key in ('total', 'passed', 'failed')}
    compared['executed'] = actual_counters['total'] - actual_counters['notExecuted']
    if counters is None or any(str(value) != counters.get(key) for key, value in compared.items()):
        errors.append('TRX counters do not match the recorded results')
    if missing:
        errors.append('Missing expected parameter executions')
    if duplicates:
        errors.append('Duplicate/retried parameter executions')
    if mismatched:
        errors.append('Owner outcome differs from its retained/excluded contract')
    if orphaned:
        errors.append('Executed original/equivalent assertion has no ledger owner')
    if any(not str(item['reason'] or '').strip() for item in skips):
        errors.append('Skipped test has no named reason')
    return dict(complete=not errors, expectedOwners=len(expected),
                passedOwners=sum(outcome == 'Passed' and observed.get(name) == ['Passed']
                                 for name, outcome in expected.items()),
                excludedOwners=sum(observed.get(name) == ['NotExecuted'] and outcome == 'NotExecuted'
                                   for name, outcome in expected.items()),
                testRunCounts=actual_counters, missingOwners=missing, duplicateOwners=duplicates,
                mismatchedOwners=mismatched, errors=errors,
                orphanedOwners=orphaned,
                skippedTests=sorted(skips, key=lambda item: item['name'] or ''))


def digest(path):
    value = hashlib.sha256()
    with path.open('rb') as source:
        for block in iter(lambda: source.read(1024 * 1024), b''):
            value.update(block)
    return value.hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('trx', type=Path)
    parser.add_argument('--output', required=True, type=Path)
    args = parser.parse_args()
    if args.output.exists():
        raise SystemExit('Preserve the previous receipt; choose a new --output')
    admission, manual = STATE / 'admission.json', STATE / 'manual-equivalents.json'
    expected = expected_owners(json.loads(admission.read_text()), json.loads(manual.read_text()))
    result = audit(args.trx, expected)
    result['inputs'] = {str(path): digest(path) for path in (args.trx, admission, manual, Path(__file__))}
    result['scope'] = ('Complete M19 source/manual NUnit owners against unchanged current ledgers. '
                       'Not a replacement for original native golden/typed-trace admission; '
                       'partial runs, retries and unexecuted parameters cannot qualify.')
    args.output.write_text(json.dumps(result, indent=2) + '\n')
    print(json.dumps({key: value for key, value in result.items()
                      if key not in ('skippedTests', 'missingOwners', 'duplicateOwners', 'mismatchedOwners', 'orphanedOwners')}, indent=2))
    raise SystemExit(0 if result['complete'] else 1)


if __name__ == '__main__':
    main()
