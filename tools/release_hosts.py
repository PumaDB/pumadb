"""Run one Git bundle and NuGet feed on the Mac and two SSH qualification hosts."""
import argparse
from concurrent.futures import ThreadPoolExecutor
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import zipfile


def windows_directory(value):
    if not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9._-]*", value):
        raise argparse.ArgumentTypeError("Use one directory name under the Windows SSH account's home, with letters, digits, dots, underscores or hyphens")
    return value


def worker(options):
    base = Path(options["base"]).expanduser().resolve()
    if os.name == "nt":
        subprocess.run(["compact.exe","/c",base], check=True)
        scratch = base / "t"
        scratch.mkdir(exist_ok=True)
        os.environ["TEMP"] = os.environ["TMP"] = str(scratch)
    root = base / "src"
    if not (root / ".git").exists():
        subprocess.run(["git", "-c", "core.longpaths=true", "init", root], check=True)
        subprocess.run(["git", "config", "core.longpaths", "true"], cwd=root, check=True)
        subprocess.run(["git", "fetch", base / "source.bundle", "HEAD"], cwd=root, check=True)
        subprocess.run(["git", "checkout", "--detach", "FETCH_HEAD"], cwd=root, check=True)
    head = subprocess.check_output(["git","rev-parse","HEAD"], cwd=root, text=True).strip()
    if head != options["commit"]:
        raise ValueError(f"Unexpected checkout {root}: {head}")
    feed = base / "feed"
    feed.mkdir(exist_ok=True)
    with zipfile.ZipFile(base / "feed.zip") as archive:
        for member in archive.namelist():
            if Path(member).name != member or not (member.endswith(".nupkg") or member == "packages.json"):
                raise ValueError(f"Unexpected feed member {member}")
            (feed / member).write_bytes(archive.read(member))
    sys.path.insert(0, str(root / "tools"))
    from release_packages import verify_feed
    manifest = verify_feed(feed)
    if options["hashes"] != {name:p["sha256"] for name,p in manifest["packages"].items()}:
        raise ValueError("Transported packages differ from the producer")
    def path(value):
        return Path(value).expanduser().resolve()
    cmd = [sys.executable, root / "tools/verify_release.py", "--feed",feed, "--output",base / "result",
           "--inputs",path(options["inputs"])]
    if options.get("tree"):
        cmd.extend(["--evidence-tree",path(options["tree"])])
    if options.get("tcl"):
        cmd.extend(["--tcl",path(options["tcl"])])
    if options.get("runtime"):
        runtime = options["runtime"]
        cmd.extend(["--runtime-source",runtime if runtime.startswith("https://") else path(runtime)])
    if sys.platform == "win32":
        env = subprocess.check_output(["powershell.exe","-NoProfile","-ExecutionPolicy","Bypass","-Command",
                                       ". ./tools/windows/enter-env.ps1; $env:PATH"], cwd=root, text=True)
        os.environ["PATH"] = env.strip()
    elif sys.platform.startswith("linux"):
        cmd = ["sh","-c",'. ./tools/linux/enter-env.sh && exec "$@"',"sh",*cmd]
    subprocess.run(cmd, cwd=root, check=True)


def coordinate(args):
    source = args.source.resolve()
    if not (source / "tools/release_packages.py").is_file():
        raise ValueError(f"No candidate release tools in {source}")
    sys.path.insert(0, str(source / "tools"))
    from release_packages import ROOT, digest, verify_feed
    from verify_release import merge
    if ROOT != source:
        raise ValueError(f"Expected release tooling from {source}, got {ROOT}")
    feed = args.feed.resolve()
    manifest = verify_feed(feed)
    commit = subprocess.check_output(["git","rev-parse","HEAD"], cwd=ROOT, text=True).strip()
    dirty = subprocess.check_output(["git", "status", "--porcelain", "--untracked-files=normal"], cwd=ROOT, text=True).strip()
    if commit != manifest["commit"] or not manifest["cleanSource"] or dirty:
        raise ValueError(f"Supply a clean --source checkout at the feed commit {manifest['commit']}")
    hashes = {name:p["sha256"] for name,p in manifest["packages"].items()}
    key = commit[:12] + "-" + digest(feed / "packages.json")[:8]
    base = args.output.resolve() / key
    base.mkdir(parents=True, exist_ok=True)
    bundle = base / "source.bundle"
    if not bundle.exists():
        subprocess.run(["git","bundle","create",bundle,"HEAD"], cwd=ROOT, check=True)
    subprocess.run(["git","bundle","verify",bundle], cwd=ROOT, check=True)
    with zipfile.ZipFile(base / "feed.zip","w") as archive:
        for file in sorted(feed.iterdir()):
            if file.suffix == ".nupkg" or file.name == "packages.json":
                archive.write(file,file.name)
    ssh_options = ["-o","BatchMode=yes","-o","StrictHostKeyChecking=yes"]
    if args.ssh_config:
        ssh_options.extend(["-F", str(args.ssh_config.resolve())])
    local = dict(base=str(base), inputs=str(args.inputs.resolve()), tree=str(args.local_evidence.resolve()) if args.local_evidence else None,
                 runtime=args.local_runtime, commit=commit, hashes=hashes)
    code = Path(__file__).read_text()

    def host(label, alias):
        receipt = base / (label + ".json")
        with (base / (label + ".log")).open("a", encoding="utf-8", buffering=1) as log:
            if not alias:
                options = local
                options_json = base / "local-options.json"
                options_json.write_text(json.dumps(options))
                subprocess.run([sys.executable,__file__,"--worker",options_json], stdout=log, stderr=subprocess.STDOUT, check=True)
                receipt.write_bytes((base / "result/host.json").read_bytes())
                return receipt
            py = "python" if label == "windows" else "python3"
            ssh = ["ssh", *ssh_options, alias]
            remote_root = args.windows_root if label == "windows" else "pm22"
            remote_dir = remote_root + "/" + key
            remote = dict(base=remote_dir, inputs=args.remote_inputs or (remote_dir + "/inputs"), tree=args.remote_evidence,
                          runtime=args.remote_runtime, tcl=args.windows_tcl if label == "windows" else None, commit=commit, hashes=hashes)
            opts = base / (label + "-options.json")
            opts.write_text(json.dumps(remote))
            mkdir = f"from pathlib import Path\nPath('{remote_dir}/inputs').mkdir(parents=True,exist_ok=True)\n"
            subprocess.run([*ssh,py,"-"], input=mkdir,text=True, stdout=log,stderr=subprocess.STDOUT,check=True)
            scp = ["scp","-q",*ssh_options]
            subprocess.run([*scp,bundle,base / "feed.zip",opts,alias+":"+remote_dir+"/"],stdout=log,stderr=subprocess.STDOUT,check=True)
            if not args.remote_inputs:
                from release_inputs import ARCHIVES
                subprocess.run([*scp,*[args.inputs/name for name in ARCHIVES],alias+":"+remote_dir+"/inputs/"],check=True)
            remote_command = [*ssh,py,"-","--worker",remote_dir+"/"+opts.name]
            result = subprocess.run(remote_command,input=code,text=True,stdout=log,stderr=subprocess.STDOUT)
            received = subprocess.run([*scp,alias+":"+remote_dir+"/result/host.json",receipt],stdout=log,stderr=subprocess.STDOUT)
            if result.returncode or received.returncode:
                raise RuntimeError(f"{label} qualification failed. See {base / (label + '.log')}")
        return receipt

    with ThreadPoolExecutor(max_workers=3) as pool:
        futures = [pool.submit(host,label,alias) for label,alias in (("macos",None),("windows",args.windows),("ubuntu",args.ubuntu))]
        receipts = [future.result() for future in futures]
    merge(receipts,base / "matrix.json")
    print(base / "matrix.json")


if __name__ == "__main__":
    if len(sys.argv) == 3 and sys.argv[1] == "--worker":
        worker(json.loads(Path(sys.argv[2]).read_text()))
    else:
        parser = argparse.ArgumentParser(description=__doc__)
        parser.add_argument("--source", type=Path, default=Path(__file__).resolve().parents[1],
                            help="Clean Git checkout of the sealed feed's commit (default: the controller checkout)")
        parser.add_argument("--feed",type=Path,required=True)
        parser.add_argument("--inputs",type=Path,required=True)
        parser.add_argument("--output",type=Path,required=True)
        parser.add_argument("--windows",required=True,help="SSH alias for the Windows test host")
        parser.add_argument("--windows-root", type=windows_directory, default="PumaDB-Release-Verification",
                            help="Directory under the Windows SSH user's home for per-candidate checkouts (default: %(default)s)")
        parser.add_argument("--ubuntu",required=True,help="SSH alias for the Ubuntu 24.04 x64 guest")
        parser.add_argument("--windows-tcl",required=True,help="Windows Tcl development prefix")
        parser.add_argument("--ssh-config",type=Path)
        parser.add_argument("--remote-inputs",help="Existing evidence archive directory on both runners")
        parser.add_argument("--remote-evidence",help="Existing immutable fixture tree on both runners")
        parser.add_argument("--local-evidence",type=Path)
        parser.add_argument("--local-runtime",help="NuGet source for runtime packs on macOS")
        parser.add_argument("--remote-runtime",help="NuGet source for runtime packs on both remote runners")
        coordinate(parser.parse_args())
