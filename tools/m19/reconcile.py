#!/usr/bin/env python3
"""Append scope/ownership/release reviews without changing the historical import."""
import argparse
import collections
import hashlib
import json
from pathlib import Path
import zipfile

ROOT = Path(__file__).resolve().parents[2]
SUITE = ROOT / "tests/PumaDB.SqliteParityTests"
STATE = SUITE / "UpstreamM19"

# Reviewed against the complete 3.53.4 -> 3.54.0 diff, including setup and
# feature guards. These are review decisions, not claims that new cases pass.
REVIEWS = {
    "ext/fts5/test/fts5porter2.test": ("M19.8", "Appended porter/unicode61 long-suffix regression; prior loop goldens unchanged."),
    "ext/fts5/test/fts5prefix2.test": ("M19.8", "All detail modes: minimum signed rowid in a prefix match; retain every mode."),
    "ext/fts5/test/fts5vocab.test": ("M19.8", "Appended BLOB-affinity, NOCASE join, and numeric/BLOB term-boundary assertions; repeated original IDs need occurrence identities."),
    "ext/fts5/test/fts5vocab2.test": ("M19.8", "Empty contentless-delete instance vocabulary and numeric term bound."),
    "ext/rtree/rtree1.test": ("M19.9", "Subnormal/infinite float bounds and new saturating i32 coordinates; preserve generated values and repeated 26.$i IDs."),
    "ext/rtree/rtreeI.test": ("M19.9", "Adds testprefix plus shadow-node BEFORE-trigger IGNORE corruption/reopen regression."),
    "ext/rtree/rtreedoc.test": ("M19.9", "Changed goldens for saturating i32 conversion and outward float rounding; existing GoldenRebases.json retains both versions."),
    "test/aggnested.test": ("M19.3", "10.1 now rejects nested correlated aggregate misuse; adds 11.1-11.3, including empty input. Existing rebase preserves old golden."),
    "test/altercons.test": ("M19.4", "CHECK(NULL) succeeds when adding constraints; appended validation, update and insert failures preserve constraint names."),
    "test/altercons2.test": ("M19.4", "8.1 changes from rejection to successful removal, with new schema-text assertion 8.2; original source now admitted."),
    "test/backup5.test": ("M19.6", "Closes db2 before new fixture; detached destination must fail backup step/finish with unknown-database error."),
    "test/conflict.test": ("M19.4", "OR REPLACE datatype errors roll back the statement inside an explicit transaction, for INSERT and UPDATE."),
    "test/date.test": ("M19.5", "Backward weekday and end-of modifiers, renamed 2.15 IDs, 24:00 normalization/rejection and calendar output; do not match by ID alone."),
    "test/enc.test": ("M19.5", "Large printf text converted to BLOB under UTF-16; byte and character lengths differ."),
    "test/existsexpr2.test": ("M19.3", "New EXISTS ORDER BY elimination compares VDBE programs; retain semantic SQL and review a managed optimizer invariant separately."),
    "test/fts4content.test": ("M19.7", "Mixed FTS3 public alias and retained FTS4 contentless table_info/integrity assertions; exclude only the alias branch."),
    "test/func7.test": ("M19.5", "Expression index coalesce/pi floating precision through json_quote."),
    "test/in4.test": ("M19.3", "DISTINCT IN RHS index reuse compares VDBE programs; separate SQL correctness from native instruction identity."),
    "test/in7.test": ("M19.3", "View/group affinity, aggregate tuple IN, indexed access, RIGHT JOIN tuple reordering; keep the new SQL independently of EQP text."),
    "test/indexexpr1.test": ("M19.4", "Explicit DQS enable/disable brackets legacy section; new nondeterministic UDF index rejection repeats 2310 three times. Keep managed callbacks in scope."),
    "test/intpkey.test": ("M19.4", "Corrected repeated ID 11.1 to 11.2; appended signed 64-bit rowid/REAL lookup endpoints."),
    "test/intreal.test": ("M19.5", "REAL affinity in tables/indexes/generated columns and 48-bit record threshold; native imposter setup needs a managed storage equivalent, not an SQL exclusion."),
    "test/json101.test": ("M19.2", "Adds strdup-owned malformed JSONB traversal. Map the test-only allocator helper through an owned managed scalar; old 26.2 remains unchanged."),
    "test/json108.test": ("M19.5", "Table-function arguments referencing sources to the right, with outer-join barriers; retained planner behavior."),
    "test/jsonb01.test": ("M19.5", "Adds malformed JSONB validation through the strdup test helper."),
    "test/misc8.test": ("M19.6", "Recursive eval extension fails at nesting bound. Native loading ABI is excluded; reentrant managed callback behavior remains in scope."),
    "test/nulls1.test": ("M19.3", "DISTINCT skip-ahead with all NULLS FIRST/LAST and ASC/DESC combinations, indexed and scan controls."),
    "test/rowvalue.test": ("M19.3", "23.110 changed asymmetric scalar-subquery affinity golden; new scalar control 23.120. Preserve old expectation and current rebase."),
    "test/subquery.test": ("M19.3", "EQP adds a bloom filter; 10.3 gains explicit prefix. Do not treat planner text as the SQL result contract."),
    "test/trigger1.test": ("M19.4", "New trigger-step limit plus UPDATE REPLACE trigger conflict; managed limit adaptation and statement abort are retained."),
    "test/values.test": ("M19.3", "IS TRUE/NOT TRUE in VALUES/CTEs, duplicate 20.4 identity, and outer join null-extension over VALUES."),
    "test/windowD.test": ("M19.3", "Appended correlated aggregate/windows over LEFT/RIGHT/FULL joins with NULL data; original full default script admitted."),
    "test/with1.test": ("M19.3", "22.1 gains expression-depth guard and changes error to nested-subquery depth; CTE used as table function must fail."),
}

# These are reviewed source correspondences, not automatic golden rebases or
# execution credit. Broad historical loop spans can include changed neighbors.
NONVERBATIM_SPANS = {
    "ext/fts5/test/fts5porter2.test": {
        (27, 68): (27, 66, "All 30 original vocabulary pairs and loop assertions are unchanged. The old span included trailing whitespace now occupied by the new section; new 2.0 remains a separate M19.8 assertion."),
    },
    "ext/rtree/rtreedoc.test": {
        (49, 275): (49, 276, "Original three-pass RTREE documentation loop, including changed 7.1/7.2 neighbors. Preserve each imported parameter; the broad span does not make every loop assertion a changed golden."),
        (209, 218): (209, 219, "7.1 now saturates i32 coordinates and changes the final minimum input from negative to positive 10^12. The historical rebased negative-input port is not execution of this new positive-input assertion."),
        (219, 228): (220, 229, "7.2 keeps its original input and changes the outward-rounded lower float coordinate to -1000000061440.0."),
        (657, 660): (658, 661, "6-1.1 keeps its input and changes both outward-rounded float endpoint goldens."),
        (643, 707): (644, 708, "Original float-bound loop and parameter population are retained; 1.1 endpoint goldens change within the shared historical span."),
        (1242, 1252): (1243, 1253, "10-1.1 retains its inputs and replaces wrapped i32 output with saturation at signed 32-bit endpoints."),
    },
    "test/aggnested.test": {
        (479, 485): (479, 485, "10.1 changes do_execsql_test to do_catchsql_test and replaces rows with aggregate-misuse error; new 11.* assertions remain distinct."),
    },
    "test/altercons2.test": {
        (173, 175): (173, 175, "8.1 now succeeds when dropping the constraint. New 8.2 independently checks resulting schema text."),
    },
    "test/intpkey.test": {
        (487, 491): (487, 491, "The second historical intpkey-11.1 occurrence becomes intpkey-11.2; SQL and expected hello value are unchanged."),
    },
    "test/date.test": {
        **{(old, old): (new, new, "Spacing-only edit; original SQL, ID and expected value are unchanged.")
           for old, new in ((84, 84), (85, 86), (91, 92), (92, 100), (93, 102), (94, 104), (95, 106), (96, 108), (97, 110))},
        (88, 88): (89, 89, "date-2.4c retains weekday -1 input; newly supported backward weekday changes NULL to 2003-10-20."),
        (89, 89): (90, 90, "date-2.4d changes malformed weakday argument from 1x to -1x; expected NULL remains unchanged."),
        (105, 105): (125, 125, "Old date-2.15a becomes date-2.15c with unchanged SQL/NULL golden. Do not match solely by the old ID."),
        (106, 106): (126, 126, "Old date-2.15b becomes date-2.15d with unchanged SQL/NULL golden. Current date-2.15b tests a different end-of-day input."),
    },
}


def reviewed_nonverbatim(path, case, current):
    first, last, reason = NONVERBATIM_SPANS[path][(case["startLine"], case["endLine"])]
    current_id = case["id"]
    if path == "test/intpkey.test":
        current_id = "intpkey-11.2"
    elif path == "test/date.test":
        current_id = {"date-2.15a": "date-2.15c", "date-2.15b": "date-2.15d"}.get(current_id, current_id)
    return dict(startLine=first, endLine=last, sha256=sha(span(current, first, last)),
                currentId=current_id, review=reason, execution="Source correspondence only; current-case admission remains separate.")


def sha(data):
    return hashlib.sha256(data).hexdigest()


def read(path):
    return json.loads(path.read_text())


def span(data, first, last):
    return b"".join(data.splitlines(keepends=True)[first - 1:last])


def generate():
    audit = read(SUITE / "UpstreamAudit/inventory.json")
    imported = read(SUITE / "Upstream/cases.json")["cases"]
    by_owner = {c["managedTest"]: c for c in imported}
    legacy = read(SUITE / "Upstream/legacy-reconciliation.json")["cases"]
    reviewed_paths = set(REVIEWS) | {"test/" + c["source"] for c in legacy}
    current = {p: (ROOT / "vendor/sqlite/source" / p).read_bytes() for p in reviewed_paths}
    with zipfile.ZipFile(ROOT / "artifacts/m19-upstream/sqlite-src-3530400.zip") as archive:
        prefix = archive.namelist()[0].split("/")[0] + "/"
        old = {p: archive.read(prefix + p) for p in reviewed_paths}
    assert set(REVIEWS) == {c["path"] for c in audit["changedFileCases"]}
    release = []
    for path, (task, review) in REVIEWS.items():
        changes = [c for c in audit["changedFileCases"] if c["path"] == path]
        mappings = []
        for change in changes:
            case = by_owner[change["managedTest"]]
            original = span(old[path], case["startLine"], case["endLine"])
            assert sha(original) == case["sourceSpanSha256"]
            # Exact spans can be relocated without editing their expectations.
            # Changed spans need individually reviewed current counterparts;
            # their semantic execution remains a separate admission decision.
            offsets = []
            offset = current[path].find(original)
            while offset >= 0:
                offsets.append(offset)
                offset = current[path].find(original, offset + 1)
            mapped = None
            context_review = None
            if len(offsets) == 1:
                offset = offsets[0]
                first = current[path][:offset].count(b"\n") + 1
                mapped = dict(startLine=first, endLine=first + len(original.splitlines()) - 1, sha256=sha(original))
            elif path=="test/func7.test" and case["startLine"] in (123,129):
                # The same cos(0) test ID/body appears twice, separated by the
                # radians(60) test. The complete surrounding sequence is
                # unchanged; preserve each occurrence instead of using find's
                # first matching span for both owners.
                context=span(old[path],117,137)
                assert context==span(current[path],117,137)
                assert span(current[path],case["startLine"],case["endLine"])==original
                mapped=dict(startLine=case["startLine"],endLine=case["endLine"],sha256=sha(original))
                context_review=dict(startLine=117,endLine=137,sha256=sha(context),reason="Reviewed unchanged ordered context distinguishes the two func7-pg-400 occurrences.")
            reviewed = reviewed_nonverbatim(path, case, current[path]) if not offsets else None
            mappings.append(dict(managedTest=case["managedTest"], originalId=case["id"],
                oldStartLine=case["startLine"], oldEndLine=case["endLine"], oldSpanSha256=sha(original),
                state=change["state"], currentVerbatimSpan=mapped,
                verbatimCandidateLines=[current[path][:at].count(b"\n") + 1 for at in offsets],
                mappingReview="reviewed ordered source context" if context_review else "ambiguous identical spans; source-context review required" if len(offsets)>1 else "unique verbatim span" if mapped else "reviewed non-verbatim current span; execution separate",
                contextReview=context_review,
                currentReviewedSpan=reviewed,
                disposition="reviewed-source-mapping; current expanded-case admission remains separate"))
        release.append(dict(path=path, oldSha256=sha(old[path]), currentSha256=sha(current[path]),
                            task=task, review=review, mappings=mappings))
    added = []
    for source in audit["sqliteScripts"]:
        if source["sincePriorRelease"] != "added" and source["path"] not in audit["summary"]["scriptsAbsentFromPriorInventoryButPresentInPriorRelease"]:
            continue
        path = source["path"]
        if path.startswith(("ext/vec1/", "ext/rbu/", "ext/session/")):
            module = path.split("/")[1]
            decision, reason, task = "reviewed-scope-exclusion", f"The {module} extension is disabled by default and outside the retained product profile; this extension's test program is not an engine-default owner.", "M19.2"
        else:
            decision, reason, task = "retained-open", "Retained engine or harness behavior; no inherited whole-file skip is accepted.", source["reviewTask"]
            if path == "test/expridx2.test": task, reason = "M19.4", "Retain expression-index update SQL/integrity; compare write-work invariants separately from SQLite's exact native cache-page count."
            if path == "mptest/crash02.subtest": task, reason = "M19.10", "Multi-process crash helper: retain WAL schedules; review rollback-specific branches individually."
            if path == "test/temptrigfault.tes": task, reason = "M19.10", "Temporary-trigger fault harness: retain trigger semantics and map native fault injection to managed equivalents."
            if path == "test/win32shm.test": task, reason = "M19.10", "Windows shared-memory behavior is retained; platform execution is pending, not a macOS pass."
        added.append(dict(path=path, sha256=source["sha256"], disposition=decision, reason=reason, task=task))
    stale = []
    for source in audit["sqliteScripts"]:
        prior = source["priorInventoryDisposition"] or ""
        if not prior.startswith("exclude"):
            continue
        reason = "Old project file policy is not coverage evidence. Review every applicable branch through the current task; managed APIs, stress workloads and native-helper adaptations remain open."
        if "fts3" in source["path"] or "fts4" in source["path"]:
            reason = "Revoke the blanket FTS3 exclusion: retain FTS4 and shared FTS3 internals, separating only the public FTS3 alias."
        if source["reviewRoute"] == "optional-module-outside-profile":
            reason = "Optional module lies outside the default product profile; source-specific retained helper/engine assertions still require branch review before final exclusion."
        stale.append(dict(path=source["path"], sha256=source["sha256"], priorDisposition=prior,
                          disposition="old-blanket-policy-revoked; branch-review-required", task=source["reviewTask"], reason=reason))
    ledger = read(STATE / "admission.json")
    admitted = collections.defaultdict(list)
    for source in ledger["files"]:
        for case in source["cases"]:
            admitted[(source["path"], case["id"])].append(case)
    orphans = []
    for old_owner in legacy:
        key = ("test/" + old_owner["source"], old_owner["id"])
        original = span(old[key[0]], old_owner["startLine"], old_owner["endLine"])
        assert sha(old[key[0]]) == old_owner["sourceSha256"]
        assert sha(original) == old_owner["spanSha256"]
        assert current[key[0]].count(original) == 1, "Historical replacement needs an explicit source-context review"
        first = current[key[0]][:current[key[0]].index(original)].count(b"\n") + 1
        owners = admitted.get(key, [])
        assert len(owners) <= 1, "Ambiguous historical replacement occurrence"
        owner = owners[0] if owners else None
        record = dict(path=key[0], originalId=key[1], originalSpanSha256=old_owner["spanSha256"], absentHistoricalOwner=old_owner["managedFile"])
        record.update(originalSourceSha256=old_owner["sourceSha256"],
                      currentVerbatimSpan=dict(startLine=first, endLine=first + len(original.splitlines()) - 1, sha256=sha(original)))
        if owner:
            assert owner.get("disposition") != "excluded", "An excluded case cannot replace a retained historical owner"
            record.update(disposition="ported-and-passed", owner="tests/PumaDB.SqliteParityTests/Infrastructure/M19SourceTests.cs", managedTest=owner["managedTest"], identity=owner["identity"])
        elif key[1] == "json101-21.1-legacy":
            record.update(disposition="reviewed-scope-exclusion", reason="Requires SQLITE_LEGACY_JSON_VALID, disabled in both product and native profiles. json101-21.1-correct is the retained NULL contract.")
        else:
            record.update(disposition="open", reason="No executing replacement has been admitted yet; the absent file does not count.")
        orphans.append(record)
    skips = []
    for name, reason in read(SUITE / "SkippedTests.json").items():
        case = by_owner[name]
        skips.append(dict(managedTest=name, path=case["upstreamPath"], originalId=case["id"],
                          originalSpanSha256=case["sourceSpanSha256"], disposition="reviewed-scope-exclusion", reason=reason,
                          scopeEvidence="src/PumaDB/Configuration/ScopePolicy.cs; docs/reference/feature-matrix.md",
                          review="Retain only this parameterized journal/legacy schedule; other branches in the same source stay in scope."))
    return dict(schemaVersion=1, auditSnapshotSha256=sha((SUITE / "UpstreamAudit/inventory.json").read_bytes()),
                historicalImportUnchanged=True, releaseReviews=release, addedAndRecoveredSources=added,
                revokedWholeFilePolicies=stale, orphanOwners=orphans, existingSkips=skips,
                verifiedEngineOwners=[dict(path="test/wal.test", originalId="wal-2." + str(i),
                    owner="tests/PumaDB.Tests/M12UpstreamWalTests.cs", method="WalTwoConnectionMvccRetainsUpstreamRowExpectations",
                    disposition="existing-equivalent; no duplicate parity denominator") for i in range(1, 7)],
                summary=dict(reviewedChangedFiles=len(release), reviewedHistoricalSpans=sum(len(r["mappings"]) for r in release),
                    reviewedNonVerbatimSpans=sum(m["currentReviewedSpan"] is not None for r in release for m in r["mappings"]),
                    orphans=dict(collections.Counter(r["disposition"] for r in orphans)), retainedSkips=len(skips)))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    output = STATE / "reconciliation.json"
    result = generate()
    text = json.dumps(result, indent=2) + "\n"
    if args.check:
        if output.read_text() != text: raise ValueError("M19 review/ownership drift")
    else:
        output.write_text(text)
    print(json.dumps(result["summary"], indent=2))


if __name__ == "__main__":
    main()
