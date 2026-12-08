#!/usr/bin/env python3
"""Verify M21.9–10 evidence, retaining primary losses and all later flags."""
import hashlib
import importlib.util
import json
from pathlib import Path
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


def verify(path, digest):
    assert sha(ROOT / path) == digest, path


def manifest(name):
    value = read(name)
    assert value.get('completedUtc') or value.get('complete'), name
    if value.get('kind', '').startswith('m21-locality-') and 'configuration' in value:
        folder = ROOT / 'artifacts/performance' / value['configuration']['prefix']
        for path, digest in value.get('sourceFiles', {}).items():
            assert sha(folder / 'inputs' / path) == digest, path
        for engine in value.get('engines', {}).values():
            for path, digest in (engine['files'] | engine.get('modifiedSourceFiles', {})).items():
                assert sha(folder / path) == digest, path
    for run in value['runs']:
        if 'path' in run:
            verify(run['path'], run['sha256'])
        if 'report' in run:
            verify(run['report'], run['reportSha256'])
        outputs = run.get('reports', [])
        if isinstance(outputs, dict):
            for path, digest in outputs.items():
                verify(path, digest)
        else:
            for output in outputs:
                verify(output['path'], output['sha256'])
        if 'trace' in run:
            verify(run['trace'], run['traceSha256'])
        for companion in run.get('companions', []):
            verify(companion['path'], companion['sha256'])
    return value


def summary(prefix):
    value = read(prefix + '-summary.json')
    verify(value['manifest'], value['manifestSha256'])
    manifest(Path(value['manifest']).name)
    return value


def key(row):
    return row['family'], row['scenario']


def flagged(row):
    return min(row['managedChangePercent']) > 5 or min(row['slowdownChangePercent']) > 5


def compact(row):
    return {k: row[k] for k in ('family', 'scenario', 'baselineSlowdown', 'slowdown',
                               'managedChangePercent', 'slowdownChangePercent')}


def main():
    spec = importlib.util.spec_from_file_location('paired', ROOT / 'tools/run-m15-foundations.py')
    paired = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(paired)
    before = paired.validate(ROOT / 'artifacts/performance/m21-fts-r5')
    current = paired.validate(ROOT / 'artifacts/performance/m21-locality-final')
    for path, digest in current['sourceFiles'].items():
        verify(path, digest)
    verify('src/PumaDB/bin/Release/net10.0/PumaDB.dll', current['engineSha256'])
    changed = [p for p, digest in current['sourceFiles'].items() if before['sourceFiles'].get(p) != digest]
    assert set(changed) == {'src/PumaDB/Extensions/RtreeReadNodes.cs', 'src/PumaDB/Extensions/RtreeCursor.cs',
                           'src/PumaDB/Extensions/RtreeModule.cs', 'src/PumaDB/Storage/BtreePayload.cs'}
    primary = summary('m21-locality-full')
    ledger = read('m21-foundation-ledger.json')
    assert primary['scenarios'] == len(primary['measurements']) == 448 and not primary['unavailable']
    assert {key(r) for r in primary['measurements']} == {key(r) for r in ledger['measurements']}
    assert {(r['family'], *(r['identity'][f] for f in IDENTITY)) for r in primary['measurements']} == {
        tuple(r['identity']) for r in ledger['measurements']}
    assert primary['baselineEngineSha256'] == before['engineSha256']
    assert primary['currentEngineSha256'] == current['engineSha256']
    plan = read('m21-locality-review-plan.json')
    followups = {prefix: summary(prefix) for prefix in plan['summaries']}
    decisions = {(r['family'], r['scenario']): r for r in plan['primaryDecisions']}
    flags = []
    for row in primary['measurements']:
        if not flagged(row):
            continue
        evidence = [dict(prefix=prefix, measurement=compact(other)) for prefix, data in followups.items()
                    for other in data['measurements'] if key(other) == key(row)]
        assert key(row) in decisions, 'Review required: ' + str(key(row))
        assert evidence, 'No confirmation: ' + str(key(row))
        flags.append(dict(primary=compact(row), followups=evidence, decision=decisions[key(row)]))
    controls = {}
    for runtime in ('untiered', 'default'):
        prefix = 'm21-locality-common-' + runtime
        value = read(prefix + '-review.json')
        verify(value['manifest'], value['manifestSha256'])
        manifest(prefix + '-manifest.json')
        assert value['scenarioCount'] == 28
        assert value['baselineEngineSha256'] == before['engineSha256'] and value['currentEngineSha256'] == current['engineSha256']
        controls[prefix] = dict(scenarios=28, flags=[r for r in value['rows'] if r['repeated5PercentFlag']])
        prefix = 'm21-locality-provider-' + runtime
        value = manifest(prefix + '-manifest.json')
        assert len(value['rows']) == 13 and value['engineComparison']
        for path, digest in value['inputs'].items():
            verify(path, digest)
        controls[prefix] = dict(scenarios=13, flags=[r for r in value['rows'] if r['repeated5PercentFlag']])
    other_manifests = {name: manifest(name) for name in plan['manifests']}
    additional_controls = {}
    for name in plan['controlReviews']:
        value = read(name)
        verify(value['manifest'], value['manifestSha256'])
        manifest(Path(value['manifest']).name)
        additional_controls[name] = value
    diagnostics = {name: read(name) for name in plan['diagnosticSummaries']}
    for value in diagnostics.values():
        if 'manifest' in value:
            verify(value['manifest'], value['manifestSha256'])
            manifest(Path(value['manifest']).name)
    for name, data in other_manifests.items():
        if 'diskChecks' in data:
            assert all(d['free'] / d['total'] >= .2 for d in data['diskChecks'])
    movements = {'gained': [], 'lost': []}
    for threshold in (1, 1.2, 1.6, 2, 5):
        for row in primary['measurements']:
            was = max(row['baselineSlowdown']) < threshold
            now = max(row['slowdown']) < threshold
            if was != now:
                movements['gained' if now else 'lost'].append(dict(threshold=threshold, measurement=compact(row)))
    groups = {}
    group_names = {key(r): r['group'] for r in ledger['measurements']}
    for row in primary['measurements']:
        groups.setdefault(group_names[key(row)], []).append(row)
    grouped = []
    for group, rows in groups.items():
        counts = lambda field: [sum(max(r[field]) < t for r in rows) for t in (1, 1.2, 1.6, 2, 5)]
        grouped.append(dict(group=group, scenarios=len(rows), before=counts('baselineSlowdown'), current=counts('slowdown'),
                            worstCurrentRatio=max(max(r['slowdown']) for r in rows)))
    ns = {'t': 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010'}
    folder = ROOT / 'artifacts/test-results/m21-locality'
    launches = json.loads((folder / 'validation-launches.json').read_text())
    assert min(launches['diskFreeFractions']) >= .2
    tests = []
    for launch in launches['runs']:
        path = folder / (launch['label'] + '.trx')
        xml = ET.parse(path).getroot()
        counters = xml.find('.//t:Counters', ns).attrib
        assert int(counters['failed']) == 0 and int(counters['passed']) > 0
        if launch['configuration'] == 'Release':
            assert launch['hashes']['PumaDB.dll'] == current['engineSha256']
        tests.append(dict(label=launch['label'], path=str(path.relative_to(ROOT)), sha256=sha(path), counters=counters,
            hashes=launch['hashes'], notPassed=[dict(name=r.attrib['testName'], outcome=r.attrib['outcome'])
                for r in xml.findall('.//t:UnitTestResult', ns) if r.attrib['outcome'] != 'Passed']))
    assert {r['label'] for r in tests} == {'release', 'debug', 'parity', 'provider'}
    report = dict(kind='m21-locality-qualification', baselineEngineSha256=before['engineSha256'],
        engineSha256=current['engineSha256'], changedEngineFiles=changed, originalScenarios=448,
        baselineCounts=primary['baselineThresholdCounts'], currentCounts=primary['thresholdCounts'],
        primaryFlags=flags, followupFlags={p: [compact(r) for r in v['measurements'] if flagged(r)] for p, v in followups.items()},
        thresholdMovements=movements, groupedScenarios=grouped, commonControls=controls,
        additionalControls=additional_controls, diagnosticSummaries=diagnostics,
        controlDecisions=plan['controlDecisions'], followupDecisions=plan['followupDecisions'],
        rejectedExperiments=plan['rejectedExperiments'], evidenceManifests=list(other_manifests),
        tests=tests, minimumTestDiskFreePercent=100 * min(launches['diskFreeFractions']),
        providerReviewLedgerSha256=sha(ROOT / 'tests/PumaDB.Data.Sqlite.Tests/Reference/engine-changes-m20-features.json'),
        sourceFiles=current['sourceFiles'], inputReceipts=INPUTS,
        remainingGoals=dict(below1_2=241 - primary['thresholdCounts']['below1.2x'], below1_6=361 - primary['thresholdCounts']['below1.6x']),
        limitations='macOS only. Two strict unrounded threshold observations. Follow-ups never replace primary rows. First-use/forced-GC companions and instrumented clocks are separate. Default RTREE/undo budgets and native contracts unchanged; cold overflow-BLOB startup remains explicitly reported.')
    (RESULTS / 'm21-locality-qualification.json').write_text(json.dumps(report, indent=2) + '\n')
    lines = ['# M21.9–M21.10 regression and threshold review', '',
        'All original results remain unchanged. Follow-ups diagnose flags; they do not replace primary measurements or restore lost threshold passes. The [verified receipt](../../benchmarks/results/m21-locality-qualification.json) includes later flags, common controls and test results.', '',
        '| Primary repeated flag | Managed change | Disposition |', '| --- | ---: | --- |']
    ratios = lambda xs: ' / '.join(f'{v:.4f}×' for v in xs)
    percent = lambda xs: ' / '.join(f'{v:+.1f}%' for v in xs)
    for item in flags:
        row = item['primary']
        lines.append(f"| {row['family']} / {row['scenario']} | {percent(row['managedChangePercent'])} | {item['decision']['disposition']} |")
    lines += ['', '## Follow-up and control decisions', '']
    for item in plan['controlDecisions'] + plan['followupDecisions']:
        lines.append(f"- **{item['scope']}:** {item['disposition']}")
    lines += ['', 'Original and confirmation rows, including unfavorable native-denominator and same-binary observations, remain in the receipt. A missing repeated flag is not proof that every individual run improved.', '']
    if not flags:
        lines.append('| None | — | No repeated >5% primary time or ratio flag. |')
    for label in ('lost', 'gained'):
        lines += ['', f'## {label.title()} threshold passes', '', '| Threshold | Identity | Before → after |', '| --- | --- | --- |']
        for item in movements[label]:
            row = item['measurement']
            lines.append(f"| <{item['threshold']:g}× | {row['family']} / {row['scenario']} | {ratios(row['baselineSlowdown'])} → {ratios(row['slowdown'])} |")
    lines += ['', '## Original scenario groups', '',
        'Each sequence is cumulative: <1× / <1.2× / <1.6× / <2× / <5×. Both unrounded ratios must pass.', '',
        '| Group | Scenarios | Before | Current | Worst current ratio |', '| --- | ---: | --- | --- | ---: |']
    for group in grouped:
        lines.append(f"| {group['group']} | {group['scenarios']} | {' / '.join(map(str, group['before']))} | {' / '.join(map(str, group['current']))} | {group['worstCurrentRatio']:.3f}× |")
    lines += ['', 'See the [implementation and limitation report](performance-m21-locality.md) for first-use, memory, callback, storage and provider interpretation.', '']
    (ROOT / 'docs/performance/performance-m21-locality-review.md').write_text('\n'.join(lines))
    print(json.dumps(dict(counts=report['currentCounts'], primaryFlags=len(flags), tests=[(r['label'], r['counters']['passed']) for r in tests]), indent=2))


if __name__ == '__main__':
    main()
