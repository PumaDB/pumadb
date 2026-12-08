#!/usr/bin/env python3
"""Render all provider observations and every original-448 historical change without rebasing."""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import statistics

ROOT = Path(__file__).resolve().parents[1]
THRESHOLDS = (1, 1.2, 1.6, 2, 5)
spec = importlib.util.spec_from_file_location("engine_report", ROOT / "tools/report-m15-baseline.py")
engine_report = importlib.util.module_from_spec(spec); spec.loader.exec_module(engine_report)


def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest()
def pair(values, scale=1, digits=3):
    return " / ".join("—" if v is None else f"{v/scale:.{digits}f}" for v in values) if values is not None else "—"
def counts(rows, field): return [sum(max(r[field]) < t for r in rows) for t in THRESHOLDS]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("platform", choices=("macos", "windows", "linux"))
    parser.add_argument("--version", default="v2")
    args = parser.parse_args(); host = args.platform
    base = f"m20-completion-{host}-{args.version}"
    files, reports = {}, {}
    for mode, prefix in (("untiered", base + "-provider-untiered"), ("default", base + "-provider-default"),
                         ("async", base + "-provider-async"), ("matched", f"m20-completion-{host}-matched-{args.version}")):
        path = ROOT / f"benchmarks/results/{prefix}-comparison.json"
        report = json.loads(path.read_text()); files[str(path.relative_to(ROOT))] = sha(path)
        manifest = ROOT / f"benchmarks/results/{prefix}-run.json"; proof = json.loads(manifest.read_text())
        assert proof.get("completedUtc"), prefix
        for run in proof["runs"]: assert sha(ROOT / run["path"].replace("\\", "/")) == run["sha256"], run["path"]
        assert len(report["rows"]) == (5 if mode == "async" else 42)
        reports[mode] = report
    lines = [f"# M20 completed provider: {host}", "",
             "Every pair is independent observation 1 / 2. Ratios use median batch times; lower is faster.",
             "The 42 synchronous provider fixtures and five async-shaped checks are separate from the 448 engine identities.",
             "Untiered and sustained-warmup default runtime are separate populations. See the [method and conclusions](performance-m20-provider-completion.md).", "",
             "| Population | <1× | <1.2× | <1.6× | <2× | <5× | Count |",
             "| --- | ---: | ---: | ---: | ---: | ---: | ---: |"]
    for mode, report in reports.items():
        lines.append("| " + mode + " | " + " | ".join(map(str, counts(report["rows"], "providerVsMicrosoft"))) + f" | {len(report['rows'])} |")
    for mode, report in reports.items():
        lines += ["", "## " + mode, "", "| Scenario | Provider / Microsoft | Provider / direct | Provider µs | Microsoft µs | Direct µs | Provider managed B/op |",
                  "| --- | ---: | ---: | ---: | ---: | ---: | ---: |"]
        for row in report["rows"]:
            lines.append(f"| {row['scenario']} | {pair(row['providerVsMicrosoft'])} | {pair(row['providerVsDirect'])} | {pair(row['providerNs'],1000)} | {pair(row['referenceNs'],1000)} | {pair(row['directNs'],1000)} | {pair(row['providerBytes'],digits=1)} |")
        lines += ["", "First open + SELECT in fresh processes (milliseconds; outside warm timing):", "",
                  "| Backend | First use, ms |", "| --- | ---: |"]
        for backend, values in report["firstOpenAndSelectMilliseconds"].items(): lines.append(f"| {backend} | {pair(values)} |")
        lines += ["", "Resource/dispersion telemetry below is for the provider. The raw comparison JSON retains the same fields for Microsoft and direct PumaDB.",
                  "Managed allocation excludes native malloc and other threads. Retained bytes are signed post-GC deltas, not peak memory. Handles are endpoint snapshots.", "",
                  "| Scenario | MAD / median % | GC collections G0/G1/G2 per observation | Retained managed bytes | Handle delta |",
                  "| --- | ---: | --- | ---: | ---: |"]
        for row in report["rows"]:
            diagnostics = row["providerDiagnostics"]
            mad = [statistics.median(abs(x-statistics.median(d["Samples"])) for x in d["Samples"]) / statistics.median(d["Samples"]) * 100 for d in diagnostics]
            gc = " / ".join(",".join(str(sum(s[g] for s in d["GcCollections"])) for g in range(3)) for d in diagnostics)
            lines.append(f"| {row['scenario']} | {pair(mad)} | {gc} | {pair([d['RetainedManagedBytes'] for d in diagnostics],digits=0)} | {pair([d['HandlesAfter']-d['HandlesBefore'] for d in diagnostics],digits=0)} |")
    (ROOT / f"docs/performance/performance-m20-provider-{host}-scenarios.md").write_text("\n".join(lines) + "\n")

    current_path = ROOT / f"benchmarks/results/{base}-engine-summary.json"
    current = json.loads(current_path.read_text())
    historical_path = ROOT / ("artifacts/m19-final/" + ("" if host == "macos" else host + "-v320-evidence/") +
                              "candidate-v315/artifacts/m19-final/qualification/m19-final-v320-comparison.json")
    historical = json.loads(historical_path.read_text())
    old = {tuple(r["identity"]):r for r in historical["measurements"]}
    rows = []
    for now in current["measurements"]:
        key = (now["family"], *engine_report.identity(now)); previous = old.pop(key)
        change = lambda a,b: [100*(x/y-1) for x,y in zip(a,b)]
        time_change = change(now["managedMedianMs"], previous["afterManagedMs"])
        ratio_change = change(now["slowdown"], previous["after"])
        rows.append(dict(identity=key, family=now["family"], scenario=now["scenario"], before=previous["after"], after=now["slowdown"],
                         beforeManagedMs=previous["afterManagedMs"], afterManagedMs=now["managedMedianMs"],
                         beforeNativeMs=previous["afterNativeMs"], afterNativeMs=now["nativeMedianMs"],
                         timeChangePercent=time_change, ratioChangePercent=ratio_change,
                         repeated5PercentFlag=min(time_change) > 5 or min(ratio_change) > 5,
                         repeated10PercentFlag=min(time_change) > 10 or min(ratio_change) > 10,
                         repeated30PercentFlag=min(time_change) > 30 or min(ratio_change) > 30,
                         lostThresholds=[t for t in THRESHOLDS if max(previous["after"]) < t <= max(now["slowdown"])],
                         gainedThresholds=[t for t in THRESHOLDS if max(now["slowdown"]) < t <= max(previous["after"])],
                         comparisonCaveat=now["comparisonCaveat"]))
    assert not old and len(rows) + len(current["unavailable"]) == 448
    evidence = dict(platform=host, beforeHistorical=True, currentCounts=current["thresholdCounts"], historicalCounts=historical["after"],
                    unavailable=current["unavailable"], measurements=rows,
                    providerCounts={mode:counts(report["rows"], "providerVsMicrosoft") for mode, report in reports.items()},
                    inputs=files | {str(p.relative_to(ROOT)):sha(p) for p in (historical_path,current_path)})
    (ROOT / f"benchmarks/results/{base}-historical-review.json").write_text(json.dumps(evidence,indent=2)+"\n")
    lines = [f"# M20 {host}: every historical engine change", "",
             "Historical M19 v315 versus the fresh M20 candidate. These are screening flags, not closely paired causal measurements.",
             "Original observations remain unchanged. Follow-up dispositions are in the [completion performance report](performance-m20-provider-completion.md).", "",
             "| Scenario | Historical ratio | Current ratio | Managed time change % | Ratio change % | Lost threshold passes | Repeated >5% flag |",
             "| --- | ---: | ---: | ---: | ---: | --- | --- |"]
    for row in rows:
        lines.append(f"| {row['family']} / {row['scenario']} | {pair(row['before'])} | {pair(row['after'])} | {pair(row['timeChangePercent'])} | {pair(row['ratioChangePercent'])} | {', '.join(map(str,row['lostThresholds'])) or '—'} | {row['repeated5PercentFlag']} |")
    (ROOT / f"docs/performance/performance-m20-{host}-historical-review.md").write_text("\n".join(lines)+"\n")
    print(json.dumps({key:value for key,value in evidence.items() if key not in ("measurements","inputs")},indent=2))


if __name__ == "__main__": main()
