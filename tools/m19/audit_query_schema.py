#!/usr/bin/env python3
"""Reconcile M19.3/.4 source selection independently of passing test counts.

A recorded source owner is evidence, not proof that every conditional branch
has been ported. This guard prevents whole files disappearing between the
upstream inventory, the explicit milestone families and the ownership ledgers.
Unfinished work stays visible even when all registered tests pass.
"""
import argparse
import collections
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SUITE = ROOT / "tests/PumaDB.SqliteParityTests"
STATE = SUITE / "UpstreamM19"
CURRENT = {"M19.3", "M19.4"}
EVIDENCE = ("admission", "manual-equivalents", "source-boundaries",
            "source-guards", "mixed-source-reviews")


def require(condition, message):
    if not condition:
        raise ValueError(message)


def candidates(inventory, scopes):
    paths = {item["path"] for item in inventory["sqliteScripts"]
             if item["reviewTask"] in CURRENT}
    paths.update(item["path"] for item in scopes["records"]
                 if CURRENT.intersection(item["retainedTasks"]))
    # The milestone explicitly names collation and nested-savepoint SQL.
    # The initial filename router assigned these families wholly to API/storage.
    paths.update(item["path"] for item in inventory["sqliteScripts"]
                 if Path(item["path"]).stem.startswith(("collate", "savepoint")))
    return paths


def reconcile(expected, evidence, reviews):
    by_path = {}
    for item in reviews:
        path = item["path"]
        require(path not in by_path, "Duplicate source review: " + path)
        require(path in expected, "Review outside candidate population: " + path)
        require(item["reason"].strip(), "Empty source disposition: " + path)
        status = item["status"]
        require(status in ("open", "later", "excluded-profile", "historical-complete"),
                "Unknown source disposition: " + path)
        tasks = set(item["tasks"])
        if status == "open":
            require(bool(CURRENT.intersection(tasks)), "Open work lost its current milestone: " + path)
        elif status == "later":
            require(bool(tasks) and not CURRENT.intersection(tasks), "Invalid later route: " + path)
        elif status == "excluded-profile":
            require(bool(item.get("guard")), "Profile exclusion lacks a source guard: " + path)
        else:
            require(bool(item.get("historicalOwners")), "Historical completion lacks owners: " + path)
            require(bool(item.get("nativeEvidence")), "Historical completion lacks original population: " + path)
        by_path[path] = item
    missing = sorted(expected - set(evidence) - set(by_path))
    require(not missing, "Unaccounted candidate sources: " + ", ".join(missing))
    # An ownership entry alone must not silently close a previously open file.
    # Keep its review until the remaining assertions are explicitly reconciled.
    return by_path


def check(require_complete=False):
    read = lambda path: json.loads(path.read_text())
    inventory = read(SUITE / "UpstreamAudit/inventory.json")
    scopes = read(STATE / "scope-reviews.json")
    review = read(STATE / "query-schema-reviews.json")
    expected = candidates(inventory, scopes)
    evidence = collections.defaultdict(list)
    for name in EVIDENCE:
        for item in read(STATE / (name + ".json"))["files"]:
            evidence[item["path"]].append(name)
    by_path = reconcile(expected, evidence, review["files"])
    old = read(SUITE / "Upstream/cases.json")["cases"]
    old_by_name = {item["managedTest"]: item for item in old}
    profiles = read(STATE / "corpus.json")["profiles"]
    files = []
    for path in sorted(expected):
        source = ROOT / "vendor/sqlite/source" / path
        body = source.read_bytes()
        sha = hashlib.sha256(body).hexdigest()
        item = by_path.get(path)
        if item:
            require(item["sourceSha256"] == sha, "Source drift reopens review: " + path)
            require(item["reviewedLines"] == len(body.splitlines()), "Source boundary drift: " + path)
            if item["status"] == "excluded-profile":
                guard = item["guard"]
                text = b"".join(body.splitlines(keepends=True)[guard["startLine"] - 1:guard["endLine"]])
                require(hashlib.sha256(text).hexdigest() == guard["sha256"], "Guard drift: " + path)
                for profile in profiles:
                    enabled = {(option if isinstance(option, str) else option[0]).split("=")[0]
                               for option in profile["compileOptions"]}
                    require(not enabled.intersection(item["excludedCompileOptions"]),
                            "Enabled profile reopens review: " + path)
            if item["status"] == "historical-complete":
                owners = item["historicalOwners"]
                require(len(set(owners)) == len(owners), "Repeated historical owner: " + path)
                for name in owners:
                    owner = old_by_name.get(name, {})
                    require(owner.get("upstreamPath") == path and owner.get("status") == "ported",
                            "Missing historical owner: " + name)
                native = item["nativeEvidence"]
                data = (ROOT / native["events"]).read_bytes()
                require(hashlib.sha256(data).hexdigest() == native["sha256"], "Native population receipt drift: " + path)
                assertions = [json.loads(line) for line in data.splitlines()]
                assertions = [event for event in assertions if event["kind"] == "assertion-end"]
                require(all(event["status"] == "passed" for event in assertions), "Failed native historical population: " + path)
                require(collections.Counter(event["id"] for event in assertions) ==
                        collections.Counter(old_by_name[name]["id"] for name in owners),
                        "Historical owners do not match original population: " + path)
        files.append(dict(path=path, sourceSha256=sha, evidence=sorted(set(evidence[path])),
                          reviewStatus=item["status"] if item else "recorded-evidence",
                          tasks=item["tasks"] if item else []))
    counts = collections.Counter(item["reviewStatus"] for item in files)
    summary = dict(candidateSources=len(files), dispositions=dict(sorted(counts.items())),
                   unaccountedSources=0, passingAssertionsAdded=0, skippedAssertionsAdded=0)
    require(review["summary"] == summary, "Query/schema review summary drift")
    if require_complete:
        require(not counts["open"], f"M19.3/.4 remain open: {counts['open']} source reviews have retained work")
    return dict(summary=summary, files=files,
                boundary="Source-selection reconciliation only; evidence presence does not certify whole-file or conditional-branch completion. Probes and later routes add no registered test credit.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--require-complete", action="store_true")
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    result = check(args.require_complete)
    if args.output:
        with args.output.open("x") as output:
            json.dump(result, output, indent=2)
            output.write("\n")
    print(json.dumps(result["summary"], indent=2))


if __name__ == "__main__":
    main()
