#!/usr/bin/env python3
"""Compare same-host frozen M12 sweeps, retaining absolute and native-normalized changes."""
import argparse
import json
import math
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def geo(values):
    return math.exp(sum(math.log(x) for x in values) / len(values))


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--before", required=True)
    p.add_argument("--after", required=True)
    p.add_argument("--platform", choices=("macos", "windows", "linux"), required=True)
    p.add_argument("--output", required=True)
    args = p.parse_args()
    def read(prefix):
        return json.loads((ROOT / "benchmarks/results" / (prefix + "-summary.json")).read_text())
    before, after = read(args.before), read(args.after)
    def identities(data):
        return {(r["family"], r["scenario"]): r for r in data["measurements"]}
    old, new = identities(before), identities(after)
    assert old.keys() == new.keys(), "Missing or changed measured identities"
    threshold = 1.3 if args.platform == "linux" else 1.1
    rows = []
    for key, a in new.items():
        b = old[key]
        managed = geo(a["managedMedianMs"]) / geo(b["managedMedianMs"])
        native = geo(a["nativeMedianMs"]) / geo(b["nativeMedianMs"])
        slowdown = geo(a["slowdown"]) / geo(b["slowdown"])
        rows.append(dict(family=key[0], scenario=key[1], beforeSlowdown=b["slowdown"], afterSlowdown=a["slowdown"],
            beforeManagedMs=b["managedMedianMs"], afterManagedMs=a["managedMedianMs"],
            beforeNativeMs=b["nativeMedianMs"], afterNativeMs=a["nativeMedianMs"],
            managedChange=managed, nativeChange=native, slowdownChange=slowdown,
            needsInvestigation=managed > threshold and slowdown > threshold,
            protectedCommonOperation=key[0] in ("sql", "m7-dml", "m7-dml-long", "m4-indexes", "m4-indexes-owned")))
    report = dict(platform=args.platform, before=args.before, after=args.after,
        population=after["populationCount"], measured=after["scenarioCount"], unavailable=after["unavailable"],
        thresholdCounts=after["thresholdCounts"], investigationThreshold=threshold,
        rule="Flag when both the geometric-mean managed duration and native-normalized slowdown increase above the platform threshold. Raw changes are always retained; noise is not automatically classified as a regression.",
        investigate=[r for r in rows if r["needsInvestigation"]],
        protected=[r for r in rows if r["protectedCommonOperation"]], measurements=rows)
    output = ROOT / args.output
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps(report, indent=2) + "\n")
    print(json.dumps({k: v for k, v in report.items() if k not in ("measurements", "protected", "investigate")}, indent=2))
    print("Investigation candidates:", len(report["investigate"]))
    for row in report["investigate"]:
        print(row["family"], row["scenario"], f"managed {row['managedChange']:.3f}x, native {row['nativeChange']:.3f}x, ratio {row['slowdownChange']:.3f}x")


if __name__ == "__main__":
    main()
