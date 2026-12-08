# Storage cost investigation

This executable compiles **copies** of production C# sources prepared under ignored
`artifacts/investigation/storage`. It never modifies `src/PumaDB`. The benchmark compares
four warmed batches followed by nine rotating native-default/native-conservative/managed
batches of 300 page-1 transactions. Modes are separate, automatic checkpointing is off,
and setup, verification and close are outside timing. Historical results remain preserved;
production now includes the optimizations identified by this investigation. See the
[historical assessment](../../docs/performance/performance-investigation.md) and
[current production results](../../docs/performance/performance-improvements.md).

From the repository root after the normal native/Release build, the following reproduces
the **historical variants**. The preparation script defaults to source commit
`9658032c69a92698f8ff5a6ee5e36d40d887e602`, before production integration:

```sh
mkdir -p artifacts/native/pager-investigation
cc -O3 -DNDEBUG -DSQLITE_ENABLE_FTS4 -DSQLITE_ENABLE_FTS5 -DSQLITE_ENABLE_RTREE \
  -dynamiclib tools/native/pager-investigation.c \
  -o artifacts/native/pager-investigation/libpumadb_pager_investigation.dylib
for variant in baseline lazy-cleanup lazy-cleanup-locks; do
  python3 tools/prepare-storage-investigation.py "$variant"
  dotnet build benchmarks/PumaDB.StorageInvestigation -c Release \
    --disable-build-servers -m:1 -p:InvestigationVariant="$variant"
  DOTNET_TieredCompilation=0 dotnet \
    "artifacts/investigation/storage/$variant/bin/net10.0/PumaDB.StorageInvestigation.dll" "$variant" "${variant}-rerun"
done
```

The `-rerun` report labels keep the original historical reports intact.

To measure the **current workspace** without applying old prototype substitutions, prepare
the `baseline` variant with an explicit source selection and a separate output label:

```sh
python3 tools/prepare-storage-investigation.py baseline --source-ref workspace
dotnet build benchmarks/PumaDB.StorageInvestigation -c Release \
  --disable-build-servers -m:1 -p:InvestigationVariant=baseline
DOTNET_TieredCompilation=0 dotnet \
  artifacts/investigation/storage/baseline/bin/net10.0/PumaDB.StorageInvestigation.dll baseline optimized
```

This writes `benchmarks/results/storage-investigation-optimized.json`.
The first argument selects the prepared source variant; the second labels the report.
Use a fresh second label for additional runs to retain previous measurements. The old
`lazy-cleanup` substitutions are for the historical source and should not be reapplied to
the optimized workspace.

Keep other benchmarks/builds idle while timing. The copied engine's tiny macOS VFS shim
comes from the normal `src/PumaDB` Release output. Production settings remain WAL/FULL
with conservative padding; the native helper's `psow=0` URI gives a second comparator
whose main-file device contract also requires padding. It does not change the shipped
native reference or establish that any actual disk safely supports powersafe overwrite.

Historical variants are cumulative:

- `baseline`: unmodified source from the selected revision, compiled into this diagnostic
  executable. The default is the historical revision; `--source-ref workspace` selects
  current production.
- `lazy-cleanup`: inspect the next WAL frame's page-map slot before clearing abandoned
  entries. Keep explicit rollback/recovery cleanup. The historical code unconditionally
  scanned all 8192 hash slots at each write-transaction start; production now uses
  conditional cleanup.
- `lazy-cleanup-locks`: additionally avoid constructing a `SortedSet` when releasing a
  native lock range that has no overlapping remaining managed owner. Retain the original
  reconciliation path for overlaps and retain native unlock plus the process-wide registry.

Every batch checks the final value. Each variant also runs savepoint/spill/rollback/tail
reuse and 4100 commits crossing the first WAL hash block before timing. These narrow checks
support the experiment; they do **not** replace the full crash/lock/native interoperability
suite used to validate production integration.

Separate untimed runs record VFS method calls/byte counts and allocation by pager operation.
Timing uses the unwrapped `MacOsVfs`; counter dictionaries do not contaminate timings or the
allocation-phase run. VFS call counts are not exact OS syscall counts when one method may
loop or perform several syscalls. The `HasMoved` count corresponds to actual path identity
probes. Array and lock overhead are assessed using those counts plus source inspection,
not a sampling CPU profiler.

Reports are `benchmarks/results/storage-investigation-{outputLabel}.json`; the label
defaults to the selected variant. Ratios against native
with its default device flags and conservative `psow=0` are distinct. Nine native/managed
samples, selected source revision and source hash are retained. Variants run in separate processes;
shared-machine variation prevents treating small differences or summing individual savings
as precise causal percentages. No full-engine SQL performance is measured.
