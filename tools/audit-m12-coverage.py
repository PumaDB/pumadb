#!/usr/bin/env python3
"""Reconcile direct/current and previously imported SQLite tests without inferring coverage."""
import argparse
from collections import Counter
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", default="tests/upstream-coverage.json")
    args = parser.parse_args()
    direct = json.loads((ROOT / "tests/upstream-imports.json").read_text())
    parity_root = ROOT / "tests/PumaDB.SqliteParityTests"
    imported = json.loads((parity_root / "Upstream/cases.json").read_text())
    skipped = json.loads((parity_root / "SkippedTests.json").read_text())
    names = {case["managedTest"] for case in imported["cases"]}
    assert len(names) == len(imported["cases"]) == 13743
    assert set(skipped) <= names and len(skipped) == 188
    assert all(reason.strip() for reason in skipped.values())
    current = ROOT / "vendor/sqlite/source"
    for case in direct["imports"]:
        path = current / case["upstreamPath"]
        assert sha(path) == case["upstreamFileSha256"], path
        text = path.read_text().splitlines(True)
        span = "".join(text[case["startLine"] - 1:case["endLine"]])
        assert hashlib.sha256(span.encode()).hexdigest() == case["sourceSpanSha256"]
        assert case["id"] in span
        assert case["managedTest"] in (ROOT / case["managedFile"]).read_text()
    paths = sorted({p.relative_to(current).as_posix() for p in (current / "test").glob("*.test")} |
                   {c["upstreamPath"] for c in imported["cases"]} | {c["upstreamPath"] for c in direct["imports"]})
    files = []
    for path in paths:
        old = [c for c in imported["cases"] if c["upstreamPath"] == path]
        new = [c for c in direct["imports"] if c["upstreamPath"] == path]
        source = current / path
        files.append(dict(path=path, presentInPinnedTree=source.is_file(),
            pinnedFileSha256=sha(source) if source.is_file() else None,
            previouslyImportedCases=len(old), activePreviouslyImportedCases=sum(c["managedTest"] not in skipped for c in old),
            explicitlySkippedCases=[dict(test=c["managedTest"], reason=skipped[c["managedTest"]]) for c in old if c["managedTest"] in skipped],
            priorSourceHashes=sorted({c["upstreamFileSha256"] for c in old}),
            directlyImportedPinnedCases=[c["id"] for c in new],
            scope="Only individually listed imports have execution evidence; all other cases remain unqualified. File-level completion is not inferred."))
    report = dict(schemaVersion=1, pinnedSourceId=direct["upstreamSourceId"], priorImportVersion=imported["sqliteVersion"],
        parityCases=len(names), parityActiveCases=len(names) - len(skipped),
        directlyImportedPinnedCases=len(direct["imports"]),
        parityExclusionsByReason=dict(Counter(skipped.values())),
        featurePolicy="docs/reference/feature-matrix.md", runtimePolicy="src/PumaDB/Configuration/ScopePolicy.cs",
        publicTestFiles=len(list((current / "test").glob("*.test"))),
        filesWithImportedCases=sum(bool(f["previouslyImportedCases"] or f["directlyImportedPinnedCases"]) for f in files),
        upstreamHarness="Public Tcl suite is not executed as a whole; adapted individual cases run through the managed/native harness.",
        unavailableSuites=direct["unavailableSuites"], files=files)
    path = ROOT / args.output
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(report, indent=2) + "\n")
    print(json.dumps({k: v for k, v in report.items() if k != "files"}, indent=2))


if __name__ == "__main__":
    main()
