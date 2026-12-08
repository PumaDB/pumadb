#!/usr/bin/env python3
"""Keep the complete M19.7/.8 source and guard population visible.

Passing an admitted subset never closes an unreviewed source. Completion also
requires an explicit full-source/guard review and complete validation evidence.
"""
import argparse
import collections
import hashlib
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
STATE = ROOT / 'tests/PumaDB.SqliteParityTests/UpstreamM19'
SOURCE = ROOT / 'vendor/sqlite/source'
REQUIRED_HELPERS = {
    'test/fts3_common.tcl', 'ext/fts5/test/fts5_common.tcl', 'test/genesis.tcl',
    'test/tester.tcl', 'test/malloc_common.tcl', 'test/lock_common.tcl',
    'test/bc_common.tcl', 'test/permutations.test',
    'ext/fts3/unicode/parseunicode.tcl', 'ext/fts3/unicode/UnicodeData.txt',
    'ext/fts3/unicode/CaseFolding.txt',
}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def candidates(root):
    result = {p.relative_to(root).as_posix() for pattern in
              ('test/fts3*.test', 'test/fts4*.test', 'ext/fts5/test/*.test')
              for p in root.glob(pattern)}
    result.update(('test/e_fts3.test', 'test/fts-9fd058691.test'))
    return result


def guards(text):
    # These markers supplement, rather than replace, the whole-source review.
    # Include disabled literal branches and native grammar switches as well as
    # feature gates, so default control flow cannot silently hide them.
    pattern = re.compile(r'\bifcapable\b|\breturn_if_no_fts[35]\b|'
        r'\bsqlite_fts3_enable_parentheses\b|\bsqlite_options\b|\bbc_find_binaries\b|'
        r'^\s*if\s+\{?[01]\}?\s*\{|\bfts3_unicode_path\b|'
        r'^\s*if\s+\{[^\n]*(?:tcl_platform\((?:byteOrder|wordSize)\)|SQLITE_MAX_LENGTH)')
    return [dict(line=i, text=line.strip()) for i, line in enumerate(text.splitlines(), 1)
            if not line.lstrip().startswith('#') and pattern.search(line)]


def reconcile(expected, reviews, evidence, require_complete=False):
    by_path = {}
    for item in reviews:
        path = item['path']
        require(path in expected, 'FTS review outside source population: ' + path)
        require(path not in by_path, 'Duplicate FTS review: ' + path)
        require(bool(item.get('review', '').strip()), 'Missing whole-source review: ' + path)
        require(item.get('milestone') == ('M19.8' if path.startswith('ext/fts5/') else 'M19.7'),
                'FTS source routed out of its current milestone: ' + path)
        status = item['status']
        require(status in ('open', 'reviewed', 'excluded-profile', 'driver'),
                'Unknown FTS review disposition: ' + path)
        if status != 'open':
            require('remaining' in item and item['remaining'] == [], 'Unresolved FTS remainder: ' + path)
            decisions = item.get('guardReviews', [])
            require([(g['line'], g['text']) for g in decisions] ==
                    [(g['line'], g['text']) for g in item['guards']], 'Unreviewed FTS guard: ' + path)
            for guard in decisions:
                require(guard.get('reason') and guard.get('disposition') in
                        ('retained', 'excluded-profile', 'fixture', 'unreachable-comment'),
                        'Invalid FTS guard decision: ' + path)
            if status == 'reviewed':
                owners = item.get('owners', [])
                require(owners and set(owners).issubset(evidence.get(path, [])), 'Missing FTS owner: ' + path)
                validation = item.get('validation', {})
                require(validation.get('complete') is True and validation.get('failed') == 0 and
                        validation.get('qualified') is True and not validation.get('until') and
                        validation.get('assertions', 0) > 0 and validation.get('receipt') and
                        validation.get('receiptSha256'), 'Unqualified FTS source: ' + path)
            elif status == 'excluded-profile':
                features=item.get('excludedFeatures', [])
                require(not features or features == ['shared-cache'], 'Unreviewed FTS feature exclusion: ' + path)
                require((item.get('excludedCompileOptions') or features) and item.get('retainedAssertions') == [],
                        'FTS profile exclusion hides retained work: ' + path)
            else:
                require(item.get('children') and set(item['children']).issubset(expected - {path}),
                        'FTS driver lost its child population: ' + path)
        by_path[path] = item
    require(set(by_path) == expected, 'Unaccounted FTS sources: ' + ', '.join(sorted(expected - set(by_path))))
    if require_complete:
        require(all(item['status'] != 'open' for item in reviews), 'FTS whole-source reviews remain open')
    return by_path


def qualified_original(path, validation, receipt, owner, execution):
    require(not receipt.get('until') and receipt.get('admitted') is True,
            'FTS qualification did not admit its population: ' + path)
    qualified = [item for item in receipt.get('qualified', []) if item['path'] == path]
    require(len(qualified) == 1 and qualified[0]['assertions'] == validation['assertions'] == len(owner['cases']),
            'FTS qualification lost original assertions: ' + path)
    require(receipt['sourceReport'] == owner['executionReport'] and
            receipt['sourceReportSha256'] == owner['executionReportSha256'] and
            receipt['engineSha256'] == owner['engineSha256'], 'Stale FTS qualification owner: ' + path)
    require(execution.get('completed') and not execution.get('until'), 'Incomplete FTS execution: ' + path)
    runs = [run for run in execution['runs'] if run['path'] == path]
    require(len(runs) == 1, 'Missing or duplicate FTS execution source: ' + path)
    backends = runs[0]['backends']
    require(sorted(b['backend'] for b in backends) == ['native', 'puma'], 'Unpaired FTS execution: ' + path)
    for backend in backends:
        require(backend['complete'] and backend['exitCode'] == 0 and not any(backend.get(key)
                for key in ('failed', 'unsupported', 'limit', 'protocolError')) and
                backend['passed'] + backend.get('excluded', 0) == validation['assertions'],
                'Incomplete FTS backend population: ' + path)


def require_known_retained(review, owners):
    """An optional grammar switch cannot erase proven shared assertions."""
    required = review.get('requiredRetainedAssertions', [])
    if not required:
        return
    keys = [(c['id'], c['occurrence']) for c in required]
    require(len(keys) == len(set(keys)), 'Duplicate required FTS assertion: ' + review['path'])
    require(review['status'] in ('open', 'reviewed'),
            'Known retained FTS assertions cannot be excluded by profile: ' + review['path'])
    if review['status'] == 'reviewed':
        retained = {(c['id'], c['occurrence']) for owner in owners
                    for c in owner.get('cases', []) if c.get('disposition') != 'excluded'}
        require(set(keys).issubset(retained),
                'Completed FTS review lost known retained assertions: ' + review['path'])


def qualified_manual(path, validation, receipt, owner, execution):
    from admission import digest_object
    require(receipt.get('kind') == 'manual-qualification' and not receipt.get('pending'),
            'Unqualified FTS manual receipt: ' + path)
    found = [q for q in receipt.get('qualified', []) if q['path'] == path]
    require(len(found) == 1, 'Missing FTS manual qualification: ' + path)
    q = found[0]
    if path in ('test/fts3expr2.test','test/fts3expr3.test'):
        from fts_expression_ports import CONTRACT, contracts, source as expression_source
        from admission import sha, sha_text
        contracts()
        require(q.get('contractFiles') == {CONTRACT.relative_to(ROOT).as_posix():sha(CONTRACT)},
                'Missing expression input/golden provenance')
        expected, _, _ = expression_source(Path(path).stem, (ROOT/'vendor/sqlite/source'/path).read_text())
        require(owner['modernSourceSha256'] == sha_text(expected), 'Unreviewed expression patch/golden')
    if path in ('test/fts3corrupt4.test','ext/fts5/test/fts5corrupt3.test','ext/fts5/test/fts5corrupt5.test'):
        contracts=q.get('contractFiles',{})
        expected={(STATE/f).relative_to(ROOT).as_posix() for f in ('fts-corruption-cases.json','fts-native-images/fts5corrupt3.json')}
        if path=='ext/fts5/test/fts5corrupt3.test':
            expected.add((STATE/'fts-native-images/fts5corrupt3-31.1.json').relative_to(ROOT).as_posix())
        require(set(contracts)==expected, 'Missing corruption contract provenance: '+path)
        for file,digest in contracts.items():
            require(hashlib.sha256((ROOT/file).read_bytes()).hexdigest()==digest, 'Corruption contract drift: '+path)
        if path=='ext/fts5/test/fts5corrupt3.test':
            from fts_corruption_cases import validate_reader_images, validate_blob_inputs
            validate_reader_images()
            validate_blob_inputs()
    require(q['ownerSha256'] == digest_object(owner) and
            q['retainedAssertions'] == validation['assertions'] == owner['retainedCount'] == len(owner['cases']) and
            q['originalAssertions'] == owner['originalCount'], 'FTS manual owner/population drift: ' + path)
    original = ROOT / q['originalEvents']
    require(hashlib.sha256(original.read_bytes()).hexdigest() == q['originalEventsSha256'],
            'FTS original native evidence drift: ' + path)
    require(execution.get('manualSchedules') and execution.get('completed') and not execution.get('until') and
            execution['engineSha256'] == receipt['engineSha256'], 'Incomplete FTS manual execution: ' + path)
    runs = [run for run in execution['runs'] if run['path'] == path]
    require(len(runs) == 2 and {r['durability'] for r in runs} == {'Normal', 'Full'} and
            sorted(q['modes'], key=lambda m:m['durability']) ==
            [dict(durability=mode, assertions=validation['assertions']) for mode in ('Full', 'Normal')],
            'Missing FTS WAL population: ' + path)
    for run in runs:
        require(run['sha256'] == owner['sourceSha256'] and
                run['modernSourceSha256'] == owner['modernSourceSha256'] and
                len(run['backends']) == 2 and sorted(b['backend'] for b in run['backends']) == ['native', 'puma'],
                'FTS manual source/backend drift: ' + path)
        for b in run['backends']:
            require(b['complete'] and b['exitCode'] == 0 and b['passed'] == b['executed'] == b['discovered'] == validation['assertions']
                    and not any(b.get(k) for k in ('failed', 'excluded', 'unsupported', 'limit', 'protocolError')),
                    'Incomplete FTS manual backend: ' + path)


def qualified_fault(path, validation, receipt):
    from qualify_fts_faults import validate
    require(receipt.get('kind') == 'fault-qualification' and not receipt.get('pending'),
            'Unqualified FTS fault receipt: ' + path)
    found = [q for q in receipt.get('qualified', []) if q['path'] == path]
    require(len(found) == 1, 'Missing FTS fault qualification: ' + path)
    execution_path = ROOT / receipt['sourceReport']
    require(hashlib.sha256(execution_path.read_bytes()).hexdigest() == receipt['sourceReportSha256'],
            'FTS fault execution receipt drift: ' + path)
    execution = json.loads(execution_path.read_text())
    require(execution['engineSha256'] == receipt['engineSha256'], 'FTS fault engine drift: ' + path)
    # Revalidate the independent native lane and every managed failure position,
    # including the final no-fault iteration. A passing prefix is insufficient.
    actual = validate(execution_path, path)
    require(actual == found[0] and actual['assertions'] == validation['assertions'],
            'FTS fault qualification population drift: ' + path)


def check(require_complete=False):
    read = lambda path: json.loads(path.read_text())
    ledger = read(STATE / 'fts-reviews.json')
    evidence = collections.defaultdict(list)
    populations = {}
    for name in ('admission', 'manual-equivalents', 'fts-fault-schedules'):
        for item in read(STATE / (name + '.json'))['files']:
            evidence[item['path']].append(name)
            populations[(item['path'], name)] = item
    expected = candidates(SOURCE)
    reviews = reconcile(expected, ledger['files'], evidence, require_complete)
    for path, item in reviews.items():
        raw = (SOURCE / path).read_bytes()
        require(hashlib.sha256(raw).hexdigest() == item['sha256'], 'FTS source hash drift: ' + path)
        require(len(raw.splitlines()) == item['lines'], 'FTS source boundary drift: ' + path)
        require(guards(raw.decode()) == item['guards'], 'FTS guard population drift: ' + path)
        for name in evidence.get(path, []):
            owner = populations[(path, name)]
            require(owner['sourceSha256'] == item['sha256'], 'FTS owner source drift: ' + path)
            if name != 'fts-fault-schedules':
                require(owner['cases'], 'FTS owner has no original assertions: ' + path)
        require_known_retained(item, [populations[(path, name)] for name in evidence.get(path, [])])
        if item['status'] == 'reviewed':
            v = item['validation']
            receipt = ROOT / v['receipt']
            require(receipt.is_file() and hashlib.sha256(receipt.read_bytes()).hexdigest() == v['receiptSha256'],
                    'FTS validation receipt drift: ' + path)
            if v.get('kind') == 'original-qualification':
                owner = populations[(path, 'admission')]
                execution_path = ROOT / owner['executionReport']
                require(hashlib.sha256(execution_path.read_bytes()).hexdigest() == owner['executionReportSha256'],
                        'FTS execution receipt drift: ' + path)
                qualified_original(path, v, read(receipt), owner, read(execution_path))
            elif v.get('kind') == 'manual-qualification':
                proof = read(receipt)
                execution_path = ROOT / proof['sourceReport']
                require(hashlib.sha256(execution_path.read_bytes()).hexdigest() == proof['sourceReportSha256'],
                        'FTS manual execution receipt drift: ' + path)
                qualified_manual(path, v, proof, populations[(path, 'manual-equivalents')], read(execution_path))
            elif v.get('kind') == 'fault-qualification':
                qualified_fault(path, v, read(receipt))
            else:
                require(False, 'Unimplemented FTS completion evidence kind: ' + path)
    helper_names = set()
    for helper in ledger['helpers']:
        path = helper['path']
        require(path not in helper_names, 'Duplicate FTS helper: ' + path)
        helper_names.add(path)
        require(hashlib.sha256((SOURCE / path).read_bytes()).hexdigest() == helper['sha256'], 'FTS helper drift: ' + path)
    require(REQUIRED_HELPERS.issubset(helper_names),
            'Missing FTS helper or document generator')
    return dict(sources=len(expected), statuses=dict(collections.Counter(x['status'] for x in reviews.values())),
        owners={name: sum(name in evidence.get(path, []) for path in expected)
                for name in ('admission', 'manual-equivalents', 'fts-fault-schedules')},
        unregistered=sorted(path for path in expected if not evidence.get(path)),
        note='Registration and passing goldens alone do not close a source or guarded branch.')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--require-complete', action='store_true')
    parser.add_argument('--output')
    args = parser.parse_args()
    result = check(args.require_complete)
    text = json.dumps(result, indent=2) + '\n'
    if args.output:
        output = ROOT / args.output
        require(not output.exists(), 'Preserve the previous FTS audit')
        output.write_text(text)
    print(text, end='')
