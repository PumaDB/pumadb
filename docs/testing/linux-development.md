# Linux development and M12 preparation

Run the Linux verification commands from the repository root. The Linux port includes the managed disk engine, WAL/NORMAL and WAL/FULL,
temporary storage, native reference engines, full test runners and benchmark
helpers. See [the VFS design/source comparison](../design/linux-vfs.md).
The broader durability, stress, fuzz and hardware gates remain in M12.

For subsequent testing on a supported Ubuntu release, use the dedicated
[Ubuntu 24.04 VM](ubuntu24-vm.md). It has its own `~/pumadb`,
Clang 18 toolchain, test evidence and performance baseline; the host measurements
below remain the original Ubuntu 20.04/Clang 10 checkpoint.

## Host and tools

The original Linux port was validated on Ubuntu 20.04 with the following toolchain.

| Component | Host state |
| --- | --- |
| Host | Ubuntu 20.04.3 LTS, kernel 5.4.0-216-generic, Linux x64 |
| CPU/RAM | Two Intel Xeon E5-2630 v2 CPUs, 24 logical processors, approximately 62 GiB RAM |
| Filesystem | Local ext4 on `/dev/sda2` |
| .NET | SDK 10.0.401, runtime 10.0.12; official SDK archive checked against Microsoft's release-metadata SHA-512 |
| Native compiler | Ubuntu Clang 10.0.0; GCC 9 development files and binutils from the matching Focal package repository |
| libc/development dependencies | glibc 2.31, Linux headers, zlib development files; host ICU 66 and OpenSSL 1.1 |
| Python | 3.12.15, installed with uv 0.13.4; `/usr/bin/python3` 3.8.10 remains available for POSIX subprocess tests |
| Git | 2.25.1 |
| Profiling | dotnet-trace and dotnet-counters 10.0.750501 |
| Native reference | Pinned SQLite 3.54.0, default and retained-extension `.so`/CLI profiles, codec oracle and 12 helper libraries |

The account has no passwordless sudo. Tools were installed under
`~/.pumadb-tools` without upgrading the host, changing services or editing shell
profiles. Compiler/development packages were downloaded and extracted into
`focal-sysroot`; wrappers pass the sysroot and GCC toolchain paths to Clang.
The wrapper's library path is scoped to compiler/linker processes. Installed
database programs use the host libc. Download hashes and the package plan are
retained under `~/.pumadb-tools`.

Ubuntu 20.04 is **outside .NET 10's supported Ubuntu release matrix**, despite
its glibc satisfying the runtime's minimum and the portable SDK working here.
This is validation on the supplied host, not a claim of Microsoft support for
this distribution. M12 must repeat qualification on a supported Ubuntu release
and additional architectures. See Microsoft's
[.NET 10 supported OS list](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md)
and [NativeAOT prerequisites](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/).

## Reproduce

```sh
sh tools/verify-linux.sh build
sh tools/verify-linux.sh test
sh tools/verify-linux.sh aot
sh tools/verify-linux.sh benchmark
```

`tools/linux/enter-env.sh` selects the prepared user-local tools. Source it in
an interactive SSH shell before using `dotnet`, `clang` or `python3` directly.
On a supported Ubuntu host, normal system installations of .NET, Clang, a C
development toolchain, zlib development files, Python 3.10+ and Git also work.
The production project builds and copies `libpumadb_vfs.so` to build and publish
outputs; retain it alongside the managed or NativeAOT application.

| Job | Coverage |
| --- | --- |
| `build` | Validate every pinned source/archive byte; build native references and helpers; check generated parser/functions/runtime/Unicode; restore/build Release; run actual-engine smoke |
| `test` | Full engine suite, full parity suite and strict parity discovery/ownership/skip audit |
| `smoke` | Portable codec/parser and parity-harness checks |
| `aot` | Publish/run the actual engine as NativeAOT and self-contained trimmed builds with compiler/linker warnings treated as errors |
| `benchmark` | Freeze the Release harnesses; run all 448 native/managed scenarios twice; report strict cumulative <1×, <1.2×, <1.6×, <2× and <5× counts |
| `benchmark-smoke` | 69 primitive scenarios |
| `profile` | EventPipe capture, separate from unprofiled performance measurements |
| `all` | All build, full test, benchmark and AOT/trimmed checks |

`build --helpers-only` reuses previously validated reference libraries and CLIs
when changing benchmark helpers. Native helper compilation uses up to four
parallel compiler processes; `tools/native/build-linux.py --jobs 1` makes that
step serial. Performance runs are always serial and must not overlap builds,
tests or profiling. `.so` probes and generated inventories stay under artifacts;
Linux probes do not overwrite the checked-in macOS reference inventories.

Verification logs/TRX files are under `artifacts/linux/verification/` and are
replaced by repeated job invocations. Performance evidence uses unique
`linux-<UTC timestamp>` prefixes under `benchmarks/results/` and immutable
`artifacts/performance/` binary archives. Keep Linux/native ratios separate from
Windows/native and macOS/native ratios; hardware and native compilers differ.

## Qualification boundaries

Release builds and generated-source checks pass with zero warnings/errors.
The Linux engine suite passes **4,036 tests**, with nine Windows-specific skips.
The 62 focused Linux/POSIX checks also pass. NativeAOT and self-contained trimmed
publications execute both durability modes successfully; the AOT smoke reports
`dynamicCode=False`. The macOS regression engine suite passes **4,033 tests**,
with twelve Windows/Linux-specific skips. Three pre-existing explicit performance
experiments are outside the executed NUnit population: TRX retains 4,048 records
per host while the executed console population is 4,045.

Both Linux and macOS parity runs pass **13,611 tests** with the unchanged **188
feature exclusions**. Their strict audits account for all 13,743 source identities,
46 harness checks, seven provider checks, three import audits and 386 restored
cases, with no new exclusions. The feature skip list remains
[SkippedTests.md](../../tests/PumaDB.SqliteParityTests/SkippedTests.md).
Linux's nine engine skips are the WindowsVfsTests fixture; opt-in performance
experiments remain separate from platform skips. EventPipe capture and both
diagnostic tool version checks also pass.

Applicable POSIX tests run on both macOS and Linux: process-owned locks, deferred
close, shared-owner reuse, fragmented intervals, pending-byte conflicts,
hard-link identity, symlink sidecar names, permissions, unlink/replacement and
native-process lock observation. Linux-specific tests cover the fixed ABI,
sparse offsets above 4 GiB, unaligned mapping/write/sync, replacement detection,
and Unicode symlinks to paths longer than Darwin's 1 KiB limit in both modes.
Guard-page decoding uses Linux mmap/mprotect constants. Historical parity IDs,
including `SqliteMac` process schedules, are preserved.

The standalone smoke uses the actual engine without native SQLite or a test
framework dependency. It exercises prepared reads/writes, index lookup,
concurrent WAL snapshots, rollback, BLOBs, callback invocation/destruction across
GC, bounded sorting, JSON, FTS4/5, RTREE, checkpoint, integrity and reopen in
both durability modes. It establishes those exercised deployment paths, not
complete callback/API coverage under trimming/AOT.

Remaining M12 work includes expanded supported-Ubuntu reliability coverage,
Linux arm64, Windows arm64, sustained reader/writer/checkpoint/alias churn, additional crash cut points,
storage fault models, fuzzing and deployment lifetime coverage. Network storage
and musl are not qualified. Process termination establishes process-loss
recovery; it does not establish power-loss durability.

## Performance and retained evidence

The [Linux performance report](../performance/performance-linux-port.md) records
both sweeps, every family, common read/write cases, VFS costs, remaining targets
and paired macOS regressions. All **448 scenarios** have two measured ratios;
strict cumulative counts are **72 / 119 / 203 / 258 / 433** below
**1× / 1.2× / 1.6× / 2× / 5×**. The overall 1.2× goal remains open.

Host/toolchain evidence (`benchmarks/results/linux-port-20261021/host.json`)
and validation hashes/counters (`benchmarks/results/linux-port-20261021/linux-validation.json`)
retain native dependency checks, download/package hashes, compiler wrappers,
all nine platform skips, three explicit experiments, parity audit, deployment
binary hashes and EventPipe trace hash. Logs are adjacent. Complete Linux TRX
files and frozen binaries remain in the remote artifacts directory; matching
TRX files are also retained locally under `artifacts/linux/verification/tests/`.
The immutable benchmark manifest records source/native/binary hashes and all
56 raw report hashes. Local macOS native metadata was preserved separately from
Linux probes.
