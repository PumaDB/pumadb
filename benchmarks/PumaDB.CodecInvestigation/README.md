# Codec performance investigation

This directory preserves the benchmark-only prototypes and a frozen copy of the original
M1 codec. The findings below describe the investigation **before** bounded fast paths were
integrated into production. Historical results remain in
`benchmarks/results/codec-investigation.json`. Current production is
measured by [PrimitiveBench](../../docs/performance/primitive-benchmark.md), including packed headers
and short source spans; see [the integration assessment](../../docs/performance/performance-improvements.md).
The diagnostic candidates and their frozen `Baseline` do not call the current production
encoder/decoder for their timed operations.

The historical 2.725× encode/decode slowdown was reproducible: the first investigation
run measured 2.722×. Its input distribution is 97.800% seven-byte values, 2.182%
six-byte values, 0.017% five-byte values and one zero. It does not measure the
small rowids, serial types and record lengths that future B-tree/record work will
also use. This investigation adds one-byte, two-byte, mixed-width and uniform
64-bit inputs, with separate encode, decode and immediate encode/decode loops.

## Findings

SQLite's decoder is unrolled. The historical managed decoder looped through a
`TryRead` method; its encoder computed the length and looped backwards, while
SQLite explicitly handles one- and two-byte values. All measured managed loops
allocated zero bytes, so GC is not the codec bottleneck.

A decoder with one `source.Length >= 9` check, fixed-offset reads and the existing
checked decoder as its short-buffer fallback reduced standalone decode slowdown
from 2.157× to 1.081× on the original distribution, and from 2.630× to 1.155× on
the mixed distribution. Simply copying loops with `AggressiveInlining` was less
effective and sometimes regressed combined cases.

The second experiment adds a fully unrolled bounded writer, with one/two-byte
paths before length computation. The following are medians from that experiment,
each ratio using its own interleaved native measurements. All times represent
two million operations. A ratio below 1 means the managed candidate was faster.

| Workload | Historical baseline slowdown | Candidate slowdown | Baseline managed ms | Candidate managed ms |
|---|---:|---:|---:|---:|
| Original distribution, encode | 0.749× | 0.429× | 6.071 | 4.010 |
| Original distribution, decode | 2.137× | 1.076× | 5.371 | 2.700 |
| Original distribution, immediate pair | 2.584× | 0.536× | 26.844 | 5.249 |
| Mixed widths, encode | 1.011× | 0.739× | 5.685 | 3.946 |
| Mixed widths, decode | 2.678× | 1.156× | 5.132 | 2.225 |
| Mixed widths, immediate pair | 2.733× | 0.587× | 17.887 | 3.906 |
| One byte, immediate pair | 10.033× | 1.854× | 4.899 | 0.899 |
| Two bytes, immediate pair | 6.656× | 1.990× | 6.006 | 1.784 |
| Uniform uint64, immediate pair | 2.922× | 0.974× | 13.471 | 4.552 |

The candidate in this table is `UnrolledBoth`. This demonstrates that substantial
codec improvement was feasible, while the isolated encoder and decoder give
more useful evidence for future engine performance than the immediate pair.
The native encoder is already slower than the existing managed encoder on the
original distribution in the historical implementation, despite the combined test
showing a managed slowdown.
Combined-loop behavior is therefore not the sum of the isolated timings.

There are important interactions: unrolling only the reader made the uniform
64-bit immediate pair worse (2.935× to 4.627×); unrolling both made it faster.
Compiler inlining/fusion and dependencies between byte stores and following
loads are possible explanations. These experiments do not establish a hardware
store-forwarding diagnosis; instruction-level profiling would be needed for
that claim. The large paired gains should not be projected onto unrelated reads
and writes or an SQL workload.

The runtime-default experiment showed large early-process variation, including
4.090× encode and 10.688× decode on the first distribution, followed by 2.512×
for its immediate pair. It does not establish steady-state dynamic-PGO behavior
and does not justify changing production runtime settings. Explicitly disabling
tiering remains appropriate for comparisons with the existing short benchmark.

## Method and correctness

Each of 135 cases has two full warmups and seven paired repeats, alternating
native/managed timing order. Every repeat processes the same 100,000 values
twenty times. Native interop occurs once per batch. Input construction, output
checksums and correctness validation are outside timing. Encode-only writes an
external buffer so the compiler cannot discard output stores; decoder input is
the same prebuilt buffer on both sides. Nine-byte slots avoid malformed input
during timing. Candidate order is fixed; this shared laptop is not a controlled
performance laboratory. Raw measurements capture native timing drift as well
as managed timing. No SQL throughput claim follows from these numbers.

Every candidate was checked against the actual pinned native encoder and decoder:
20,194 canonical values covering boundaries and random 64-bit inputs; 20,000
random/noncanonical nine-byte buffers; and every truncated prefix. The final
validation also checks exact-size write destinations, rejected short destinations
and untouched trailing bytes. Fast ref-based accesses occur only after proving
the entire accessed span exists. The prototype short-buffer path uses the frozen checked
implementation. These checks supported feasibility. Production adoption added the normal
unit suite, record-level tests and representative packed-header/page-edge benchmarks; those
measurements are recorded separately from this historical candidate study.

## Reproduction

Run on local macOS arm64 with the pinned SDK, without competing benchmarks:

```sh
python3 benchmarks/PumaDB.CodecInvestigation/run.py
```

The script builds the unmodified pinned SQLite amalgamation into an isolated
native shim using `-O3 -DNDEBUG -dynamiclib`, builds this Release project, and
runs all three experiments serially. `--skip-build` reuses prepared artifacts.
New runs write `benchmarks/results/codec-investigation-current.json`, preserving
`codec-investigation.json` as the historical report. Use `--output <path>` to retain an
additional run. The report records each process's runtime/tiering configuration separately.
The diagnostic `Baseline` remains the frozen pre-optimization implementation, so this
command remeasures the historical candidates rather than the production codec. For current
production measurements, run `PumaDB.PrimitiveBench` instead.

For correctness alone after building:

```sh
DOTNET_TieredCompilation=0 dotnet benchmarks/PumaDB.CodecInvestigation/bin/Release/net10.0/PumaDB.CodecInvestigation.dll --validate-only
```
