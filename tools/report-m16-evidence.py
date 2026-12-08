#!/usr/bin/env python3
"""Validate and inventory M16.0–M16.5 evidence without rewriting raw receipts."""
import collections
import hashlib
import json
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
RESULTS = ROOT / 'benchmarks/results'
ARCHIVE = ROOT / 'artifacts/performance/m16-qualified-c14'
FINAL = {
    'qualification': 448, 'reads': 74, 'default': 74, 'scale-narrow': 8,
    'scale-wide': 24, 'spill': 10, 'small-spill': 4, 'wide': 4, 'wal': 12,
    'retained': 120, 'default-retained': 68, 'startup8': 8, 'range-plans': 6,
}


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read(path):
    return json.loads(path.read_text())


def verify(path, expected):
    assert sha(path) == expected, f'Evidence changed: {path}'


def counts(rows, field='slowdown'):
    return {f'below{t:.1f}x': sum(max(r[field]) < t for r in rows)
            for t in (1.0, 1.2, 1.6, 2.0, 5.0)}


def main():
    frozen = read(ARCHIVE / 'provenance.json')
    engine = frozen['engineSha256']
    for name, digest in frozen['archiveFiles'].items():
        verify(ARCHIVE / name, digest)
    for group in ('sourceFiles', 'nativeFiles'):
        for name, digest in frozen[group].items():
            verify(ROOT / name, digest)
    # Old investigation projects outside the solution retain historical builds.
    # Check precisely the maintained harnesses used by this frozen qualification.
    projects = {Path(name).parts[0] for name in frozen['archiveFiles']
                if name.endswith('/PumaDB.dll')}
    for project in projects:
        verify(ROOT / 'benchmarks' / project / 'bin/Release/net10.0/PumaDB.dll', engine)
    for project in ('PumaDB.Tests', 'PumaDB.SqliteParityTests'):
        verify(ROOT / 'tests' / project / 'bin/Release/net10.0/PumaDB.dll', engine)

    validation = read(RESULTS / 'm16-validation.json')
    assert validation['engineSha256'] == engine
    outcomes = {}
    skip_names = {}
    for name, digest in validation['reports'].items():
        file = ROOT / name
        verify(file, digest)
        tree = ET.parse(file).getroot()
        ns = {'t': tree.tag.split('}')[0][1:]}
        rows = tree.findall('.//t:UnitTestResult', ns)
        kind = 'parity' if 'Parity' in name else 'engine'
        outcomes[kind] = dict(collections.Counter(r.attrib['outcome'] for r in rows))
        skip_names[kind] = sorted(r.attrib['testName'] for r in rows
                                  if r.attrib['outcome'] == 'NotExecuted')
    assert outcomes == validation['outcomes']
    assert outcomes['engine'] == {'Passed': 3673, 'NotExecuted': 1}
    assert outcomes['parity'] == {'Passed': 13611, 'NotExecuted': 188}
    old = ET.parse(ROOT / validation['comparedSkipReport']).getroot()
    ns = {'t': old.tag.split('}')[0][1:]}
    assert skip_names['parity'] == sorted(r.attrib['testName'] for r in
        old.findall('.//t:UnitTestResult', ns) if r.attrib['outcome'] == 'NotExecuted')
    assert hashlib.sha256('\n'.join(skip_names['parity']).encode()).hexdigest() == validation['paritySkipNamesSha256']

    work = read(RESULTS / 'm16-c14-work-manifest.json')
    assert work['kind'] == 'm16-instrumented-work' and len(work['runs']) == 13
    assert work['engineSha256'] != engine
    verify(ROOT / 'artifacts/performance/m16-c14-work/PumaDB.dll', work['engineSha256'])
    for name, digest in work['sourceFiles'].items():
        assert frozen['sourceFiles'][name] == digest, name
    for name, digest in work['nativeFiles'].items():
        verify(ROOT / name, digest)

    cohorts = {}
    for suffix, expected in FINAL.items():
        prefix = 'm16-c14-' + suffix
        summary = read(RESULTS / (prefix + '-summary.json'))
        manifest = read(ROOT / summary['manifest'])
        verify(ROOT / summary['manifest'], summary['manifestSha256'])
        assert manifest.get('completedUtc')
        assert summary['scenarios'] == len(summary['measurements']) == expected
        if 'provenance' in manifest:
            assert manifest['provenance']['current']['engineSha256'] == engine
        else:
            assert manifest['files']['candidate']['PumaDB.dll'] == engine
        current_counts = counts(summary['measurements'])
        if 'thresholdCounts' in summary:
            assert all(current_counts[k]==v for k,v in summary['thresholdCounts'].items())
        cohorts[prefix] = dict(scenarios=expected, thresholdCounts=current_counts,
            baselineThresholdCounts=counts(summary['measurements'], 'baselineSlowdown'),
            population='original448' if suffix == 'qualification' else 'supplemental',
            runtime=manifest['configuration'].get('runtime', 'untiered'),
            summarySha256=sha(RESULTS / (prefix + '-summary.json')))

    manifests = {}
    for file in sorted(RESULTS.glob('m16*-manifest.json')):
        manifest = read(file)
        verified = 0
        for run in manifest.get('runs', []):
            if isinstance(run.get('path'), str) and 'sha256' in run:
                verify(ROOT / run['path'], run['sha256'])
                verified += 1
            reports = run.get('reports', [])
            if isinstance(reports, dict):
                reports = [dict(path=k, sha256=v) for k, v in reports.items()]
            for report in [*reports, *run.get('companions', [])]:
                verify(ROOT / report['path'], report['sha256'])
                verified += 1
        prefix = file.name.removesuffix('-manifest.json')
        if prefix in cohorts:
            category = 'final-C14-cohort'
        elif 'work' in prefix:
            category = 'instrumented-work-not-elapsed-acceptance'
        elif prefix.startswith('m16-c14-'):
            category = 'C14-follow-up-or-work-diagnostic'
        elif 'ablation' in prefix or 'prototype' in prefix:
            category = 'attribution-experiment-not-acceptance'
        else:
            category = 'checkpoint-or-follow-up'
        manifests[prefix] = dict(category=category, sha256=sha(file),
            recordedRuns=len(manifest.get('runs', [])), verifiedRawReports=verified,
            hasCompletionMarker=bool(manifest.get('completedUtc')))

    files = [*RESULTS.glob('m16*.json'),
             *(ROOT / 'docs/performance').glob('performance-m16*.md'),
             ROOT / 'docs/performance/performance-status.md', ROOT / 'docs/todo.md',
             ROOT / 'docs/design/architecture.md', ROOT / 'docs/README.md',
             *(ROOT / 'tools').glob('*m16*.py'), ROOT / 'tools/native/m16-diagnostics.c',
             ROOT / 'tools/report-m15-foundations.py',
             *(ROOT / 'tests/PumaDB.Tests').glob('M16*.cs'),
             *(ROOT / 'benchmarks/PumaDB.SqlBench').glob('M16*.cs'),
             ROOT / 'benchmarks/Fixtures/M16Fixtures.cs', ARCHIVE / 'provenance.json']
    output = RESULTS / 'm16-evidence.json'
    inventory = {str(p.relative_to(ROOT)): sha(p) for p in sorted(set(files)) if p != output}
    evidence = dict(kind='m16-implementation-evidence', engineSha256=engine,
        baselineEngineSha256=read(ROOT / 'artifacts/performance/m16-baseline/provenance.json')['engineSha256'],
        qualification='M16.0–M16.5 implementation; unmet numerical gates remain open.',
        thresholdRule='Both unrounded pairs strictly below each threshold; cumulative, unweighted. Supplemental populations never alter the original448 denominator.',
        validation=validation, finalCohorts=cohorts, manifests=manifests, files=inventory,
        instrumentedWork=dict(manifest='benchmarks/results/m16-c14-work-manifest.json',
            engineSha256=work['engineSha256'], profiles=13, timingIsAcceptance=False),
        verificationScope='Current frozen source/native/archive hashes, current tests and unchanged skip names, final cohort identity/counts, and every recorded historical raw report are verified. Old working-tree source hashes are historical provenance, not assertions about current files. Missing completion markers, failed/prototype and stopped runs do not establish qualification.')
    output.write_text(json.dumps(evidence, indent=2) + '\n')
    print(json.dumps(dict(engineSha256=engine, outcomes=outcomes,
        original448=cohorts['m16-c14-qualification']['thresholdCounts'],
        cohorts=len(cohorts), manifests=len(manifests), files=len(inventory)), indent=2))


if __name__ == '__main__':
    main()
