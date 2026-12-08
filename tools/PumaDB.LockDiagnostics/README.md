# Local macOS lock attribution

This helper distinguishes public VFS dispatch from actual own-process kernel
syscall totals. It uses Darwin `proc_pidinfo(PROC_PIDTASKINFO)` and records all
seven raw samples, an empty counter window and both Unix/Mach counters. Those
counters include observer/runtime activity; they do not identify syscall names.
Native `xLock`/`xUnlock` calls are separately counted by forwarding methods.
Managed counts observe public calls, including the database-specific operation.
Each nonempty diagnostic sample performs 20,000 iterations. The clean
already-held timing controls retain their original 2,000,000 iterations;
diagnostic elapsed times cannot replace those controls.

The helper includes the pinned native VFS fixture in an isolated dylib under
`artifacts/performance/`. It never replaces the native acceptance library.
There is one process at a time and no tracing of other processes. Instrumented
elapsed times are attribution only; use the unchanged complete VFS benchmark
for native slowdown qualification.

Build the managed helper before running, with no concurrent tests or benchmarks:

```sh
dotnet build tools/PumaDB.LockDiagnostics/PumaDB.LockDiagnostics.csproj -c Release \
  -p:UseSharedCompilation=false -nodeReuse:false -m:1
python3 tools/run-m17-lock-diagnostics.py \
  --baseline artifacts/performance/m17-late-c23 \
  --current artifacts/performance/m17-finish-c3 \
  --prefix your-new-prefix
python3 tools/report-m17-lock-diagnostics.py --prefix your-new-prefix
```

The runner validates frozen archives, compiles the isolated observer and loads
the same managed harness with each archived engine. It retains source, SDK
counter-header, harness, engine, helper, output and log hashes. Existing prefixes
are preserved.

The generic pending-byte protocol and SQLite's database-lock operation have
different ownership contracts under an existing local reader. Keep both in
the reports. The external pending-owner test in `VfsProcessTests` verifies that
an explicit generic lock cannot reuse the database operation's no-syscall proof.
