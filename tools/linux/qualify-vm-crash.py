#!/usr/bin/env python3
"""Hard-stop only the dedicated M12 VM at an observed WAL boundary, then recover.

Run from the macOS control machine after all guest benchmarks/tests have exited.
This discards guest RAM, not host/device caches; it is not a physical power cut.
The UUID guard, named worker boundary and explicit idle checks protect other VMs.
"""
import argparse
from datetime import datetime, timezone
import json
from pathlib import Path
import selectors
import shlex
import subprocess
import time

ROOT = Path(__file__).resolve().parents[2]
DOMAIN = "pumadb-ubuntu24"


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--output", required=True)
    p.add_argument("--vm-uuid", required=True, help="Expected libvirt UUID of the dedicated test guest")
    p.add_argument("--key", help="Override the identity selected by the user's SSH configuration")
    args = p.parse_args()
    output = ROOT / args.output
    assert not output.exists(), "Preserve previous evidence"
    output.mkdir(parents=True)
    guest_root = "artifacts/m12-vm-crash/" + output.name
    ssh = ["ssh", "-o", "ConnectTimeout=5"]
    if args.key:
        ssh.extend(["-i", args.key])
    report = dict(startedUtc=datetime.now(timezone.utc).isoformat(), domain=DOMAIN, uuid=args.vm_uuid,
                  libvirtUri="qemu:///system", guestEvidenceDirectory=guest_root,
                  model="QEMU domain hard stop: guest RAM lost; host and storage remain powered", cases=[], complete=False)

    def save():
        (output / "validation.json").write_text(json.dumps(report, indent=2) + "\n")

    def remote(alias, command, timeout=60):
        result = subprocess.run([*ssh, alias, command], cwd=ROOT, text=True, capture_output=True, timeout=timeout)
        if result.returncode:
            raise RuntimeError(f"{alias}: {command}: {result.stdout}\n{result.stderr}")
        return result.stdout.strip()

    def host(command):
        return remote("pumadb-test-host", command)

    def virsh(command):
        return host("virsh -c qemu:///system " + command)

    def guest(command):
        return remote("pumadb-ubuntu24", "cd ~/pumadb && " + command)

    def guard():
        if virsh("domuuid " + DOMAIN) != args.vm_uuid:
            raise RuntimeError("The test guest UUID differs from --vm-uuid")
        assert virsh("domstate " + DOMAIN) == "running"

    def other_domains():
        names = sorted(name for name in virsh("list --all --name").splitlines() if name and name != DOMAIN)
        return {name: virsh("domstate " + shlex.quote(name)) for name in names}

    guard()
    busy = guest("pgrep -af '[d]otnet.*(testhost|Bench|Workloads|StorageWorker)|[p]ython3 tools/(qualify-m12|run-m15)' || true")
    assert not busy, "Do not interrupt other qualification work: " + busy
    report["otherDomainsBefore"] = other_domains()
    save()
    worker = "tools/PumaDB.StorageWorker/bin/Release/net10.0/PumaDB.StorageWorker.dll"
    for mode, operation, stage in (("Normal", "commit", "acknowledged"), ("Full", "commit", "acknowledged"),
                                   ("Normal", "checkpoint", "checkpoint-page-written"), ("Full", "checkpoint", "checkpoint-page-written")):
        name = f"{mode}-{operation}"
        directory = guest_root + "/" + name
        path = directory + "/original.db"
        expected = "101,202" if mode == "Normal" and operation == "commit" else "202"
        guest("test ! -e " + shlex.quote(directory) + " && mkdir -p " + shlex.quote(directory) +
              " && artifacts/native/enabled/sqlite3 " + shlex.quote(path) + " " +
              shlex.quote("PRAGMA journal_mode=WAL; PRAGMA user_version=101; PRAGMA wal_checkpoint(TRUNCATE);") + " && sync")
        command = "cd ~/pumadb && exec dotnet " + " ".join(map(shlex.quote, (worker, path, mode, operation, stage)))
        with (output / (name + "-worker-stderr.log")).open("w") as errors:
            process = subprocess.Popen([*ssh, "pumadb-ubuntu24", command], stdout=subprocess.PIPE, stderr=errors, text=True)
            try:
                selector = selectors.DefaultSelector(); selector.register(process.stdout, selectors.EVENT_READ)
                try:
                    assert selector.select(30), "Worker did not reach the requested boundary"
                    boundary = process.stdout.readline().strip()
                finally:
                    selector.close()
                assert boundary == "PAUSED " + stage, boundary
                guard()
                case = dict(mode=mode, operation=operation, boundary=boundary, allowedVersions=expected,
                            stoppedUtc=datetime.now(timezone.utc).isoformat())
                report["cases"].append(case); save()
                try:
                    case["stop"] = virsh("destroy " + DOMAIN)
                finally:
                    # Recovery is attempted even if destroy's transport fails.
                    if virsh("domstate " + DOMAIN) != "running":
                        case["start"] = virsh("start " + DOMAIN)
                try: case["workerSshExitCode"] = process.wait(timeout=15)
                except subprocess.TimeoutExpired:
                    process.kill(); case["workerSshExitCode"] = process.wait()
            finally:
                if process.poll() is None: process.kill(); process.wait()
        deadline = time.monotonic() + 120
        while True:
            try: guest("true"); break
            except (RuntimeError, subprocess.TimeoutExpired):
                if time.monotonic() > deadline: raise
                time.sleep(2)
        # Copy every recovery input before either engine has opened the crash
        # image. Neither copy can repair the other's WAL/shared-memory state.
        code = """from pathlib import Path
import hashlib,json,shutil
p=Path(%r)
hashes={}
for name in ('managed','native'):
 d=p.parent/name;d.mkdir()
 for suffix in ('','-wal','-shm'):
  source=Path(str(p)+suffix)
  if source.exists():
   shutil.copyfile(source,d/('db'+suffix))
   hashes[source.name]=hashlib.sha256(source.read_bytes()).hexdigest()
print(json.dumps(hashes,sort_keys=True))
""" % path
        case["crashImageHashes"] = json.loads(guest("python3 -c " + shlex.quote(code)))
        native = guest("artifacts/native/enabled/sqlite3 " + shlex.quote(directory + "/native/db") + " " +
                       shlex.quote("PRAGMA user_version; PRAGMA integrity_check;")).splitlines()
        assert len(native) == 2 and native[0] in expected.split(',') and native[1] == "ok", native
        case["native"] = native
        case["managed"] = guest("dotnet " + " ".join(map(shlex.quote, (worker, directory + "/managed/db", mode, "recover", expected))))
        assert case["managed"] == "RECOVERED " + native[0] + " ok"
        case["completedUtc"] = datetime.now(timezone.utc).isoformat(); save()
        print(name, "passed:", native[0], flush=True)
    guard()
    report["otherDomainsAfter"] = other_domains()
    assert report["otherDomainsAfter"] == report["otherDomainsBefore"]
    report["failedServices"] = guest("systemctl --failed --no-legend --plain")
    assert not report["failedServices"], report["failedServices"]
    report["guestHealth"] = guest("uname -r; hostname")
    report["complete"] = True; report["completedUtc"] = datetime.now(timezone.utc).isoformat(); save()


if __name__ == "__main__":
    main()
