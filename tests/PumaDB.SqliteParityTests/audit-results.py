#!/usr/bin/env python3
"""Validate a full TRX run against imported ownership and explicit exclusions."""
import argparse
import json
from pathlib import Path
import xml.etree.ElementTree as ET


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("trx", type=Path)
    args = parser.parse_args()
    suite = Path(__file__).resolve().parent
    ledger = json.loads((suite / "Upstream/cases.json").read_text())
    source = {case["managedTest"] for case in ledger["cases"]}
    harness = set(json.loads((suite / "Upstream/harness-tests.json").read_text())["tests"])
    provider = set(json.loads((suite / "Upstream/provider-contract-tests.json").read_text())["tests"])
    audits = {
        "EveryImportedUpstreamIdentityIsDiscoveredExactlyOnce",
        "ReviewedAdaptationsReferToExistingCaseSteps",
        "EverySourceFileHasAnImportedDestinationAndFixturesRetainTheirHashes",
    }
    expected = source | harness | provider | audits
    skipped = json.loads((suite / "SkippedTests.json").read_text())
    restored_groups = json.loads((suite / "RestoredTests.json").read_text())
    restored = [name for group in restored_groups for name in group["cases"]]
    root = ET.parse(args.trx).getroot()
    ns = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}
    results = root.findall(".//t:UnitTestResult", ns)
    actual = {case.attrib["testName"]: case.attrib["outcome"] for case in results}
    problems = []
    if len(restored) != 386 or len(set(restored)) != len(restored) or not set(restored) <= source or set(restored) & set(skipped):
        problems.append("restored cases must be 386 unique source cases with no skip entries")
    if {group["originalSection"] for group in restored_groups} != {1, 3, 6, 7, 8, 9, 11, 12, 13}:
        problems.append("restored groups differ from the requested original sections")
    if len(actual) != len(results):
        problems.append("duplicate executed test names")
    if set(actual) != expected:
        problems.append(f"missing={sorted(expected-set(actual))}; unexpected={sorted(set(actual)-expected)}")
    if not set(skipped) <= source:
        problems.append(f"orphan skip entries: {sorted(set(skipped)-source)}")
    wrong = {name: outcome for name, outcome in actual.items()
             if outcome != ("NotExecuted" if name in skipped else "Passed")}
    if wrong:
        problems.append(f"unexpected outcomes: {wrong}")
    if problems:
        raise SystemExit("\n".join(problems))
    print(json.dumps({
        "source_cases": len(source),
        "original_harness_checks": len(harness),
        "original_provider_checks": len(provider),
        "import_audits": len(audits),
        "restored_requested_cases": len(restored),
        "passed": len(actual) - len(skipped),
        "skipped": len(skipped),
        "failed": 0,
        "total": len(actual),
    }, indent=2))


if __name__ == "__main__":
    main()
