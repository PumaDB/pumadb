# Qualifying PumaDB v1

Use Python 3.11 or later, Git and the SDK in `global.json`. Build on a local
filesystem. macOS needs the Xcode command-line tools, Ubuntu 24.04 needs Clang,
zlib, pkg-config and Tcl 8.6 development headers, and Windows needs LLVM-MinGW,
Visual Studio x64 C++ tools and the Tcl 8.6 x64 development prefix.
[Windows setup](windows-development.md) · [Ubuntu setup](ubuntu24-vm.md)

## Historical test inputs

The checks use two original M21 archives. Their 601 files expand to 27,521,995,213
bytes. Each file's size and SHA-256 is pinned in the repository. The first archive
also carries the pinned SQLite 3.53.4 archive used for historical reconciliation.
The current engine comparison uses the separately vendored SQLite 3.54.0.
[File manifest](../../tests/PumaDB.SqliteParityTests/Qualification/audit-inputs.json)

| Archive | SHA-256 |
| --- | --- |
| `m21-audit-inputs-v1.tar.gz` | `9f088581fb49efa7da0fa6a17b85d55db3db01944b9038ba1e0208be65f28ffd` |
| `audit-inputs-v2-overlay.tar.gz` | `f6ee9b7fb34941d5b15d3b9221624913cd0814a103e9099c68177c541a92e3f5` |

The Ubuntu qualification host retains both archives under
`~/pumadb/artifacts/qualification/`. The controller also keeps a copy under
`artifacts/m22/recovered/`. For example, with the Ubuntu host configured as
`qualification-host`, run the following from a clean checkout.

```sh
mkdir -p artifacts/release/inputs
scp qualification-host:pumadb/artifacts/qualification/m21-audit-inputs-v1.tar.gz artifacts/release/inputs/
scp qualification-host:pumadb/artifacts/qualification/audit-inputs-v2-overlay.tar.gz artifacts/release/inputs/
```

Alternatively, pass a directory with both archives using `--inputs`, or supply
an HTTPS mirror containing those filenames with `--input-url`. A runner with
an existing immutable fixture checkout can pass `--evidence-tree` to verify and
reuse the exact files. A missing or changed input stops verification before the
test suites start.

## Build the feed once

From the candidate commit, run `dotnet build src/PumaDB/PumaDB.csproj -c Release`
on macOS arm64 and Linux x64. Collect the resulting `src/PumaDB/obj/native/`
libraries under `artifacts/release/native/osx-arm64/libpumadb_vfs.dylib` and
`artifacts/release/native/linux-x64/libpumadb_vfs.so` on the packaging host.
Windows uses system imports. All three NuGet projects take their version from
`src/Directory.Build.props`. The adapters declare that version as their minimum
engine dependency. Qualification installs the exact candidate versions.

```sh
python3 tools/release_packages.py pack --output artifacts/release/feed
```

The packer invokes ordinary `dotnet pack` on each project, inspects the packages,
tests omission of each Unix library and records the package hashes in
`packages.json`. Supply this entire directory to each host.

## Run qualification

```sh
python3 tools/verify_release.py --feed artifacts/release/feed --output artifacts/release/qualification
```

On Windows add `--tcl <amd64-development-prefix>`. Self-contained deployment
uses Microsoft's NuGet runtime packs. An offline runner can supply its populated
NuGet source with `--runtime-source`. The package-only JIT consumer restores
the three candidate packages from the isolated feed into an empty cache.

The command verifies source and fixture hashes, builds both native test helpers
and restores the locked reference-provider dependencies. Each host tests the
packages with JIT, trimming, single-file and NativeAOT. It then runs core,
provider, async, samples, fast parity, the 49-source public selection, 430
supplemental equivalents and the RTREE fault source in Debug and Release.
It checks every selected case name against TRX and records each skip reason.
The four historical audits, 12 encoded WAL recovery cases and four 1,023-cut
writer campaigns must execute successfully in each configuration. The exit code
and `host.json` record the outcome. For an interrupted run, repeat the command
with the same output directory, clean commit and feed to resume.

To run the matrix from macOS, supply SSH aliases for the prepared Windows machine
and Ubuntu guest. The controller transfers a fetchable Git bundle and the sealed
feed into new per-candidate checkouts and collects the three receipts.

```sh
python3 tools/release_hosts.py --windows windows-runner --ubuntu ubuntu-runner \
  --windows-tcl '<Windows Tcl amd64 prefix>' --inputs artifacts/release/inputs \
  --feed artifacts/release/feed --output artifacts/release/matrix
```

Use `--ssh-config` for a dedicated SSH profile, and `--remote-inputs` when both
hosts already have the archives. The matrix accepts matching commit, SDK, SQLite
source ID and package hashes from all three supported platforms.

When running a newer controller against an existing sealed feed, pass `--source`
with a clean checkout at the commit in `packages.json`. The controller bundles
that checkout and uses its qualification checks on all three hosts. For this
candidate, the producer checkout is `artifacts/m22/producer-097c407/`.

Windows checkouts default to `~/PumaDB-Release-Verification/<candidate>/`.
Use `--windows-root` to select another directory under the SSH account's home.
For Windows release verification, use a location covered by the machine's
normal endpoint policy. The 1.0.0 report identifies the checkouts, package
hashes, original inputs and results. [M22 qualification report](m22-v1-qualification.md)

To verify the recorded M22 matrix from its archived host reports, run this
from the repository root. The final command exits successfully when the new
matrix matches the recorded one byte for byte.

```sh
mkdir -p artifacts/release/m22-receipts
unzip -oq docs/testing/m22-v1-receipts.zip -d artifacts/release/m22-receipts
python3 tools/verify_release.py --merge \
  artifacts/release/m22-receipts/hosts/macos.json \
  artifacts/release/m22-receipts/hosts/windows.json \
  artifacts/release/m22-receipts/hosts/ubuntu.json \
  --output artifacts/release/m22-receipts/recomputed.json
cmp artifacts/release/m22-receipts/matrix.json artifacts/release/m22-receipts/recomputed.json
```
