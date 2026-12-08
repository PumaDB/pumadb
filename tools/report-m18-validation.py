#!/usr/bin/env python3
"""Archive complete local M18 test results and check exclusions against C6."""
import argparse
import collections
from datetime import datetime, timezone
import gzip
import hashlib
import json
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
NS = {'t': 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010'}


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--candidate', required=True)
    args = parser.parse_args()
    candidate = args.candidate
    archive = ROOT / 'artifacts/performance' / ('m18-' + candidate)
    proof = json.loads((archive / 'provenance.json').read_text())
    previous = json.loads((ROOT / 'docs/testing/results/m18/validation-c6.json').read_text())
    target = ROOT / 'docs/testing/results/m18'
    receipt = target / ('validation-' + candidate + '.json')
    assert not receipt.exists(), receipt
    production = proof['sourceFiles']
    for path, digest in production.items():
        assert sha(ROOT / path) == digest, path
    tests = {str(p.relative_to(ROOT)): sha(p) for p in sorted((ROOT / 'tests').rglob('*.cs'))
             if not {'bin', 'obj'} & set(p.parts)}
    results, totals = [], {}
    expected = {'PumaDB.Tests', 'PumaDB.SqliteParityTests', 'PumaDB.SamplesTests', 'PumaDB.AsyncTests'}
    for configuration in ('Debug', 'Release'):
        directory = ROOT / 'artifacts/tests' / ('m18-' + candidate + '-' + configuration.lower())
        projects, total = set(), collections.Counter()
        for path in sorted(directory.glob('*.trx')):
            root = ET.parse(path).getroot()
            assembly = root.find('t:TestDefinitions/t:UnitTest/t:TestMethod', NS).get('codeBase')
            project = Path(assembly).stem
            assert project in expected and project not in projects, project
            projects.add(project)
            rows = root.findall('t:Results/t:UnitTestResult', NS)
            counts = collections.Counter(r.get('outcome') for r in rows)
            assert counts['Failed'] == 0 and counts['Passed'] > 0, (project, counts)
            total.update(counts)
            excluded = sorted((r.get('testName'), r.get('outcome')) for r in rows if r.get('outcome') != 'Passed')
            old = next(r for r in previous['runs'] if r['configuration'] == configuration and r['project'] == project)
            assert excluded == sorted((r['name'], r['outcome']) for r in old['excluded']), (project, 'changed exclusions')
            packed = target / (candidate + '-' + configuration.lower() + '-' + project.lower() + '.trx.gz')
            assert not packed.exists(), packed
            packed.write_bytes(gzip.compress(path.read_bytes(), mtime=0))
            binary = ROOT / 'tests' / project / 'bin' / configuration / 'net10.0'
            engine = sha(binary / 'PumaDB.dll')
            if configuration == 'Release':
                assert engine == proof['engineSha256'], project
            results.append(dict(configuration=configuration, project=project, counts=dict(counts),
                originalTrx=str(path.relative_to(ROOT)), trxSha256=sha(path),
                compressedTrx=str(packed.relative_to(ROOT)), compressedSha256=sha(packed),
                engineSha256=engine, testAssemblySha256=sha(binary / (project + '.dll')),
                excluded=[dict(name=name, outcome=outcome) for name, outcome in excluded]))
        assert projects == expected, projects
        totals[configuration] = dict(total)
    data = dict(complete=True, generatedUtc=datetime.now(timezone.utc).isoformat(),
        scope='Local macOS arm64 M18; full Debug and Release engine, parity, samples and async-consumer suites. Exclusions audited against C6; platform confirmation has separate receipts.',
        engineSha256=proof['engineSha256'], productionSources=production,
        nativeFiles=proof['nativeFiles'], testSources=tests, runs=results, totalsPerConfiguration=totals)
    receipt.write_text(json.dumps(data, indent=2) + '\n')
    print(json.dumps(totals, indent=2))


if __name__ == '__main__':
    main()
