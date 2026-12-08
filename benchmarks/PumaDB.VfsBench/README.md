# Paired macOS VFS checks

`python3 tools/native/build.py` builds the VFS helper and records its compiler,
flags, source/helper identities and library SHA256 in
`artifacts/native/vfs/metadata.json`. The standard
`bash tools/verify-local.sh benchmark` command also builds and runs this program.

Run from the repository root, with no other build, test or timing jobs active:

```sh
mkdir -p artifacts/native/vfs
xcrun clang -O3 -DNDEBUG -dynamiclib tools/native/vfs-benchmark.c -o artifacts/native/vfs/libpumadb_vfs_bench.dylib
dotnet build benchmarks/PumaDB.VfsBench -c Release
DOTNET_TieredCompilation=0 dotnet benchmarks/PumaDB.VfsBench/bin/Release/net10.0/PumaDB.VfsBench.dll benchmarks/results/reanalysis-m2-vfs.json
```

The native helper embeds the pinned, unchanged SQLite amalgamation and calls its
`unix-posix` VFS methods once per operation inside a native batch. PumaDB uses
`IVfsFile`. Each pair uses separate files with equal contents and validates the
checksum and all 64 KiB of the final file. Open, fixture setup, final validation,
close, and initial held-lock acquisition are outside the timed section.

Jobs cover warm 4 KiB reads and writes, file length, shared lock/unlock, repeated
already-held shared lock, two-owner shared lock churn, and `HasMoved` against an
unchanged long Unicode canonical path. Three warmups precede seven alternating
native/managed pairs. The JSON records raw times, allocations, GC collections,
native source ID and SHA256 of the actual loaded managed/native assemblies.

The lock cycle and churn use the pager's pending-byte read-lock, shared-range
read-lock, pending-byte unlock, then shared-range unlock. Native SQLite can skip
the entire pending-byte sequence when another local owner already holds shared
access. PumaDB's generic byte-range API retains the individual requests; the
reported churn ratio includes this API/design difference. The already-held job
directly repeats the same shared lock request on both engines.

These are VFS subsystem checks, not SQL throughput, cold storage or durability
latency. They intentionally omit fsync, WAL, contention and concurrent native
and managed handles for the same inode. A slowdown ratio is managed median time
divided by native median time; ratios below 1 mean the managed batch was faster.
