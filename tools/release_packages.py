"""Pack the three shipping projects, verify their NuGet payloads and seal a local feed."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import struct
import subprocess
import tempfile
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parents[1]
PROJECTS = ("PumaDB", "PumaDB.Data.Sqlite", "PumaDB.Async")
SHIMS = {"osx-arm64": "libpumadb_vfs.dylib", "linux-x64": "libpumadb_vfs.so"}
VERSION = ET.parse(ROOT / "src/Directory.Build.props").findtext(".//Version")


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def check(condition, detail):
    if not condition:
        raise ValueError(detail)


def inspect_package(package, name):
    with zipfile.ZipFile(package) as archive:
        members = archive.namelist()
        check(len(members) == len(set(members)), f"Duplicate payload in {package}")
        metadata = ET.fromstring(archive.read(name + ".nuspec")).find("{*}metadata")
        for tag, expected in (("id", name), ("version", VERSION), ("license", "MIT"), ("readme", "README.md")):
            check(metadata.findtext("{*}" + tag) == expected, f"{package}: {tag}")
        dependencies = [(d.get("id"), d.get("version")) for d in metadata.findall(".//{*}dependency")]
        check(dependencies == ([] if name == "PumaDB" else [("PumaDB", VERSION)]), f"{package}: {dependencies}")
        notices = {"licenses/LICENSE": ROOT / "LICENSE"}
        if name == "PumaDB":
            notices["licenses/SQLite-LICENSE.md"] = ROOT / "vendor/sqlite/source/LICENSE.md"
        if name == "PumaDB.Data.Sqlite":
            notices["licenses/Microsoft.Data.Sqlite.LICENSE.txt"] = ROOT / "vendor/microsoft-data-sqlite/10.0.14/LICENSE.txt"
            check(f"lib/net10.0/{name}.xml" in members, f"{package}: provider XML documentation")
        for member, source in notices.items():
            check(archive.read(member) == source.read_bytes(), f"{package}: {member}")
        check(archive.read("README.md").strip(), f"{package}: empty README")
        assembly = f"lib/net10.0/{name}.dll"
        check([p for p in members if p.startswith("lib/") and p.endswith(".dll")] == [assembly], f"{package}: managed payload")
        native = {f"runtimes/{rid}/native/{file}" for rid, file in SHIMS.items()} if name == "PumaDB" else set()
        check({p for p in members if p.startswith("runtimes/")} == native, f"{package}: native payload")
        if native:
            mac = archive.read("runtimes/osx-arm64/native/" + SHIMS["osx-arm64"])
            linux = archive.read("runtimes/linux-x64/native/" + SHIMS["linux-x64"])
            check(mac[:4] == bytes.fromhex("cffaedfe") and struct.unpack_from("<I", mac, 4)[0] == 0x100000c
                  and struct.unpack_from("<I", mac, 12)[0] == 6, f"{package}: expected arm64 Mach-O dynamic library")
            check(linux[:6] == bytes.fromhex("7f454c460201") and struct.unpack_from("<HH", linux, 16) == (3, 62),
                  f"{package}: expected x86-64 ELF shared object")
        return {"sha256": digest(package), "assemblySha256": hashlib.sha256(archive.read(assembly)).hexdigest(),
                "dependencies": dependencies, "native": {p: hashlib.sha256(archive.read(p)).hexdigest() for p in sorted(native)}}


def inspect_feed(feed):
    expected = {f"{name}.{VERSION}.nupkg" for name in PROJECTS}
    check({p.name for p in feed.glob("*.nupkg")} == expected, f"{feed}: expected {sorted(expected)}")
    return {name: inspect_package(feed / f"{name}.{VERSION}.nupkg", name) for name in PROJECTS}


def verify_feed(feed):
    receipt = json.loads((feed / "packages.json").read_text())
    # JSON arrays are lists after decoding.
    actual = json.loads(json.dumps(inspect_feed(feed)))
    check(receipt["version"] == VERSION and receipt["packages"] == actual, f"{feed}: package manifest mismatch")
    check(receipt["omissionsRejected"] == sorted(SHIMS), f"{feed}: missing native omission checks")
    return receipt


def pack(assets, output):
    check(not output.exists(), f"Choose a fresh feed directory: {output}")
    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=output.parent) as temporary:
        scratch = Path(temporary)
        feed = scratch / "feed"
        for name in PROJECTS:
            project = ROOT / "src" / name / (name + ".csproj")
            subprocess.run(["dotnet", "pack", project, "-c", "Release", "--disable-build-servers",
                            "-p:PumaNativeAssets=" + str(assets), "-o", feed], cwd=ROOT, check=True)
        packages = inspect_feed(feed)
        for rid, file in SHIMS.items():
            member = f"runtimes/{rid}/native/{file}"
            check(packages["PumaDB"]["native"][member] == digest(assets / rid / file), member)
        for missing in SHIMS:
            incomplete = scratch / ("missing-" + missing)
            for rid, file in SHIMS.items():
                if rid != missing:
                    (incomplete / rid).mkdir(parents=True)
                    shutil.copyfile(assets / rid / file, incomplete / rid / file)
            attempt = subprocess.run(["dotnet", "pack", "src/PumaDB/PumaDB.csproj", "-c", "Release",
                                      "--no-build", "--no-restore", "-p:PumaNativeAssets=" + str(incomplete),
                                      "-o", incomplete / "out"], cwd=ROOT, capture_output=True, text=True)
            check(attempt.returncode and "Missing release shim:" in attempt.stdout + attempt.stderr
                  and SHIMS[missing] in attempt.stdout + attempt.stderr and not list((incomplete / "out").glob("*.nupkg")),
                  f"Pack did not reject omission of {missing}: {attempt.stdout} {attempt.stderr}")
        commit = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
        dirty = subprocess.check_output(["git", "status", "--porcelain", "--untracked-files=normal"], cwd=ROOT, text=True)
        receipt = {"version": VERSION, "commit": commit, "cleanSource": not dirty.strip(),
                   "packages": packages, "omissionsRejected": sorted(SHIMS)}
        (feed / "packages.json").write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
        os.rename(feed, output)
    return verify_feed(output)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    build = commands.add_parser("pack")
    build.add_argument("--assets", type=Path, default=ROOT / "artifacts/release/native")
    build.add_argument("--output", type=Path, required=True)
    verify = commands.add_parser("verify")
    verify.add_argument("feed", type=Path)
    args = parser.parse_args()
    receipt = pack(args.assets.resolve(), args.output.resolve()) if args.command == "pack" else verify_feed(args.feed.resolve())
    for name, package in receipt["packages"].items():
        print(f"{name} {receipt['version']} {package['sha256']}")
