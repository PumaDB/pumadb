#!/usr/bin/env python3
"""Join every frozen M20.5–M20.9 case to unique Release and Debug test results."""
import argparse
from collections import Counter
import hashlib
import json
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
REFERENCE = ROOT / "tests/PumaDB.Data.Sqlite.Tests/Reference"
NS = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}
EXCLUSIONS = {
    "upstream/SqliteDataReaderTest.GetSchemaTable_works_when_virtual_table": "Pinned fixture uses excluded FTS3; separate FTS4 and FTS5 metadata cases pass.",
    **{f"upstream/SqliteTransactionTest.{name}": "Shared-cache/read-uncommitted engine profile is excluded; private-cache WAL contention has separate coverage."
       for name in ["Ctor_sets_read_uncommitted", "Ctor_unsets_read_uncommitted_when_serializable", "Deferred_allows_parallel_reads", "ReadUncommitted_allows_dirty_reads", "Serialized_disallows_dirty_reads"]},
}


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read_run(path):
    document = ET.parse(path)
    definitions = {}
    for test in document.findall(".//t:UnitTest", NS):
        method = test.find("t:TestMethod", NS)
        key = (method.get("className"), test.get("name"))
        if test.get("id") in definitions:
            raise RuntimeError("Duplicate test definition: " + str(key))
        definitions[test.get("id")] = key
    results = {}
    for result in document.findall(".//t:UnitTestResult", NS):
        key = definitions[result.get("testId")]
        if key in results:
            raise RuntimeError("Collapsed test identity: " + str(key))
        results[key] = {"name": key[1], "testId": result.get("testId"), "outcome": result.get("outcome")}
    if set(definitions.values()) != set(results):
        raise RuntimeError("Missing test execution")
    if any(r["outcome"] not in ("Passed", "NotExecuted") for r in results.values()):
        raise RuntimeError("Failing or incomplete test run")
    return results


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("release", type=Path)
    parser.add_argument("debug", type=Path)
    parser.add_argument("--output", type=Path, default=REFERENCE / "feature-coverage.json")
    args = parser.parse_args()
    paths = {"Release": args.release, "Debug": args.debug}
    runs = {configuration: read_run(path) for configuration, path in paths.items()}
    inventory = REFERENCE / "test-inventory.json"
    entries = [e for e in json.loads(inventory.read_text()) if e["Owner"] in {f"M20.{n}" for n in range(5, 10)}]
    cases, covered = [], set()
    for entry in entries:
        _, method = entry["Id"].split("/", 1)
        type_name, method_name = method.split(".")
        class_name = f"PumaDB.Data.Sqlite.Tests.Upstream.{type_name}"
        for index, case in enumerate(entry["Cases"]):
            observations = {}
            for configuration, run in runs.items():
                key = (class_name, method_name + f"#{index:04d}")
                if key not in run and len(entry["Cases"]) == 1:
                    key = (class_name, method_name)
                if key not in run:
                    raise RuntimeError(f"Unmapped {configuration} case: {case}")
                expected = "NotExecuted" if entry["Id"] in EXCLUSIONS else "Passed"
                if run[key]["outcome"] != expected:
                    raise RuntimeError(f"Unexpected disposition: {configuration} {case}")
                observations[configuration] = run[key]
                covered.add((configuration, key))
            cases.append(dict(case=case, owner=entry["Owner"], status="profile-excluded" if entry["Id"] in EXCLUSIONS else "passed",
                              adaptation=EXCLUSIONS.get(entry["Id"], "Test framework/API namespace translation; original input and assertion semantics retained."),
                              observations=observations))
    owners = {owner: dict(Counter(c["status"] for c in cases if c["owner"] == owner)) for owner in sorted({e["Owner"] for e in entries})}
    output = dict(inventorySha256=digest(inventory), methods=len(entries), cases=len(cases), owners=owners,
                  runs={name: dict(path=str(path), sha256=digest(path), uniqueExecutions=len(runs[name]), outcomes=dict(Counter(r["outcome"] for r in runs[name].values()))) for name, path in paths.items()},
                  note="Frozen source cases are joined by stable per-method ordinal; supplemental cases and earlier/future-slice tests remain outside the feature-case denominator.", coverage=cases)
    args.output.write_text(json.dumps(output, indent=2) + "\n")
    print(json.dumps({"methods": len(entries), "cases": len(cases), "owners": owners}, indent=2))


if __name__ == "__main__":
    main()
