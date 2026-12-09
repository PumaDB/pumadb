#!/usr/bin/env python3
"""Package the source-identical M12-qualified engine and OS shims as a local M13 preview.

Fails closed if qualification inputs changed. New engine work requires new
qualification, not silently reusing this release checkpoint's evidence.
"""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parents[1]
VERSION = "0.1.0-preview.m13"


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--linux-shim", type=Path, required=True)
    parser.add_argument("--output", type=Path, default=ROOT / "artifacts/release/m13/package")
    args = parser.parse_args()
    if (ROOT / "src/Directory.Build.props").exists():
        parser.error("Use tools/release_packages.py pack for this release. Reproduce M13 at its original source revision.")
    output = args.output.resolve()
    if output.exists():
        parser.error("Preserve previous package evidence; choose a fresh output directory")
    qualifications = {p: json.loads((ROOT / f"benchmarks/results/m12-qualification/{p}/validation.json").read_text())
                      for p in ("macos", "windows", "linux")}
    sources = qualifications["macos"]["productionSources"]
    current_sources = {p.relative_to(ROOT).as_posix() for p in (ROOT / "src/PumaDB").rglob("*")
                       if p.is_file() and p.suffix in (".cs", ".csproj", ".c", ".h") and not {"bin", "obj"}.intersection(p.parts)}
    assert current_sources == set(sources), "Production source inventory changed; requalify the new release"
    for data in qualifications.values():
        assert data["complete"] and data["productionSources"] == sources
    for name, sha in sources.items():
        assert digest(ROOT / name) == sha, f"Source changed since qualification: {name}"
    engine = ROOT / "src/PumaDB/bin/Release/net10.0/PumaDB.dll"
    summary = json.loads((ROOT / "benchmarks/results/m12-macos-final-summary.json").read_text())
    assert digest(engine) == summary["engineSha256"], "Use the qualified Release engine, or requalify a new release."
    shims = {"osx-arm64": ROOT / "src/PumaDB/obj/native/libpumadb_vfs.dylib", "linux-x64": args.linux_shim.resolve()}
    for rid, path in shims.items():
        host = "macos" if rid == "osx-arm64" else "linux"
        assert digest(path) == qualifications[host]["deployments"]["aot"]["files"][path.name], f"Unqualified shim: {rid}"
    output.mkdir(parents=True)
    stage = output / "stage"
    stage.mkdir()
    payload = {"lib/net10.0/PumaDB.dll": engine,
               "README.md": ROOT / "docs/releases/m13-package.md",
               "provenance/sqlite-upstream.json": ROOT / "vendor/sqlite/upstream.json"}
    for rid, path in shims.items():
        payload[f"runtimes/{rid}/native/{path.name}"] = path
    for name, path in payload.items():
        target = stage / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(path, target)
    proof = dict(schemaVersion=1, version=VERSION, createdUtc=datetime.now(timezone.utc).isoformat(),
                 engineSha256=digest(engine), productionSources=sources,
                 qualifiedRids=["osx-arm64", "win-x64", "linux-x64"],
                 qualificationFiles={f"benchmarks/results/m12-qualification/{p}/validation.json":
                                     digest(ROOT / f"benchmarks/results/m12-qualification/{p}/validation.json") for p in qualifications},
                 files={n: digest(p) for n, p in payload.items()},
                 releaseStatus="Local M13 qualification preview. See the package README for license information.")
    (stage / "provenance/qualification.json").write_text(json.dumps(proof, indent=2) + "\n")
    # SDK packing supplies NuGet relationships/metadata. No project reference or
    # dependency can accidentally bring a native SQLite engine into the payload.
    project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
    properties = ET.SubElement(project, "PropertyGroup")
    for k, v in dict(TargetFramework="net10.0", PackageId="PumaDB", PackageVersion=VERSION,
                     Authors="PumaDB contributors", Description="Managed SQLite-compatible WAL engine; local qualified preview.",
                     PackageReadmeFile="README.md", IncludeBuildOutput="false", EnableDefaultItems="false",
                     IsPackable="true", NuGetAudit="false").items():
        ET.SubElement(properties, k).text = v
    items = ET.SubElement(project, "ItemGroup")
    expected = set(payload) | {"provenance/qualification.json"}
    for name in sorted(expected):
        ET.SubElement(items, "None", Include="stage/" + name, Pack="true", PackagePath=name)
    ET.ElementTree(project).write(output / "Package.csproj", encoding="utf-8", xml_declaration=True)
    env = os.environ | {"DOTNET_CLI_TELEMETRY_OPTOUT": "1"}
    # An empty NuGet source list proves the package project needs no dependencies.
    (output / "NuGet.Config").write_text('<configuration><packageSources><clear /></packageSources></configuration>\n')
    subprocess.run(["dotnet", "restore", str(output / "Package.csproj"), "--configfile", str(output / "NuGet.Config")],
                   cwd=ROOT, env=env, check=True)
    subprocess.run(["dotnet", "pack", str(output / "Package.csproj"), "-c", "Release", "--no-build",
                    "--output", str(output / "feed"), "--disable-build-servers", "-m:1"], cwd=ROOT, env=env, check=True)
    package = output / "feed" / f"PumaDB.{VERSION}.nupkg"
    with zipfile.ZipFile(package) as archive:
        names = set(archive.namelist())
        metadata = {n for n in names if n in ("_rels/.rels", "[Content_Types].xml", "PumaDB.nuspec")
                    or n.startswith("package/services/metadata/core-properties/")}
        assert names == expected | metadata, names ^ (expected | metadata)
        for name in expected:
            assert archive.read(name) == (stage / name).read_bytes()
        nuspec = ET.fromstring(archive.read("PumaDB.nuspec"))
        assert not any(x.tag.endswith("}dependency") for x in nuspec.iter()), "Unexpected package dependency"
    audit_log = output / "assembly-audit.log"
    with audit_log.open("w") as stream:
        subprocess.run(["dotnet", "run", "--project", str(ROOT / "tools/PumaDB.PackageAudit"), "-c", "Release",
                        "--disable-build-servers", "--", str(stage / "lib/net10.0/PumaDB.dll")],
                       cwd=ROOT, env=env, stdout=stream, stderr=subprocess.STDOUT, check=True)
    audit_text = audit_log.read_text()
    proof.update(packageSha256=digest(package), packageFile=package.relative_to(ROOT).as_posix(),
                 assemblyAudit=json.loads(audit_text[audit_text.index("{"):]), complete=True)
    (output / "package.json").write_text(json.dumps(proof, indent=2) + "\n")
    print(f"Verified local package: {package}\nSHA256: {proof['packageSha256']}")


if __name__ == "__main__":
    main()
