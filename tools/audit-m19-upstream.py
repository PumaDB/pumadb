#!/usr/bin/env python3
"""Inventory public SQLite corpora and registered ports; never infer whole-file coverage.

Offline: uses the pinned source tree/archives, the original import metadata and
the retained test-dbs manifest. It does not execute Tcl or corpus SQL. --check
compares a fresh inventory with the checked-in result without rewriting it.
"""

import argparse
from collections import Counter, defaultdict
import hashlib
import json
from pathlib import Path
import re
import sqlite3
import zipfile


ROOT = Path(__file__).resolve().parents[1]
SUITE = ROOT / "tests/PumaDB.SqliteParityTests"
AUDIT = SUITE / "UpstreamAudit"
SOURCE = ROOT / "vendor/sqlite/source"
TEST_SUFFIXES = {".test", ".tes", ".subtest"}
OPTIONAL = {"expert", "intck", "rbu", "recover", "session", "vec1"}
DRIVERS = {
    "all", "full", "quick", "veryquick", "extraquick", "permutations",
    "mallocAll", "fts3", "rtree", "session", "rbu",
}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def digest(data):
    return hashlib.sha256(data).hexdigest()


def read_json(path):
    return json.loads(path.read_text())


def archive_files(path):
    with zipfile.ZipFile(path) as archive:
        return {name.split("/", 1)[1]: archive.read(name)
                for name in archive.namelist() if "/" in name and not name.endswith("/")}


def span(data, first, last):
    return b"".join(data.splitlines(keepends=True)[first - 1:last])


def task_for(path):
    """Routing only. Mixed files still require case/branch review in M19.1/.2."""
    p = Path(path)
    name = p.stem
    parts = p.parts
    if len(parts) > 1 and parts[0] == "ext" and parts[1] in OPTIONAL:
        return "M19.2", "optional-module-outside-profile"
    if path.startswith(("ext/jni/", "ext/wasm/", "autoconf/", "autosetup/")):
        return "M19.2", "binding-or-build-harness-review"
    if path == "test/permutations.test" or name in DRIVERS:
        return "M19.13", "orchestration-and-permutation-review"
    if path.startswith("ext/fts5/"):
        return "M19.8", "retained-feature-case-review"
    if path.startswith("ext/rtree/"):
        return "M19.9", "retained-feature-and-optional-geopoly-review"
    if path.startswith("ext/fts3/") or re.match(r"(?:fts[34]|e_fts3|fts-)", name):
        return "M19.7", "shared-fts4-review-not-blanket-fts3-exclusion"
    if re.match(r"(?:fuzz|dbfuzz|ossfuzz|optfuzz|sessionfuzz)", name):
        return "M19.12", "corpus-and-driver-case-review"
    if name.startswith(("speed", "fp-speed", "kvtest", "wordcount")):
        return "M19.13", "stress-and-supplemental-performance-review"
    if re.match(r"(?:json|date|func|funcapi|math|percentile|round|printf|format|time|like|glob|regexp|soundex|unhex)", name):
        return "M19.5", "builtins-and-optional-function-review"
    if re.match(r"(?:alter|attach|autoindex|autoinc|auth|check|conflict|delete|foreign|fkey|gencol|index|insert|reindex|schema|strict|trigger|update|upsert|without|returning)", name):
        return "M19.4", "schema-and-mutation-case-review"
    if re.match(r"(?:capi|api|bind|blob|busy|collat|column|complete|config|errmsg|errcode|exec|hook|incrblob|interrupt|limit|loadext|malloc|mem|misuse|mutex|notify|ptr|prepare|pragma|progress|releasemem|reset|shared|status|tableapi|thread|trace|uri|vtab|bestindex|test_)", name):
        return "M19.6", "managed-api-or-internal-harness-review"
    if path.startswith("mptest/") or re.match(r"(?:wal|e_wal|jrnl|journal|rollback|savepoint|crash|corrupt|pager|pcache|ioerr|diskfull|lock|exclusive|sync|snapshot|backup|vacuum|avtrans|autovac|mmap|mmapfault|pagesize|btree|btreefault|btreefault2|big|large|nockpt|win32)", name) or "fault" in name:
        return "M19.10", "storage-contract-and-fault-review"
    return "M19.3", "sql-and-regression-case-review"


def supporting_paths(files):
    # Include every non-.test file in test directories, not just files with
    # assertions in their names. C adapters/generators determine Tcl semantics.
    paths = {p for p in files if p.startswith(("test/", "mptest/", "ext/fts5/test/", "ext/wasm/tests/", "ext/jni/src/tests/"))}
    paths |= {p for p in files if any(token in p.lower() for token in ("test", "fuzz", "stress", "bench"))}
    paths |= {p for p in files if re.search(r"(?:^|/)(?:test[^/]*|[^/]*test|[^/]*fuzz[^/]*)\.(?:c|tcl|js|java|html)$", p)}
    paths |= {p for p in files if p.startswith("ext/wasm/") and Path(p).name.startswith(("tester", "speedtest", "test-"))}
    paths |= {p for p in files if p.startswith("ext/rtree/") and Path(p).suffix in {".tcl", ".sql"}}
    paths |= {"main.mk", "Makefile.msc", "doc/testrunner.md", "ext/rtree/README", "tool/fuzzershell.c", "ext/fts3/fts3_test.c"}
    paths |= {p for p in files if p.endswith("_common.tcl")}
    paths |= {"tool/soak1.tcl", "ext/fts3/fts3speed.tcl", "ext/fts3/tool/fts3cov.sh",
              "ext/fts5/tool/fts5cost.tcl", "ext/fts5/tool/fts5speed.tcl", "ext/fts5/tool/fts5txt2db.tcl"}
    # TESTSRC contains test-only optional extensions as well as native adapters.
    makefile = files["main.mk"].decode()
    for block in re.finditer(r"^TESTSRC\s*(?:\+?=)(.*?)(?=^\S|\Z)", makefile, re.M | re.S):
        paths.update(re.findall(r"\$\(TOP\)/([^\s\\]+)", block.group(1)))
    return sorted(p for p in paths if p in files and Path(p).suffix not in TEST_SUFFIXES)


def build(prior_archive):
    metadata = read_json(ROOT / "vendor/sqlite/upstream.json")
    prior = read_json(SUITE / "Upstream/sources.json")
    imported = read_json(SUITE / "Upstream/cases.json")["cases"]
    original_inventory = read_json(SUITE / "Upstream/inventory.json")
    skips = read_json(SUITE / "SkippedTests.json")
    direct = read_json(ROOT / "tests/upstream-imports.json")["imports"]
    names = [c["managedTest"] for c in imported]
    require(len(set(names)) == len(names), "Duplicate imported owner")
    require(set(skips) <= set(names), "Orphan imported skip")
    for c in imported:
        require((ROOT / c["managedFile"]).is_file(), f"Missing registered owner: {c['managedFile']}")

    current_archive = next(a for a in metadata["archives"] if a["kind"] == "source")
    archive_path = ROOT / "vendor/sqlite" / current_archive["archive"]
    raw = archive_path.read_bytes()
    require(len(raw) == current_archive["bytes"] and hashlib.sha3_256(raw).hexdigest() == current_archive["sha3_256"], "Pinned source archive mismatch")
    raw = prior_archive.read_bytes()
    require(len(raw) == prior["sqlite"]["archiveBytes"] and digest(raw) == prior["sqlite"]["archiveSha256"], "Prior source archive mismatch")
    current_files = archive_files(archive_path)
    old_files = archive_files(prior_archive)
    require(current_files["manifest.uuid"].decode().strip() == metadata["source_id"].split()[-1], "Current source ID mismatch")
    require(old_files["manifest.uuid"].decode().strip() == prior["sqlite"]["sourceId"].split()[-1], "Prior source ID mismatch")
    scripts = sorted(p for p in current_files if Path(p).suffix in TEST_SUFFIXES)
    old_scripts = {p for p in old_files if Path(p).suffix in TEST_SUFFIXES}
    require(set(scripts) == {p.relative_to(SOURCE).as_posix() for p in SOURCE.rglob("*") if p.suffix in TEST_SUFFIXES}, "Source tree script inventory differs from archive")
    supports = supporting_paths(current_files)
    for p in scripts + supports:
        require((SOURCE / p).read_bytes() == current_files[p], f"Source tree differs from pinned archive: {p}")

    by_corpus = defaultdict(lambda: defaultdict(list))
    for case in imported:
        by_corpus[case.get("sourceKind", "sqlite")][case["upstreamPath"]].append(case)
    direct_by_path = defaultdict(list)
    for c in direct:
        data = current_files[c["upstreamPath"]]
        require(digest(data) == c["upstreamFileSha256"], "Direct port file hash mismatch")
        require(digest(span(data, c["startLine"], c["endLine"])) == c["sourceSpanSha256"], "Direct port span mismatch")
        require(c["managedTest"] in (ROOT / c["managedFile"]).read_text(), "Missing direct port owner")
        direct_by_path[c["upstreamPath"]].append(c)

    # Old spans are validated against the actual release, not merely trusted
    # because a case ledger contains a hash. Relocation is byte search, not a
    # semantic comparison; setup/control-flow changes still require review.
    drift_counts = Counter()
    drift_cases = []
    setup_hashes = set()
    for p, cases in sorted(by_corpus["sqlite"].items()):
        old_data, current_data = old_files[p], current_files[p]
        for c in cases:
            require(digest(old_data) == c["upstreamFileSha256"], f"Old file mismatch: {p}")
            original_span = span(old_data, c["startLine"], c["endLine"])
            require(digest(original_span) == c["sourceSpanSha256"], f"Old span mismatch: {c['managedTest']}")
            for s in c.get("setupSpans", []):
                setup_key = (s["path"], s["startLine"], s["endLine"], s["sha256"])
                if setup_key not in setup_hashes:
                    require(digest(span(old_files[s["path"]], s["startLine"], s["endLine"])) == s["sha256"], f"Old setup mismatch: {setup_key}")
                    setup_hashes.add(setup_key)
            if old_data == current_data:
                state = "same-file"
            elif original_span == span(current_data, c["startLine"], c["endLine"]):
                state = "same-lines-in-changed-file"
            elif original_span in current_data:
                state = "verbatim-span-found-elsewhere"
            else:
                state = "span-no-longer-verbatim"
            drift_counts[state] += 1
            if old_data != current_data:
                drift_cases.append({"managedTest": c["managedTest"], "path": p, "oldStartLine": c["startLine"], "state": state})

    old_inventory = {f["path"]: f for f in original_inventory["sqliteTests"]}
    files = []
    for p in scripts:
        cases = by_corpus["sqlite"].get(p, [])
        task, route = task_for(p)
        files.append({
            "path": p, "sha256": digest(current_files[p]),
            "sincePriorRelease": "added" if p not in old_files else "unchanged" if current_files[p] == old_files[p] else "changed",
            "priorInventoryDisposition": old_inventory.get(p, {}).get("disposition"),
            "registeredCases": len(cases), "activeRegisteredCases": sum(c["managedTest"] not in skips for c in cases),
            "skippedRegisteredCases": sum(c["managedTest"] in skips for c in cases),
            "parityOwnerFiles": sorted({c["managedFile"] for c in cases}),
            "directEngineAssertionIds": [c["id"] for c in direct_by_path[p]],
            "coverage": "individually-registered-cases-only" if cases else "no-registered-parity-cases",
            "reviewTask": task, "reviewRoute": route,
        })

    selections = read_json(SUITE / "Upstream/slt-selection.json")["files"]
    reviews = {r["path"]: r for r in read_json(SUITE / "Upstream/slt-reviews.json")["reviews"]}
    selection_by_path = defaultdict(list)
    for selected in selections:
        fixture = SUITE / "Fixtures/SqlLogic" / selected["fixture"]
        require(digest(fixture.read_bytes()) == selected["sha256"], f"Changed selected SLT fixture: {fixture}")
        selection_by_path[selected["path"]].append(selected["fixture"])
    slt = []
    for f in original_inventory["sqllogictest"]:
        p = f["path"]
        cases = by_corpus["sqllogictest"].get(p, [])
        review = reviews.get(p, {})
        slt.append({
            "path": p, "fossilSha1": f["fossilSha1"], "originalSha256": f.get("sha256"),
            "registeredCases": len(cases), "selectedFixtures": selection_by_path[p],
            "historicalRecordDispositions": dict(sorted(Counter(r["disposition"] for r in review.get("records", [])).items())),
            "coverage": "registered-records-only" if cases else "no-registered-parity-cases",
            "reviewTask": "M19.11",
        })
    require({f["path"] for f in slt} >= set(by_corpus["sqllogictest"]), "Uncatalogued SLT owner")

    manifest_path = AUDIT / "test-dbs.manifest"
    manifest = manifest_path.read_bytes()
    require(digest(manifest) == "57767d1c3c4daccc3118552baba10827f3337cac5224c4ec017907a3e3f3ff04", "test-dbs manifest mismatch")
    require(b"\nF " in manifest and b"<html" not in manifest.lower(), "Not a Fossil manifest")
    test_dbs = []
    for line in manifest.decode().splitlines():
        if line.startswith("F "):
            _, p, fossil_hash, *_ = line.split()
            test_dbs.append({"path": p, "fossilHash": fossil_hash, "bodyAcquired": False,
                             "coverage": "no-registered-public-corpus-owner",
                             "reviewTask": "M19.2" if p.startswith("rbu/") else "M19.12"})

    fuzzdata = []
    for p in scripts + supports:
        if re.fullmatch(r"test/fuzzdata\d+\.db", p):
            # Read metadata only. No SQL from the xsql payload is executed.
            with sqlite3.connect((SOURCE / p).as_uri() + "?mode=ro&immutable=1", uri=True) as db:
                counts = {table: db.execute(f'SELECT count(*) FROM "{table}"').fetchone()[0] for table in ("db", "xsql", "readme")}
            fuzzdata.append({"path": p, "sha256": digest(current_files[p]), "bytes": len(current_files[p]), "payloadRows": counts,
                             "coverage": "no-registered-public-corpus-owner", "reviewTask": "M19.12"})

    legacy = read_json(SUITE / "Upstream/legacy-reconciliation.json")["cases"]
    orphaned = [{"id": c["id"], "path": "test/" + c["source"], "recordedOwner": c["managedFile"],
                 "recordedOwnerPresent": (ROOT / c["managedFile"]).is_file()} for c in legacy]
    sqlite_paths = set(by_corpus["sqlite"])
    families = []
    for label, pattern in [
        ("FTS3-named (shared FTS4 review)", r"test/fts3.*\.test"),
        ("FTS4-named", r"test/fts4.*\.test"),
        ("FTS5", r"ext/fts5/test/.*\.test"),
        ("RTREE (includes optional geopoly)", r"ext/rtree/.*\.test"),
        ("WAL-named", r"test/wal.*\.test"),
        ("ALTER-named", r"test/alter.*\.test"),
        ("Window functions / CTEs", r"test/(?:window|with).*\.test"),
        ("C API-named", r"test/capi.*\.test"),
    ]:
        subset = [f for f in files if re.fullmatch(pattern, f["path"])]
        families.append({"family": label, "scripts": len(subset), "scriptsWithRegisteredCases": sum(f["registeredCases"] > 0 for f in subset), "registeredCases": sum(f["registeredCases"] for f in subset)})
    summary = {
        "sqliteScripts": len(files), "sqliteScriptsByDirectory": dict(sorted(Counter(str(Path(f["path"]).parent) for f in files).items())),
        "sqliteScriptsBySuffix": dict(sorted(Counter(Path(f["path"]).suffix for f in files).items())),
        "scriptsWithParityCases": len(sqlite_paths & set(scripts)), "scriptsWithoutParityCases": len(set(scripts) - sqlite_paths),
        "sqliteSourceCases": sum(len(c) for c in by_corpus["sqlite"].values()),
        "sqliteSourcePathsRepresented": len(sqlite_paths),
        "sqliteImportedFilesChanged": sum(old_files[p] != current_files[p] for p in sqlite_paths),
        "sqliteImportedSpanStates": dict(sorted(drift_counts.items())),
        "validatedDistinctOldSetupSpans": len(setup_hashes),
        "priorReleaseScripts": len(old_scripts), "addedScripts": len(set(scripts) - old_scripts), "removedScripts": len(old_scripts - set(scripts)),
        "changedScripts": sum(current_files[p] != old_files[p] for p in set(scripts) & old_scripts),
        "scriptsAbsentFromPriorInventoryButPresentInPriorRelease": sorted((set(scripts) - set(old_inventory)) & old_scripts),
        "sltCatalogFiles": len(slt), "sltFilesWithRegisteredCases": len(by_corpus["sqllogictest"]),
        "sltSourceCases": sum(len(c) for c in by_corpus["sqllogictest"].values()),
        "sltSelectedFixturesVerified": len(selections),
        "sltReviewedUnportedRecords": sum(sum(f["historicalRecordDispositions"].get(k, 0) for k in ("hold-resource", "defer-sample-remainder")) for f in slt),
        "allImportedSourceCases": len(imported), "activeImportedSourceCases": len(imported) - len(skips),
        "explicitSkips": len(skips), "skipsByReason": dict(sorted(Counter(skips.values()).items())),
        "directEngineUpstreamAssertions": len(direct),
        "orphanedAlternativeProjectOwnerReferences": sum(not c["recordedOwnerPresent"] for c in orphaned),
        "supportingFilesInventoried": len(supports), "publicFuzzdataDatabases": len(fuzzdata),
        "publicFuzzdataPayloadRows": {k: sum(f["payloadRows"][k] for f in fuzzdata) for k in ("db", "xsql")},
        "testDbsManifestEntries": len(test_dbs),
    }
    input_files = [ROOT / "vendor/sqlite/upstream.json", ROOT / "tests/upstream-imports.json", SUITE / "SkippedTests.json",
                   SUITE / "Upstream/cases.json", SUITE / "Upstream/sources.json", SUITE / "Upstream/inventory.json",
                   SUITE / "Upstream/slt-selection.json", SUITE / "Upstream/slt-reviews.json", SUITE / "Upstream/legacy-reconciliation.json",
                   ROOT / "src/PumaDB/Configuration/ScopePolicy.cs", ROOT / "docs/reference/feature-matrix.md",
                   ROOT / "docs/milestones/milestones-m11.md", Path(__file__).resolve()]
    return {
        "schemaVersion": 1, "auditDate": "2026-10-22",
        "method": "Recursive pinned file/corpus inventory plus registered case/span reconciliation. No Tcl expansion, whole-corpus execution or semantic whole-file completion is inferred. Review routes are not exclusions or admission decisions.",
        "sqlite": {"version": metadata["version"], "sourceId": metadata["source_id"], "archiveUrl": current_archive["url"], "archiveSha3_256": current_archive["sha3_256"]},
        "priorSqlite": {k: prior["sqlite"][k] for k in ("version", "sourceId", "url", "archiveSha256")},
        "sqllogictest": {"revision": prior["sqllogictest"]["revision"], "expectedManifestSha256": prior["sqllogictest"]["manifestSha256"], "freshManifestVerified": False, "limitation": "Official raw endpoints returned HTML browser verification during this audit. Inventory comes from retained pinned import metadata; 622 files is not a verified current-head total."},
        "testDbs": {"manifestUrl": "https://sqlite.org/test-dbs/raw/trunk", "observedDate": "2026-02-27T12:28:41.743", "manifestSha256": digest(manifest), "manifestArtifactSha3_256": hashlib.sha3_256(manifest).hexdigest(), "payloadsExecuted": False},
        "inputSha256": {p.relative_to(ROOT).as_posix(): digest(p.read_bytes()) for p in input_files},
        "summary": summary, "familyExamples": families,
        "sqliteScripts": files,
        "sqliteNonScriptSourceCases": [{"path": p, "registeredCases": len(by_corpus["sqlite"][p]), "reviewTask": "M19.9"} for p in sorted(sqlite_paths - set(scripts))],
        "changedFileCases": drift_cases,
        "sqllogictestFiles": slt,
        "sqliteSupportingFiles": [{"path": p, "sha256": digest(current_files[p]), "reviewTask": task_for(p)[0], "role": "driver-helper-fixture-or-test-only-source; not a case count"} for p in supports],
        "publicFuzzdata": fuzzdata, "testDbsFiles": test_dbs,
        "unresolvedHistoricalOwnerReferences": orphaned,
        "scopeReferences": ["src/PumaDB/Configuration/ScopePolicy.cs", "docs/reference/feature-matrix.md", "docs/milestones/milestones-m11.md"],
        "unavailable": prior["unavailable"],
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--prior-archive", type=Path, default=ROOT / "artifacts/m19-upstream/sqlite-src-3530400.zip")
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    report = build(args.prior_archive)
    rendered = json.dumps(report, indent=2, ensure_ascii=False) + "\n"
    output = AUDIT / "inventory.json"
    if args.check:
        require(output.read_text() == rendered, f"Stale audit: regenerate {output.relative_to(ROOT)}")
    else:
        output.parent.mkdir(parents=True, exist_ok=True)
        output.write_text(rendered)
    print(json.dumps(report["summary"], indent=2))
    print("Inventory verified (no tests executed)." if args.check else f"Wrote {output.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
