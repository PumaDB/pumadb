#!/bin/sh
# Run as root inside the dedicated Ubuntu 24.04 test guest, after apt setup.
set -eu
. /etc/os-release
test "$ID" = ubuntu && test "$VERSION_ID" = 24.04
test "$(id -u)" = 0
test "$(dpkg --print-architecture)" = amd64
test_user=${1:?Pass the test guest account name}
test_home=$(getent passwd "$test_user" | cut -d: -f6)
test -d "$test_home"

install -d /var/lib/pumadb-provision /usr/share/dotnet
cd /var/lib/pumadb-provision
curl --fail --location --retry 3 -o dotnet-releases.json \
    https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json
python3 - <<'PY'
import hashlib
import json
from pathlib import Path
import subprocess

version = "10.0.401"  # Match global.json; do not silently move benchmark runtimes.
metadata = json.loads(Path("dotnet-releases.json").read_text())
sdks = [sdk for release in metadata["releases"] for sdk in release.get("sdks", [release["sdk"]])]
sdk = next(sdk for sdk in sdks if sdk["version"] == version)
archive = next(f for f in sdk["files"] if f["rid"] == "linux-x64" and f["name"].endswith(".tar.gz"))
subprocess.run(["curl", "--fail", "--location", "--retry", "3", "-o", "dotnet-sdk.tar.gz", archive["url"]], check=True)
digest = hashlib.sha512(Path("dotnet-sdk.tar.gz").read_bytes()).hexdigest()
if digest.lower() != archive["hash"].lower():
    raise SystemExit("SDK SHA-512 mismatch")
Path("dotnet-sdk.json").write_text(json.dumps(dict(version=version, **archive), indent=2) + "\n")
subprocess.run(["tar", "-xzf", "dotnet-sdk.tar.gz", "-C", "/usr/share/dotnet"], check=True)
PY
ln -sfn /usr/share/dotnet/dotnet /usr/local/bin/dotnet
export DOTNET_ROOT=/usr/share/dotnet
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true
for tool in dotnet-trace dotnet-counters; do
    runuser -u "$test_user" -- env DOTNET_ROOT=/usr/share/dotnet \
        DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true \
        /usr/share/dotnet/dotnet tool install "$tool" --version 10.0.750501 \
        --tool-path "$test_home/.pumadb-tools/dotnet-tools"
done
# The virtio device activates this static unit on later boots.
systemctl start qemu-guest-agent
dotnet --info > dotnet-info.txt
dpkg-query -W > packages.tsv
touch bootstrap-complete
