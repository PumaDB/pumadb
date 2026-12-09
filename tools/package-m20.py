#!/usr/bin/env python3
"""Stage the exact provider/engine binaries as local packages; never publish."""
import argparse
import hashlib
import json
from pathlib import Path
import platform
import shutil
import subprocess
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parents[1]
VERSION = "0.1.0-preview.m20"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--linux-shim", type=Path)
    parser.add_argument("--macos-shim", type=Path)
    args = parser.parse_args()
    if (ROOT / "src/Directory.Build.props").exists():
        parser.error("Use tools/release_packages.py pack for this release. Reproduce M20 at its original source revision.")
    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=False)
    feed = output / "feed"; feed.mkdir()
    shims = {}
    for rid, name, supplied in (("osx-arm64", "libpumadb_vfs.dylib", args.macos_shim), ("linux-x64", "libpumadb_vfs.so", args.linux_shim)):
        local = ROOT / "src/PumaDB/obj/native" / name
        candidate = supplied or (local if local.exists() else None)
        if candidate: shims[f"runtimes/{rid}/native/{name}"] = candidate.resolve()
    sources = {str(p.relative_to(ROOT)): sha(p) for root in ("src/PumaDB", "src/PumaDB.Data.Sqlite")
               for p in (ROOT / root).rglob("*") if p.is_file() and p.suffix in (".cs", ".csproj", ".c", ".h") and not {"bin", "obj"}.intersection(p.parts)}
    proof = dict(version=VERSION, complete=False, host=platform.platform(), sources=sources, packages={}, commands=[])
    for name in ("PumaDB", "PumaDB.Data.Sqlite"):
        stage = output / name; stage.mkdir()
        payload = {f"lib/net10.0/{name}.dll": ROOT / f"src/{name}/bin/Release/net10.0/{name}.dll"}
        if name == "PumaDB":
            payload |= shims | {"README.md": ROOT / "docs/releases/m20-engine-package.md", "licenses/SQLite-LICENSE.md": ROOT / "vendor/sqlite/source/LICENSE.md"}
        else:
            payload |= {f"lib/net10.0/{name}.xml": ROOT / f"src/{name}/bin/Release/net10.0/{name}.xml",
                        "README.md": ROOT / "src/PumaDB.Data.Sqlite/README.md",
                        "licenses/Microsoft.Data.Sqlite.LICENSE.txt": ROOT / "vendor/microsoft-data-sqlite/10.0.14/LICENSE.txt"}
        for relative, path in payload.items():
            target = stage / "payload" / relative; target.parent.mkdir(parents=True, exist_ok=True); shutil.copy2(path, target)
        (stage / "Directory.Build.props").write_text("<Project />\n")
        (stage / "NuGet.Config").write_text(f'<configuration><packageSources><clear/><add key="local" value="{feed}"/></packageSources></configuration>\n')
        project = ET.Element("Project", Sdk="Microsoft.NET.Sdk"); props = ET.SubElement(project, "PropertyGroup")
        properties = dict(TargetFramework="net10.0", PackageId=name, PackageVersion=VERSION,
                          Authors="PumaDB contributors", Description="Local M20 managed provider qualification preview.",
                          PackageReadmeFile="README.md", IncludeBuildOutput="false", EnableDefaultItems="false",
                          IsPackable="true", NuGetAudit="false", Deterministic="true")
        if name.endswith("Sqlite"): properties["PackageLicenseExpression"] = "MIT"
        for key, value in properties.items(): ET.SubElement(props, key).text = value
        items = ET.SubElement(project, "ItemGroup")
        for relative in sorted(payload): ET.SubElement(items, "None", Include="payload/" + relative, Pack="true", PackagePath=relative)
        if name.endswith("Sqlite"): ET.SubElement(items, "PackageReference", Include="PumaDB", Version="[" + VERSION + "]")
        ET.ElementTree(project).write(stage / "Package.csproj", encoding="utf-8", xml_declaration=True)
        for action, command in (("restore", ["dotnet", "restore", "Package.csproj", "--configfile", "NuGet.Config", "--packages", str(output / "pack-cache")]),
                                ("pack", ["dotnet", "pack", "Package.csproj", "-c", "Release", "--no-build", "--no-restore", "-o", str(feed)])):
            log = stage / (action + ".log")
            with log.open("w") as stream: result = subprocess.run(command, cwd=stage, stdout=stream, stderr=subprocess.STDOUT)
            proof["commands"].append(dict(project=name, action=action, exitCode=result.returncode, logSha256=sha(log)))
            if result.returncode: raise RuntimeError(log.read_text())
        package = feed / f"{name}.{VERSION}.nupkg"
        with zipfile.ZipFile(package) as archive:
            for relative, path in payload.items(): assert archive.read(relative) == path.read_bytes()
            assert not any("sqlite3" in relative.lower() or "SQLitePCL" in relative for relative in archive.namelist())
            spec = ET.fromstring(archive.read(name + ".nuspec"))
            dependencies = [element.attrib for element in spec.iter() if element.tag.endswith("}dependency")]
            assert dependencies == ([dict(id="PumaDB", version="[" + VERSION + "]", exclude="Build,Analyzers")] if name.endswith("Sqlite") else []), dependencies
        proof["packages"][name] = dict(path=package.as_posix(), sha256=sha(package), payload={relative: sha(path) for relative, path in payload.items()}, dependencies=dependencies)
    proof["complete"] = True
    (output / "package.json").write_text(json.dumps(proof, indent=2) + "\n")
    print(json.dumps({"feed": str(feed), "packages": list(proof["packages"]), "nativeAssets": list(shims)}, indent=2))


if __name__ == "__main__": main()
