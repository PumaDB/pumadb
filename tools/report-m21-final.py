#!/usr/bin/env python3
"""Join the final matched inventories without pooling hosts or replacing observations."""
import argparse
import csv
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
THRESHOLDS = (1, 1.2, 1.6, 2, 5)
HOSTS = ("macos", "windows", "linux")


def path(name):
    return ROOT / name.replace("\\", "/")


def sha(file):
    return hashlib.sha256(file.read_bytes()).hexdigest()


def counts(rows, field="slowdown"):
    return {str(t): sum(max(r[field]) < t for r in rows) for t in THRESHOLDS}


def bands(values, measured):
    previous = 0
    result = {}
    for label, threshold in zip(("<1", "1–<1.2", "1.2–<1.6", "1.6–<2", "2–<5"), THRESHOLDS):
        result[label] = values[str(threshold)] - previous
        previous = values[str(threshold)]
    return result | {"≥5": measured - previous}


def numbers(values):
    return " / ".join(str(values[str(t)]) for t in THRESHOLDS)


def pair(values):
    return " / ".join(f"{x:.4f}" for x in values)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--prefix", default="m21-final")
    args = parser.parse_args()
    foundation = path("benchmarks/results/m21-foundation-ledger.json")
    members = {(r["family"], r["scenario"]): r for r in json.loads(foundation.read_text())["measurements"]}
    assert len(members) == 448
    result = dict(population=448, foundationSha256=sha(foundation), platforms={},
        rule="Cumulative counts require both unrounded candidate/native ratios strictly below each threshold. "
             "Disjoint bands use the worse of the two observations. Same-host baseline/current pairs only; "
             "Windows HAS_MOVED remains unavailable in the 448 denominator. Follow-ups never replace primary observations.")
    lines = ["# M21 final matched performance inventory", "", result["rule"], "",
        "See the [qualification and regression decisions](performance-m21-final.md). "
        "All five counts are cumulative; the CSV retains every absolute time, ratio and allocation pair.", "",
        "| Host | Measured / total | Starting <1 / <1.2 / <1.6 / <2 / <5 | Current <1 / <1.2 / <1.6 / <2 / <5 |",
        "| --- | ---: | ---: | ---: |"]
    sections, csv_rows = [], []
    for host in HOSTS:
        # Windows v1 stopped at native VFS open before a complete observation;
        # v2 preserves the same workload under a short monitored scratch path.
        version = "v2" if host == "windows" else "v1"
        prefix = args.prefix + "-" + host + "-" + version + "-full"
        source = path("benchmarks/results/" + prefix + "-summary.json")
        summary = json.loads(source.read_text())
        manifest_path = path(summary["manifest"])
        assert sha(manifest_path) == summary["manifestSha256"]
        manifest = json.loads(manifest_path.read_text())
        assert manifest.get("completedUtc") and manifest["configuration"]["repeats"] == 2
        assert manifest["configuration"]["only"] is None
        assert manifest["configuration"].get("runtime", "untiered") == "untiered"
        assert len(manifest["runs"]) == 92
        for run in manifest["runs"]:
            for report in run["reports"]:
                assert sha(path(report["path"])) == report["sha256"], report["path"]
        rows = summary["measurements"]
        keys = {(r["family"], r["scenario"]) for r in rows}
        assert len(keys) == len(rows)
        missing = set(members) - keys
        assert missing == ({("m2-vfs", "canonical_path_has_moved")} if host == "windows" else set())
        assert not keys - set(members)
        assert len(rows) + len(summary["unavailable"]) == 448
        before, after = counts(rows, "baselineSlowdown"), counts(rows)
        for threshold in THRESHOLDS:
            assert after[str(threshold)] == summary["thresholdCounts"][f"below{threshold:.1f}x"]
            assert before[str(threshold)] == summary["baselineThresholdCounts"][f"below{threshold:.1f}x"]
        for row in rows:
            member = members[row["family"], row["scenario"]]
            row.update(id=member["id"], group=member["group"], protected=member["protected"],
                       commonControl=member["commonControl"])
            row["screeningFlags"] = {str(t): min(row["managedChangePercent"]) > t or
                min(row["slowdownChangePercent"]) > t for t in (5, 10, 30)}
            flat = dict(host=host, id=row["id"], family=row["family"], scenario=row["scenario"],
                        group=row["group"], status="measured", protected=row["protected"])
            for field in ("baselineSlowdown", "slowdown", "baselineManagedMs", "baselineNativeMs",
                          "managedMs", "nativeMs", "managedChangePercent", "nativeChangePercent",
                          "slowdownChangePercent", "baselineAllocatedBytesPerOperation", "allocatedBytesPerOperation"):
                for i, value in enumerate(row[field], 1):
                    flat[field + str(i)] = value
            csv_rows.append(flat)
        for key in missing:
            member = members[key]
            csv_rows.append(dict(host=host, id=member["id"], family=key[0], scenario=key[1],
                group=member["group"], status="unavailable-native-HAS_MOVED", protected=member["protected"]))
        groups = {}
        for group in dict.fromkeys(r["group"] for r in members.values()):
            selected = [r for r in rows if r["group"] == group]
            groups[group] = dict(population=sum(r["group"] == group for r in members.values()),
                measured=len(selected), before=counts(selected, "baselineSlowdown"), current=counts(selected),
                worstCurrentRatio=max(max(r["slowdown"]) for r in selected))
        movements = {str(t): {
            "gained": [r["id"] for r in rows if max(r["slowdown"]) < t <= max(r["baselineSlowdown"])],
            "lost": [r["id"] for r in rows if max(r["baselineSlowdown"]) < t <= max(r["slowdown"])]}
            for t in THRESHOLDS}
        host_result = dict(summary=source.relative_to(ROOT).as_posix(), summarySha256=sha(source),
            manifest=summary["manifest"], manifestSha256=sha(manifest_path), measured=len(rows),
            unavailable=summary["unavailable"], baselineEngineSha256=summary["baselineEngineSha256"],
            currentEngineSha256=summary["currentEngineSha256"], before=before, current=after,
            beforeBands=bands(before, len(rows)), currentBands=bands(after, len(rows)),
            perObservationCounts={role: [{str(t):sum(r[field][i] < t for r in rows) for t in THRESHOLDS}
                for i in range(2)] for role, field in (("baseline", "baselineSlowdown"), ("current", "slowdown"))},
            groups=groups, thresholdMovements=movements, measurements=rows)
        result["platforms"][host] = host_result
        lines.append(f"| {host} | {len(rows)} / 448 | {numbers(before)} | {numbers(after)} |")
        sections += ["", "## " + host, "", "| Disjoint band | Starting | Current |", "| --- | ---: | ---: |"]
        for band, number in host_result["currentBands"].items():
            sections.append(f"| {band}× | {host_result['beforeBands'][band]} | {number} |")
        sections += [f"| Unavailable | {len(missing)} | {len(missing)} |", "",
            "| Group | Measured / population | Starting cumulative counts | Current cumulative counts | Worst current ratio |",
            "| --- | ---: | ---: | ---: | ---: |"]
        for group, detail in groups.items():
            sections.append(f"| {group} | {detail['measured']} / {detail['population']} | {numbers(detail['before'])} | {numbers(detail['current'])} | {detail['worstCurrentRatio']:.4f}× |")
        sections += ["", f"[All scenario times, allocations and both ratios](performance-{prefix}-scenarios.md).", "",
            "| Threshold | Gained | Lost |", "| --- | ---: | ---: |"]
        for threshold, move in movements.items():
            sections.append(f"| <{threshold}× | {len(move['gained'])} | {len(move['lost'])} |")
        sections += ["", "| Movement | ID / scenario | Starting ratios | Current ratios |", "| --- | --- | ---: | ---: |"]
        by_id = {r["id"]:r for r in rows}
        for threshold, move in movements.items():
            for direction, ids in move.items():
                for identity in ids:
                    row = by_id[identity]
                    label = (row["family"] + " / " + row["scenario"]).replace("|", "\\|")
                    sections.append(f"| {direction} <{threshold}× | {identity} / {label} | {pair(row['baselineSlowdown'])} | {pair(row['slowdown'])} |")
    mac = result["platforms"]["macos"]["current"]
    result["numericalGate"] = {str(t): dict(required=n, actual=mac[str(t)], shortfall=max(0,n-mac[str(t)]),
        passed=mac[str(t)] >= n) for t,n in ((1.2,241),(1.6,361))}
    result["numericalGatePassed"] = all(x["passed"] for x in result["numericalGate"].values())
    output = path("benchmarks/results/" + args.prefix + "-inventory.json")
    output.write_text(json.dumps(result, indent=2) + "\n")
    csv_path = output.with_suffix(".csv")
    with csv_path.open("w", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=list(csv_rows[0]))
        writer.writeheader(); writer.writerows(csv_rows)
    lines += ["", "The macOS numerical gates require at least 241 below 1.2× and 361 below 1.6×.", ""]
    for threshold, gate in result["numericalGate"].items():
        lines.append(f"- <{threshold}×: {gate['actual']} / {gate['required']} required; shortfall {gate['shortfall']}.")
    lines += ["", f"[Machine-readable inventory](../../benchmarks/results/{output.name}) and "
              f"[all 1,344 host/scenario identities](../../benchmarks/results/{csv_path.name}).", *sections]
    path("docs/performance/performance-" + args.prefix + "-inventory.md").write_text("\n".join(lines)+"\n")
    print(json.dumps({h:{k:result['platforms'][h][k] for k in ('measured','before','current')} for h in HOSTS},indent=2))


if __name__ == "__main__":
    main()
