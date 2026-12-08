# M14 async feasibility experiment

This standalone executable measures caller offloading around the existing **synchronous**
PumaDB API. It is outside the solution, production sources and package. It is not a
supported async API, and intentionally does not implement cancellation, transactions
across awaits, ownership guards, a multi-connection executor or stream lifetime rules.
Those remain M14 implementation work. The user requested feasibility/contracts only.

The project references the already-built Release engine to avoid modifying/rebuilding
its binary. The checked-in evidence uses the M13 engine; if rebuilding that engine,
record a new baseline rather than relabeling the results. `EngineDirectory` can override
the reference location. Local macOS only; it uses the repository's enabled native
SQLite dylib as a test oracle and copies only PumaDB's VFS shim beside the experiment.

From the repository root:

```sh
dotnet build tools/experiments/m14-async-feasibility/M14.AsyncFeasibility.csproj -c Release --nologo
DOTNET_TieredCompilation=0 dotnet tools/experiments/m14-async-feasibility/bin/Release/net10.0/M14.AsyncFeasibility.dll "$PWD" benchmarks/results/m14-feasibility-macos-new-r1.json
DOTNET_TieredCompilation=0 dotnet tools/experiments/m14-async-feasibility/bin/Release/net10.0/M14.AsyncFeasibility.dll "$PWD" benchmarks/results/m14-feasibility-macos-new-r2.json
python3 tools/experiments/m14-async-feasibility/report.py
```

Use fresh output filenames to retain existing evidence. `report.py` deliberately reads
the committed `m14-feasibility-macos-r1.json` and `r2.json`, validates both, checks the
production source/binary against M13, and regenerates their summary/tables. To report
a new series, first select its input paths in a separate reporter revision; do not
overwrite the retained raw files. The executable writes the requested output path;
choose an unused path before running it.

The executable creates its own uniquely named directory under `artifacts/m14-feasibility`,
copies a native seed into isolated files, and deletes only that directory on completion.
No user database is opened. Seven jobs cover cached reads, a file-backed one-MiB BLOB,
and NORMAL/FULL commit plus checkpoint. There are three warmups and seven retained
alternating/rotating rounds per mode/engine. Native is called through the same C# driver;
it is a different comparator from the 448-case benchmark inventory.

The experiment asserts read values, all BLOB bytes, native-reopened write sums, forced
suspension and the queue bound. The synthetic I/O probe inserts exactly one 20-ms delay
inside each of two VFS reads; its times are responsiveness evidence only. All awaited
work drains before cleanup. On failure the process fails rather than writing a
successful partial report. No production correctness or cancellation claim follows.

Read the [design/contract decision](../../../docs/design/async-api-feasibility.md) and
[performance method and evidence](../../../docs/performance/performance-m14-feasibility.md).
