#!/usr/bin/env python3
"""Build local M14 packages and validate an isolated package-only async consumer."""
import argparse
import hashlib
import json
from pathlib import Path
import platform
import subprocess
import zipfile

ROOT = Path(__file__).resolve().parents[1]
VERSION = "0.1.0-preview.m14"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", default="artifacts/release/m14")
    args = parser.parse_args()
    if (ROOT / "src/Directory.Build.props").exists():
        parser.error("Use tools/release_packages.py pack for this release. Reproduce M14 at its original source revision.")
    output = (ROOT / args.output).resolve()
    if output.exists():
        parser.error("Choose a fresh output directory to retain prior evidence")
    packages = output / "packages"
    packages.mkdir(parents=True)
    commands = []

    def run(name, command, cwd=ROOT):
        command = list(map(str, command))
        with (output / (name + ".log")).open("w") as log:
            result = subprocess.run(command, cwd=cwd, stdout=log, stderr=subprocess.STDOUT)
        commands.append(dict(name=name, command=command, exitCode=result.returncode, logSha256=sha(output / (name + ".log"))))
        if result.returncode:
            raise RuntimeError((output / (name + ".log")).read_text())

    contents = {}
    for project in ("PumaDB", "PumaDB.Async"):
        run("pack-" + project, ["dotnet", "pack", f"src/{project}/{project}.csproj", "-c", "Release",
                                  "--no-build", "--no-restore", "--nologo", "-o", packages])
        package = packages / f"{project}.{VERSION}.nupkg"
        with zipfile.ZipFile(package) as archive:
            names = archive.namelist()
            contents[project] = names
            assembly = archive.read(f"lib/net10.0/{project}.dll")
            assert hashlib.sha256(assembly).hexdigest() == sha(ROOT / f"src/{project}/bin/Release/net10.0/{project}.dll")
            assert all("sqlite3" not in name.lower() and "tests" not in name.lower() for name in names)
            if project == "PumaDB.Async":
                nuspec = archive.read("PumaDB.Async.nuspec").decode()
                assert f'id="PumaDB" version="{VERSION}"' in nuspec, nuspec
    consumer = output / "consumer"
    consumer.mkdir()
    (consumer / "Directory.Build.props").write_text("<Project />\n")
    (consumer / "Consumer.csproj").write_text(f'''<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
  <ItemGroup><PackageReference Include="PumaDB.Async" Version="{VERSION}" /></ItemGroup>
</Project>
''')
    (consumer / "NuGet.Config").write_text(f'''<configuration><packageSources><clear /><add key="local" value="{packages}" /></packageSources></configuration>\n''')
    (consumer / "Program.cs").write_text('''using PumaDB.Async;
using PumaDB.Api;
await using var executor = new AsyncExecutor();
await using var database = await AsyncDatabase.OpenAsync(args[0], executor: executor);
await database.ExecuteAsync("CREATE TABLE t(x); INSERT INTO t VALUES(42)");
var rows = await database.QueryAsync("SELECT x FROM t");
if (rows.Count != 1 || rows[0][0].Integer != 42) throw new InvalidOperationException();
(await database.CheckpointAsync()).ThrowIfFailed();
Console.WriteLine("Package-only async file database: 42");
''')
    run("restore-consumer", ["dotnet", "restore", "Consumer.csproj", "--configfile", "NuGet.Config", "--packages", output / "cache"], consumer)
    run("build-consumer", ["dotnet", "build", "Consumer.csproj", "-c", "Release", "--no-restore", "--disable-build-servers", "-m:1"], consumer)
    run("run-consumer", ["dotnet", consumer / "bin/Release/net10.0/Consumer.dll", output / "consumer.db"], consumer)
    report = dict(complete=True, version=VERSION, platform=platform.platform(), architecture=platform.machine(),
                  packages={p.name: sha(p) for p in packages.glob("*.nupkg")}, packageContents=contents,
                  assemblies={name: sha(ROOT / f"src/{name}/bin/Release/net10.0/{name}.dll") for name in ("PumaDB", "PumaDB.Async")},
                  commands=commands, scope="Local host package qualification only; no public publishing")
    (output / "validation.json").write_text(json.dumps(report, indent=2) + "\n")
    print(json.dumps(dict(complete=True, packages=report["packages"]), indent=2))


if __name__ == "__main__":
    main()
