# Reproducing M21 final qualification

The [final report](../performance/performance-m21-final.md) separates final-source
correctness, original 448-scenario measurements, runtime/lifecycle controls and
the numerical goals. Every benchmark family keeps its original workload,
consumption, warmups and repetitions. Follow-ups never replace primary results.

## Frozen inputs

Production source is Git revision `33d64bd891b717a517b5286702be4d19cf26f8a0`.
The M21 starting source is `84fd3b0997c075264b443a1db39d2c835fcb53ce`.
No production source changes were needed during final qualification. The starting
engine is portable managed IL, executed on each host with that host's native
SQLite/VFS libraries and .NET JIT. Candidate assemblies are built from the same
production source on each host; generated build metadata makes their hashes
different.

| Host | Hardware and OS | Runtime / storage |
| --- | --- | --- |
| macOS | Apple M4 Max, 16 logical CPUs, 128 GiB; macOS 26.6.2 (25G83), arm64 | .NET 10.0.12 / SDK 10.0.401; APFS |
| Windows | Ryzen 7 255, 16 logical CPUs, 64 GB installed; Windows 11 build 26300, x64 | .NET 10.0.12 / SDK 10.0.401; NTFS |
| Ubuntu VM | Xeon E5-2630 v2 host, 8 vCPUs, 32 GiB; Ubuntu 24.04, kernel 6.8.0-147, x64 | .NET 10.0.12 / SDK 10.0.401; ext4, `commit=30`, KVM/qcow2 |

The macOS host capture (`artifacts/m21-final/host-info.json`), per-host frozen
archives and raw benchmark environments bind the runtime/native inputs.
The [Windows setup](windows-development.md) and [dedicated VM setup](ubuntu24-vm.md)
record host configuration. CPU, filesystem, virtualization and OS costs differ;
only each host's matched starting/current observations establish its M21 change.
All synchronous ratios use the pinned SQLite 3.54.0 source ID
`2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`,
except the explicitly labelled Microsoft stock-bundle provider reference.

| Input | SHA-256 |
| --- | --- |
| Starting engine | `06b81f475e3112e4a29c8b3e1b322af45836094bec2d4a7fbe6ca653d5365ea0` |
| macOS candidate | `9d82aaa3e409d53a6f8b161678cc3064ab0df12daa90f392418cd19de30c6584` |
| Windows candidate | `be6d95955c7de0457ddb52118f9596b6cc50e8981862ba04dc63535596542864` |
| Ubuntu candidate | `ef9685b1c9319d241b0e29daecf8dce7f3dbe8fab56ecc847fa3098d61b24114` |
| Initial source archive | `a186e11a4f3fc901b5314fcfea8a973b6c71e42fbe3448f8558afa6f8f935fe6` |
| Driver/probe overlay v2 | `590b3c4cb96bf451b2da465dd2f3c0e918f41fe2f1b14175853c18c8d060af81` |
| Fixture-only overlay v3 | `98683c9c8ec33ac80f736e938ee716af06e2b1976a6174604f93f494e5fd767e` |
| Historical audit-input archive | `9f088581fb49efa7da0fa6a17b85d55db3db01944b9038ba1e0208be65f28ffd` |
| Supplemental expression-audit inputs | `f6ee9b7fb34941d5b15d3b9221624913cd0814a103e9099c68177c541a92e3f5` |

The final source manifest (`artifacts/m21-final/source-v3-manifest.json`)
lists every source/input hash and its predecessor. Each host's `host-freeze.json`
records its native libraries and rebuilt assemblies. The v3 overlay changes six
Tcl test/worker files and the qualification runner; it changes no engine,
benchmark binary or package. The audit-input manifest (`artifacts/m21-final/audit-inputs-final.json`)
records all 601 historical files needed by the unchanged integrity tests. Its
two small transitive expression-capture inputs supplement the first archive.
Failed runs and obsolete v1 benchmark archives remain preserved; final timing
uses the **v2** baseline/current archives.

## Serial host runs

Use the repository's Windows/Ubuntu environment scripts before invoking tools.
Remote checkouts live at `~/pumadb/artifacts/qualification/m21-final/source-v1`;
the directory name remains stable after applying verified overlays. Routine
development stayed on macOS; these are milestone-end qualification checkouts.

`tools/qualify-m21-host.py` runs each child through `run-disk-guarded.py`, recording
the command, exit status, logs, engine/TRX hashes and source hashes. Its 21% stop
threshold, plus a minimum 5 GiB margin above 20%, protects the required reserve.
The guard's normal 25% default is unchanged. Check the Ubuntu host's backing
volume separately as well as the guest filesystem. Do not run builds or tests
alongside timed work on the same host.

For a fresh checkout, use a new prefix for every stage and retry:

```sh
python3 tools/qualify-m21-host.py build --prefix <fresh-host-prefix>
python3 tools/qualify-m21-host.py tests --prefix <fresh-host-prefix>
python3 tools/qualify-m21-host.py public --prefix <fresh-host-prefix>
python3 tools/qualify-m21-host.py performance --prefix <fresh-host-prefix>
python3 tools/qualify-m21-host.py companions --prefix <fresh-host-prefix>
python3 tools/qualify-m21-host.py deployment --prefix <fresh-host-prefix>
```

The build stage does not create benchmark archives: stage the frozen inputs and
record each host's native substitutions first, using the retained staging/freezing
scripts and receipts in `artifacts/m21-final`. The performance stage contains the
448 inventory, 28 common engine controls under both runtime policies, 13 provider
controls under both policies, 42 provider cases and two eight-case async checks.
`finish-host-v1.py` adds a provider run against the matched SQLite build, guard
tests, provider inventory verification and package consumers.

The public selection is 49 whole source files / 39,093 owner configurations (`artifacts/m21-final/public-selection.json`).
Run the 430 supplemental equivalent owners (`artifacts/m21-final/public-equivalents-selection.json`)
with `public --selection artifacts/m21-final/public-equivalents-selection.json`
under a separate prefix. These overlap portions of the ordinary suite; do not
sum them into a unique-corpus claim. The selected public corpus is not the whole
SQLite test repository.

The final coverage review adds the complete `ext/rtree/rtree3.test` fault source,
which was absent from the 49-file selection. Run the
supplemental fault selection (`artifacts/m21-final/public-rtree-faults-selection-v1.json`)
in Release and Debug with `public --selection` under a new prefix. Its single
NUnit owner executes the original native allocator loops, both native auxiliary
durability schedules and all four managed original/auxiliary NORMAL/FULL
populations. It verifies 27 active original blocks, two inert blocks that receive
no injected-failure credit, and six auxiliary resource blocks. This is additional
correctness coverage; neither the original 49-file selection nor the 448 timing
population is replaced. Final receipts use `m21-final-macos-rtree-faults-v2-public`
and `m21-final-{windows,linux}-rtree-faults-v1-public`. The first macOS v1 launch
was blocked before execution by the sandbox's test-host socket restriction;
its aborted receipt remains, and the fresh v2 run uses the required local socket
access. Linux runs this addition after its original timing and package work;
both configurations pass on all three hosts.

Linux's first Debug FTS/BLOB group completed 4,268 owners and failed the 58
`fts5rowid` owners: both shared schedules were interrupted at the harness's
10-second SQL limit during the original 10,000-document insert. The
test-only allowance overlay (`artifacts/m21-final/sql-budget-tools-v1.json`)
sets 60 seconds for that source, retaining its 600-second full-source deadline, 20,000 Tcl
callbacks, all rows and assertions. The engine/worker assemblies are unchanged.
All hosts repeat the complete 58-owner source in Release and Debug under
`m21-final-<host>-fts5rowid-v1-public`. Linux's `retry-linux-v3.py` additionally
repeats the entire failed Debug group and resumes RTREE/storage-fault/FTS-fault
groups using the four-group selection (`artifacts/m21-final/public-linux-remaining-debug-v3.json`).
The reporter retains the first ten successful v2 public groups, gives no final
credit to its failed eleventh group, and requires all four v3 groups to pass.
The 58 source-confirmation rows overlap the full group; they are not extra unique
coverage. Original failed receipts and the exact source/assembly hashes remain.

The final run preserves the initial failed physical-layout/audit receipts.
macOS ordinary Release/Debug results remain valid for the unchanged engine;
all 192 adapter controls were refreshed in both configurations after the fixture
correction, followed by the full public selection. On Windows/Ubuntu, the initial
Release run's four successful 1,023-cut crash campaigns are retained separately;
the complete fast suite and crash-encoding tests rerun after the audit inputs are
restored, and Debug executes the full suite including all four crash campaigns.
The correctness reporter requires all five formerly failed audit identities to
pass and verifies that the retained crash results used the same production source
and engine.

Final provenance review also found that fresh RTREE Python captures defaulted to
the Release worker even under a Debug NUnit host. Other selected source and
storage/FTS fault owners already choose their worker with the active configuration.
The worker-selection overlay (`artifacts/m21-final/worker-tools-v1.json`)
corrects the RTREE launcher to set `PUMADB_CORPUS_WORKER`; explicit worker-directory
arguments still take precedence, and direct CLI invocation retains its Release
default. Every fresh RTREE capture now compares its frozen engine hash with the
engine under test and records the engine/receipt hashes in TRX. A small
`NativeSupervisorFreezesTheEngineUnderTest` control runs in both configurations.

The initial macOS/Windows Debug RTREE rows are retained as superseded Release-worker
evidence and receive no Debug credit. The complete six-source selection is repeated
under `m21-final-{macos,windows}-worker-v1-public`. Linux installs the corrected
launcher before its scheduled Debug RTREE group. Only parity-test assemblies were
rebuilt; Linux/Windows compile them with `-t:Compile` and atomically install the
DLL/PDB, preserving the engine and worker hashes before and after. This does not
change the active Linux FTS worker or any benchmark assembly. The reporter requires
the actual frozen-worker hash for all corrected Debug RTREE rows, plus the new
Release/Debug control on each host. The 49-source population and every original
assertion remain unchanged.

Before the corrected Windows run, NTFS compression was applied only to five
JSONL traces in one completed historical RTREE2 capture. Every content hash was
checked before and after; the receipt (`artifacts/m21-final/m21-final-windows-rtree-compression-v1/receipt.json`)
records 2,721,202,176 bytes reclaimed. No active trace, executable, database or
directory was compressed. Performance runs had already completed.

## Reports and receipts

The primary inventory is generated by `tools/report-m21-final.py`; correctness
and all excluded identities by `tools/report-m21-qualification.py`. Remote receipt
exports contain raw JSON/TRX/logs and a SHA-256 manifest. Large Tcl traces stay on
their qualification host. Each full timing manifest binds all 92 family/process
runs and their output hashes. The Windows unavailable `canonical_path_has_moved`
identity stays in the 448 denominator.

The final Windows export `windows-v8` verifies 1,154 files, including the manifest,
with archive SHA-256
`8a9445ab08932763df03628d2a8d239f1160a10523a59c11cc5d0430f881d4a7`.
The importer checks every member and refuses to replace differing local evidence.

The completed Ubuntu correctness/package export `linux-v3` verifies 594 files,
including its manifest, with archive SHA-256
`e812bcb482528244069f83901a4bfb15a876a93a26f4f45c0ab8ecd03d79834b`.
Its preceding timing-only and full-suite imports are preserved; later exports
may add confirmation evidence but cannot replace an earlier raw observation.
The source audit (`benchmarks/results/m21-final-source-audit.json`) verifies
342 production inputs (303 core, 30 provider, nine async), the eight previously
frozen test/tool files changed after that freeze, and the generated reporting
inputs. New diagnostic helpers and drivers have separate input proofs.

The final Ubuntu export `linux-v5` verifies 985 files, including its manifest,
with archive SHA-256
`dc81bf143f9e821752a23eb008f6c47bd36315c61cd770c93dfbce689f1ef233`.
It retains all earlier observations and adds the completed confirmation and
generated-code evidence. Imports verify every hash and preserve immutable paths.

`tools/report-m21-final-companions.py --host <host>` verifies and summarizes
common controls, all 42 provider cases against stock and matched native builds,
eight async checks, 63 SQL lifecycle workloads per runtime and 54 memory
processes. `tools/report-m21-final-review.py --host <host>` retains all primary,
follow-up and identical-binary flags, every threshold movement, and isolated
original-workload controls. Their generated JSON binds every raw input hash.
The primary full-sweep prefix is `m21-final-windows-v2-full` on Windows and
`m21-final-{macos,linux}-v1-full` on the other hosts. Windows' initial v1 sweep
stopped after its first primitive pair when native VFS open returned `CANTOPEN`:
the nested guard temporary directory plus the unchanged long Unicode fixture
exceeded the Windows path limit. Native long/short-path controls return 14/0.
The guard-tool overlay (`artifacts/m21-final/guard-tools-v4.json`) adds an
explicit fresh scratch path, monitored by the same disk reserve. Windows uses
short owned paths under `~/pumadb/tmp`; Unix defaults are unchanged. No engine,
native library, benchmark binary, fixture tail or timed operation was modified.
The incomplete sweep and the first Python long-path diagnostic attempt remain
as failed setup evidence. The fresh complete sweep runs with the v2 result
prefix; other Windows companion populations retain their unused v1 prefixes.
`retry-windows-performance-v3.ps1` invokes the recorded Python plan; its guarded
commands live under `m21-final-windows-v3-performance`, independently of those
raw result prefixes. The updated ten-case guard suite passes on macOS and
Windows (Windows retains the POSIX-only process-session exclusion).
The final guard overlay (`artifacts/m21-final/guard-tools-v5.json`) also
monitors the output directory explicitly when scratch is separate. Earlier
completed jobs used one volume for cwd/output/scratch, so their reserve evidence
remains valid. The previous scripts are preserved. The ten-case guard suite
passes again on all three hosts (the same one Windows exclusion); Ubuntu's
finish stage uses this version.
The 26 macOS isolated lifecycle controls use the existing
`run-m18-cold-control.py`; lookup/maintenance isolation uses
`run-m21-lookup-control.py`. The explicit plans and guarded commands are retained
under `artifacts/m21-final/macos-followups-v*.json` and their corresponding
`m21-final-macos-followups-v*` receipts.

The optional-runner overlay (`artifacts/m21-final/followup-tools-v1.json`)
records two later setup-only portability fixes: isolated lifecycle copies take
their VFS shim from the qualified host archive, and lookup reports reuse the
active Python interpreter. Both remote hosts preserve the prior scripts and
verify before/after hashes. Production/native/benchmark binaries are unchanged;
earlier macOS observations retain their original script hashes.

Windows follow-up plans are retained as `windows-followups-v1.json` through
`windows-followups-v4.json`, with serial guarded receipts under the corresponding
`m21-final-windows-followups-*` directories. The first plan repeats nine affected
families (207 identities), provider controls and both lifecycle policies, then
isolates original SQL workloads. The second adds NORMAL/FULL batch isolation
under both policies, matched and identical-current controls, and the remaining
FTS/percentile histories. The third checks the newly observed DISTINCT-median
flag; the fourth compares the existing row-layout ablation and rebuilt-current
assemblies on that same SQL. Every unfavorable observation remains in the
regression report. The diagnostic transfer proof (`artifacts/m21-final/windows-row-diagnostic-v1.json`)
binds the portable IL and originating source proofs. Windows native dependencies
remain those of its qualified archive; no shipping assembly is replaced.

The SQL isolation driver proof (`artifacts/m21-final/sql-isolation-driver-v1.json`)
records a nonshipping copy of the frozen 27-file SQL benchmark. Its sole change
selects one original workload before entering the existing loop. Fixture creation,
1,000 inserts, four warmups, seven samples, BEGIN/COMMIT, consumption, allocation
and integrity checks are unchanged. The archive hash is
`74a0748d8c977fb1117f985f6ed9123f71972326aeef9c32dd2a5d6be3574e93`.
`artifacts/m21-final/run-sql-isolation-v1.py` records four ordered processes using
the frozen engines and this driver. No extra warmup or forced GC was introduced.
The lookup-control runner also accepts the existing `fts-merge` case filter;
it preserves original SQL, operation count, WAL mode, table options and checksum.
Its before/after hashes and the Windows installation receipt are in the same
proof. These diagnostic controls cannot replace primary population results.

Ubuntu's follow-up plan (`artifacts/m21-final/linux-followups-v1.json`)
keeps its >30% merge-ratio investigation separate from additional protection for
ordinary commits, indexed writes, DDL and default-runtime aggregate/provider
controls. It repeats four original families, filters seven original FTS lookup
cases and three merge cases using existing selectors, and isolates eight
runtime/SQL combinations with matched and identical-current engines. The plan
has 30 serial guarded commands, including report generation. Its staging archive
is `3f72a8ae0caa8e580024bd6dd9ca8ca6c332bc7a1a91d409054138ee35f99712`;
`m21-final-linux-followup-tools-v2/receipt.json` records the helper hashes and
unchanged engine assemblies. The earlier `followup-tools-v1` receipt is retained.
No timed work, warmup count, GC policy or production binary is changed by these
controls. They run after the complete supplemental RTREE fault selection.

The later `linux-followups-v2.json` uses the existing
`run-m15-foundation-diagnostics.py` VFS instrumentation for merge requests 1/16
and column-detail controls. The qualified SQL driver already contains the
counters; no benchmark assembly is rebuilt for I/O attribution. Every original
sample is retained, and instrumented timings are excluded from acceptance.

`linux-followups-v3.json` adds four original write profiles as matched and
identical-current process pairs. The diagnostic driver proof (`artifacts/m21-final/write-isolation-driver-v1.json`)
binds the original 27 C# benchmark files and two shared fixture sources. Its
only source edits select a DML/maintenance case before fixture creation; work,
timing bodies, four warmups, seven samples and verification are unchanged.
The archive is `45dbe32c12f07aa776daa29444cfd7d5adef191dc77615171f8a16685ecf7710`.
Each engine uses the same diagnostic IL and its qualified host VFS shim. These
eight controls supplement the primary full-family observations without replacing
them. Source, binaries and build logs remain under
`artifacts/performance/m21-final-write-isolation-*`.

`linux-followups-v4.json` records 39 x64 FullOpts method listings and a fresh
matched/identical sustained-update pair. The generated-code diagnostic uses
`DOTNET_JitDisasm` with a separate log and the established untiered policy;
its timings cannot establish performance. The comparison (`benchmarks/results/m21-final-linux-write-codegen-comparison.json`)
retains raw listing hashes and explicitly limits its address-normalized textual
comparison. The [I/O attribution](../performance/performance-m21-final-linux-merge-io.md)
likewise preserves its measurement limits and all samples. No production or
original qualification-driver assembly changes during these investigations.

Diagnostic FTS-read/row-layout ablations and a current-source rebuild stay under
`artifacts/performance/m21-final-lookup-*-source`; they never replace the shipping
candidate. Their manifests record the reverted source and hashes. The first
ablation build attempts failed while restoring array/list call sites; their
logs remain and receive no validation credit. Corrected builds execute the
original result-checked lookup controls. A frozen B-tree driver's descriptive
text still mentions conservative FULL padding: its actual options select the
engine default, so the starting engine is conservative and the candidate uses
PSOW. The explicitly labelled conservative pager controls select `psow=0`.
This metadata limitation does not change timed work or the preserved driver hash.
The abandoned-writer receipt likewise retains an older descriptive sentence
about FULL padding. Its current assertions require at least eight actual
uncommitted frames, an unchanged committed prefix, successful reopen and native
integrity; they do not require conservative sector padding. These are process
termination controls, not hardware power-loss simulations. The resolved shipping
PSOW policy and explicit conservative schedules are described in the final report.

The shared local package feed is `artifacts/m21-final/package/feed`. It uses the
existing preview package version in an isolated feed and is never published.
Verification covers actual package-based JIT, trimmed single-file and NativeAOT
consumers, plus the separate async package. Provider and async measurements stay
outside the 448 engine population.

The retained `artifacts/m21-final/verify-deployment-receipts-v1.py` audit joins
package consumer logs, package/assembly hashes and every collected disk-guard
summary, including failed setup attempts. Its
deployment receipt (`benchmarks/results/m21-final-deployment.json`) verifies
all three hosts; it never credits an unfinished or failed consumer.
