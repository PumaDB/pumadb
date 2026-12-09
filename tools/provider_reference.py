#!/usr/bin/env python3
"""Acquire/verify the immutable M20 reference, API/test ledgers and engine freeze."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import tarfile
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
REFERENCE = ROOT / "tests/PumaDB.Data.Sqlite.Tests/Reference"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def check(path, expected):
    if not path.is_file() or sha(path) != expected:
        raise RuntimeError(f"Missing/stale reference: {path}")


def fetch(url, destination, digest):
    destination.parent.mkdir(parents=True, exist_ok=True)
    if not destination.exists():
        with urllib.request.urlopen(url) as response:
            destination.write_bytes(response.read())
    check(destination, digest)


def acquire():
    downloads = ROOT / "artifacts/m20-reference-downloads"
    for package in json.loads((REFERENCE / "packages.json").read_text()):
        fetch(package["url"], downloads / package["url"].rsplit("/", 1)[1], package["sha256"])
    vendor = ROOT / "vendor/microsoft-data-sqlite/10.0.14"
    provenance = json.loads((vendor / "provenance.json").read_text())
    archive = downloads / ("efcore-" + provenance["commit"] + ".tar.gz")
    fetch(provenance["archiveUrl"], archive, provenance["archiveSha256"])
    # Extract only the pinned file allowlist; archive paths cannot escape vendor/.
    with tarfile.open(archive) as source:
        for relative, digest in provenance["files"].items():
            member = source.getmember("efcore-" + provenance["commit"] + "/" + relative)
            value = source.extractfile(member).read()
            if hashlib.sha256(value).hexdigest() != digest:
                raise RuntimeError("Archive member mismatch: " + relative)
            target = vendor / relative
            if target.exists():
                check(target, digest)
            else:
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(value)
    subprocess.run(["dotnet", "restore", "tools/PumaDB.ProviderReference/PumaDB.ProviderReference.csproj", "--locked-mode"], cwd=ROOT, check=True)


def verify(executable):
    vendor = ROOT / "vendor/microsoft-data-sqlite/10.0.14"
    upstream = json.loads((vendor / "provenance.json").read_text())
    for name, digest in upstream["files"].items():
        check(vendor / name, digest)
    frozen = json.loads((REFERENCE / "engine-freeze.json").read_text())
    changes = json.loads((REFERENCE / "engine-changes-m20-features.json").read_text())
    reviewed = {item["path"]: item for item in changes}
    if len(reviewed) != len(changes) or not set(reviewed).issubset({item["path"] for item in frozen["files"]}):
        raise RuntimeError("Duplicate or unknown reviewed engine change")
    for item in frozen["files"]:
        change = reviewed.get(item["path"])
        if change:
            if change["beforeSha256"] != item["sha256"] or not change["reason"] or not change["tests"]:
                raise RuntimeError("Incomplete reviewed engine change: " + item["path"])
            for test in change["tests"]:
                if not (ROOT / test).is_file():
                    raise RuntimeError("Missing engine regression test: " + test)
        check(ROOT / item["path"], change["afterSha256"] if change else item["sha256"])
    census = json.loads((REFERENCE / "original-448.json").read_text())
    identities = [json.dumps(row["identity"]) for row in census["identities"]]
    if len(identities) != 448 or len(set(identities)) != 448:
        raise RuntimeError("Original 448 population changed")
    controls = json.loads((REFERENCE / "common-controls.json").read_text())
    if sum(control["scenarioCount"] for control in controls) != 56:
        raise RuntimeError("Common/default-runtime control population changed")
    for control in controls:
        keys = {(row["family"], row["identity"], row["repeat"]) for row in control["measurements"]}
        if len(keys) != control["scenarioCount"] * 2 or len(keys) != len(control["measurements"]):
            raise RuntimeError("Missing or duplicate common control observation")
    entries = json.loads((REFERENCE / "test-inventory.json").read_text())
    if len({e["Id"] for e in entries}) != len(entries):
        raise RuntimeError("Duplicate test method")
    cases = [case for entry in entries for case in entry["Cases"]]
    if len(set(cases)) != len(cases) or any(not e["Owner"] or not e["Disposition"] or not e["Cases"] for e in entries):
        raise RuntimeError("Duplicate, missing, or unclassified expanded case")
    package_cache = Path(os.environ.get("NUGET_PACKAGES", Path.home() / ".nuget/packages"))
    for package in json.loads((REFERENCE / "packages.json").read_text()):
        base = package_cache / package["id"].lower() / package["version"]
        check(base / (package["id"].lower() + "." + package["version"] + ".nupkg"), package["sha256"])
        for file in package["files"]:
            check(base / file["path"], file["sha256"])
    if executable:
        artifacts = ROOT / "artifacts/m20-reference-verification"
        artifacts.mkdir(parents=True, exist_ok=True)
        subprocess.run(["dotnet", "build", "tools/PumaDB.ProviderReference", "-c", "Release", "--no-restore", "-p:UseSharedCompilation=false", "-m:1", "-nr:false", "-v:q"], cwd=ROOT, check=True)
        tool = ROOT / "tools/PumaDB.ProviderReference/bin/Release/net10.0/PumaDB.ProviderReference.dll"
        for mode, name, arguments in [("--api", "api.json", []), ("--inventory", "test-inventory.json", [str(ROOT)])]:
            result = artifacts / name
            subprocess.run(["dotnet", str(tool), mode, *arguments, str(result)], check=True)
            if json.loads(result.read_text()) != json.loads((REFERENCE / name).read_text()):
                raise RuntimeError("Missing/stale generated inventory: " + name)
        subprocess.run(["dotnet", str(tool), "--callbacks", str(ROOT), str(artifacts / "callbacks")], check=True)
        for generated in (artifacts / "callbacks").glob("*.cs"):
            if generated.read_bytes() != (ROOT / "src/PumaDB.Data.Sqlite" / generated.name).read_bytes():
                raise RuntimeError("Stale callback generator output: " + generated.name)
    print(f"Verified {len(upstream['files'])} pinned upstream files, {len(entries)} methods/{len(cases)} cases, 448 identities, {len(frozen['files'])-len(reviewed)} unchanged inputs and {len(reviewed)} reviewed input changes")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=["acquire", "verify"])
    parser.add_argument("--static-only", action="store_true", help="Do not rebuild/re-extract executable API and test inventories")
    options = parser.parse_args()
    if options.action == "acquire":
        acquire()
    else:
        verify(not options.static_only)
