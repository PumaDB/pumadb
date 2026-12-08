#!/usr/bin/env python3
"""Generate the three-host M12 performance inventory from verified frozen summaries."""
from collections import defaultdict
import hashlib
import json
import math
from pathlib import Path
import statistics

ROOT = Path(__file__).resolve().parents[1]
PLATFORMS = ("macos", "windows", "linux")
NAMES = {"macos": "macOS arm64", "windows": "Windows x64", "linux": "Ubuntu 24.04 VM x64"}


def pair(values):
    return " / ".join(f"{v:.3f}×" for v in values)


def assess_rechecks(platform, comparison):
    histories, grouped = [], defaultdict(list)
    for suffix in ("recheck", "confirm"):
        path = ROOT / f"benchmarks/results/m12-{platform}-regression-{suffix}-summary.json"
        if not path.exists():
            continue
        data = json.loads(path.read_text())
        histories.append(dict(path=path.relative_to(ROOT).as_posix(), sha256=hashlib.sha256(path.read_bytes()).hexdigest()))
        for row in data["measurements"]:
            grouped[row["family"], row["scenario"]].append(row)
    rows = []
    for (family, scenario), values in grouped.items():
        def change(field):
            ratios = [1 + x / 100 for value in values for x in value[field]]
            return math.exp(sum(map(math.log, ratios)) / len(ratios))
        managed = change("managedChangePercent")
        slowdown = change("slowdownChangePercent")
        rows.append(dict(family=family, scenario=scenario, independentPairs=sum(len(v["slowdown"]) for v in values),
                         managedChange=managed, slowdownChange=slowdown,
                         needsInvestigation=min(managed, slowdown) > comparison["investigationThreshold"]))
    indexed = {(r["family"], r["scenario"]): r for r in rows}
    original = [dict(fullSweep=row, matched=indexed.get((row["family"], row["scenario"]))) for row in comparison["investigate"]]
    return dict(histories=histories, originalCandidates=original, matchedScenarios=rows,
                remainingMatchedCandidates=[r for r in rows if r["needsInvestigation"]],
                unexaminedFullSweepCandidates=[r["fullSweep"] for r in original if r["matched"] is None],
                rule="Retain all full-sweep observations. Pool all available matched alternating pairs geometrically per scenario; flag only when managed time and normalized ratio both exceed the platform threshold. A failed original observation is not deleted by a recheck.")


def main():
    data = {p: json.loads((ROOT / f"benchmarks/results/m12-{p}-final-summary.json").read_text()) for p in PLATFORMS}
    comparisons = {p: json.loads((ROOT / f"benchmarks/results/m12-{p}-comparison.json").read_text()) for p in PLATFORMS}
    validated = {p: json.loads((ROOT / f"benchmarks/results/m12-qualification/{p}/validation.json").read_text()) for p in PLATFORMS}
    assert all(v["complete"] for v in validated.values())
    assert len({d["nativeSourceId"] for d in data.values()}) == 1
    assert all(d["populationCount"] == 448 and d["independentRuns"] == 2 for d in data.values())
    assessments = {p: assess_rechecks(p, comparisons[p]) for p in PLATFORMS}
    (ROOT / "benchmarks/results/m12-regression-assessment.json").write_text(json.dumps(assessments, indent=2) + "\n", encoding="utf-8")
    rows = {p: {(r["family"], r["scenario"]): r for r in d["measurements"]} for p, d in data.items()}
    lines = ["# M12: final performance on macOS, Windows and Ubuntu", "",
        "These are paired PumaDB/native SQLite slowdown ratios on each host, with .NET 10.0.12 / SDK 10.0.401 Release, tiered compilation disabled and the pinned SQLite 3.54.0 oracle. They compare engines on the same hardware; they are not cross-machine throughput comparisons.", "",
        "[Qualification, defects, fault/fuzz bounds and hardware limits](../testing/m12-qualification.md) describe what was tested. Each full sweep retains all 448 original identities. Windows has 447 measurements and one unavailable `canonical_path_has_moved` native control; the unavailable case is never a pass.", "",
        "## Five cumulative groups", "", "Both **unrounded** ratios must be strictly below each threshold. These groups overlap and have no workload-frequency weighting.", "",
        "| Host | <1× | <1.2× | <1.6× | <2× | <5× | Measured |",
        "| --- | ---: | ---: | ---: | ---: | ---: | ---: |"]
    for p in PLATFORMS:
        d = data[p]
        lines.append("| " + NAMES[p] + " | " + " | ".join(str(d["thresholdCounts"][f"below{t:.1f}x"]) for t in (1, 1.2, 1.6, 2, 5)) + f" | {d['scenarioCount']} / 448 |")
    lines += ["", "The corresponding before-run counts are retained below. Count movement includes timing variability and does not establish a broad speedup from the reliability fixes.", "",
              "| Before anchor | <1× | <1.2× | <1.6× | <2× | <5× |", "| --- | ---: | ---: | ---: | ---: | ---: |"]
    for p in PLATFORMS:
        prefix = comparisons[p]["before"]
        before = json.loads((ROOT / f"benchmarks/results/{prefix}-summary.json").read_text())
        lines.append(f"| `{prefix}` | " + " | ".join(str(before["thresholdCounts"][f"below{t:.1f}x"]) for t in (1, 1.2, 1.6, 2, 5)) + " |")
    lines += ["", "## Common operations", "", "Each cell retains the two independent native/managed ratios, in sweep order.", "",
              "| Operation | macOS | Windows | Ubuntu VM |", "| --- | ---: | ---: | ---: |"]
    for key in rows["macos"]:
        if key[0] == "sql":
            lines.append("| " + key[1].replace("_", " ") + " | " + " | ".join(pair(rows[p][key]["slowdown"]) for p in PLATFORMS) + " |")
    lines += ["", "## Indexed and constrained writes", "", "Short and long fixtures remain separate. These preserve the same indexes, constraints, rowids, transaction boundaries and durability across engines.", "",
              "| Fixture / operation | macOS | Windows | Ubuntu VM |", "| --- | ---: | ---: | ---: |"]
    for key in rows["macos"]:
        if key[0] in ("m7-dml", "m7-dml-long"):
            lines.append("| " + ("long / " if key[0].endswith("long") else "short / ") + key[1].replace("_", " ") + " | " + " | ".join(pair(rows[p][key]["slowdown"]) for p in PLATFORMS) + " |")
    lines += ["", "## All scenario families", "", "Each cell is the **median / maximum** of the larger of the two slowdown ratios per scenario. This conservative view matches the cumulative gate; it is not an aggregate elapsed-time ratio.", "",
              "| Family | Scenarios (Mac / Windows / Linux) | macOS median / max | Windows median / max | Ubuntu median / max |", "| --- | ---: | ---: | ---: | ---: |"]
    groups = {p: defaultdict(list) for p in PLATFORMS}
    for p in PLATFORMS:
        for row in rows[p].values(): groups[p][row["family"]].append(max(row["slowdown"]))
    for family in groups["macos"]:
        lines.append("| " + family + " | " + " / ".join(str(len(groups[p][family])) for p in PLATFORMS) + " | " + " | ".join(pair([statistics.median(groups[p][family]), max(groups[p][family])]) for p in PLATFORMS) + " |")
    lines += ["", "## Largest remaining ratios", "",
              "Generic shared-owner churn exercises arbitrary range ownership bookkeeping beyond SQLite's database-lock control; retain it as a contract diagnostic. It does not represent SQL point-read overhead. Existing expensive FTS mutation and cold/planning scenarios remain optimization targets; M12's changes address qualification defects.", "",
              "| Host | Scenario | Both ratios |", "| --- | --- | ---: |"]
    for p in PLATFORMS:
        for r in sorted(rows[p].values(), key=lambda r: max(r["slowdown"]), reverse=True)[:6]:
            lines.append(f"| {NAMES[p]} | {r['family']} / {r['scenario']} | {pair(r['slowdown'])} |")
    lines += ["", "## Regression gates and validation", "",
              "Same-host before/after comparisons retain every absolute native and managed duration, allocation metric and ratio. Initial investigation thresholds are >10% on macOS/Windows and >30% on Linux, requiring increases in both managed duration and native-normalized ratio. Flagged full-sweep observations require matched, alternating frozen-engine rechecks before attribution; isolated timing noise is not silently deleted from the full population.", "",
              "| Host | Engine passes, each Debug and Release | Parity passes, each Debug and Release | Fuzz inputs | Initial investigation candidates |", "| --- | ---: | ---: | ---: | ---: |"]
    for p in PLATFORMS:
        v = validated[p]
        lines.append(f"| {NAMES[p]} | {v['enginePassesPerConfiguration']} | {v['parityPassesPerConfiguration']} | {v['fuzzInputs']} | {len(comparisons[p]['investigate'])} |")
    lines += ["", "All hosts pass JIT, NativeAOT and self-contained trimmed deployment checks, including custom virtual modules, tokenizer/FTS/RTREE callbacks and cleanup. Platform exclusions, three explicit diagnostic experiments and 188 parity scope exclusions are recorded separately.", "",
              "Matched rechecks use the same harness/native binaries with the before and current engine, reversing order between pairs. The table pools every available matched pair for each original flag, including the confirmation batch. The [machine-readable assessment](../../benchmarks/results/m12-regression-assessment.json) also retains every additional matched scenario and any remaining candidates.", "",
              "| Host / initial candidate | Matched pairs | Managed time change | Native-normalized ratio change |", "| --- | ---: | ---: | ---: |"]
    for p in PLATFORMS:
        for candidate in assessments[p]["originalCandidates"]:
            row = candidate["matched"]
            if row:
                lines.append(f"| {NAMES[p]} / {row['scenario']} | {row['independentPairs']} | {(row['managedChange'] - 1) * 100:+.2f}% | {(row['slowdownChange'] - 1) * 100:+.2f}% |")
            else:
                lines.append(f"| {NAMES[p]} / {candidate['fullSweep']['scenario']} | 0 | Not rechecked | Open |")
    for p in PLATFORMS:
        assessment = assessments[p]
        lines += ["", f"{NAMES[p]}: **{len(assessment['remainingMatchedCandidates'])}** remaining matched candidates and **{len(assessment['unexaminedFullSweepCandidates'])}** unexamined full-sweep candidates at its investigation threshold."]
    lines += ["", "See the qualification document's final performance assessment for interpretation and any limitations.", "", "## Frozen evidence", "",
              "| Host | Measured UTC interval | Engine SHA-256 | Reports |", "| --- | --- | --- | --- |"]
    for p in PLATFORMS:
        d = data[p]
        lines.append(f"| {NAMES[p]} | {d['measuredFromUtc']} to {d['measuredToUtc']} | `{d['engineSha256']}` | [Every scenario](performance-m12-{p}-final-scenarios.md), [before/after JSON](../../benchmarks/results/m12-{p}-comparison.json), [qualification evidence](../../benchmarks/results/m12-qualification/{p}/validation.json) |")
    lines += ["", f"Oracle source ID: `{data['macos']['nativeSourceId']}`. Raw per-repeat reports and manifests remain under `benchmarks/results/m12-*`; binaries are frozen under each host's `artifacts/performance/`. Metadata records the actual OS, filesystem, compiler, runtime, source and native-library hashes.", ""]
    (ROOT / "docs/performance/performance-m12.md").write_text("\n".join(lines), encoding="utf-8")


if __name__ == "__main__":
    main()
