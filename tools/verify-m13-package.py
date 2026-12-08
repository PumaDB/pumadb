#!/usr/bin/env python3
"""Restore a real NuGet package into a standalone consumer and validate JIT/trim/AOT on this host."""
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


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--package", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    output = args.output.resolve()
    if output.exists():
        parser.error("Preserve previous verification; use a fresh output path")
    output.mkdir(parents=True)
    feed, consumer = output / "feed", output / "consumer"
    feed.mkdir(); consumer.mkdir()
    package = args.package.resolve()
    shutil.copy2(package, feed / package.name)
    with zipfile.ZipFile(package) as archive:
        nuspec = ET.fromstring(archive.read("PumaDB.nuspec"))
        version = next(e.text for e in nuspec.iter() if e.tag.endswith("}version"))
        engine_sha = hashlib.sha256(archive.read("lib/net10.0/PumaDB.dll")).hexdigest()
        payload = {n: hashlib.sha256(archive.read(n)).hexdigest() for n in archive.namelist() if n.startswith("runtimes/")}
    for path in (ROOT / "tools/PumaDB.PlatformSmoke").glob("*.cs"):
        shutil.copy2(path, consumer / path.name)
    project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
    props = ET.SubElement(project, "PropertyGroup")
    for k, v in dict(OutputType="Exe", TargetFramework="net10.0", Nullable="enable", ImplicitUsings="enable",
                     AllowUnsafeBlocks="true", TreatWarningsAsErrors="true", NuGetAudit="false",
                     RestorePackagesPath=str(output / "packages"),
                     RestoreFallbackFolders=os.environ.get("NUGET_PACKAGES", str(Path.home() / ".nuget/packages"))).items():
        ET.SubElement(props, k).text = v
    ET.SubElement(ET.SubElement(project, "ItemGroup"), "PackageReference", Include="PumaDB", Version=version)
    project_path = consumer / "PackageConsumer.csproj"
    ET.ElementTree(project).write(project_path, encoding="utf-8", xml_declaration=True)
    config = ET.Element("configuration")
    sources = ET.SubElement(config, "packageSources")
    ET.SubElement(sources, "clear")
    ET.SubElement(sources, "add", key="local-preview", value=str(feed))
    ET.ElementTree(config).write(consumer / "NuGet.Config", encoding="utf-8", xml_declaration=True)
    # Run away from source/oracle directories; no resolver or project reference
    # can satisfy the OS shim on the package's behalf.
    working = output / "run"
    working.mkdir()
    rid = ("win" if os.name == "nt" else "osx" if platform.system() == "Darwin" else "linux") + (
        "-arm64" if platform.machine().lower() in ("arm64", "aarch64") else "-x64")
    assert rid in ("osx-arm64", "win-x64", "linux-x64"), "Unqualified RID"
    report = dict(schemaVersion=1, complete=False, startedUtc=datetime.now(timezone.utc).isoformat(),
                  rid=rid, platform=platform.platform(), packageSha256=digest(package), engineSha256=engine_sha,
                  smokeSources={p.name: digest(p) for p in consumer.glob("*.cs")}, commands=[], deployments={})
    env = {k: v for k, v in os.environ.items() if not k.startswith(("PUMADB_", "DOTNET_Tiered"))}
    env.update(DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true")
    def save():
        (output / "validation.json").write_text(json.dumps(report, indent=2) + "\n")
    def run(name, command):
        log = output / (name + ".log")
        with log.open("w", encoding="utf-8") as stream:
            result = subprocess.run(list(map(str, command)), cwd=working, env=env, stdout=stream, stderr=subprocess.STDOUT)
        report["commands"].append(dict(name=name, command=list(map(str, command)), exitCode=result.returncode,
                                      log=log.name, logSha256=digest(log)))
        save()
        print("\n".join(log.read_text(errors="replace").splitlines()[-6:]), flush=True)
        if result.returncode:
            raise SystemExit(f"{name} failed; see {log}")
    save()
    run("jit-build", ["dotnet", "build", project_path, "-c", "Release", "--disable-build-servers", "-m:1"])
    assembly = consumer / "bin/Release/net10.0/PumaDB.dll"
    assert digest(assembly) == engine_sha, "Consumer did not load the packaged engine"
    assets = json.loads((consumer / "obj/project.assets.json").read_text())
    assert set(assets["libraries"]) == {"PumaDB/" + version}, "Unexpected dependency/project reference"
    run("jit-run", ["dotnet", consumer / "bin/Release/net10.0/PackageConsumer.dll"])
    report["deployments"]["jit"] = dict(engineSha256=digest(assembly), dependencyLibraries=list(assets["libraries"]))
    for mode, properties in (("trimmed", ["-p:PublishTrimmed=true"]),
                              ("aot", ["-p:PublishAot=true", "-p:IlcTreatWarningsAsErrors=true"])):
        target = output / mode
        run(mode + "-publish", ["dotnet", "publish", project_path, "-c", "Release", "-r", rid,
            "--self-contained", "true", "--disable-build-servers", "-m:1", "-p:ILLinkTreatWarningsAsErrors=true",
            *properties, "-o", target])
        if rid != "win-x64":
            name = "libpumadb_vfs.dylib" if rid == "osx-arm64" else "libpumadb_vfs.so"
            assert digest(target / name) == payload[f"runtimes/{rid}/native/{name}"], "Wrong native package asset"
        assert not any("sqlite" in p.name.lower() for p in target.iterdir()), "Unexpected native SQLite payload"
        run(mode + "-run", [target / ("PackageConsumer.exe" if os.name == "nt" else "PackageConsumer")])
        report["deployments"][mode] = {p.name: digest(p) for p in sorted(target.iterdir()) if p.is_file()}
        save()
    report.update(complete=True, completedUtc=datetime.now(timezone.utc).isoformat())
    save()
    print(f"Package validation passed on {rid}: {output / 'validation.json'}")


if __name__ == "__main__":
    main()
