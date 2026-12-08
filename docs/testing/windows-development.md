# Windows development and M12 preparation

PumaDB runs on Windows x64. The Windows port includes the disk
VFS, WAL/NORMAL and WAL/FULL, temporary query storage, full test runners, native
SQLite benchmark helpers, and actual-engine NativeAOT/trimmed smoke validation.
The broader durability, stress, fuzz and hardware qualification remains in M12.
See [the Win32 design and source comparison](../design/windows-vfs.md).

## Workspace and toolchain

The original Windows port used the following toolchain. On Windows, set `core.longpaths=true` if your checkout path requires it.

| Component | Installed/verified state |
| --- | --- |
| Host/filesystem | Windows 11 x64, build 26300.9711, NTFS |
| CPU/memory | AMD Ryzen 7 255, 16 logical processors; 59.75 GiB available to Windows |
| .NET | SDK 10.0.401, runtime 10.0.12, `C:\Program Files\dotnet` |
| Visual Studio Build Tools | 2026 version 18.11.0; complete, launchable, no pending reboot; MSBuild 18.11.0.47511 |
| MSVC/Windows SDK | x64 toolset 14.51.36231 and SDK 10.0.26100.0; C++20 and NativeAOT compile/link/run verified |
| Native reference compiler | LLVM-MinGW 20261006, Clang 23.1.3, x64 UCRT |
| Git | 2.55.0.windows.5, user installation |
| Python | 3.14.7, official NuGet distribution under `~\.pumadb-tools\python-3.14.7\tools` |
| Profiling | `dotnet-trace` and `dotnet-counters` 10.0.750501 under `~\.pumadb-tools\dotnet-tools` |
| Shell | Windows PowerShell 5.1; Python owns subprocess logging and exit codes |
| Reference SQLite | Pinned 3.54.0, separate default and retained-extension DLL/CLI profiles, codec and 12 benchmark/diagnostic helper DLLs |

`tools/windows/enter-env.ps1` refreshes the user PATH for SSH sessions. The account
is non-administrative; WMI/Service Control Manager access is restricted. Workload
inspection in `dotnet --info` can report that restriction; SDK listing, restore,
build, tests, NativeAOT and EventPipe work. No service ACLs or system execution
policy were changed.

The original setup evidence (`benchmarks/results/windows-readiness-20261020/summary.json`)
retains download hashes, host metadata, portable smoke counts and the initial
69-case codec baseline. Toolchain follow-up (`benchmarks/results/windows-readiness-20261020/toolchain-followup.json`)
records `vswhere`, MSVC/SDK checks and the successful isolated NativeAOT probe.
The earlier failed pre-installation probe remains historical evidence. Current
PumaDB validation below goes beyond that dependency-free probe.

## Reproduce

Run the following commands from the repository root in PowerShell.

```powershell
. .\tools\windows\enter-env.ps1
python tools/verify-windows.py build
python tools/verify-windows.py test
python tools/verify-windows.py aot
python tools/verify-windows.py benchmark
```

The newer M19 source audits also require the immutable historical artifacts
referenced by their ledgers. The [2026-10-29 validation](windows-linux-current-20261029.md)
records the isolated snapshot, artifact hashes and current test results. Its
portable Tcl parser uses the official CPython
[Tcl/Tk 8.6.15 dependency](https://github.com/python/cpython-bin-deps/tree/tcltk-8.6.15.0):
set `PUMADB_TCL_LIBRARY` to its `amd64/bin/tcl86t.dll` when running these audits.
M19.14 now builds the SQLite Tcl testfixture on Windows with
`python tools/m19/build_windows.py --tcl <development-prefix>`, followed by
`python tools/m19/build_crash_fixture.py`. The prefix is the dependency
package's `amd64` directory, containing its headers, import library and runtime.
The [parity README](../../tests/PumaDB.SqliteParityTests/README.md#original-tcl-harness-on-all-three-hosts)
describes the actual-host bridge and separates its controls from full corpus
qualification. The standalone
`snprintf` control uses the same Clang and reference DLL as the native build.

| Job | Coverage |
| --- | --- |
| `build` | Verify pinned native sources; build reference engines and helper DLLs; check generated parser/functions/runtime/Unicode tables; restore/build Release solution; native WAL host probe |
| `test` | Full engine suite, full parity suite and strict parity TRX ownership/skip audit |
| `smoke` | Original 196 portable engine and 12 parity-harness checks for quick setup diagnosis |
| `aot` | Publish/run actual PumaDB in Windows x64 NativeAOT and self-contained trimmed builds, linker/compiler warnings treated as errors |
| `benchmark` | Freeze Release harnesses, run the complete paired matrix twice serially, retain raw reports/source/binary hashes and emit a scenario ledger |
| `benchmark-smoke` | Original 69 paired primitive scenarios |
| `profile` | EventPipe capture; intentionally separate from unprofiled timings |
| `all` | Build, full tests, full benchmarks and AOT/trimmed smoke |

Logs and TRX files are under `artifacts/windows/verification/`; these current-run
files can be overwritten by another invocation. Complete benchmarks use unique
`windows-<UTC timestamp>` prefixes under `benchmarks/results/` and immutable
`artifacts/performance/` binary archives. Native metadata is in `artifacts/native/`.
Keep native/managed runs serial on a host; do not run builds, tracing or tests
concurrently with timing. Compare each platform against its own native reference.
`generate-inventories.py --artifacts-only` keeps Windows inventory probes separate
from the checked-in macOS inventories.

## Validation

| Check | Result |
| --- | --- |
| Windows Release solution | Builds with zero warnings/errors |
| Windows engine suite | 4,018 passed; 24 platform-specific skips; 0 failed; 4,042 total |
| Windows parity suite | 13,611 passed; unchanged 188 explicit feature skips; 0 failed; 13,799 total |
| Parity ownership audit | All 13,743 source identities, 46 harness checks, seven provider checks, three import audits and 386 restored cases accounted for; no new exclusions |
| macOS arm64 engine regression | 4,033 passed; nine Windows-only skips; 0 failed |
| Windows NativeAOT/trimmed engine smoke | Both publish and execute successfully; NativeAOT reports `dynamicCode=False`, trimmed JIT reports `True` |

Windows-specific coverage includes Unicode/long paths, compatible sharing,
positioned reads/short-read fill, writes/truncation/sync, 64 KiB mapping alignment,
cross-region growth, orphaned WAL-index mappings, native-process lock conflicts,
process termination/lock release, sibling close behavior, default temporary
pagers and memory-query spill, and bidirectional native/managed WAL snapshots.
The shared range-lock model and existing engine storage/fault/process tests also
run on Windows. Full parity executes the supported specialist process schedules
under their historical `SqliteMac` IDs; those IDs were not renamed or omitted.

The 24 engine skips retain Darwin-specific POSIX lock, unlink/replacement,
symbolic-link/permission and native process-probe fixtures. Equivalent applicable
Win32 behaviors have dedicated tests. Three pre-existing explicit performance
experiments are outside the executed NUnit population on both platforms.
TRX includes those three as `NotExecuted`, giving 4,045 engine records; the
console's 4,042 total excludes them. The evidence manifest separates platform
skips from opt-in experiments rather than relying on VSTest's skip counters.
The 188 parity exclusions remain enumerated in
[SkippedTests.md](../../tests/PumaDB.SqliteParityTests/SkippedTests.md).

The platform smoke references the real managed engine, with no native SQLite or
test-runner dependency. Both durability modes exercise prepared bindings,
CRUD/index lookup, WAL snapshots, rollback, incremental BLOBs, callback invocation
and destruction across GC, bounded sorting, JSON, FTS4/5, RTREE, integrity checking,
checkpoint and reopen. This validates exercised paths; it does not close M12's
full API/lifetime coverage for trimming and NativeAOT.

Port fixes preserved the assertions: paths now compare normalized full names;
fixture header/live-WAL reads explicitly share read/write access; child process
paths handle Windows separators and `.exe`; percentile tests retain exact-bit
native comparisons with the x64 arithmetic behavior. No failing case was added
to the parity skip ledger to obtain these results.

## Performance and remaining M12 work

The Windows matrix retains the original **448 scenario identities**. **447** have
paired timings; `canonical_path_has_moved` is explicitly unavailable because
SQLite's Windows VFS does not implement `SQLITE_FCNTL_HAS_MOVED`. It is not counted
as zero or as a performance success. Threshold reports use strict cumulative
<1×, <1.2×, <1.6×, <2× and <5× counts, requiring both independent runs to pass.
Windows and historical macOS populations remain separate.

The paired macOS pre-port/current controls cover six SQL and ten indexed DML
scenarios in two alternating runs. Managed point-lookup time changes by +0.6%;
indexed DML medians range from approximately −4.7% to +2.1%. The largest common
control increase is +6.2% for NORMAL single-insert commits, with overlapping
native slowdown ranges; no measured common-control regression exceeds 10%.
See [port performance and evidence](../performance/performance-windows-port.md).

M12 still needs sustained many-reader/writer/checkpoint stress, adversarial
exclusive-lock conversion/restoration races, open/close and alias churn,
additional failure injection and crash cut points, fuzzing, modeled and actual
storage failure qualification, and broader AOT/callback lifetime coverage.
Process termination tests establish recovery from process loss, not power loss.
This report's evidence is Windows x64 on local NTFS and macOS arm64. The subsequent
[Linux port](linux-development.md) has its own host and validation record; Windows
arm64 and network storage still require separate hosts and evidence.
