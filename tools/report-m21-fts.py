#!/usr/bin/env python3
"""Verify M21.6–8 evidence without replacing unfavorable primary measurements."""
import hashlib
import importlib.util
import json
from pathlib import Path
import re
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
RESULTS = ROOT / 'benchmarks/results'
INPUTS = {}
IDENTITY = ('module', 'workload', 'phase', 'durability', 'transactionProfile',
            'managedInput', 'materializesFullManagedSql', 'reference',
            'checkpointInclusive', 'dataset', 'operation', 'byteOrder')


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read(name):
    path = RESULTS / name
    INPUTS[str(path.relative_to(ROOT))] = sha(path)
    return json.loads(path.read_text())


def verify_file(path, digest):
    assert sha(ROOT / path) == digest, path


def manifest(name):
    value = read(name)
    assert value.get('completedUtc') or value.get('complete'), name
    for run in value['runs']:
        if 'path' in run:
            verify_file(run['path'], run['sha256'])
        reports = run.get('reports', [])
        if isinstance(reports, dict):
            for path, digest in reports.items():
                verify_file(path, digest)
        else:
            for report in reports:
                verify_file(report['path'], report['sha256'])
        for field in ('counts', 'phases'):
            if field in run:
                verify_file(run[field], run[field + 'Sha256'])
    return value


def summary(prefix):
    value = read(prefix + '-summary.json')
    verify_file(value['manifest'], value['manifestSha256'])
    manifest(Path(value['manifest']).name)
    return value


def flagged(row):
    return min(row['managedChangePercent']) > 5 or min(row['slowdownChangePercent']) > 5


def key(row):
    return row['family'], row['scenario']


def compact(row):
    return {k: row[k] for k in ('family', 'scenario', 'baselineSlowdown', 'slowdown',
                               'managedChangePercent', 'slowdownChangePercent')}


def main():
    spec = importlib.util.spec_from_file_location('paired', ROOT / 'tools/run-m15-foundations.py')
    paired = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(paired)
    before = paired.validate(ROOT / 'artifacts/performance/m21-execution-json-final')
    current = paired.validate(ROOT / 'artifacts/performance/m21-fts-r5')
    for path, digest in current['sourceFiles'].items():
        verify_file(path, digest)
    verify_file('src/PumaDB/bin/Release/net10.0/PumaDB.dll', current['engineSha256'])
    changed = [p for p, digest in current['sourceFiles'].items() if before['sourceFiles'].get(p) != digest]
    assert len(changed) == 6 and all(p.startswith('src/PumaDB/Extensions/Fts') for p in changed)

    primary = summary('m21-fts-full')
    repeat = summary('m21-fts-review')
    codec = summary('m21-fts-codec-confirm')
    noop = summary('m21-fts-codec-identical')
    codegen = manifest('m21-fts-codegen-codegen.json')
    assert len(codegen['runs']) == 2
    listings = {}
    for run in codegen['runs']:
        verify_file(run['log'], run['logSha256'])
        listings[run['role']] = (ROOT / run['log']).read_text().splitlines()
    assert len(listings['baseline']) == len(listings['current'])
    literal_differences = []
    literal = re.compile(r'(\s+mov[zk]\s+\w+, #)0x[0-9A-Fa-f]+')
    for number, (old, new) in enumerate(zip(listings['baseline'], listings['current']),1):
        if old != new:
            assert literal.sub(r'\g<1><literal>',old) == literal.sub(r'\g<1><literal>',new), number
            literal_differences.append(dict(line=number,before=old,after=new))
    ledger = read('m21-foundation-ledger.json')
    identity = lambda r: (r['family'], r['scenario'])
    assert primary['scenarios'] == len(primary['measurements']) == 448 and not primary['unavailable']
    assert {identity(r) for r in primary['measurements']} == {identity(r) for r in ledger['measurements']}
    assert {(r['family'], *(r['identity'][field] for field in IDENTITY))
            for r in primary['measurements']} == {tuple(r['identity']) for r in ledger['measurements']}
    assert primary['baselineEngineSha256'] == before['engineSha256']
    assert primary['currentEngineSha256'] == current['engineSha256']
    follow = {key(r): r for r in repeat['measurements']}
    codecs = {key(r): r for r in codec['measurements']}
    isolated = {}
    for prefix in ('m21-fts-lookup-review', 'm21-fts-lookup-noop', 'm21-fts-desc-isolated',
                   'm21-fts-backup-isolated'):
        manifest(prefix + '-manifest.json')
        review = read(prefix + '-review.json')
        isolated[prefix] = review
    lookup = {r['scenario']: r for r in isolated['m21-fts-lookup-review']['rows']}
    flags = []
    for row in primary['measurements']:
        if not flagged(row):
            continue
        if row['family'] == 'fts-lookup':
            later = lookup[row['scenario']]
            last = isolated['m21-fts-desc-isolated']['rows'][0] if later['repeated5PercentFlag'] else None
            assert not (last or later)['repeated5PercentFlag'], row['scenario']
            reason = 'Original workload follow-up has no repeated flag; keep the primary result and intermediate flags.'
        else:
            later = compact(follow[key(row)])
            last = compact(codecs[key(row)]) if row['family'].startswith('m1-') else None
            reason = ('Unchanged primitive source and no FTS calls. Preserve the original, confirmation and identical-binary results; no codec speedup is attributed to this change.'
                      if last else 'The repeated primary flag did not reproduce in the complete original-family repeat.')
            if not last:
                assert not flagged(follow[key(row)]), key(row)
        flags.append(dict(primary=compact(row),followup=later,confirmation=last,disposition=reason))

    movements = {'gained': [], 'lost': []}
    for threshold in (1., 1.2, 1.6, 2., 5.):
        label = f'below{threshold}x'
        assert primary['thresholdCounts'][label] == sum(max(r['slowdown']) < threshold for r in primary['measurements'])
        assert primary['baselineThresholdCounts'][label] == sum(max(r['baselineSlowdown']) < threshold for r in primary['measurements'])
        for row in primary['measurements']:
            old, new = max(row['baselineSlowdown']) < threshold, max(row['slowdown']) < threshold
            if old != new:
                movements['gained' if new else 'lost'].append(dict(threshold=threshold,measurement=compact(row)))

    controls = {}
    sql_repeat = read('m21-fts-common-sql-review-review.json')
    manifest('m21-fts-common-sql-review-manifest.json')
    assert not any(r['repeated5PercentFlag'] for r in sql_repeat['rows'])
    for runtime in ('untiered', 'default'):
        engine = read(f'm21-fts-common-{runtime}-review.json')
        manifest(f'm21-fts-common-{runtime}-manifest.json')
        provider = manifest(f'm21-fts-provider-{runtime}-manifest.json')
        assert len(engine['rows']) == 28 and len(provider['rows']) == 13
        engine_flags = [r for r in engine['rows'] if r['repeated5PercentFlag']]
        assert {r['scenario'] for r in engine_flags} <= {'batched_insert / NORMAL'}
        controls[runtime] = dict(engineRows=engine['rows'],providerRows=provider['rows'],
            followup='m21-fts-common-sql-review-review.json' if engine_flags else None)
    controls['providerDefaultRepeat'] = manifest('m21-fts-provider-default-review-manifest.json')['rows']
    controls['providerDefaultIdentical'] = manifest('m21-fts-provider-default-identical-manifest.json')['rows']

    lifecycle = {}
    for runtime in ('untiered', 'default'):
        data = summary(f'm21-fts-lifecycle-v3-{runtime}')
        assert data['scenarios'] == 44
        lifecycle[runtime] = dict(measurements=data['measurements'],flags=[compact(r) for r in data['measurements'] if flagged(r)])
    completion = manifest('m21-fts-completion-manifest.json')
    assert len(completion['runs']) == 8
    geometry = {}
    for run in completion['runs']:
        data = json.loads((ROOT / run['path']).read_text())
        for row in data['measurements']:
            checksums = {sample[engine]['Checksum'] for sample in row['samples'] for engine in ('native','managed')}
            assert len(checksums) == 1
            if run['family'] == 'merge':
                observations = {(sample[engine]['OutputLeaves'],sample[engine]['OutputBytes'],len(sample[engine]['Steps']))
                                for sample in row['samples'] for engine in ('native','managed')}
                assert len(observations) == 1
                observed = next(iter(observations))
                assert geometry.setdefault(row['workload'],observed) == observed
    ownership = manifest('m21-fts-ownership-final-manifest.json')
    assert len(ownership['runs']) == 2
    budgets = manifest('m21-fts-budgets-final-manifest.json')
    assert len(budgets['runs']) == 38 and not budgets['timingIsAcceptance']
    assert budgets['sourceEngineSha256'] == current['engineSha256']
    for run in budgets['runs']:
        data = json.loads((ROOT / run['path']).read_text())
        last = data['samples'][-1]
        assert last['stage'] == 'disposed' and last['cacheChargeBytes'] == last['nativeAllocatorBytes'] == 0
        assert last['admittedPostingArrayPayloadBytes'] == 0
        for sample in data['samples']:
            if sample['stage'] == 'borrower-reset':
                assert sample['borrowers'] == 0
    work = manifest('m21-fts-work-final-manifest.json')
    assert len(work['runs']) == 54 and not work['timingIsAcceptance']
    assert work['sourceEngineSha256'] == current['engineSha256']
    read_cases = set()
    for run in work['runs']:
        if run['name'] in ('writes', 'fts4-merge', 'fts5-merge'):
            continue
        data = json.loads((ROOT / run['path']).read_text())
        for row in data['measurements']:
            read_cases.add((row.get('module', 'fts5-lookup'), row['workload']))
    assert len(read_cases) == 62
    work_lines = ['# M21.6–M21.8 instrumented FTS attribution', '',
        'These are process totals including setup, warmups and cleanup. Inclusive phase clocks overlap and perturb execution; they are not CPU percentages or acceptance times. All 49 original lookup identities run separately, and all 13 original FTS4/5 extension reads run in two module groups. The [manifest](../../benchmarks/results/m21-fts-work-final-manifest.json) retains every driver, engine, source and raw-report hash.', '',
        '| Process | Leaf advances | Key comparisons | Doclist-index probes | Validated position B | Packed graph expansions | Content reads |',
        '| --- | ---: | ---: | ---: | ---: | ---: | ---: |']
    for run in work['runs']:
        counts = json.loads((ROOT / run['counts']).read_text())['counters']
        fields = ['FtsShortLeafAdvances', 'KeyComparisons', 'FtsDoclistIndexProbes',
                  'FtsValidatedPositionBytes', 'FtsPackedExpansions', 'FtsContentReads']
        work_lines.append('| ' + run['name'] + ' | ' + ' | '.join(f'{counts.get(f,0):,}' for f in fields) + ' |')
    work_lines += ['', '## Original read ratios', '',
        'Both observations remain separate. This table is the 62-case subset of the unchanged 448 population, not the additional cached-phrase/repeated-prefix lifecycle companions.', '',
        '| Original identity | Before slowdown | Current slowdown | Managed-time change |',
        '| --- | ---: | ---: | ---: |']
    fts_ids = {(r['family'],r['scenario']) for r in ledger['measurements'] if r['group']=='FTS reads'}
    assert len(fts_ids) == 62
    for row in primary['measurements']:
        if key(row) in fts_ids:
            ratios = lambda xs:' / '.join(f'{x:.4f}×' for x in xs)
            changes = ' / '.join(f'{x:+.1f}%' for x in row['managedChangePercent'])
            work_lines.append(f"| {row['family']} / {row['scenario']} | {ratios(row['baselineSlowdown'])} | {ratios(row['slowdown'])} | {changes} |")
    (ROOT/'docs/performance/performance-m21-fts-attribution.md').write_text('\n'.join(work_lines)+'\n')
    prototype = read('m21-fts-pending-prototype.json')
    assert len(prototype['rows']) == 40

    tests = []
    ns = {'t': 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010'}
    folder = ROOT / 'artifacts/test-results/m21-fts'
    launches = json.loads((folder / 'validation-launches.json').read_text())
    assert min(launches['diskFreeFractions']) >= .2
    for label, project, config in [('release','PumaDB.Tests','Release'),('debug','PumaDB.Tests','Debug'),
                                   ('parity','PumaDB.SqliteParityTests','Release'),('provider','PumaDB.Data.Sqlite.Tests','Release')]:
        path = folder / f'm21-fts-{label}.trx'
        xml = ET.parse(path).getroot()
        counters = xml.find('.//t:Counters',ns).attrib
        assert int(counters['failed']) == 0 and int(counters['passed']) > 0
        output = ROOT / f'tests/{project}/bin/{config}/net10.0'
        engine = sha(output / 'PumaDB.dll')
        if config == 'Release':
            assert engine == current['engineSha256']
        tests.append(dict(label=label,path=str(path.relative_to(ROOT)),sha256=sha(path),counters=counters,
            engineSha256=engine,testAssemblySha256=sha(output / (project+'.dll')),
            notPassed=[dict(name=r.attrib['testName'],outcome=r.attrib['outcome'])
                       for r in xml.findall('.//t:UnitTestResult',ns) if r.attrib['outcome']!='Passed']))

    report = dict(kind='m21-fts-qualification',sourceEngineSha256=current['engineSha256'],
        baselineEngineSha256=before['engineSha256'],sourceFiles=current['sourceFiles'],changedEngineFiles=changed,
        originalScenarios=448,baselineCounts=primary['baselineThresholdCounts'],currentCounts=primary['thresholdCounts'],
        primaryFlags=flags,thresholdMovements=movements,followupFlags=[compact(r) for r in repeat['measurements'] if flagged(r)],
        codecConfirmationFlags=[compact(r) for r in codec['measurements'] if flagged(r)],
        identicalCodecFlags=[compact(r) for r in noop['measurements'] if flagged(r)],
        generatedCode=dict(receipt='m21-fts-codegen-codegen.json',literalDifferences=literal_differences,
            limitation='Full listings have matching instruction structure apart from movz/movk literals (process addresses/stack cookies). Strict ARM64 footer validation is inconclusive for the two loop listings, so this is not a complete machine-code equivalence or size proof. Disassembly timings are not acceptance.'),
        isolatedControls=isolated,commonControls=controls,lifecycle=lifecycle,
        attributedReadCases=sorted(read_cases),budgetHistories=len(budgets['runs']),tests=tests,
        verifiedFts5MergeGeometry=geometry,
        minimumTestDiskFreePercent=100*min(launches['diskFreeFractions']),
        providerReviewLedgerSha256=sha(ROOT/'tests/PumaDB.Data.Sqlite.Tests/Reference/engine-changes-m20-features.json'),
        inputReceipts=INPUTS,
        remainingGoals=dict(below1_2=241-primary['thresholdCounts']['below1.2x'],below1_6=361-primary['thresholdCounts']['below1.6x']),
        limitations='macOS only. Both unrounded ratios must pass each cumulative threshold. Follow-ups never replace primary counts. Instrumented phases overlap and include setup; forced-GC/first-use budget timings are diagnostic. Prototype comparisons are packed/graph, not SQLite. Rejected pending integration and intra-term continuation are not implemented.')
    (RESULTS/'m21-fts-qualification.json').write_text(json.dumps(report,indent=2)+'\n')
    lines=['# M21.6–M21.8 regression and threshold review','',
        'The original 448-case results are retained unchanged. Follow-ups diagnose flags; they do not restore lost threshold passes. See the [verified receipt](../../benchmarks/results/m21-fts-qualification.json) for all raw hashes, later flags, controls and tests.','',
        '| Original repeated flag | Managed-time change | Follow-up |','| --- | ---: | --- |']
    fmt=lambda xs:' / '.join(f'{x:+.1f}%' for x in xs)
    ratio=lambda xs:' / '.join(f'{x:.4f}×' for x in xs)
    for record in flags:
        row=record['primary']
        lines.append(f"| {row['family']} / {row['scenario']} | {fmt(row['managedChangePercent'])} | {record['disposition']} |")
    for label in ('lost','gained'):
        lines += ['',f'## {label.title()} primary threshold passes','',
                  '| Threshold | Identity | Before → after (two ratios) |','| --- | --- | --- |']
        for item in movements[label]:
            row=item['measurement']
            lines.append(f"| <{item['threshold']:g}× | {row['family']} / {row['scenario']} | {ratio(row['baselineSlowdown'])} → {ratio(row['slowdown'])} |")
    lines += ['', 'Later codec, backup, merge and provider flags remain in the receipt and are discussed in the [implementation report](performance-m21-fts.md). No numerical result is silently waived or replaced.','']
    (ROOT/'docs/performance/performance-m21-fts-review.md').write_text('\n'.join(lines))
    print(json.dumps(dict(counts=report['currentCounts'],primaryFlags=len(flags),
                         tests=[(r['label'],r['counters']['passed']) for r in tests]),indent=2))


if __name__ == '__main__':
    main()
