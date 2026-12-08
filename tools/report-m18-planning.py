#!/usr/bin/env python3
"""Derive the M18 planning inventory from retained measurements; does not run benchmarks."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
THRESHOLDS = (1, 1.2, 1.6, 2, 5)
GROUPS = [
    "Shared SQL preparation", "Query and aggregate execution", "JSON and scalar execution",
    "FTS reads", "RTREE", "Managed callbacks and API", "Transfer and maintenance",
    "FTS writes and merge", "Storage controls", "Primitive controls", "Ordinary SQL and DML controls",
]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def group(row):
    family, workload = row["family"], row.get("workload", "")
    if family == "m5-prepare" or row.get("phase") == "prepare":
        return "Shared SQL preparation"
    if family == "queries" or family == "parity-functions" and workload not in (
            "math_numeric", "math_transcendental", "json_filtered_key"):
        return "Query and aggregate execution"
    if family in ("builtins", "parity-functions"):
        return "JSON and scalar execution"
    if family.startswith("fts-"):
        return "FTS reads" if family == "fts-lookup" else "FTS writes and merge"
    if family == "extensions":
        if row["module"] == "rtree":
            return "RTREE"
        return "FTS reads" if workload in (
            "term", "phrase", "prefix", "prefix-indexed", "rowid-point", "rank-top10", "snippet") else "FTS writes and merge"
    if family == "api":
        return "Managed callbacks and API"
    if family.startswith("m1-"):
        return "Primitive controls"
    if family == "parity-maintenance":
        return "Transfer and maintenance"
    if family.startswith(("m2-", "m3-", "m4-")):
        return "Storage controls"
    assert family in ("m6-execution", "m7-dml", "m7-dml-long", "m7-maintenance", "sql"), family
    return "Ordinary SQL and DML controls"


def counts(rows):
    return {f"below{t:.1f}x": sum(max(r["slowdown"]) < t for r in rows) for t in THRESHOLDS}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--baseline", default="benchmarks/results/m14-sync-final-summary.json")
    args = parser.parse_args()
    baseline = json.loads((ROOT / args.baseline).read_text())
    assert baseline["scenarioCount"] == 448 and baseline["independentRuns"] == 2
    assert sha(ROOT / baseline["manifest"]) == baseline["manifestSha256"]
    current = sha(ROOT / "src/PumaDB/bin/Release/net10.0/PumaDB.dll")
    assert current == baseline["engineSha256"], "Refresh the baseline before assigning a changed core its old ratios"
    rows = []
    for original in baseline["measurements"]:
        assert len(original["slowdown"]) == 2 and all(r > 0 for r in original["slowdown"])
        worst = max(original["slowdown"])
        rows.append(dict(identity=original["family"] + " :: " + original["scenario"],
                         family=original["family"], scenario=original["scenario"], group=group(original),
                         slowdown=original["slowdown"], worstRatio=worst,
                         passes=counts([original]),
                         reductionToBoundary={str(t): max(0, 1 - t / worst) for t in (1.2, 1.6)},
                         nativeMedianMs=original["nativeMedianMs"], managedMedianMs=original["managedMedianMs"],
                         operationsPerRepeat=original.get("operationsPerRepeat"), operationUnit=original.get("operationUnit"),
                         allocatedBytesPerOperation=original.get("allocatedBytesPerOperation"),
                         comparisonCaveat=original.get("comparisonCaveat")))
    assert len(rows) == len({r["identity"] for r in rows}) == 448
    totals = counts(rows)
    assert totals == baseline["thresholdCounts"]
    groups = []
    for name in GROUPS:
        members = [r for r in rows if r["group"] == name]
        passed = counts(members)
        groups.append(dict(group=name, scenarios=len(members), thresholdCounts=passed,
                           misses={str(t): len(members) - passed[f"below{t:.1f}x"] for t in (1.2, 1.6)},
                           additionalPassesIfEachMissImproved={str(t): {str(cut): sum(
                               r["worstRatio"] >= t and r["worstRatio"] * (1 - cut) < t for r in members)
                               for cut in (.1, .2, .3)} for t in (1.2, 1.6)}))
    assert sum(g["scenarios"] for g in groups) == 448
    sensitivity = [dict(managedTimeReduction=cut, thresholdCounts={str(t): sum(
        r["worstRatio"] * (1 - cut) < t for r in rows) for t in (1.2, 1.6)})
        for cut in (0, .05, .1, .15, .2, .25, .3)]
    output = dict(schemaVersion=1, kind="m18-planning-not-new-measurements", generatedUtc=datetime.now(timezone.utc).isoformat(),
                  baseline=dict(path=args.baseline, sha256=sha(ROOT / args.baseline),
                                measuredFromUtc=baseline["measuredFromUtc"], measuredToUtc=baseline["measuredToUtc"]),
                  engineSha256=current, nativeSourceId=baseline["nativeSourceId"], scenarioCount=448,
                  thresholdCounts=totals, targets={"below1.2x": 241, "below1.6x": 361},
                  netAdditionalPassesRequired={"below1.2x": 241 - totals["below1.2x"], "below1.6x": 361 - totals["below1.6x"]},
                  rule="Both unrounded independent ratios strictly below threshold; cumulative counts. Required reductions reach the boundary, so acceptance needs a larger reduction. Sensitivity is arithmetic with fixed native time, not a forecast.",
                  groups=groups, sensitivity=sensitivity, measurements=rows)
    json_path = ROOT / "benchmarks/results/m18-planning-inventory.json"
    json_path.write_text(json.dumps(output, indent=2) + "\n")
    lines = ["# M18 planning inventory", "",
             "Derived from the retained [M14 synchronous summary](../../" + args.baseline + "). These are existing macOS measurements, not a new benchmark run. The current core Release binary matches the measured binary. The [M18 research and priorities](performance-m18-plan.md) explain candidate mechanisms and risks; the [active roadmap](../todo.md) defines implementation and qualification tasks.", "",
             "Both unrounded independent ratios must be strictly below each threshold. Counts are cumulative. Groups below are disjoint, so shared-code opportunities cannot be counted twice. Preparation rows from queries, built-ins and parity functions belong to shared SQL preparation, not their execution groups.", "",
             "| Scenarios | <1× | <1.2× | <1.6× | <2× | <5× |", "| ---: | ---: | ---: | ---: | ---: | ---: |",
             "| 448 | " + " | ".join(str(totals[f"below{t:.1f}x"]) for t in THRESHOLDS) + " |", "",
             "Goals: **at least 241 below 1.2× and 361 below 1.6×**, requiring **62 and 105 net new passes** from this baseline. Losses in previously passing rows subtract from gains.", "",
             "## Disjoint opportunity groups", "",
             "The last three columns are arithmetic opportunities: additional <1.6× passes if every current miss in that group became 10%, 20% or 30% faster with native time fixed. They are not predictions or permission to slow protected scenarios.", "",
             "| Group | Scenarios | <1.2× | <1.6× | Misses <1.2× | Misses <1.6× | +passes at −10% | at −20% | at −30% |",
             "| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |"]
    for g in groups:
        capacity = g["additionalPassesIfEachMissImproved"]["1.6"]
        lines.append(f"| {g['group']} | {g['scenarios']} | {g['thresholdCounts']['below1.2x']} | {g['thresholdCounts']['below1.6x']} | {g['misses']['1.2']} | {g['misses']['1.6']} | {capacity['0.1']} | {capacity['0.2']} | {capacity['0.3']} |")
    lines += ["", "## Arithmetic sensitivity", "",
              "A uniform improvement is not a realistic implementation model. This table quantifies why a few small micro-optimizations cannot establish the requested milestone: even a hypothetical 25% reduction everywhere yields only 356 below 1.6×.", "",
              "| Hypothetical managed-time reduction | Count <1.2× | Count <1.6× |", "| ---: | ---: | ---: |"]
    for row in sensitivity:
        lines.append(f"| {row['managedTimeReduction']:.0%} | {row['thresholdCounts']['1.2']} | {row['thresholdCounts']['1.6']} |")
    lines += ["", "## All 448 identities", "",
              "Cuts use the worse of the two ratios: `max(0, 1 - threshold / worstRatio)`. They reach the mathematical boundary; a strict pass requires more, plus measurement headroom. Zero means already passing unless a ratio is exactly on the boundary. Contract differences stay in the machine-readable inventory and original reports. A large ratio with a tiny denominator is not automatically a high-value target.", "",
              "| Group / scenario | Ratio run 1 / 2 | Cut to 1.6× boundary | Cut to 1.2× boundary |", "| --- | ---: | ---: | ---: |"]
    for name in GROUPS:
        for row in sorted((r for r in rows if r["group"] == name), key=lambda r: r["worstRatio"], reverse=True):
            a, b = row["slowdown"]
            label = (row["family"] + " / " + row["scenario"]).replace("|", "\\|")
            cuts = row["reductionToBoundary"]
            lines.append(f"| {label} | {a:.4f}× / {b:.4f}× | {cuts['1.6']:.1%} | {cuts['1.2']:.1%} |")
    lines += ["", f"Core SHA-256: `{current}`. Baseline summary SHA-256: `{output['baseline']['sha256']}`.", "",
              "[Machine-readable inventory](../../benchmarks/results/m18-planning-inventory.json). Regenerate with `python3 tools/report-m18-planning.py`; this command performs no tests or benchmarks and does not update historical measurement files."]
    (ROOT / "docs/performance/performance-m18-planning-inventory.md").write_text("\n".join(lines) + "\n")
    print(json.dumps(dict(scenarios=len(rows), counts=totals, netNewPasses=output["netAdditionalPassesRequired"],
                         groups=[{k: g[k] for k in ("group", "scenarios", "misses")} for g in groups]), indent=2))


if __name__ == "__main__":
    main()
