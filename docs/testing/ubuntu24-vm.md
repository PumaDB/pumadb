# Ubuntu 24.04 test VM

Ubuntu 24.04 x64 is one of the platforms used to qualify the Linux VFS,
WAL recovery, NativeAOT and performance. The [Linux development guide](linux-development.md)
covers the toolchain and the [M12 qualification](m12-qualification.md) records
the original test results.

## Run the checks

Use a Linux x64 guest with the SDK in [global.json](../../global.json),
Python 3, a C toolchain and zlib development headers. Run the following
commands from the checkout inside the guest.

```sh
sh tools/verify-linux.sh build
sh tools/verify-linux.sh smoke
sh tools/verify-linux.sh test
sh tools/verify-linux.sh aot
```

The optional `tools/linux/bootstrap-ubuntu24.sh ACCOUNT` installs the pinned
SDK and profiling tools in a dedicated Ubuntu 24.04 guest. Run it as root
after installing the system prerequisites.

## VM crash qualification

The optional M12 recovery runner expects a dedicated libvirt guest named
`pumadb-ubuntu24`. Configure local SSH aliases `pumadb-test-host` for its
libvirt host and `pumadb-ubuntu24` for the guest. The runner checks the guest
UUID you supply before stopping it. The [qualification procedure](m12-qualification.md)
describes the workload and recovery checks.

## Initial validation

The 2026-10-21 UTC run builds the pinned references, checks all generated
sources and builds Release with **zero warnings/errors**. The actual-engine
smoke passes in both WAL/NORMAL and WAL/FULL modes. Full engine validation
passes **4,036 tests**, with the same nine Windows-specific platform skips.
Three pre-existing opt-in performance experiments remain separate from the
executed NUnit population; TRX contains 4,048 records, versus 4,045 in the
executed console population.

Full parity passes **13,611 tests**, with the unchanged **188 feature
exclusions**. The strict audit accounts for 13,743 original source identities,
46 original harness checks, seven provider checks, three import audits and
386 restored cases, with no failed or missing cases. The feature exclusions
remain [SkippedTests.md](../../tests/PumaDB.SqliteParityTests/SkippedTests.md).

NativeAOT and self-contained trimmed publications also pass the actual-engine
smoke in both durability modes, with compiler/linker warnings treated as
errors. NativeAOT reports `dynamicCode=False`. EventPipe trace collection,
GDB/strace child-process debugging, and Linux perf software and hardware
counters all work; hardware-counter collection uses guest sudo. Both diagnostic
tool version probes pass. A clean guest reboot preserves the workspace, tools,
private address, SSH host key and guest-agent availability.

This preparation does not close M12's sustained concurrency, expanded fault
injection, fuzzing, power-loss or additional architecture/filesystem gates.
VM/process termination and a successful WAL recovery do not establish
physical power-loss durability of the host storage stack.

## Initial VM performance baseline

The immutable `ubuntu24-vm-20261021-c1` archive measures all **448 scenarios
in two independent sweeps**, reversing family order in the second sweep.
Every native/managed result passes the harness checks. The Release engine is
`35cf18978b61f286`; native references use the pinned SQLite 3.54.0 source and
Ubuntu Clang 18. The same production source files as the original Linux port
are retained; this setup introduces no engine optimization.

| Strict cumulative threshold; both unrounded ratios | Scenarios / 448 |
| --- | ---: |
| <1× | **66** |
| <1.2× | **113** |
| <1.6× | **205** |
| <2× | **253** |
| <5× | **433** |

Counts overlap and are unweighted. They include the original diagnostic and
ownership controls, whose contract differences remain labelled. The overall
<1.2× performance goal remains open. VM storage and the different native
compiler change the baseline; compare subsequent engine changes with these
VM measurements under the same configuration.

| Common SQL scenario | Run 1 / run 2 slowdown vs SQLite |
| --- | ---: |
| prepare_finalize / NORMAL | 0.8258× / 0.8499× |
| prepared_primary_key_lookup / NORMAL | 1.2845× / 1.2508× |
| batched_insert / NORMAL | 1.1766× / 1.3057× |
| batched_insert / FULL | 1.0189× / 1.1534× |
| single_insert_commits / NORMAL | 1.3906× / 1.4288× |
| single_insert_commits / FULL | 1.2518× / 1.3198× |
| m7-dml: range across 10 scenarios and both runs | 1.4139–2.6888× |
| m7-dml-long: range across 7 scenarios and both runs | 1.9524–2.3882× |

The [complete 448-case ledger](../performance/performance-ubuntu24-vm-20261021-c1-scenarios.md)
retains both ratios, absolute timings, allocations and comparison boundaries.
The manifest (`benchmarks/results/ubuntu24-vm-20261021-c1-manifest.json`)
and summary (`benchmarks/results/ubuntu24-vm-20261021-c1-summary.json`)
retain frozen source/binary/native hashes and all 56 raw report hashes.
Build servers were shut down before timing; tests, builds and profiling did
not overlap measurements. Normal guest services and maintenance timers were
retained, and their pre-run state is recorded.

Guest/toolchain evidence (`benchmarks/results/ubuntu24-vm-20261021/guest.json`),
VM configuration (`benchmarks/results/ubuntu24-vm-20261021/provision.json`),
hypervisor evidence (`benchmarks/results/ubuntu24-vm-20261021/hypervisor.json`),
and validation hashes/counters (`benchmarks/results/ubuntu24-vm-20261021/validation.json`)
record the environment, all exclusions, job exits, deployment hashes and trace
hash. Logs and native metadata are adjacent. Complete TRX files and the trace
also reside locally under `artifacts/ubuntu24-vm/verification/`; frozen benchmark
binaries and published AOT/trimmed programs remain in the guest's artifacts.
