#!/usr/bin/env python3
"""Verify the fresh M21 inputs and derive a disjoint, loss-preserving opportunity ledger."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[1]
R = runpy.run_path(str(ROOT / "tools/report-m15-baseline.py"))
P = runpy.run_path(str(ROOT / "tools/report-m18-planning.py"))
H = runpy.run_path(str(ROOT / "tools/report-m21-planning.py"))
TARGETS = {"below1.2x": 241, "below1.6x": 361}
OWNERS = dict(zip(P["GROUPS"], (
    "M21.2", "M21.4", "M21.5", "M21.6", "M21.9", "M21.9",
    "M21.10", "M21.7/M21.8", "M21.10", "M21.10", "protected common controls")))


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def key(row):
    return (row["family"], *R["identity"](row))


def proof(path):
    return dict(path=str(path.relative_to(ROOT)), sha256=sha(path))


def load_current():
    path = ROOT / "benchmarks/results/m21-baseline-macos-summary.json"
    data = json.loads(path.read_text())
    manifest = ROOT / data["manifest"]
    assert sha(manifest) == data["manifestSha256"]
    inputs = json.loads(manifest.read_text())
    assert inputs.get("completedUtc") and inputs["independentRuns"] == 2
    reports, raw = set(), {}
    for run in inputs["runs"]:
        assert run["engineSha256"] == data["engineSha256"]
        for output in run["reports"]:
            report = ROOT / output["path"]
            assert sha(report) == output["sha256"]
            assert report not in reports
            reports.add(report)
            for row in json.loads(report.read_text())["measurements"]:
                identity = (output["family"], *R["identity"](row))
                raw.setdefault(identity, []).append((row, output["path"]))
    assert len(reports) == data["reportCount"] == 56
    assert len(data["measurements"]) == data["populationCount"] == len(raw) == 448
    assert not data["unavailable"]
    for row in data["measurements"]:
        observations = raw[key(row)]
        assert len(observations) == 2
        for i, (item, _) in enumerate(observations):
            assert item["slowdown"] == row["slowdown"][i]
            assert item["managed"]["elapsedMs"] == row["managedMedianMs"][i]
            assert item["native"]["elapsedMs"] == row["nativeMedianMs"][i]
            assert math.isclose(item["slowdown"], item["managed"]["elapsedMs"] / item["native"]["elapsedMs"], rel_tol=1e-12)
    assert R["threshold_counts"](data["measurements"]) == data["thresholdCounts"]
    return data, proof(path), raw


def experiments(row, group):
    if group == "Shared SQL preparation": return ["prepare-facts", "semantic-build"]
    if group == "Query and aggregate execution":
        return ["execution-layout", "sort-working-set"]
    if group == "JSON and scalar execution": return ["json-reuse"]
    if group == "FTS reads": return ["fts-read"]
    if group == "RTREE": return ["rtree-nodes"]
    if group == "Managed callbacks and API": return ["callback-boundary"]
    if group == "FTS writes and merge":
        return ["fts-merge"] if row["family"] == "fts-merge" else ["fts-pending", "fts-merge"]
    if group == "Primitive controls": return ["codec-consumers"]
    return ["storage-maintenance"]


def render(data):
    lines = ["# M21.0 fresh macOS opportunity ledger", "",
        "[Foundation report](performance-m21-foundation.md) · [Experiment contracts](performance-m21-experiments.md) · "
        "[Machine-readable ledger](../../benchmarks/results/m21-foundation-ledger.json).", "",
        "The 448 identities and original budgets are unchanged. Both independent unrounded ratios must be strictly below a threshold. "
        "Counts are cumulative and unweighted. Historical M20 movements use identical engine bytes; none is an optimization claim. "
        "Absolute times, units, allocations, raw report links, native contracts, source hashes, control membership, "
        "all historical flags and gained **and lost** passes are retained in the JSON.", "",
        "| Disjoint group | Cases | Owner | <1× | <1.2× | <1.6× | <2× | <5× | Extra <1.6× at −10% / −20% / −30% |",
        "| --- | ---: | --- | ---: | ---: | ---: | ---: | ---: | --- |"]
    for group in data["groups"]:
        counts = " | ".join(str(group["thresholdCounts"][f"below{t:.1f}x"]) for t in R["THRESHOLDS"])
        sensitivity = " / ".join(str(group["additionalPassesIfEachMissImproved"]["1.6"][str(c)]) for c in (.1, .2, .3))
        lines.append(f"| {group['group']} | {group['scenarios']} | {group['owner']} | {counts} | {sensitivity} |")
    lines += ["", "Sensitivity assumes unchanged native time and applies a uniform cut to every miss in one disjoint group. "
        "It measures arithmetic opportunity, **not predicted gains**. Candidate experiments can overlap these groups and must never be summed as independent wins.", "",
        "| Threshold | M20 | M21 | Gained | Lost |",
        "| --- | ---: | ---: | ---: | ---: |"]
    for name, movement in data["thresholdMovements"].items():
        lines.append(f"| {name} | {data['historicalCounts'][name]} | {data['thresholdCounts'][name]} | {len(movement['gained'])} | {len(movement['lost'])} |")
    lines += ["", "## All 448 identities", "",
        "Every row has one disjoint owner. `P` protects a common control or a current <1.6× pass. "
        "Cuts reach the boundary only; strict passing needs a larger saving and repeatable headroom.", "",
        "| ID | Family / scenario | Ratios 1 / 2 | Cut to 1.2× | Cut to 1.6× | Protected |",
        "| --- | --- | ---: | ---: | ---: | --- |"]
    for group in P["GROUPS"]:
        lines.append(f"| | **{group} — {OWNERS[group]}** | | | | |")
        for row in sorted((r for r in data["measurements"] if r["group"] == group), key=lambda r: r["worstRatio"], reverse=True):
            name = (row["family"] + " / " + row["scenario"]).replace("|", "\\|")
            ratios = " / ".join(f"{v:.4f}×" for v in row["slowdown"])
            cuts = row["reductionToBoundary"]
            lines.append(f"| {row['id']} | {name} | {ratios} | {cuts['1.2']:.1%} | {cuts['1.6']:.1%} | {'P' if row['protected'] else ''} |")
    lines += ["", "Regenerate with `python3 tools/report-m21-foundation.py`; verify with `--check`. "
        "Both validate the frozen source/engine/harness/native inputs, current raw observations, historical inputs, "
        "and all 448 identities. Supplemental measurements never replace primary rows."]
    return "\n".join(lines) + "\n"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true")
    parser.add_argument("--verify-current", action="store_true", help="Also require the checkout to match the original source freeze; omit after later implementation changes")
    args = parser.parse_args()
    current, current_proof, raw = load_current()
    historical, historical_proof = H["load_baseline"]("macos")
    old = {key(r): r for r in historical}
    assert set(old) == {key(r) for r in current["measurements"]}
    assert historical_proof["engineSha256"] == current["engineSha256"]
    source_path = ROOT / "benchmarks/results/m21-start-source-manifest.json"
    source = json.loads(source_path.read_text())
    for name, digest in source["sourceFiles"].items():
        assert sha(ROOT / source["sourceDirectory"] / name) == digest, name
        if args.verify_current:
            assert sha(ROOT / name) == digest, name
    for name, digest in source["providerFiles"].items():
        assert sha(ROOT / name) == digest, name
    archive = ROOT / "artifacts/performance/m21-start"
    archive_proof = json.loads((archive / "provenance.json").read_text())
    for name, digest in archive_proof["archiveFiles"].items(): assert sha(archive / name) == digest, name
    for name, digest in archive_proof["nativeFiles"].items(): assert sha(ROOT / name) == digest, name
    controls_path = ROOT / "benchmarks/results/m21-common-untiered-review.json"
    controls = json.loads(controls_path.read_text())
    assert controls["scenarioCount"] == 28
    # Common-control family aliases describe filters; the workload's remaining
    # identity fields are unchanged. Include every matching primary scenario.
    common = {tuple(r["identity"][1:]) for r in controls["rows"]}
    rows = []
    for number, item in enumerate(current["measurements"], 1):
        row = {k: v for k, v in item.items() if k not in ("native", "managed", "status", "minimumManagedReductionTo1_2Percent")}
        before = old[key(item)]
        group, worst = P["group"](item), max(item["slowdown"])
        time_change = [100 * (a / b - 1) for a, b in zip(item["managedMedianMs"], before["managedMedianMs"])]
        ratio_change = [100 * (a / b - 1) for a, b in zip(item["slowdown"], before["slowdown"])]
        row.update(id=f"S{number:03d}", identity=key(item), group=group, owner=OWNERS[group],
            candidateExperiments=experiments(item, group), worstRatio=worst,
            currentBand=next((f"<{t:g}x" for t in R["THRESHOLDS"] if worst < t), ">=5x"),
            reductionToBoundary={str(t): max(0, 1 - t / worst) for t in (1.2, 1.6)},
            commonControl=R["identity"](item) in common,
            protected=worst < 1.6 or R["identity"](item) in common or group == "Ordinary SQL and DML controls",
            rawReports=[p for _, p in raw[key(item)]],
            historical=dict(slowdown=before["slowdown"], managedMedianMs=before["managedMedianMs"],
                nativeMedianMs=before["nativeMedianMs"], managedChangePercent=time_change, ratioChangePercent=ratio_change,
                flags={str(t): min(time_change) > t or min(ratio_change) > t for t in (5, 10, 30)}))
        rows.append(row)
    groups = []
    for name in P["GROUPS"]:
        members = [r for r in rows if r["group"] == name]
        groups.append(dict(group=name, owner=OWNERS[name], scenarios=len(members), thresholdCounts=R["threshold_counts"](members),
            additionalPassesIfEachMissImproved={str(t): {str(c): sum(r["worstRatio"] >= t and r["worstRatio"] * (1-c) < t for r in members)
                for c in (.1, .2, .3)} for t in (1.2, 1.6)}))
    counts = R["threshold_counts"](rows)
    movements = {f"below{t:.1f}x": dict(
        gained=[r["id"] for r in rows if r["worstRatio"] < t <= max(r["historical"]["slowdown"])],
        lost=[r["id"] for r in rows if max(r["historical"]["slowdown"]) < t <= r["worstRatio"]]) for t in R["THRESHOLDS"]}
    for name, change in movements.items():
        assert historical_proof["thresholdCounts"][name] + len(change["gained"]) - len(change["lost"]) == counts[name]
        assert sum(g["thresholdCounts"][name] for g in groups) == counts[name]
    data = dict(kind="m21-fresh-foundation-ledger", schemaVersion=1, current=current_proof, historical=historical_proof,
        sourceManifest=proof(source_path), controlManifest=proof(controls_path), engineSha256=current["engineSha256"],
        nativeSourceId=current["nativeSourceId"], originalMemoryPolicy=True, scenarioCount=448, unavailable=current["unavailable"],
        thresholdCountRule=R["THRESHOLD_COUNT_RULE"], thresholdCounts=counts,
        historicalCounts=historical_proof["thresholdCounts"], targets=TARGETS,
        netAdditionalPassesRequired={name: target-counts[name] for name, target in TARGETS.items()},
        thresholdMovements=movements, historicalFlags={str(t): [r["id"] for r in rows if r["historical"]["flags"][str(t)]] for t in (5, 10, 30)},
        historicalAttribution="Identical engine bytes; historical movement is not a code change. All flags and threshold losses retained. Matched controls and calibration are separate; they never replace these 448 observations.",
        groups=groups, measurements=rows)
    for path, text in {
        ROOT / "benchmarks/results/m21-foundation-ledger.json": json.dumps(data, indent=2) + "\n",
        ROOT / "docs/performance/performance-m21-foundation-ledger.md": render(data),
    }.items():
        if args.check: assert path.read_text() == text, f"Stale output: {path}"
        else: path.write_text(text)
    print(json.dumps(dict(scenarios=448, counts=counts, historicalFlags={k: len(v) for k, v in data["historicalFlags"].items()},
        thresholdMovement={k: {n:len(ids) for n,ids in v.items()} for k,v in movements.items()}, checked=args.check)))


if __name__ == "__main__":
    main()
