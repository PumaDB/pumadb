"""Qualify a release from a clean Git checkout, or merge three host receipts."""
import argparse
from collections import Counter
import json
import os
from pathlib import Path
import platform
import subprocess
import sys
import uuid
import xml.etree.ElementTree as ET
import zipfile

from release_inputs import QUALIFICATION, restore
from release_packages import ROOT, check, digest, verify_feed

PROJECTS = ("PumaDB.Tests", "PumaDB.Data.Sqlite.Tests", "PumaDB.AsyncTests", "PumaDB.SamplesTests", "PumaDB.SqliteParityTests")
FAST_PARITY = "TestCategory=SqliteFast|FullyQualifiedName~M19WalCrashEncodingTests|FullyQualifiedName~M19WalAbandonedWriterTests"
TARGETS = {"osx-arm64", "win-x64", "linux-x64"}


def capture(*args):
    return subprocess.check_output(args, cwd=ROOT, text=True).strip()


def write_json(path, value):
    temporary = path.with_suffix(".tmp")
    temporary.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")
    os.replace(temporary, path)


def test_groups():
    groups = [(project, project, FAST_PARITY if project.endswith("ParityTests") else None, None) for project in PROJECTS]
    with zipfile.ZipFile(QUALIFICATION / "public-selection.zip") as selections:
        for member in selections.namelist():
            for group in json.loads(selections.read(member))["groups"]:
                expected = group["expectedCases"]
                for source in group["sources"]:
                    if "sha256" in source:
                        check(digest(ROOT / "vendor/sqlite/source" / source["path"]) == source["sha256"],
                              "Public source mismatch: " + source["path"])
                check(len(set(expected)) == len(expected), group["name"] + ": duplicate selection")
                groups.append((group["name"], PROJECTS[-1], group["filter"], expected))
    check(len(groups) == 14 and sum(len(g[3] or []) for g in groups) == 39093 + 430 + 1, "Incomplete public selection")
    return groups


def required_parity_cases():
    cases = {
        "QueryAndSchemaSourceSelectionCannotLoseUnregisteredFiles",
        "CorruptionContractsRejectOkDiagnosticsMissingChecksAndMutatedRows",
        "FtsReviewsRejectMissingOwnersFalseClosuresAndChangedContracts",
        "FtsSourceSelectionRetainsAllOriginalsHelpersAndGuards",
        "ForeignKeyParentViewProducesMismatchAtPreparation",
    }
    for engine in ("native", "puma"):
        for mode in ("Normal", "Full"):
            cases.add(f'All1023AbandonedWritersLeaveWalHashSearchBounded("{engine}","{mode}")')
            for encoding in ("UTF8", "UTF16LE", "UTF16BE"):
                cases.add(f'OriginalRollbackToolWalCrashPreservesFullEncodedDatabase("{engine}","{mode}","{encoding}")')
    return cases


def read_trx(path, expected, required=()):
    root = ET.parse(path)
    rows = root.findall(".//{*}Results/{*}UnitTestResult")
    check(rows, f"No tests ran: {path}")
    if expected is not None:
        actual = Counter(row.get("testName") for row in rows)
        wanted = Counter(expected)
        check(actual == wanted, f"{path}: missing {list((wanted-actual).elements())[:8]}, extra {list((actual-wanted).elements())[:8]}")
    skipped, failed = [], []
    for row in rows:
        status = row.get("outcome")
        if status == "Passed":
            continue
        reason = row.findtext(".//{*}Message") or row.findtext(".//{*}StdOut") or ""
        item = {"name": row.get("testName"), "reason": reason.strip()}
        if status == "NotExecuted":
            check(item["reason"], f"Missing skip reason for {item['name']} in {path}")
            skipped.append(item)
        else:
            failed.append(item)
    passed_names = Counter(row.get("testName") for row in rows if row.get("outcome") == "Passed")
    return {"passed":len(rows) - len(skipped) - len(failed), "skipped":skipped, "failed":failed,
            "unmetRequiredCases":sorted(name for name in required if passed_names[name] != 1), "trxSha256":digest(path)}


def identify():
    system = platform.system()
    arch = platform.machine().lower()
    rid = {"Darwin": "osx-arm64", "Windows": "win-x64", "Linux": "linux-x64"}[system]
    check(arch in (("arm64", "aarch64") if rid == "osx-arm64" else ("amd64", "x86_64")), "Unsupported architecture: " + arch)
    if rid == "linux-x64":
        os_info = platform.freedesktop_os_release()
        check((os_info["ID"], os_info["VERSION_ID"]) == ("ubuntu", "24.04"), "Release qualification requires Ubuntu 24.04")
    sdk = capture("dotnet", "--version")
    check(sdk == json.loads((ROOT / "global.json").read_text())["sdk"]["version"], "Unexpected SDK " + sdk)
    sqlite = json.loads((ROOT / "vendor/sqlite/upstream.json").read_text())
    return {"rid":rid, "os":platform.platform(), "commit":capture("git","rev-parse","HEAD"), "sdk":sdk,
            "sqliteVersion":sqlite["version"], "sqliteSourceId":sqlite["source_id"]}


def qualify(args):
    identity = identify()
    if not args.tests_only:
        check(not capture("git", "status", "--porcelain", "--untracked-files=normal"), "Release qualification requires a clean checkout")
        manifest = verify_feed(args.feed)
        check(manifest["commit"] == identity["commit"] and manifest["cleanSource"], "Feed did not come from this clean commit")
        identity["packageHashes"] = {name:p["sha256"] for name,p in manifest["packages"].items()}
    if os.name == "nt":
        check(args.tcl and (args.tcl / "bin/tcl86t.dll").is_file(), "Supply the Windows Tcl 8.6 amd64 development prefix with --tcl")
        os.environ["PUMADB_TCL_LIBRARY"] = str(args.tcl / "bin/tcl86t.dll")
        os.environ["PATH"] = str(args.tcl / "bin") + os.pathsep + os.environ["PATH"]
    os.environ["PATH"] = str(Path(sys.executable).parent) + os.pathsep + os.environ["PATH"]
    os.environ["PYTHONUTF8"] = "1"
    groups = test_groups()
    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    receipt = output / "host.json"
    report = {"identity":identity, "testsOnly":args.tests_only, "complete":False, "steps":{}, "suites":{}}
    if receipt.exists():
        previous = json.loads(receipt.read_text())
        check(previous["identity"] == identity and previous["testsOnly"] == args.tests_only, "Choose a fresh output for this source, host and feed")
        report = previous
    report["complete"] = False
    write_json(receipt, report)
    report["inputs"] = restore(args.inputs, args.input_url, args.evidence_tree)
    write_json(receipt, report)

    def step(name, command, *, test=False, expected=None, required=()):
        history = report["steps"].setdefault(name, [])
        if history and history[-1]["passed"] and not args.tests_only:
            old = history[-1]
            check(digest(output / old["guard"]) == old["guardSha256"], "Changed guard for " + name)
            if test:
                check(digest(output / old["trx"]) == report["suites"][name]["trxSha256"], "Changed TRX for " + name)
            return (output / old["guard"]).parent
        folder = output / (name + "-" + str(len(history) + 1))
        if folder.exists():
            folder = output / (folder.name + "-" + uuid.uuid4().hex[:8])
        command = list(command)
        trx = folder / (name + ".trx") if test else None
        if trx:
            command.extend(["--logger", "trx;LogFileName=" + trx.name, "--results-directory", folder])
        if name == "deployment":
            command.extend(["--output", folder / "consumer"])
        command = list(map(str, command))
        guarded = [sys.executable, ROOT / "tools/run-disk-guarded.py", "--output", folder, "--reserve-percent", "21", "--timeout", "21600"]
        if os.name == "nt":
            guarded += ["--scratch", Path(os.environ["TEMP"]) / ("pumadb-" + uuid.uuid4().hex[:8])]
        print(name, flush=True)
        result = subprocess.run([*guarded, "--", *command], cwd=ROOT)
        proof = folder / "summary.json"
        item = {"passed":False, "exitCode":result.returncode, "guard":str(proof.relative_to(output))}
        if proof.exists():
            item["guardSha256"] = digest(proof)
        history.append(item)
        if trx and trx.exists():
            item["trx"] = str(trx.relative_to(output))
            try:
                suite = read_trx(trx, expected, required)
                report["suites"][name] = suite
                item["passed"] = result.returncode == 0 and not suite["failed"] and not suite["unmetRequiredCases"]
            except (ValueError, ET.ParseError) as error:
                item["error"] = str(error)
        else:
            item["passed"] = result.returncode == 0 and trx is None
        write_json(receipt, report)
        if not item["passed"]:
            print(f"{name} failed. See {folder} and {receipt}", flush=True)
        return folder if item["passed"] else None

    py = sys.executable
    native = {"win-x64":"build-windows", "linux-x64":"build-linux", "osx-arm64":"build"}[identity["rid"]]
    setup = [("native", [py, f"tools/native/{native}.py"]),
             ("tcl", [py,"tools/m19/build_windows.py","--tcl",args.tcl] if os.name == "nt" else [py,"tools/m19/build.py"]),
             ("crash-fixture", [py,"tools/m19/build_crash_fixture.py"]),
             ("inventories", [py,"tools/generate-inventories.py","--artifacts-only"]),
             ("provider-restore", ["dotnet", "restore", "tools/PumaDB.ProviderReference/PumaDB.ProviderReference.csproj", "--locked-mode",
                                   "--packages", os.environ.get("NUGET_PACKAGES", Path.home() / ".nuget/packages")]),
             ("provider-audit", [py,"tools/provider_reference.py","verify","--static-only"])]
    for script in ("generate", "generate-functions", "generate-runtime", "generate-fts-unicode"):
        setup.append((script, [py, f"tools/parser/{script}.py", "--check", *(["--verify-lemon"] if script == "generate" else [])]))
    for name, cmd in setup:
        check(step(name, cmd), "Prerequisite failed: " + name)
    passed = True
    if not args.tests_only:
        deployment = step("deployment", [py, "tools/release_consumer.py", "--feed", args.feed, "--runtime-source", args.runtime_source])
        if deployment:
            consumer = json.loads((deployment / "consumer/consumer.json").read_text())
            check(consumer["packageHashes"] == identity["packageHashes"], "Consumer hashes differ")
            validation = deployment / "consumer/deployment/validation.json"
            check(digest(validation) == consumer["deployment"]["receiptSha256"], "Changed deployment receipt")
            report["deployment"] = consumer
            write_json(receipt, report)
        else:
            passed = False
    for config in ("Release", "Debug"):
        check(step("build-" + config, ["dotnet","build","PumaDB.slnx","-c",config,"--disable-build-servers","-m:1"]), "Build failed: " + config)
        for label, project, selection, expected in groups:
            name = config + "-" + label
            command = ["dotnet","test",f"tests/{project}/{project}.csproj","-c",config,"--no-build","--no-restore",
                       "--disable-build-servers","-m:1"]
            if selection:
                command += ["--filter",selection]
            required = required_parity_cases() if label == "PumaDB.SqliteParityTests" else ()
            if not step(name, command, test=True, expected=expected, required=required):
                passed = False
    report["complete"] = passed
    write_json(receipt, report)
    check(passed, f"Failed qualification checks in {receipt}")
    print(receipt, flush=True)


def merge(paths, output):
    hosts = {}
    groups = test_groups()
    expected = {conf + "-" + label for conf in ("Debug","Release") for label, *_ in groups}
    shared = None
    for path in paths:
        report = json.loads(path.read_text())
        identity = report["identity"]
        rid = identity["rid"]
        check(report["complete"] and not report["testsOnly"] and rid not in hosts, f"Unqualified/duplicate host: {path}")
        common = {k:identity[k] for k in ("commit","sdk","sqliteVersion","sqliteSourceId","packageHashes")}
        check(shared is None or shared == common, f"Source, SDK, SQLite or package divergence: {rid}")
        shared = common
        check(set(report["suites"]) == expected and all(not s["failed"] and not s["unmetRequiredCases"] for s in report["suites"].values()), f"Incomplete suites: {rid}")
        deployment = report["deployment"]
        check(deployment["packageHashes"] == common["packageHashes"] and deployment["jit"] and deployment["deployment"]["rid"] == rid
              and set(deployment["deployment"]["modes"]) == {"jit", "trimmed", "single-file", "aot"},
              f"Unqualified packages: {rid}")
        hosts[rid] = {"os":identity["os"], "receiptSha256":digest(path), "inputs":report["inputs"], "deployment":deployment,
                      "suites":{k:{"passed":s["passed"],"skipped":len(s["skipped"]),"skipReasons":s["skipped"],"trxSha256":s["trxSha256"]} for k,s in report["suites"].items()}}
    check(set(hosts) == TARGETS, "Expected macOS arm64, Windows x64 and Ubuntu x64 receipts")
    output.parent.mkdir(parents=True, exist_ok=True)
    write_json(output, {"complete":True, **shared, "hosts":hosts})


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--feed", type=Path, default=ROOT / "artifacts/release/feed")
    parser.add_argument("--inputs", type=Path, default=os.environ.get("PUMADB_RELEASE_INPUTS",ROOT / "artifacts/release/inputs"))
    parser.add_argument("--input-url", default=os.environ.get("PUMADB_RELEASE_INPUT_URL"))
    parser.add_argument("--evidence-tree", type=Path)
    parser.add_argument("--tcl", type=Path, default=os.environ.get("PUMADB_TCL_PREFIX"))
    parser.add_argument("--runtime-source", default="https://api.nuget.org/v3/index.json")
    parser.add_argument("--tests-only", action="store_true")
    parser.add_argument("--merge", nargs=3, type=Path, metavar="HOST_JSON")
    args = parser.parse_args()
    if args.merge:
        merge(args.merge, args.output)
    else:
        qualify(args)
