# Preparation trace analysis

This optional local diagnostic is outside the solution and timing gates. It reads
EventPipe traces with the TraceEvent assemblies from the repository's installed
`dotnet-trace` tool; it does not add a production dependency or restore a package.
Override `TraceToolsPath` when using another installed tool directory.

Capture one frozen engine at a time, with no concurrent benchmarks or tests:

```sh
DOTNET_TieredCompilation=0 PUMADB_QUERY_ONLY=join PUMADB_QUERY_PREPARE_SCALE=64 \
  artifacts/tools/dotnet-trace collect \
  --profile dotnet-sampled-thread-time,gc-verbose \
  --output artifacts/performance/example-join.nettrace -- \
  dotnet artifacts/performance/ENGINE/PumaDB.SqlBench/PumaDB.SqlBench.dll \
  --queries artifacts/performance/example-join-timing.json

DOTNET_CLI_HOME=/tmp/pumadb-dotnet dotnet run \
  --project tools/PumaDB.PreparationProfile -c Release -- \
  artifacts/performance/example-join.nettrace \
  benchmarks/results/example-join-profile.json
```

The analyzer includes only stacks containing `Database.PrepareCore`. It reports
sampled allocation types and inclusive/exclusive frames. GC allocation ticks
represent allocation quanta, not exact object sizes. Inclusive counts overlap;
inlining can move attribution to callers. The macOS sample profiler measures
sampled thread time with safepoint bias, **not exact CPU time**. A zero sample
count means the trace did not collect preparation stack samples; never infer a
CPU breakdown from allocation events. `dotnet-common` alone is not a sampling
profile. Instrumented timings do not qualify performance changes.

An optional third analyzer argument selects another required stack frame, such
as `PumaDB.Api.Database.EvaluateWindowPartition`. For execution attribution,
capture the complete unchanged benchmark family and runtime history. Filtering
the analyzer's stacks does not justify filtering the clean acceptance workload.

Use `tools/run-m15-preparation-phases.py` with an isolated engine build using
`-p:DefineConstants=PUMADB_PREPARATION_DIAGNOSTICS` for separate name-resolution,
loop-planning and binding counters/timing. Keep the ordinary Release binary and
its immutable before/after archive for acceptance measurements.
