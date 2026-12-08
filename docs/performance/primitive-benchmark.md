# Primitive benchmark

Run on local macOS from the repository root:

```sh
python3 tools/native/build.py
DOTNET_TieredCompilation=0 dotnet run --project benchmarks/PumaDB.PrimitiveBench -c Release --disable-build-servers
```

The native shim includes the unmodified pinned SQLite amalgamation and calls its
actual internal varint encoder and decoder. The managed side calls
`SqliteVarint.Write` and `SqliteVarint.Read` with a nine-byte stack buffer. Both
execute ten rounds of 100,000 values (`i * 2000000003`), accumulating an identical
unsigned checksum. Validation happens outside the timer. This is a codec
microbenchmark; it measures neither SQL nor pager throughput.

Four complete warmup batches precede nine measured pairs. Pair order alternates.
Native interop occurs once per batch of one million codec pairs. Startup, loading
and checksum validation are excluded. Tiered compilation is disabled explicitly
to avoid background recompilation during these short measurements. The recorded
elapsed time is the median; individual samples, range, standard deviation,
allocations, GC counts, runtime, architecture, source ID and configuration are in
the current machine-readable result (`benchmarks/results/m1-codec-optimized.json`).
The command preserves the original M1 baseline (`benchmarks/results/m1-codec.json`).

The historical run, before the bounded fast paths were integrated, measured **2.725x slowdown**: native median **4.941 ms** versus
managed **13.462 ms** per million encode/decode pairs. The managed timed loop
allocated **0 bytes** and caused **0 GC collections**. The ratio is always managed
elapsed time divided by native elapsed time. This shared development machine is
an informational baseline, not a stable regression threshold or an engine-wide
performance claim.

The same executable also writes
`benchmarks/results/m1-codec-optimized-representative.json`.
These additional checks time encode, decode and immediate pairs separately for the original
distribution, mixed widths, packed serial-type headers and exact-size spans near a page edge.
Each uses three warmups and seven alternating measured pairs. Inputs and checksums are
prepared outside timing; native interop occurs once per batch. The packed fixture models
serial-type varints, not full record parsing; exact spans constrain the available managed
bytes without allocating one physical page per value. Immediate-pair gains must not be
projected onto independent record decoding. Current results and remaining costs are discussed
in [performance-improvements.md](performance-improvements.md).

M1 correctness checks independently cover random/boundary varints, malformed
records, native-generated record decoding and native reads of managed records,
numeric casts/affinities/arithmetic, pinned floating-point parsing/formatting,
invalid UTF-8/UTF-16 conversions, built-in collations, and resource cleanup.
