#!/usr/bin/env python3
"""Build the pinned upstream Tcl testfixture outside the unmodified source tree."""
import argparse
import hashlib
import json
import platform
from pathlib import Path
import shlex
import shutil
import subprocess
from native_profile import record

ROOT = Path(__file__).resolve().parents[2]
BUILD = ROOT / "artifacts/native/m19-testfixture"
FLAGS = "-O2 -DSQLITE_ENABLE_FTS4 -DSQLITE_ENABLE_FTS5 -DSQLITE_ENABLE_RTREE -DSQLITE_ENABLE_MATH_FUNCTIONS -DSQLITE_ENABLE_PERCENTILE"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    host = platform.system()
    if host not in ("Darwin", "Linux"):
        raise SystemExit("Use the Windows testfixture build entry point on Windows.")
    BUILD.mkdir(parents=True, exist_ok=True)
    if host == "Darwin":
        sdk = subprocess.check_output(["xcrun", "--show-sdk-path"], text=True).strip()
        tcl_config = sdk + "/System/Library/Frameworks/Tcl.framework"
        observer_flags = ["-dynamiclib", "-fPIC", "-undefined", "dynamic_lookup",
                          "-I" + tcl_config + "/Headers", "-framework", "Tcl"]
        tclsh = "/usr/bin/tclsh"
    else:
        configs = [Path('/usr/lib/x86_64-linux-gnu/tcl8.6'), Path('/usr/lib/aarch64-linux-gnu/tcl8.6'),
                   Path('/usr/lib/tcl8.6')]
        config = next((path for path in configs if (path / 'tclConfig.sh').is_file()), None)
        if config is None:
            raise SystemExit("Install Tcl 8.6 development headers (tcl8.6-dev on Ubuntu).")
        tcl_config = str(config)
        observer_flags = ["-shared", "-fPIC", *shlex.split(subprocess.check_output(
            ["pkg-config", "--cflags", "--libs", "tcl8.6"], text=True))]
        tclsh = shutil.which('tclsh8.6')
        if tclsh is None:
            raise SystemExit("Install Tcl 8.6 and its development package (tcl8.6-dev on Ubuntu).")
    command = [str(ROOT / "vendor/sqlite/source/configure"), "--disable-readline",
               "--with-tcl=" + tcl_config, "--with-tclsh=" + tclsh,
               "CFLAGS=" + FLAGS]
    if host == "Linux":
        # The observer must resolve SQLite and test1.c from this executable,
        # rather than linking a second SQLite engine into the same process.
        command.append("LDFLAGS=-Wl,--export-dynamic")
    if not args.check:
        with (BUILD / "build.log").open("w") as log:
            subprocess.run(command, cwd=BUILD, stdout=log, stderr=subprocess.STDOUT, check=True)
            # A previously interrupted generator may have left an empty header.
            subprocess.run(["make", "-j4", "-B", "sqlite3.h", "sqlite3.c"], cwd=BUILD, stdout=log, stderr=subprocess.STDOUT, check=True)
            subprocess.run(["make", "-j4", "testfixture", "sqlite3", "sqldiff"], cwd=BUILD, stdout=log, stderr=subprocess.STDOUT, check=True)
        # Retain the observer artifact's established name; Tcl loads an ELF
        # shared object by explicit filename on Linux as well.
        subprocess.run(["cc", "-O2",
                        "-I" + str(ROOT / "vendor/sqlite/amalgamation"),
                        str(ROOT / "tools/m19/typed-observer.c"), *observer_flags,
                        "-o", str(BUILD / "m19observer.dylib")], check=True)
    profile = BUILD / "profile.tcl"
    profile.write_text('load {' + str(BUILD / 'm19observer.dylib') + '} M19observer\n'
        'sqlite3 profile :memory:\nputs [profile one {SELECT json_object(\'sourceId\',sqlite_source_id(),\'version\',sqlite_version(),\'options\',(SELECT json_group_array(compile_options) FROM pragma_compile_options))}]\nputs [info patchlevel]\nputs [m19_json_ascii {"probe"}]\nprofile close\n', encoding='utf-8', newline='\n')
    output = subprocess.check_output([str(BUILD / "testfixture"), str(profile)], cwd=BUILD, text=True).splitlines()
    data = json.loads(output[0])
    assert output[2] == '"probe"', 'Observer cannot call the fixture SQLite engine'
    provenance = json.loads((ROOT / "vendor/sqlite/upstream.json").read_text())
    if data["sourceId"] != provenance["source_id"]:
        raise ValueError("Native Tcl fixture source mismatch")
    data.update(tclVersion=output[1], binarySha256=hashlib.sha256((BUILD / "testfixture").read_bytes()).hexdigest(),
                configure=command, flags=FLAGS, host=platform.platform(),
                scope="Discovery harness includes test-only extensions. Product parity uses the enabled profile; native-only helpers require explicit adaptation.")
    record(ROOT, BUILD, data)
    (BUILD / "metadata.json").write_text(json.dumps(data, indent=2) + "\n", encoding='utf-8', newline='\n')
    print(json.dumps(data, indent=2))


if __name__ == "__main__":
    main()
