#!/usr/bin/env python3
"""Reconcile all 514 pinned methods / 689 source cases with actual TRX executions."""
import argparse
from collections import Counter
import json
from pathlib import Path
from provider_feature_coverage import ROOT, REFERENCE, read_run, digest, EXCLUSIONS

BOUNDARIES = EXCLUSIONS | {
    "upstream/SqliteConnectionTest.Open_works_when_memory_shared": "Shared named memory/cache is outside the engine profile; rejection has separate differential probes.",
    "upstream/SqliteConnectionTest.Open_decrypts_lazily_when_no_password": "Only optional SQLCipher/SQLite3MC profiles declare this method; it is absent from the pinned shipped e_sqlite3 profile and encryption is excluded.",
    "upstream/SqliteConnectionFactoryTest.ReadUncommitted_doesnt_bleed_across_connections": "Read-uncommitted/shared-cache profile is excluded; private-cache WAL isolation and pool cleanup execute separately.",
    **{f"upstream/SqliteConnectionTest.{name}": "Native extension/VFS contract is unavailable; exact supported rejection and reference behavior have separate boundary tests."
       for name in ("EnableExtensions_works", "EnableExtensions_works_when_closed", "LoadExtension_works", "LoadExtension_works_when_closed", "Open_works_when_vfs", "Open_throws_when_vfs_invalid")},
    "upstream/SqliteConnectionFactoryTest.EnableExtensions_doesnt_bleed_across_connections": "Native extension state is outside the managed engine profile.",
}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("release", type=Path)
    parser.add_argument("debug", type=Path)
    parser.add_argument("--output", type=Path, default=REFERENCE / "completion-coverage.json")
    args = parser.parse_args()
    if args.release.resolve() == args.debug.resolve():
        raise ValueError("Release and Debug require distinct execution receipts")
    paths = {"Release": args.release, "Debug": args.debug}
    runs = {name: read_run(path) for name, path in paths.items()}
    inventory = REFERENCE / "test-inventory.json"
    entries = json.loads(inventory.read_text())
    assert len(entries) == 514 and sum(len(e["Cases"]) for e in entries) == 689
    cases, used = [], set()
    for entry in entries:
        profile, method = entry["Id"].split("/", 1)
        type_name, method_name = method.split(".")
        classes = [f"PumaDB.Data.Sqlite.Tests.Upstream.{type_name}"]
        if type_name == "SqliteConnectionTest": classes.append("PumaDB.Data.Sqlite.Tests.Upstream.SqliteConnectionRemainingTest")
        upstream_skip = next((a for a in entry["Attributes"] if "Skip =" in a), None)
        excluded = BOUNDARIES.get(entry["Id"], "Pinned upstream exclusion: " + upstream_skip if upstream_skip else None)
        adaptation = "Namespace/framework translation; original source inputs and assertions retained."
        if type_name == "SqliteConnectionFactoryTest" and not excluded:
            adaptation = "Use private-cache WAL for pool lease tests; inspect internal managed owner identity instead of native handles. Original worker/iteration counts remain unchanged; files are isolated per test."
        if method_name in ("Open_works_when_password", "Open_releases_handle_when_constructor_fails"):
            adaptation = "Pinned unencrypted-bundle rejection and state are retained with the named PUMA_ENCRYPTION_UNSUPPORTED diagnostic."
        for ordinal, case in enumerate(entry["Cases"]):
            observations = {}
            for configuration, run in runs.items():
                names = [method_name + f"#{ordinal:04d}"]
                if len(entry["Cases"]) == 1: names.append(method_name)
                matches = [key for key in run if key[0] in classes and key[1] in names]
                if len(matches) != 1: raise RuntimeError(f"Missing/ambiguous {configuration} {case}: {matches}")
                key = matches[0]
                if (configuration, key) in used: raise RuntimeError("Reused source case execution: " + case)
                used.add((configuration, key))
                expected = "NotExecuted" if excluded else "Passed"
                if run[key]["outcome"] != expected: raise RuntimeError(f"Unexpected {configuration} outcome: {case} {run[key]}")
                observations[configuration] = run[key]
            cases.append(dict(case=case, owner=entry["Owner"], profile=profile,
                              status="excluded" if excluded else "passed", reason=excluded or adaptation, observations=observations))
    result = dict(methods=len(entries), cases=len(cases), inventorySha256=digest(inventory),
                  outcomes=dict(Counter(c["status"] for c in cases)),
                  sources={"upstream": dict(methods=len(entries), cases=len(cases))},
                  runs={name: dict(path=path.as_posix(), sha256=digest(path), uniqueExecutions=len(runs[name]), outcomes=dict(Counter(r["outcome"] for r in runs[name].values()))) for name, path in paths.items()}, coverage=cases)
    args.output.write_text(json.dumps(result, indent=2) + "\n")
    print(json.dumps({k: v for k, v in result.items() if k != "coverage"}, indent=2))


if __name__ == "__main__":
    main()
