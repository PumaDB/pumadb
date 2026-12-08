#!/usr/bin/env python3
"""Qualify a complete original and both independently executed FTS WAL ports."""
import argparse
import collections
import json
import re
from pathlib import Path

from admission import ROOT, STATE, digest_object, events, reconcile, require, sha, sha_text
import fts_contracts


def assertions(rows, *, allow_empty=False):
    require(rows and rows[-1]['kind'] == 'complete' and rows[-1]['status'] == 'passed',
            'Missing complete original execution')
    require(not any(e['kind'] in ('unsupported', 'source-error', 'transport-error') for e in rows),
            'Unsupported helper or original source error')
    counts, result, active = collections.Counter(), {}, None
    for e in rows:
        if e['kind'] == 'assertion-start':
            require(active is None, 'Nested original assertion')
            active = (e['id'], json.loads(e['detail']))
        elif e['kind'] == 'assertion-end':
            require(e['status'] == 'passed' and active == (e['id'], json.loads(e['detail'])),
                    'Failed or mismatched original assertion')
            counts[e['id']] += 1
            result[e['id'], counts[e['id']]] = active[1]
            active = None
    require(active is None and (result or allow_empty), 'Incomplete original population')
    return result


def original_source(owner, source):
    original = (ROOT / 'vendor/sqlite/source' / source).read_text()
    if 'nativePatches' not in owner:
        require('guardedOriginal' not in owner, 'Guard receipt without an activated source')
        return original
    # This is a specific retained branch, not permission to replace native
    # originals generally or to count a guard-produced empty run as coverage.
    require(source in ('test/fts3expr4.test','test/fts4merge3.test'), 'Unreviewed native FTS branch activation')
    from port_fts_schedules import basic_icu_source, current_interop_source, patches
    activated = (basic_icu_source if source=='test/fts3expr4.test' else current_interop_source)(original)
    require(owner['nativePatches'] == patches(original, activated) and
            owner['nativeSourceSha256'] == sha_text(activated), 'Activated native source drift')
    guard = owner['guardedOriginal']
    profile='default-without-ICU' if source=='test/fts3expr4.test' else 'without-historical-binaries'
    require(guard['profile'] == profile and guard['assertions'] == 0,
            'Unexpected guarded native profile')
    path = ROOT / guard['events']
    require(sha(path) == guard['eventsSha256'] and
            sha(path.parent / Path(source).name) == owner['sourceSha256'], 'Unmodified guard evidence drift')
    require(not assertions(events(path), allow_empty=True), 'Guarded original unexpectedly has assertions')
    expected=([('fts3expr4-'+s,1) for s in ('3.1','3.3','3.4','3.5','3.6','3.7','3.8')]+[('fts3expr4-3.8',2)]
        if source=='test/fts3expr4.test' else
        [('fts4merge3-1.1 (this takes around 12 seconds)',1)]+
        [('fts4merge3-1.'+str(i),1) for i in range(2,6)]+
        [(f'fts4merge3-1.6.{i}.{j}',1) for i in range(10) for j in (1,2)]+
        [('fts4merge3-1.'+str(i),1) for i in range(7,16)])
    require([(c['id'],c['occurrence']) for c in owner['cases']] == expected and
            owner['originalCount'] == owner['retainedCount'] == len(expected) and not owner['excluded'],
            'Missing or additional hidden original assertion')
    return activated


def population(owner, original, modern):
    expected = {(c['id'], c['occurrence']): c for c in owner['cases']}
    original_expected={}
    for identity,case in expected.items():
        original_id=case.get('originalId',identity[0])
        if 'originalId' in case:
            require(owner['path']=='ext/fts5/test/fts5ah.test' and
                re.fullmatch(r'fts5ah-(full|col|none)-1\.7\.(?:[1-9]|10)\.(asc|desc)\.\(n=\d+ ret=\d+\)',original_id) and
                re.sub(r'\(n=\d+ ret=(\d+)\)',r'(ret=\1)',original_id)==identity[0],
                'Unreviewed original identity mapping')
        key=(original_id,identity[1])
        require(key not in original_expected,'Duplicate mapped original identity')
        original_expected[key]=case
    excluded = {(c['id'], c['occurrence']) for c in owner['excluded']}
    require(len(expected) == len(owner['cases']) == owner['retainedCount'] and
            len(excluded) == len(owner['excluded']) and not expected.keys() & excluded,
            'Duplicate or conflicting retained/excluded owner')
    require(len(original) == owner['originalCount'] and
            original.keys() == original_expected.keys() | excluded and modern.keys() == expected.keys(),
            'Missing or extra original/retained assertion occurrence')
    for identity, case in expected.items():
        prior=(case.get('originalId',identity[0]),identity[1])
        for actual, prefix in ((original[prior], 'original'), (modern[identity], 'modern')):
            command = 'commandSha256' if prefix == 'original' else 'modernCommandSha256'
            require(sha_text(actual['command']) == case[command] and
                    actual['expected'] == case[prefix + 'Expected'],
                    'Source-bound assertion body or golden drift: ' + str(identity))


def validate(report_path, original_events, source):
    report = json.loads(report_path.read_text())
    require(report.get('manualSchedules') and report['completed'] and not report.get('until'),
            'Incomplete or non-manual FTS schedule report')
    owner = next(x for x in json.loads((STATE / 'manual-equivalents.json').read_text())['files']
                 if x['path'] == source and x['owner'].endswith('/M19FtsScheduleTests.cs'))
    require(sha(ROOT / 'vendor/sqlite/source' / source) == owner['sourceSha256'], 'Original source drift')
    # The original capture must include the exact unmodified source beside its
    # events, rather than a passing native execution of the modern port.
    require(sha(original_events.parent / Path(source).name) == sha_text(original_source(owner, source)),
            'Original native evidence used a modified source')
    if source == 'ext/fts5/test/fts5corrupt3.test':
        from fts_corruption_cases import validate_reader_images, validate_blob_inputs
        validate_reader_images()
        validate_blob_inputs()
    original_rows = events(original_events)
    if source == 'test/fts3atoken2.test':
        from fts_native_contracts import tokenizer_pointer
        original_rows = tokenizer_pointer(original_rows)
    original = assertions(original_rows)
    runs = [r for r in report['runs'] if r['path'] == source]
    require(len(runs) == 2 and {r['durability'] for r in runs} == {'Normal', 'Full'},
            'Both unique WAL durability populations are required')
    harness = report_path.parent / 'harness'
    for name, digest in report['harnessFiles'].items():
        require(sha(harness / name) == digest, 'Frozen FTS harness drift: ' + name)
    require(sha(harness / 'worker/PumaDB.dll') == report['engineSha256'], 'Engine evidence drift')
    qualified = []
    for run in runs:
        require(run['sha256'] == owner['sourceSha256'] and
                run['modernSourceSha256'] == owner['modernSourceSha256'] and
                run['expectedAssertions'] == owner['retainedCount'], 'Retained source or population drift')
        lines = (ROOT / 'vendor/sqlite/source' / source).read_text().split('\n')
        for patch in reversed(owner['patches']):
            first, before = patch['startLine'] - 1, patch['old']
            require(lines[first:first + len(before)] == before, 'Source patch drift')
            lines[first:first + len(before)] = patch['replacement']
        modern = '\n'.join(lines)
        require(sha_text(modern) == owner['modernSourceSha256'], 'Patched source drift')
        executed = modern.replace('source $testdir/tester.tcl', 'source $testdir/tester.tcl\n'
                                  'db eval {PRAGMA synchronous=' + run['durability'].upper() + '}')
        require(sha_text(executed) == run['executionSourceSha256'], 'Durability source drift')
        backends = {b['backend']: b for b in run['backends']}
        require(len(run['backends']) == 2 and set(backends) == {'native', 'puma'}, 'Missing paired backend')
        parsed = {}
        for backend, b in backends.items():
            require(b['complete'] and b['exitCode'] == 0 and not any(b.get(k) for k in
                    ('failed', 'excluded', 'unsupported', 'limit', 'protocolError')) and
                    b['passed'] == b['executed'] == b['discovered'] == owner['retainedCount'],
                    'Incomplete or failed FTS backend: ' + backend)
            path = ROOT / b['events']
            require(sha(path) == b['eventsSha256'], 'Event receipt drift')
            parsed[backend] = events(path)
            population(owner, original, assertions(parsed[backend]))
        roots = tuple(str((ROOT / backends[b]['events']).parent) for b in ('native', 'puma'))
        compared = reconcile(fts_contracts.apply(parsed['native'], source, 'native'),
                             fts_contracts.apply(parsed['puma'], source, 'puma'),
                             fixture_roots=roots, source=source)
        require(len(compared) == owner['retainedCount'], 'Strict comparison lost retained assertions')
        qualified.append(dict(durability=run['durability'], assertions=len(compared)))
    contract_files = {}
    if source in ('test/fts3expr2.test','test/fts3expr3.test'):
        from fts_expression_ports import CONTRACT, contracts, source as expression_source
        contracts()
        expected, _, _ = expression_source(Path(source).stem, (ROOT/'vendor/sqlite/source'/source).read_text())
        require(owner['modernSourceSha256'] == sha_text(expected), 'Unreviewed expression patch/golden')
        contract_files[CONTRACT.relative_to(ROOT).as_posix()] = sha(CONTRACT)
    if source in ('test/fts3corrupt4.test','ext/fts5/test/fts5corrupt3.test','ext/fts5/test/fts5corrupt5.test'):
        for filename in ('fts-corruption-cases.json','fts-native-images/fts5corrupt3.json'):
            path = STATE / filename
            contract_files[path.relative_to(ROOT).as_posix()] = sha(path)
    if source == 'ext/fts5/test/fts5corrupt3.test':
        path = STATE/'fts-native-images/fts5corrupt3-31.1.json'
        contract_files[path.relative_to(ROOT).as_posix()] = sha(path)
    return dict(contractFiles=contract_files, path=source, ownerSha256=digest_object(owner), originalAssertions=len(original),
                retainedAssertions=owner['retainedCount'], modes=qualified,
                originalEvents=original_events.relative_to(ROOT).as_posix(),
                originalEventsSha256=sha(original_events))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--report', required=True)
    parser.add_argument('--original-events', required=True)
    parser.add_argument('--source', required=True)
    parser.add_argument('--output', required=True)
    args = parser.parse_args()
    output, report_path = ROOT / args.output, ROOT / args.report
    require(not output.exists(), 'Preserve earlier qualification receipts')
    report = json.loads(report_path.read_text())
    receipt = dict(kind='manual-qualification', sourceReport=args.report,
                   sourceReportSha256=sha(report_path), engineSha256=report['engineSha256'],
                   qualified=[], pending=[])
    try:
        receipt['qualified'].append(validate(report_path, ROOT / args.original_events, args.source))
    except (ValueError, AssertionError) as error:
        receipt['pending'].append(dict(path=args.source, reason=str(error)))
    output.write_text(json.dumps(receipt, indent=2) + '\n')
    print(json.dumps(receipt, indent=2))


if __name__ == '__main__':
    main()
