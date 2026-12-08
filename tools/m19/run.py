#!/usr/bin/env python3
"""Bounded paired execution of unmodified upstream Tcl scripts (no pass sampling)."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import signal
import shutil
import subprocess
import time
from host import environment, fixture, freeze_runtime, freeze_supervisor, resident_bytes, start, stop

ROOT = Path(__file__).resolve().parents[2]
LANES = {"fast": (60, 256), "slow": (600, 1024), "stress": (3600, 4096),
         "large": (14400, 32768), "platform": (600, 1024), "fts-document-fault": (3600, 16384)}
MEMORY_MB = {"fast": 768, "slow": 1536, "stress": 3072, "large": 6144, "platform": 1536,
             "fts-document-fault": 3072}


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def read_events(path):
    if not path.exists(): return
    with path.open() as stream:
        for sequence, line in enumerate(stream, 1):
            event = json.loads(line)
            if event['sequence'] != sequence: raise ValueError('Missing or repeated event sequence')
            yield event


def owned_bytes(folder):
    total = 0
    for path in folder.rglob("*"):
        try:
            if path.is_file():
                total += path.stat().st_size
        except FileNotFoundError:
            pass  # Test workers unlink transient WAL/journal files concurrently.
    return total


def summarize(report):
    result = {}
    for backend in ("native", "puma"):
        records = [b for r in report["runs"] for b in r["backends"] if b["backend"] == backend]
        result[backend] = dict(selectedFiles=len(report["selected"]), attemptedFiles=len(records),
            completedFiles=sum(b["complete"] and not b["limit"] and not b.get("protocolError") for b in records),
            discovered=sum(b["discovered"] for b in records), executed=sum(b["executed"] for b in records),
            passed=sum(b["passed"] for b in records), failed=sum(b["failed"] for b in records),
            excluded=sum(b.get("excluded",0) for b in records), pendingDiscovered=sum(b["discovered"] - b["executed"] - b.get("excluded",0) for b in records),
            unattemptedFiles=len(report["selected"]) - len(records),
            undiscoveredRemainder="unknown until complete execution and applicability review")
    return result


def execute(source, backend, folder, lane, harness, until=""):
    if lane == 'fts-document-fault':
        assert source.name == 'e_fts3.test' and backend == 'puma' and os.environ.get('M19_FTS_FAULT_MODEL') == 'owned-resource'
    folder.mkdir(parents=True, exist_ok=True)
    output = folder / "events.jsonl"
    output.unlink(missing_ok=True)
    command = [str(fixture(harness)), str(harness / "runner.tcl"),
               str(ROOT), str(source), backend, str(output), str(harness / "worker/PumaDB.SqliteParityWorker.dll"),
               str(harness / "m19observer.dylib")]
    if until:
        command.append(until)
    seconds, megabytes = LANES[lane]
    resident_budget = MEMORY_MB[lane] * 1024 * 1024
    heap_bytes = resident_budget // 2
    if lane == 'large' and source.name == 'fts5bigpl.test':
        # Keep the full 150-million-position original. The Tcl generator
        # itself retains about 2.4 GiB; managed integrity also retains exact
        # decoded expected/disk lists instead of native's XOR checksum. This
        # explicitly recorded per-source budget includes both processes.
        resident_budget = 12 * 1024**3
        heap_bytes = 8 * 1024**3
    started = time.monotonic()
    limit = None
    peak_rss = 0
    checked = started - 1
    # Since 2026-08-13, test1.c's sanitizer helper also returns true unless
    # ENABLE_MISUSE is present. sort2 uses that guard for its safe, large SQL
    # population. Enable that original branch only for this reviewed source;
    # never misreport the two million-row assertions as a quick-run pass.
    fixture_environment = {"ENABLE_MISUSE": "1"} if source.name == "sort2.test" else {}
    if os.environ.get('M19_FTS_FAULT_MODEL'):
        fixture_environment['M19_FTS_FAULT_MODEL'] = os.environ['M19_FTS_FAULT_MODEL']
    if os.environ.get('M19_RTREE_FAULT_MODEL'):
        fixture_environment['M19_RTREE_FAULT_MODEL'] = os.environ['M19_RTREE_FAULT_MODEL']
    if os.environ.get('M19_STORAGE_FAULT_MODEL'):
        fixture_environment['M19_STORAGE_FAULT_MODEL'] = os.environ['M19_STORAGE_FAULT_MODEL']
    if os.environ.get('M19_EXCEPTION_TRACE'):
        fixture_environment['M19_EXCEPTION_TRACE'] = os.environ['M19_EXCEPTION_TRACE']
    with (folder / "run.log").open("w") as log:
        process = start(command, cwd=folder, stdout=log, stderr=subprocess.STDOUT,
                                   env=environment(harness) | fixture_environment | {
                                       "DOTNET_GCHeapHardLimit": format(heap_bytes, "x"),
                                       "M19_SQL_SECONDS": str(seconds), "M19_RESULT_MB": str(megabytes // 2),
                                       "M19_RESULT_ROWS": str(1_000_000 if lane == "fast" else 100_000_000)})
        try:
            while process.poll() is None:
                if os.environ.get('M19_CAMPAIGN_CHILD'):
                    disk = shutil.disk_usage(folder)
                    if disk.free < .20 * disk.total + (2 << 30):
                        limit = "campaign-disk-reserve"
                if time.monotonic() - started > seconds:
                    limit = "timeout"
                if owned_bytes(folder) > megabytes * 1024 * 1024:
                    limit = "owned-file-budget"
                if time.monotonic() - checked >= 0.5:
                    peak_rss = max(peak_rss, resident_bytes(process.pid))
                    checked = time.monotonic()
                    if peak_rss > resident_budget:
                        limit = "resident-memory-budget"
                if limit:
                    break
                time.sleep(0.02)
        finally:
            # Also close workers after an upstream exit or watchdog exception.
            stop(process)
    protocol_error = None
    last = None
    cases = []
    unsupported = []
    discovered = 0
    try:
        for event in read_events(output):
            if last is not None and last['kind'] == 'complete': raise ValueError('Events after completion')
            last = event
            if event['kind'] == 'assertion-start': discovered += 1
            elif event['kind'] == 'assertion-end': cases.append(event)
            elif event['kind'] == 'unsupported': unsupported.append(event)
    except (ValueError, UnicodeError) as error:
        protocol_error = str(error)
    completed = bool(last is not None and last['kind'] == 'complete' and protocol_error is None)
    return dict(backend=backend, environment=fixture_environment, residentBudgetBytes=resident_budget, managedHeapBudgetBytes=heap_bytes, exitCode=process.returncode, seconds=time.monotonic() - started, peakResidentBytes=peak_rss,
                complete=completed, limit=limit, protocolError=protocol_error, discovered=discovered,
                executed=sum(e["status"] != "excluded" for e in cases), excluded=sum(e["status"] == "excluded" for e in cases),
                passed=sum(e["status"] == "passed" for e in cases),
                failed=sum(e["status"] == "failed" for e in cases), unsupported=unsupported,
                events=output.relative_to(ROOT).as_posix(), eventsSha256=digest(output) if output.exists() else None)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("files", nargs="+")
    parser.add_argument("--lane", choices=LANES, default="fast")
    parser.add_argument("--output", default="artifacts/m19-implementation/paired")
    parser.add_argument("--backend", choices=("native", "puma", "both"), default="both")
    parser.add_argument("--shard", default="0/1")
    parser.add_argument("--resume", action="store_true")
    parser.add_argument("--configuration", choices=("Debug", "Release"), default="Release")
    parser.add_argument("--until", default="", help="Execute an explicitly bounded original-source prefix; never whole-file coverage")
    parser.add_argument("--fts-fault-model", action="store_true", help="Managed resource-boundary fault lane; separate native original goldens are required")
    args = parser.parse_args()
    if args.fts_fault_model:
        if args.backend != 'puma': parser.error('The managed fault model is not a native allocator model')
        os.environ['M19_FTS_FAULT_MODEL'] = 'owned-resource'
    shard, shards = map(int, args.shard.split("/"))
    if not 0 <= shard < shards:
        parser.error("Shard must be i/n with 0 <= i < n")
    files = sorted(set(args.files))
    tool_sources = [f for f in files if Path(f).name.startswith('shell') or Path(f).name == 'sqldiff1.test']
    if tool_sources and args.backend != 'native':
        parser.error('CLI tool originals are native discovery only; reusable engine SQL requires explicit managed owners')
    for file in files:
        source = (ROOT / "vendor/sqlite/source" / file).resolve()
        if not source.is_relative_to(ROOT / "vendor/sqlite/source") or not source.is_file():
            parser.error("Unknown original source path: " + file)
    if args.until and len(files) != 1:
        parser.error("A source prefix must select exactly one original file")
    selected = [f for f in files if int(hashlib.sha256(f.encode()).hexdigest(), 16) % shards == shard]
    worker = ROOT / f"tests/PumaDB.SqliteParityTests/Worker/bin/{args.configuration}/net10.0"
    report = dict(lane=args.lane, shard=args.shard, population=files, selected=selected, runs=[], completed=False, seed=0, until=args.until,
                  configuration=args.configuration, launcherSha256=digest(Path(__file__)),
                  budgets=dict(wallSeconds=LANES[args.lane][0], ownedFileMb=LANES[args.lane][1], residentMb=MEMORY_MB[args.lane]),
                  runnerSha256=digest(ROOT / "tools/m19/runner.tcl"),
                  nativeSha256=digest(ROOT / "artifacts/native/m19-testfixture/testfixture"),
                  observerSha256=digest(ROOT / "artifacts/native/m19-testfixture/m19observer.dylib"),
                  observerSourceSha256=digest(ROOT / "tools/m19/typed-observer.c"),
                  engineSha256=digest(worker / "PumaDB.dll"))
    destination = (ROOT / args.output).resolve()
    if not destination.is_relative_to(ROOT / "artifacts"):
        parser.error("Reports and owned fixtures must be under artifacts/")
    destination.mkdir(parents=True, exist_ok=True)
    harness = destination / "harness"
    manifest = destination / f"report-{shard}-of-{shards}.json"
    if args.resume:
        report = json.loads(manifest.read_text())
        if report["selected"] != selected or report["lane"] != args.lane or report["shard"] != args.shard:
            raise ValueError("Resume selection/profile mismatch")
        if report["configuration"] != args.configuration or report.get("until", "") != args.until or report["launcherSha256"] != digest(Path(__file__)):
            raise ValueError("Resume launcher/configuration changed; restore the recorded launcher or use a new output directory")
        for file, sha in report["harnessFiles"].items():
            if digest(harness / file) != sha:
                raise ValueError("Frozen harness changed: " + file)
    else:
        if manifest.exists():
            raise ValueError("Use a new output directory or --resume; reports are not overwritten")
        harness.mkdir(exist_ok=True)
        shutil.copy2(ROOT / "tools/m19/runner.tcl", harness / "runner.tcl")
        shutil.copy2(ROOT / "tools/m19/fts_faults.tcl", harness / "fts_faults.tcl")
        shutil.copy2(ROOT / "tools/m19/typed-observer.c", harness / "typed-observer.c")
        shutil.copy2(ROOT / "tests/PumaDB.SqliteParityTests/UpstreamM19/exclusions.json", harness / "exclusions.json")
        shutil.copy2(Path(__file__), harness / "launcher.py")
        shutil.copy2(ROOT / "artifacts/native/m19-testfixture/testfixture", harness / "testfixture")
        shutil.copy2(ROOT / "artifacts/native/m19-testfixture/m19observer.dylib", harness / "m19observer.dylib")
        shutil.copy2(ROOT / "artifacts/native/m19-testfixture/metadata.json", harness / "native-profile.json")
        freeze_supervisor(harness)
        if tool_sources:
            # Keep the actual pinned CLI/tool binaries beside testfixture, as
            # tester.tcl requires. A missing executable must not turn the
            # source's conditional early return into apparent coverage.
            for name in ('sqlite3', 'sqldiff'):
                binary = ROOT / 'artifacts/native/m19-testfixture' / name
                if not binary.is_file(): raise ValueError('Build the pinned native tool first: ' + name)
                shutil.copy2(binary, harness / name)
        freeze_runtime(ROOT / "artifacts/native/m19-testfixture", harness)
        shutil.copytree(worker, harness / "worker", dirs_exist_ok=True)
        report["harnessFiles"] = {p.relative_to(harness).as_posix(): digest(p) for p in sorted(harness.rglob("*")) if p.is_file()}
    done = {r["path"] for r in report["runs"]}
    # Preserve the selected population even if the first worker is interrupted.
    # A resume reuses the frozen binaries, never silently the latest build.
    report["completed"] = False
    report["counts"] = summarize(report)
    manifest.write_text(json.dumps(report, indent=2) + "\n", encoding='utf-8', newline='\n')
    for path in selected:
        if path in done:
            continue
        source = (ROOT / "vendor/sqlite/source" / path).resolve()
        if not source.is_relative_to(ROOT / "vendor/sqlite/source") or source.suffix not in (".test", ".tes", ".subtest"):
            raise ValueError("Invalid pinned source path: " + path)
        record = dict(path=path, sha256=digest(source), backends=[])
        for backend in ("native", "puma") if args.backend == "both" else (args.backend,):
            result = execute(source, backend, destination / path / backend, args.lane, harness, args.until)
            record["backends"].append(result)
            print(path, backend, f'{result["passed"]}/{result["executed"]}', result["limit"] or "", flush=True)
        report["runs"].append(record)
        report["counts"] = summarize(report)
        manifest.write_text(json.dumps(report, indent=2) + "\n", encoding='utf-8', newline='\n')
    report["completed"] = True
    report["counts"] = summarize(report)
    manifest.write_text(json.dumps(report, indent=2) + "\n", encoding='utf-8', newline='\n')


if __name__ == "__main__":
    main()
