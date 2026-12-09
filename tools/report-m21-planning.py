#!/usr/bin/env python3
"""Derive M21 planning evidence from the frozen M20 sweeps; run no benchmarks."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[1]
# Preserve the established disjoint groups and full benchmark identity fields.
PLANNING = runpy.run_path(str(ROOT / "tools/report-m18-planning.py"))
REPORTING = runpy.run_path(str(ROOT / "tools/report-m15-baseline.py"))
GROUPS = PLANNING["GROUPS"]
THRESHOLDS = REPORTING["THRESHOLDS"]
COUNTS = REPORTING["threshold_counts"]
IDENTITY = REPORTING["identity"]
HOSTS = ("macos", "windows", "linux")
TARGETS = {"below1.2x": 241, "below1.6x": 361}


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def key(row):
    return (row["family"], *IDENTITY(row))


def load_baseline(host):
    path = ROOT / f"benchmarks/results/m20-completion-{host}-v2-engine-summary.json"
    summary = json.loads(path.read_text())
    manifest_path = ROOT / summary["manifest"]
    assert sha(manifest_path) == summary["manifestSha256"], manifest_path
    manifest = json.loads(manifest_path.read_text())
    assert manifest.get("completedUtc") and manifest["independentRuns"] == 2
    assert manifest["provenance"]["engineSha256"] == summary["engineSha256"]
    reports = set()
    for run in manifest["runs"]:
        assert run["engineSha256"] == summary["engineSha256"]
        for report in run["reports"]:
            assert sha(ROOT / report["path"]) == report["sha256"], report["path"]
            assert report["path"] not in reports, report["path"]
            reports.add(report["path"])
    rows = summary["measurements"]
    assert summary["populationCount"] == 448 and summary["independentRuns"] == 2
    assert len(rows) == summary["scenarioCount"] == len({key(r) for r in rows})
    assert len(rows) + len(summary["unavailable"]) == 448
    assert len(reports) == summary["reportCount"] == 56
    for row in rows:
        assert len(row["slowdown"]) == len(row["nativeMedianMs"]) == len(row["managedMedianMs"]) == 2
        for ratio, managed, native in zip(row["slowdown"], row["managedMedianMs"], row["nativeMedianMs"]):
            assert all(math.isfinite(v) and v > 0 for v in (ratio, managed, native))
            assert math.isclose(ratio, managed / native, rel_tol=1e-12)
    assert COUNTS(rows) == summary["thresholdCounts"]
    proof = {k: summary[k] for k in ("manifest", "manifestSha256", "engineSha256", "gitCommit",
             "nativeSourceId", "measuredFromUtc", "measuredToUtc", "scenarioCount",
             "populationCount", "unavailable", "thresholdCounts")}
    proof.update(path=str(path.relative_to(ROOT)), sha256=sha(path), verifiedRawReports=len(reports))
    return rows, proof


def render(output):
    lines = ["# M21 planning inventory", "",
        "Derived from the completed M20 sweeps on 2026-11-02. **No new performance run** is represented here. "
        "These historical engine hashes are not asserted to match an arbitrary later checkout. "
        "[M21.0](../archive/todo-m21-2026-12-08.md#m210--freeze-the-starting-point-and-reproduce-the-macos-baseline) requires a fresh matched baseline before implementation claims.", "",
        "[Research and candidate mechanisms](performance-m21-plan.md). "
        "[All input hashes, times, allocations, identities and target distances](../../benchmarks/results/m21-planning-inventory.json).", "",
        "Slowdown is managed median / native median. Both unrounded independent ratios must be strictly below "
        "each threshold. Counts are cumulative, unweighted and use the original 448 denominator; "
        "they are not an application-wide speedup. Supplemental provider, async, runtime and memory-profile rows stay separate.", "",
        "| Retained platform sweep | Measured / 448 | <1× | <1.2× | <1.6× | <2× | <5× |",
        "| --- | ---: | ---: | ---: | ---: | ---: | ---: |"]
    for host, proof in output["baselines"].items():
        counts = " | ".join(str(proof["thresholdCounts"][f"below{t:.1f}x"]) for t in THRESHOLDS)
        lines.append(f"| [{host}](../../{proof['path']}) | {proof['scenarioCount']} / 448 | {counts} |")
    lines += ["", "Windows keeps `m2-vfs/canonical_path_has_moved` unavailable because native win32 lacks "
        "`SQLITE_FCNTL_HAS_MOVED`; it is neither a pass nor removed from the denominator.", "",
        "The macOS goals remain **≥241 below 1.2× and ≥361 below 1.6×**, needing "
        f"**{output['netAdditionalPassesRequired']['below1.2x']} and {output['netAdditionalPassesRequired']['below1.6x']} net new passes**. "
        "The disjoint bands are 72 below 1×, 91 at 1–<1.2×, 98 at 1.2–<1.6×, "
        "70 at 1.6–<2×, 109 at 2–<5× and 8 at ≥5×. Even moving all 70 near misses below 1.6× "
        "leaves 30 necessary gains among cases now at ≥2×, assuming no lost passes.", "",
        "## Disjoint opportunity groups", "",
        "Preparation rows from query/built-in/parity families belong only to Shared SQL preparation. "
        "Sensitivity columns count extra <1.6× passes if every current miss in that group became "
        "10%, 20% or 30% faster with native time fixed. **These are arithmetic capacities, not forecasts or additive promises across experiments.**", "",
        "| Group | Cases | <1× | <1.2× | <1.6× | <2× | <5× | +passes at −10% | at −20% | at −30% |",
        "| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |"]
    for group in output["groups"]:
        counts = " | ".join(str(group["thresholdCounts"][f"below{t:.1f}x"]) for t in THRESHOLDS)
        capacity = " | ".join(str(group["additionalPassesIfEachMissImproved"]["1.6"][str(cut)]) for cut in (.1, .2, .3))
        lines.append(f"| {group['group']} | {group['scenarios']} | {counts} | {capacity} |")
    lines += ["", "## Scale of the remaining goal", "",
        "A hypothetical uniform 20% managed-time reduction would produce 248 below 1.2× and 331 below 1.6×; "
        "25% would produce 261 and 358. This is not a realistic optimization model. It shows why "
        "isolated micro-optimizations or threshold noise cannot establish the larger goal.", "",
        "## All 448 macOS identities", "",
        "Cuts are `max(0, 1 - threshold / max(two ratios))`. They only reach the boundary; "
        "strict acceptance needs a larger cut and measurement headroom. "
        "Contract caveats and absolute timings remain in the JSON and original reports.", "",
        "| Group / scenario | Ratio run 1 / 2 | Cut to 1.6× boundary | Cut to 1.2× boundary |",
        "| --- | ---: | ---: | ---: |"]
    for name in GROUPS:
        lines += [f"| **{name}** | | | |"]
        for row in sorted((r for r in output["measurements"] if r["group"] == name), key=lambda r: r["worstRatio"], reverse=True):
            label = (row["family"] + " / " + row["scenario"]).replace("|", "\\|")
            cuts = row["reductionToBoundary"]
            a, b = row["slowdown"]
            lines.append(f"| {label} | {a:.4f}× / {b:.4f}× | {cuts['1.6']:.1%} | {cuts['1.2']:.1%} |")
    lines += ["", "Regenerate with `python3 tools/report-m21-planning.py`; validate without writing with "
        "`python3 tools/report-m21-planning.py --check`. Both commands verify all three summaries, "
        "their manifests, 168 raw report hashes, ratio arithmetic, identities and threshold counts. "
        "Neither runs tests/benchmarks or modifies historical results."]
    return "\n".join(lines) + "\n"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="Verify the checked-in derived outputs without rewriting them")
    args = parser.parse_args()
    datasets, baselines = {}, {}
    for host in HOSTS:
        datasets[host], baselines[host] = load_baseline(host)
    original = datasets["macos"]
    assert len(original) == 448
    assert {key(r) for r in datasets["linux"]} == {key(r) for r in original}
    missing = [r for r in original if key(r) not in {key(w) for w in datasets["windows"]}]
    assert len(missing) == 1 and missing[0]["family"] == "m2-vfs" and missing[0]["workload"] == "canonical_path_has_moved"
    assert len({p["nativeSourceId"] for p in baselines.values()}) == 1
    rows = []
    for item in original:
        row = {k: v for k, v in item.items() if k not in ("native", "managed", "status", "minimumManagedReductionTo1_2Percent")}
        worst = max(row["slowdown"])
        row.update(identity=[row["family"], *IDENTITY(item)], group=PLANNING["group"](item), worstRatio=worst,
                   reductionToBoundary={str(t): max(0, 1 - t / worst) for t in (1.2, 1.6)})
        rows.append(row)
    groups = []
    for name in GROUPS:
        members = [r for r in rows if r["group"] == name]
        groups.append(dict(group=name, scenarios=len(members), thresholdCounts=COUNTS(members),
            additionalPassesIfEachMissImproved={str(t): {str(cut): sum(
                r["worstRatio"] >= t and r["worstRatio"] * (1 - cut) < t for r in members)
                for cut in (.1, .2, .3)} for t in (1.2, 1.6)}))
    assert sum(g["scenarios"] for g in groups) == 448
    counts = COUNTS(rows)
    for threshold in counts:
        assert sum(g["thresholdCounts"][threshold] for g in groups) == counts[threshold]
    output = dict(schemaVersion=1, kind="m21-planning-derived-from-m20-not-new-measurements",
        baselines=baselines, scenarioCount=448, thresholdCounts=counts, targets=TARGETS,
        netAdditionalPassesRequired={k: TARGETS[k] - counts[k] for k in TARGETS},
        thresholdCountRule=REPORTING["THRESHOLD_COUNT_RULE"],
        arithmeticCaveat="Cuts reach the boundary, not a strict pass. Sensitivity holds native time fixed and is not a forecast.",
        groups=groups, measurements=rows)
    outputs = {
        ROOT / "benchmarks/results/m21-planning-inventory.json": json.dumps(output, indent=2) + "\n",
        ROOT / "docs/performance/performance-m21-planning-inventory.md": render(output),
    }
    for path, text in outputs.items():
        if args.check:
            assert path.read_text() == text, f"Stale planning output: {path}"
        else:
            path.write_text(text)
    print(json.dumps(dict(scenarios=448, verifiedRawReports=168, counts=counts,
                          netNewPassesRequired=output["netAdditionalPassesRequired"], checked=args.check)))


if __name__ == "__main__":
    main()
