#!/usr/bin/env python3
"""Verify an isolated NuGet provider consumer in JIT, trimmed, single-file and AOT modes."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import platform
import shutil
import subprocess
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parents[1]
VERSION = "0.1.0-preview.m20"


def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--feed", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--version", default=VERSION)
    parser.add_argument("--runtime-source", help="NuGet source for Microsoft runtime and AOT packs")
    args = parser.parse_args(); feed = args.feed.resolve(); output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=False)
    consumer = output / "consumer"; consumer.mkdir()
    work = output / "work"; work.mkdir()
    (consumer / "Directory.Build.props").write_text("<Project />\n")
    shutil.copy2(ROOT / "tools/provider-package-consumer.cs", consumer / "Program.cs")
    project = ET.Element("Project", Sdk="Microsoft.NET.Sdk"); props = ET.SubElement(project, "PropertyGroup")
    for key, value in dict(OutputType="Exe", TargetFramework="net10.0", ImplicitUsings="enable", Nullable="enable",
                           TreatWarningsAsErrors="true", NuGetAudit="false", UseSharedCompilation="false",
                           RestorePackagesPath=str(output / "cache")).items():
        ET.SubElement(props, key).text = value
    if not args.runtime_source:
        ET.SubElement(props, "RestoreFallbackFolders").text = os.environ.get("NUGET_PACKAGES", str(Path.home() / ".nuget/packages"))
    ET.SubElement(ET.SubElement(project, "ItemGroup"), "PackageReference", Include="PumaDB.Data.Sqlite", Version="[" + args.version + "]")
    project_path = consumer / "Consumer.csproj"; ET.ElementTree(project).write(project_path, encoding="utf-8", xml_declaration=True)
    config = ET.Element("configuration")
    sources = ET.SubElement(config, "packageSources")
    ET.SubElement(sources, "clear")
    ET.SubElement(sources, "add", key="local", value=str(feed))
    if args.runtime_source:
        ET.SubElement(sources, "add", key="runtime", value=args.runtime_source)
        mapping = ET.SubElement(config, "packageSourceMapping")
        ET.SubElement(ET.SubElement(mapping, "packageSource", key="local"), "package", pattern="PumaDB*")
        runtime = ET.SubElement(mapping, "packageSource", key="runtime")
        for pattern in ("Microsoft.*", "runtime.*"):
            ET.SubElement(runtime, "package", pattern=pattern)
    ET.ElementTree(config).write(consumer / "NuGet.Config", encoding="utf-8")
    rid = ("win" if os.name == "nt" else "osx" if platform.system() == "Darwin" else "linux") + ("-arm64" if platform.machine().lower() in ("arm64", "aarch64") else "-x64")
    report = dict(complete=False, rid=rid, startedUtc=datetime.now(timezone.utc).isoformat(), sourceSha256=sha(consumer / "Program.cs"), packages={}, commands=[], deployments={})
    assembly_hashes = {}
    for name in ("PumaDB", "PumaDB.Data.Sqlite"):
        package = feed / f"{name}.{args.version}.nupkg"; report["packages"][name] = sha(package)
        with zipfile.ZipFile(package) as archive: assembly_hashes[name] = hashlib.sha256(archive.read(f"lib/net10.0/{name}.dll")).hexdigest()

    def save(): (output / "validation.json").write_text(json.dumps(report, indent=2) + "\n")
    def run(name, command):
        if shutil.disk_usage(output).free / shutil.disk_usage(output).total < .20: raise RuntimeError("20% disk reserve reached")
        log = output / (name + ".log")
        with log.open("w", encoding="utf-8") as stream: result = subprocess.run(list(map(str, command)), cwd=work, stdout=stream, stderr=subprocess.STDOUT)
        report["commands"].append(dict(name=name, command=list(map(str, command)), exitCode=result.returncode, logSha256=sha(log)))
        save(); print(name, result.returncode, flush=True)
        if result.returncode: raise RuntimeError(log.read_text(errors="replace")[-12000:])
        return log

    save()
    run("jit-build", ["dotnet", "build", project_path, "-c", "Release", "--disable-build-servers", "-m:1"])
    assets = json.loads((consumer / "obj/project.assets.json").read_text())
    assert set(assets["libraries"]) == {name + "/" + args.version for name in assembly_hashes}, assets["libraries"]
    for name, digest in assembly_hashes.items(): assert sha(consumer / f"bin/Release/net10.0/{name}.dll") == digest
    log = run("jit-run", ["dotnet", consumer / "bin/Release/net10.0/Consumer.dll"])
    assert "value=42; callbacks=6; bytes=65536" in log.read_text()
    report["deployments"]["jit"] = dict(assemblies=assembly_hashes, libraries=list(assets["libraries"]))
    for mode, options in (("trimmed", ["-p:PublishTrimmed=true"]),
                          ("single-file", ["-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true"]),
                          ("aot", ["-p:PublishAot=true", "-p:IlcTreatWarningsAsErrors=true"])):
        target = output / mode
        run(mode + "-publish", ["dotnet", "publish", project_path, "-c", "Release", "-r", rid, "--self-contained", "true",
                               "--disable-build-servers", "-m:1", "-p:ILLinkTreatWarningsAsErrors=true", *options, "-o", target])
        log = run(mode + "-run", [target / ("Consumer.exe" if os.name == "nt" else "Consumer")])
        assert "value=42; callbacks=6; bytes=65536" in log.read_text()
        assert not any("e_sqlite3" in p.name.lower() or "sqlitepcl" in p.name.lower() for p in target.iterdir())
        report["deployments"][mode] = {p.relative_to(target).as_posix(): sha(p) for p in target.rglob("*") if p.is_file()}
        save()
    report.update(complete=True, completedUtc=datetime.now(timezone.utc).isoformat()); save()
    print(json.dumps(dict(complete=True, rid=rid, packages=report["packages"]), indent=2))


if __name__ == "__main__": main()
