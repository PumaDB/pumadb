#!/usr/bin/env python3
"""Verify final test identities, receipts and exclusions, including remote copies."""
import argparse
import collections
import hashlib
import json
from pathlib import Path
import re
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
NS = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--hosts", nargs="+", default=["macos", "windows", "linux"])
    parser.add_argument("--prefix", default="m21-final")
    args = parser.parse_args()
    selection_path = ROOT / "artifacts/m21-final/public-selection.json"
    selection = json.loads(selection_path.read_text())
    expected = {group["name"]:set(group["expectedCases"]) for group in selection["groups"]}
    assert sum(len(x) for x in expected.values()) == 39093
    extra_path = ROOT / "artifacts/m21-final/public-equivalents-selection.json"
    extra = json.loads(extra_path.read_text())
    expected.update({g["name"]:set(g["expectedCases"]) for g in extra["groups"]})
    assert len(expected["public-equivalents"]) == 430
    rtree_path = ROOT / "artifacts/m21-final/public-rtree-worker-selection-v1.json"
    rtree = json.loads(rtree_path.read_text())
    assert len(rtree['groups']) == 1 and set(rtree['groups'][0]['expectedCases']) == expected['public-rtree']
    faults_path = ROOT / 'artifacts/m21-final/public-rtree-faults-selection-v1.json'
    faults = json.loads(faults_path.read_text())
    assert len(faults['groups']) == 1
    fault_group = faults['groups'][0]
    assert fault_group['sources'] == [{'path': 'ext/rtree/rtree3.test'}]
    assert fault_group['expectedCases'] == ['OriginalAndAuxiliaryFaultSchedulesReachEveryResourceBoundary']
    expected[fault_group['name']] = set(fault_group['expectedCases'])
    budget_path = ROOT / 'artifacts/m21-final/public-fts5rowid-selection-v1.json'
    budget = json.loads(budget_path.read_text())
    assert len(budget['groups']) == 1
    budget_group = budget['groups'][0]
    assert budget_group['sources'] == [{'path': 'ext/fts5/test/fts5rowid.test'}]
    expected_budget = {name for name in expected['public-fts-blob-schedules'] if name.startswith('M19FtsEquivalent[fts5rowid/')}
    assert len(expected_budget) == 58 and set(budget_group['expectedCases']) == expected_budget
    expected[budget_group['name']] = expected_budget
    remaining_path = ROOT / 'artifacts/m21-final/public-linux-remaining-debug-v3.json'
    remaining = json.loads(remaining_path.read_text())
    assert remaining['groups'] == selection['groups'][3:]
    report = dict(selectionSha256=sha(selection_path), selectedSources=sum(len(g["sources"]) for g in selection["groups"]),
        selectedPublicOwnersPerConfiguration=39093, supplementalEquivalentOwnersPerConfiguration=430,
        supplementalSelectionSha256=sha(extra_path), supplementalRtreeFaultSources=1,
        supplementalRtreeFaultOwnersPerConfiguration=1, supplementalRtreeFaultSelectionSha256=sha(faults_path),
        ftsAllowanceConfirmationOwnersPerConfiguration=58, ftsAllowanceSelectionSha256=sha(budget_path), hosts={})
    source_proofs = []
    lines = ["# M21 final correctness and exclusion inventory", "",
        "Every final test result and guard receipt is hashed. Public-source rows are joined against "
        "the complete selected owner-name sets, including exclusions; no source is credited through a sample.", "",
        "| Host | Configuration / suite | Passed | Excluded or explicit measurement |", "| --- | --- | ---: | ---: |"]
    exclusion_lines = []
    for host in args.hosts:
        tests, receipts, exclusions, disk, superseded, budget_failures = [], [], [], [], [], []
        passed_release = set()
        stages = ([("tests", "v1-tests", 10, None)] if host == "macos" else
                  [("tests", "v3-release-tests" if host == "windows" else "v2-release-tests", 5, None),
                   ("tests", "v2-debug-tests", 5, None)])
        stages += ([("public", "v2-public", 14, selection_path)] if host != 'linux' else
                   [('public-retained', 'v2-public', 11, selection_path),
                    ('public-resumed', 'v3-public', 4, remaining_path)])
        stages += [("equivalents", "equivalents-v1-public", 2, extra_path),
                  ("worker-selection", "worker-v1-tests", 2, None)]
        if host in ('macos', 'windows'):
            stages.append(('rtree-refresh', 'worker-v1-public', 1, rtree_path))
        stages.append(('rtree-faults', 'rtree-faults-v2-public' if host == 'macos' else 'rtree-faults-v1-public', 2, faults_path))
        stages.append(('fts-budget', 'fts5rowid-v1-public', 2, budget_path))
        if host == "macos":
            # The engine and ordinary tests are unchanged. Re-execute the whole
            # adapter fixture after adding the explicit historical PSOW profile;
            # retain the already completed 1,023-cut crash populations.
            stages.insert(1, ("adapter-refresh", "fixture-v3-tests", 2, None))
        for stage, suffix, command_count, selected in stages:
            folder = ROOT / "artifacts/m21-final" / (args.prefix + "-" + host + "-" + suffix)
            receipt_path = folder / "receipt.json"
            receipt = json.loads(receipt_path.read_text())
            assert receipt["complete"] is (stage != 'public-retained')
            source_proofs.append(receipt["productionSources"])
            assert len(receipt["commands"]) == command_count
            if selected:
                assert receipt["publicSelection"]["sha256"] == sha(selected)
            receipts.append(dict(path=receipt_path.relative_to(ROOT).as_posix(), sha256=sha(receipt_path)))
            for command in receipt["commands"]:
                budget_failure = stage == 'public-retained' and command['name'] == 'Debug-public-fts-blob-schedules'
                expected_exit = 1 if budget_failure else 0
                assert command["exitCode"] == expected_exit
                guard_path = ROOT / command["guard"].replace("\\", "/")
                assert sha(guard_path) == command["guardSha256"]
                guard = json.loads(guard_path.read_text())
                assert guard["complete"] and guard["exitCode"] == expected_exit and not guard["stopReason"]
                for filesystem, observation in guard["paths"].items():
                    free = 100 * observation["minimumFree"] / observation["total"]
                    assert free >= 20
                    disk.append(dict(path=filesystem, minimumFreePercent=free))
                trx = folder / (command["name"] + ".trx")
                if budget_failure:
                    assert sha(trx) == sha(ROOT / 'artifacts/m21-final/diagnostic-linux-fts-blob-debug-v2.trx')
                else:
                    assert sha(trx) == command["trxSha256"]
                root = ET.parse(trx).getroot()
                rows = root.findall(".//t:UnitTestResult", NS)
                assert rows and len({r.attrib['testId'] for r in rows}) == len(rows)
                status = collections.Counter(r.attrib["outcome"] for r in rows)
                if budget_failure:
                    assert status == {'Passed':4268, 'Failed':58}
                    assert {r.attrib['testName'] for r in rows} == expected['public-fts-blob-schedules']
                    failed = [r for r in rows if r.attrib['outcome'] == 'Failed']
                    assert {r.attrib['testName'] for r in failed} == expected_budget
                    assert all('fts5rowid-2.2...' in r.findtext('t:Output/t:ErrorInfo/t:Message', default='', namespaces=NS)
                        and 'Error: interrupted' in r.findtext('t:Output/t:ErrorInfo/t:Message', default='', namespaces=NS) for r in failed)
                    budget_failures.append(dict(credited=False, trx=trx.relative_to(ROOT).as_posix(), trxSha256=sha(trx),
                        passed=4268, failed=58, failedIdentities=sorted(expected_budget),
                        reason='Both complete managed fts5rowid schedules reached the harness 10-second SQL deadline. '
                            'The source now has a bounded 60-second allowance, unchanged source deadline and all original work. '
                            'The entire 4326-owner Debug group is repeated; no result from this failed group receives final credit.'))
                    continue
                assert set(status) <= {"Passed", "NotExecuted"}, (trx, status)
                configuration, label = command["name"].split("-", 1)
                if configuration == "Release":
                    passed_release.update(r.attrib["testName"] for r in rows if r.attrib["outcome"] == "Passed")
                if selected:
                    actual = {r.attrib["testName"] for r in rows}
                    assert len(actual) == len(rows)
                    assert actual == expected[label], (trx, sorted(expected[label]-actual), sorted(actual-expected[label]))
                else:
                    assert label in ("PumaDB.Tests", "PumaDB.Data.Sqlite.Tests", "PumaDB.SqliteParityTests", "PumaDB.SamplesTests", "PumaDB.AsyncTests")
                info = dict(configuration=configuration, suite=label, stage=stage, passed=status["Passed"], excluded=status["NotExecuted"],
                    trx=trx.relative_to(ROOT).as_posix(), trxSha256=sha(trx), engineSha256=command["engineSha256"])
                if host in ('macos', 'windows') and stage == 'public' and command['name'] == 'Debug-public-rtree':
                    superseded.append(info | dict(credited=False,
                        reason='Fresh Python captures used the Release worker despite the Debug NUnit host. '
                               'Replaced by the complete corrected Debug RTREE selection; original receipt preserved.'))
                    continue
                if stage in ('worker-selection', 'rtree-faults') or label == 'public-rtree' and configuration == 'Debug':
                    expected_count = 6 if label == 'public-rtree' else 1
                    assert len(rows) == expected_count and status['Passed'] == expected_count
                    proofs = []
                    for row in rows:
                        stdout = row.findtext('t:Output/t:StdOut', default='', namespaces=NS)
                        match = re.search(r'Frozen worker engine SHA-256: ([0-9a-f]{64}); receipt: ([^;]+); receipt SHA-256: ([0-9a-f]{64})', stdout)
                        assert match and match[1] == command['engineSha256'], (trx, row.attrib['testName'], stdout)
                        proofs.append(dict(name=row.attrib['testName'], engineSha256=match[1],
                            receipt=match[2], receiptSha256=match[3]))
                    info['frozenWorkerProofs'] = proofs
                tests.append(info)
                suffix = {'adapter-refresh':' (adapter refresh)', 'worker-selection':' (worker-selection control)',
                          'rtree-refresh':' (corrected Debug worker)', 'rtree-faults':' (supplemental complete fault schedule)',
                          'fts-budget':' (complete-source allowance confirmation)'}.get(stage, '')
                display = label + suffix
                lines.append(f"| {host} | {configuration} / {display} | {info['passed']} | {info['excluded']} |")
                definitions = {x.attrib['id']:x for x in root.findall('.//t:TestDefinitions/t:UnitTest',NS)}
                for row in rows:
                    if row.attrib["outcome"] == "Passed":
                        continue
                    definition = definitions[row.attrib['testId']]
                    method = definition.find('t:TestMethod',NS)
                    reason = row.findtext('t:Output/t:ErrorInfo/t:Message',default='',namespaces=NS)
                    reason = reason or row.findtext('t:Output/t:StdOut',default='',namespaces=NS)
                    exclusions.append(dict(configuration=configuration,suite=label,name=row.attrib['testName'],
                        className=method.attrib.get('className') if method is not None else None,
                        reason=reason.strip(),trx=info['trx']))
        if host != "macos":
            # Preserve successful current-engine crash campaigns from the first
            # run. Its five missing-input audits must all pass in the new run;
            # no failed row receives execution credit or disappears.
            old_folder = ROOT / "artifacts/m21-final" / (args.prefix + "-" + host + "-v1-tests")
            old_receipt_path = old_folder / "receipt.json"
            old = json.loads(old_receipt_path.read_text())
            assert old["productionSources"] == source_proofs[-1]
            old_engine = next(c["engineSha256"] for c in old["commands"] if c["name"] == "Release-PumaDB.Tests")
            assert {t["engineSha256"] for t in tests if t["configuration"] == "Release"} == {old_engine}
            command = next(c for c in old["commands"] if c["name"] == "Release-PumaDB.SqliteParityTests")
            guard_path = ROOT / command["guard"].replace("\\", "/")
            assert sha(guard_path) == command["guardSha256"]
            guard = json.loads(guard_path.read_text())
            assert guard["complete"] and guard["exitCode"] == 1 and not guard["stopReason"]
            for filesystem, observation in guard["paths"].items():
                free = 100 * observation["minimumFree"] / observation["total"]
                assert free >= 20
                disk.append(dict(path=filesystem, minimumFreePercent=free))
            trx = old_folder / "Release-PumaDB.SqliteParityTests.trx"
            root = ET.parse(trx).getroot()
            rows = root.findall(".//t:UnitTestResult", NS)
            failed = {r.attrib["testName"] for r in rows if r.attrib["outcome"] == "Failed"}
            assert failed == {
                "ReleaseReconciliationPreservesEveryHistoricalSpanAndCurrentMapping",
                "FtsSourceSelectionRetainsAllOriginalsHelpersAndGuards",
                "FtsReviewsRejectMissingOwnersFalseClosuresAndChangedContracts",
                "QueryAndSchemaSourceSelectionCannotLoseUnregisteredFiles",
                "CorruptionContractsRejectOkDiagnosticsMissingChecksAndMutatedRows"}, failed
            assert failed <= passed_release
            definitions = {x.attrib['id']:x for x in root.findall('.//t:TestDefinitions/t:UnitTest',NS)}
            retained = [r for r in rows if "M19WalAbandonedWriterTests" in
                        definitions[r.attrib['testId']].find('t:TestMethod',NS).attrib['className']]
            assert len(retained) == 4 and all(r.attrib['outcome'] == 'Passed' for r in retained)
            assert not {r.attrib['testName'] for r in retained}.intersection(passed_release)
            tests.append(dict(configuration="Release", suite="M19WalAbandonedWriterTests", stage="retained-current-engine-crash-campaigns",
                passed=4, excluded=0, trx=trx.relative_to(ROOT).as_posix(), trxSha256=sha(trx), engineSha256=old_engine,
                retainedIdentities=[r.attrib['testName'] for r in retained], correctedAuditIdentities=sorted(failed)))
            receipts.append(dict(path=old_receipt_path.relative_to(ROOT).as_posix(), sha256=sha(old_receipt_path),
                scope="Only the four passed current-engine crash campaigns; all five failed audit identities revalidated above."))
            lines.append(f"| {host} | Release / retained 1,023-cut crash campaigns | 4 | 0 |")
        engines = {config:sorted({t['engineSha256'] for t in tests if t['configuration']==config}) for config in ('Release','Debug')}
        assert all(len(values)==1 for values in engines.values())
        assert len(budget_failures) == (1 if host == 'linux' else 0)
        report['hosts'][host] = dict(receipts=receipts,engineHashes=engines,tests=tests,exclusions=exclusions,
            supersededDebugRtree=superseded, supersededFtsAllowanceFailure=budget_failures,
            minimumTestDiskFreePercent=min(x['minimumFreePercent'] for x in disk),diskObservations=disk)
        exclusion_lines += ['', '## ' + host + ' exclusions', '',
            '| Configuration | Suite / identity | Recorded reason |', '| --- | --- | --- |']
        for row in exclusions:
            label=(row['suite']+' / '+row['name']).replace('|','\\|')
            reason=row['reason'].replace('\n',' ').replace('|','\\|') or 'Explicit fixture; see the linked TRX/source attribute.'
            exclusion_lines.append(f"| {row['configuration']} | {label} | {reason} |")
    assert all(proof == source_proofs[0] for proof in source_proofs)
    report['productionSources'] = source_proofs[0]
    output = ROOT / 'benchmarks/results' / (args.prefix+'-correctness.json')
    output.write_text(json.dumps(report,indent=2)+'\n')
    lines += ['', f"[Hashed receipts and every excluded identity](../../benchmarks/results/{output.name}).",
        '', 'The initial macOS/Windows Debug RTREE captures used a Release worker and receive no Debug credit. '
        'All six sources were repeated with the corrected launcher. Every corrected Debug RTREE case '
        'and the Release/Debug worker-selection control record the actual frozen engine and receipt hashes in TRX. '
        'Linux installed the corrected test launcher before its Debug RTREE group. '
        'The original superseded receipts remain in the JSON.',
        '', 'Linux Debug also reached the test harness SQL deadline in the complete fts5rowid source. '
        'Its 58 dependent owners failed from the same two interrupted schedules. The bounded per-source allowance '
        'increases from 10 to 60 seconds while preserving the source deadline, all 10000 documents, '
        '20000 callbacks and every assertion. Both configurations repeat all 58 owners on all hosts, '
        'and Linux repeats the entire 4326-owner Debug group. Its failed group receives no final credit.',
        '', 'Four pre-existing explicit measurement fixtures are not correctness-test failures. '
        'Host/profile exclusions retain their recorded reasons. The selected public-source population '
        'is 49 files and 39,093 owners plus 430 supplemental managed-equivalent owners per configuration. '
        'The additional complete rtree3.test fault source contributes one NUnit owner per configuration, '
        'covering original native allocator failures and all four managed NORMAL/FULL original/auxiliary populations. '
        'Its frozen engine hash is verified too. The ordinary fast suite can overlap these selections, '
        'so suite counts must not be added into a unique-corpus claim.', *exclusion_lines]
    (ROOT/'docs/testing/m21-final-correctness.md').write_text('\n'.join(lines)+'\n')
    print(json.dumps({h:dict(suites=len(v['tests']),excluded=len(v['exclusions']),minimumFreePercent=v['minimumTestDiskFreePercent'])
        for h,v in report['hosts'].items()},indent=2))


if __name__ == '__main__':
    main()
