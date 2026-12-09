"""Verify a clean NuGet restore and actual database writes through all three public APIs."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET

from release_packages import PROJECTS, ROOT, VERSION, check, digest, verify_feed


def run(feed, output, runtime_source, jit_only=False):
    receipt = verify_feed(feed)
    output.mkdir(parents=True, exist_ok=False)
    project = output / "Consumer.csproj"
    cache = output / "cache"
    # Isolate the consumer even when the scratch directory is inside the repository.
    for filename in ("Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props"):
        (output / filename).write_text("<Project />\n")
    tree = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
    props = ET.SubElement(tree, "PropertyGroup")
    for key, value in {"TargetFramework":"net10.0", "OutputType":"Exe", "ImplicitUsings":"enable",
                       "Nullable":"enable", "NuGetAudit":"false", "RestorePackagesPath":str(cache)}.items():
        ET.SubElement(props, key).text = value
    refs = ET.SubElement(tree, "ItemGroup")
    for name in PROJECTS:
        ET.SubElement(refs, "PackageReference", Include=name, Version=f"[{VERSION}]")
    ET.ElementTree(tree).write(project, encoding="utf-8")
    config = ET.Element("configuration")
    sources = ET.SubElement(config, "packageSources")
    ET.SubElement(sources, "clear")
    ET.SubElement(sources, "add", key="candidate", value=str(feed))
    ET.ElementTree(config).write(output / "NuGet.Config", encoding="utf-8")
    shutil.copyfile(ROOT / "tools/release-jit-consumer.cs", output / "Program.cs")
    subprocess.run(["dotnet", "restore", project, "--configfile", output / "NuGet.Config", "--packages", cache], cwd=output, check=True)
    assets = json.loads((output / "obj/project.assets.json").read_text())
    check(set(assets["libraries"]) == {f"{name}/{VERSION}" for name in PROJECTS}, "Unexpected JIT dependency graph")
    for name in PROJECTS:
        restored = cache / name.lower() / VERSION / f"{name.lower()}.{VERSION}.nupkg"
        check(digest(restored) == receipt["packages"][name]["sha256"], f"Restored archive differs: {name}")
    subprocess.run(["dotnet", "build", project, "-c", "Release", "--no-restore", "--disable-build-servers", "-m:1"], cwd=output, check=True)
    subprocess.run(["dotnet", output / "bin/Release/net10.0/Consumer.dll", output / "consumer.db"], cwd=output, check=True)
    result = {"packageHashes": {name: p["sha256"] for name, p in receipt["packages"].items()}, "jit": True}
    if not jit_only:
        subprocess.run([sys.executable, ROOT / "tools/verify-m20-package.py", "--version", VERSION, "--feed", feed,
                        "--runtime-source", runtime_source, "--output", output / "deployment"], cwd=ROOT, check=True)
        report = json.loads((output / "deployment/validation.json").read_text())
        check(report["complete"] and set(report["deployments"]) == {"jit","trimmed","single-file","aot"}, "Deployment incomplete")
        result["deployment"] = {"rid":report["rid"], "modes":list(report["deployments"]), "receiptSha256":digest(output / "deployment/validation.json")}
    verify_feed(feed)
    (output / "consumer.json").write_text(json.dumps(result, indent=2) + "\n")
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--feed", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--runtime-source", default="https://api.nuget.org/v3/index.json")
    parser.add_argument("--jit-only", action="store_true")
    args = parser.parse_args()
    print(json.dumps(run(args.feed.resolve(), args.output.resolve(), args.runtime_source, args.jit_only), indent=2))
