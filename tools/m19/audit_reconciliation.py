#!/usr/bin/env python3
"""Reconcile actual NUnit discovery, new executions, and literal historical IDs."""
import argparse
from collections import Counter
import json
from pathlib import Path
import xml.etree.ElementTree as ET
from admission import ROOT, STATE, sha
from audit_execution import expected_owners, NS

CLASSES = ('M19BindingSourceTests', 'M19CompanionContractTests', 'M19JniFtsTests', 'M19KeyValueWorkloadTests',
    'M19PermutationTests', 'M19PublicPrimitiveWorkloadTests', 'M19RemainingSourceTests',
    'M19RemainingTicketTests')


def executions(path):
    found = {}
    for _, element in ET.iterparse(path, events=('end',)):
        if element.tag == NS + 'UnitTestResult':
            name = element.get('testName')
            assert name not in found, ('Duplicate execution', name)
            assert element.get('outcome') == 'Passed', (name, element.get('outcome'))
            found[name] = element.get('outcome')
            element.clear()
    assert found, 'Empty execution report'
    return found


def discover(path):
    summary = json.loads(Path(str(path) + '.summary.json').read_text())
    assert summary['complete'] and not summary['invalid']
    assert sha(path) == summary['outputSha256']
    assert sha(Path(summary['assembly'])) == summary['assemblySha256']
    names = Counter(); new = set(); orchestration = set(); count = 0; adapter = 0
    for line in path.open():
        item = json.loads(line); names[item['name']] += 1; count += 1
        assert item['state'] != 'NotRunnable', item
        if item['fullName'].startswith('PumaDB.SqliteParityTests.M19TclAdapterTests.'): adapter += 1
        if any(item['fullName'].startswith('PumaDB.SqliteParityTests.' + name + '.') for name in CLASSES + ('M19TclAdapterTests',)):
            assert item['name'] not in new, ('Duplicate new owner', item['name'])
            new.add(item['name'])
        if item['fullName'].startswith('PumaDB.SqliteParityTests.M19OrchestrationTests.'):
            assert item['name'] not in orchestration
            orchestration.add(item['name'])
    assert count == summary['tests']
    expected = expected_owners(json.loads((STATE / 'admission.json').read_text()),
        json.loads((STATE / 'manual-equivalents.json').read_text()))
    missing = [name for name in expected if names[name] != 1]
    assert not missing, ('Missing/duplicate original parameter owners', missing[:20], len(missing))
    orphaned = [name for name in names if name.startswith(('M19Source[', 'M19Equivalent[', 'SQLiteM19')) and name not in expected]
    assert not orphaned, ('Unowned discovered source case', orphaned[:20])
    summary['affectedAdapterTests'] = adapter
    return summary, names, expected, new, orchestration


def audit(discovery, debug, release, orchestration, literal):
    summary, names, expected, new, campaigns = discover(discovery)
    assert new and campaigns
    for configuration, path in [('Debug', debug), ('Release', release)]:
        observed = set(executions(path))
        assert observed == new, (configuration, sorted(new - observed), sorted(observed - new))
    assert set(executions(orchestration)) == campaigns
    admission = json.loads((STATE / 'admission.json').read_text())
    selected = {case['managedTest'] for source in admission['files']
        if Path(source['path']).stem in ('fts5aj', 'fts5phrase', 'fts5prefix') for case in source['cases']}
    # The same filter also executes 45 earlier individual ports. Account for
    # those through their own ledger, without confusing them with the complete
    # source owners or accepting arbitrary extra executions.
    earlier_path = STATE.parent / 'Upstream/cases.json'
    earlier = {case['managedTest'] for case in json.loads(earlier_path.read_text())['cases']
        if Path(case['upstreamPath']).stem in ('fts5aj', 'fts5phrase', 'fts5prefix')}
    assert not selected.intersection(earlier), 'Duplicate source/individual owner'
    selected.update(earlier)
    observed = set(executions(literal))
    assert observed == selected, ('Literal execution mismatch', sorted(selected - observed), sorted(observed - selected))
    assert all(names[name] == 1 for name in selected), 'Missing/duplicate literal discovered owner'
    mapping_path = ROOT / 'artifacts/m19-feature-verification/execution-name-aliases-022.json'
    mapping = json.loads(mapping_path.read_text())['aliases']
    assert len(mapping) == 17
    for row in mapping:
        assert row['ledgerName'] in selected and names[row['ledgerName']] == 1
        assert row['reportedName'] not in names, 'Historical expanded name still discovered'
    paths = [discovery, Path(str(discovery) + '.summary.json'), debug, release, orchestration,
        literal, mapping_path, STATE / 'admission.json', STATE / 'manual-equivalents.json', earlier_path]
    return dict(complete=True, discoveredTests=summary['tests'], originalParameterOwners=len(expected),
        originalRetained=sum(value == 'Passed' for value in expected.values()),
        originalNamedExclusions=sum(value == 'NotExecuted' for value in expected.values()),
        newTestsPerBuild=len(new)-summary['affectedAdapterTests'], affectedAdapterTestsPerBuild=summary['affectedAdapterTests'],
        fullCompanionOwners=len(campaigns), literalSourceTests=len(selected),
        literalEarlierIndividualPorts=len(earlier),
        literalBraceIdentities=sum('{' in name for name in selected), correctedHistoricalNames=len(mapping),
        missing=[], duplicateOwners=[], orphanedOwners=[],
        inputs=[dict(path=str(path.relative_to(ROOT)), sha256=sha(path)) for path in paths],
        boundary='Discovery is not execution. Every source/manual parameter is discovered exactly once; historical native/managed traces are independently audited. New fast owners execute freshly in both builds; the 16 companion owners verify explicit complete frozen executions. All 497 selected literal-source tests execute freshly. M19.14 owns a fresh full-suite and cross-platform execution, not replaced by this reconciliation.')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    for argument in ('discovery', 'debug', 'release', 'orchestration', 'literal', 'output'):
        parser.add_argument('--' + argument, type=Path, required=True)
    args = parser.parse_args()
    result = audit(*(getattr(args, name).resolve() for name in
        ('discovery', 'debug', 'release', 'orchestration', 'literal')))
    args.output.write_text(json.dumps(result, indent=2) + '\n')
    print(json.dumps({key: value for key, value in result.items() if key != 'inputs'}, indent=2))
