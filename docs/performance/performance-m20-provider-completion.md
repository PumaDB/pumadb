# M20 provider completion: three-platform performance

M20.10–M20.14 completes qualification of the declared thin-wrapper profile. It does **not** achieve overall <1.2× parity or close M18’s 241/361 numerical gate. Common provider reads/writes are protected by matched before/after checks; substantial existing pool/open, metadata, BLOB and backup gaps remain visible below.

See the [test/package qualification](../testing/m20-provider-completion.md) and [migration limits](../design/m20-provider-migration.md). Every pair is independent observation 1 / 2. Lower ratios are faster. No platform populations or durability modes are combined.

## Original 448 engine scenarios

These are fresh final-candidate sweeps with unchanged scenario IDs, driver bodies and native oracle profiles. Counts are cumulative; **both observations must be strictly below** the threshold. They are not disjoint buckets. The provider and its async-shaped methods never enter this denominator.

| Host | <1× | <1.2× | <1.6× | <2× | <5× | Measured / original |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| macos | 72 | 163 | 261 | 331 | 440 | 448 / 448 |
| windows | 74 | 117 | 217 | 308 | 443 | 447 / 448 |
| linux | 53 | 109 | 191 | 233 | 429 | 448 / 448 |

Windows retains the unavailable `m2-vfs/canonical_path_has_moved`: native SQLite win32 has no SQLITE_FCNTL_HAS_MOVED. It is neither a pass nor removed from the original denominator. The macOS <1.2×/<1.6× counts remain far below 241/361. Threshold changes near a cutoff do not establish a causal improvement or regression.

| Host | All current ratios, times, allocations and caveats | Every historical change / lost pass |
| --- | --- | --- |
| macos | [448 inventory](performance-m20-completion-macos-v2-engine-scenarios.md) | [M19-to-M20 review](performance-m20-macos-historical-review.md) |
| windows | [448 inventory](performance-m20-completion-windows-v2-engine-scenarios.md) | [M19-to-M20 review](performance-m20-windows-historical-review.md) |
| linux | [448 inventory](performance-m20-completion-linux-v2-engine-scenarios.md) | [M19-to-M20 review](performance-m20-linux-historical-review.md) |

The historical M19 counts were macOS **72 / 164 / 262 / 330 / 441**, Windows **73 / 114 / 216 / 306 / 443**, and Ubuntu **52 / 101 / 188 / 244 / 430**. Original observations, all gained/lost thresholds and screening flags remain in the linked reviews; follow-ups do not replace them.

## Provider measurements and denominators

The immutable set has **42 synchronous scenarios**: the original 39 plus Dapper point/stream and DataTable consumers. A separate five-case async-shaped set includes its synchronous scalar control. Six fresh processes balance Microsoft/provider/direct order and reverse it for observation 2. Each fixture consumes results and retains seven batch samples. Untiered and default-runtime sustained-warmup measurements are separate populations; first open/SELECT is also recorded outside warmed timing.

`provider / Microsoft` measures end-to-end replacement cost. `provider / direct` uses the same engine through its native-style C# API and estimates wrapper cost; unequal process/JIT/GC history can move it below one. A missing direct ratio means no equivalent direct contract, especially pooling, metadata, boxed readers and generic consumers. It never means zero overhead.

The shipping reference remains Microsoft.Data.Sqlite **10.0.14**, SQLitePCLRaw **2.1.13**, SQLite **3.53.3**. A separately labelled matched-native run uses the pinned **3.54.0** engine-oracle source/compiler profile plus `SQLITE_ENABLE_COLUMN_METADATA` and `SQLITE_DEFAULT_FOREIGN_KEYS=1`, required for the ADO.NET contract. Its library has a separate path/hash and is loaded only by the benchmark resolver. Differences from the bundle include build configuration as well as SQLite version; the run does not isolate a version-only effect. It does not replace the shipping bundle or the original 448 oracle.

| Host / 42-case population | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: |
| macos / untiered | 16 | 21 | 27 | 32 | 38 |
| macos / default | 15 | 24 | 31 | 35 | 38 |
| macos / matched | 14 | 18 | 25 | 30 | 38 |
| windows / untiered | 11 | 16 | 23 | 29 | 38 |
| windows / default | 12 | 16 | 25 | 31 | 39 |
| windows / matched | 11 | 14 | 23 | 29 | 38 |
| linux / untiered | 13 | 16 | 23 | 28 | 36 |
| linux / default | 15 | 20 | 24 | 32 | 36 |
| linux / matched | 13 | 19 | 22 | 22 | 36 |

Complete per-scenario tables include both denominators, all three raw times, allocation, median absolute deviation, GC collections, retained managed bytes and OS handle deltas: [macOS](performance-m20-provider-macos-scenarios.md), [Windows](performance-m20-provider-windows-scenarios.md), [Ubuntu](performance-m20-provider-linux-scenarios.md). The comparison JSON also retains every sample and the same resource fields for Microsoft and direct PumaDB. Managed B/op excludes native malloc and other threads; signed retained deltas are post-GC endpoints, not peak memory. Small one-time handle increases can include runtime initialization; isolated lifecycle stress separately bounds ongoing handles and memory.

Adding GC/retained/handle telemetry changes heap history versus earlier M20 fixtures. Earlier tables remain historical feature checkpoints; causal wrapper comparisons use the **same new driver and current engine** with old/current provider DLLs.

## Common provider usage

The following warmed untiered measurements preserve all 13 protected workloads. Each cell is **provider/Microsoft; provider/direct**, with both observations. Default-runtime values and allocations are in the full tables. These residual end-to-end misses are not called wrapper parity.

| Scenario | macOS | Windows | Ubuntu |
| --- | ---: | ---: | ---: |
| open-memory | 0.914 / 0.902; 0.949 / 0.944 | 1.040 / 0.982; 1.130 / 1.053 | 0.898 / 0.995; 1.192 / 1.205 |
| open-file-unpooled | 6.720 / 6.886; 0.986 / 0.997 | 4.231 / 4.262; 1.011 / 1.016 | 42.136 / 47.302; 1.102 / 1.167 |
| open-file-pooled | 4.514 / 4.316; — | 36.741 / 35.790; — | 3.583 / 3.513; — |
| prepare-and-first-point | 1.586 / 1.532; 1.245 / 1.220 | 1.404 / 1.380; 1.151 / 1.076 | 1.506 / 1.584; 1.357 / 1.434 |
| point-read-reused | 1.184 / 1.173; 1.182 / 1.170 | 1.321 / 1.316; 1.102 / 1.112 | 1.052 / 1.129; 1.329 / 1.348 |
| indexed-read-reused | 1.537 / 1.558; 1.135 / 1.133 | 1.602 / 1.565; 1.065 / 1.026 | 1.894 / 2.133; 1.300 / 1.289 |
| point-update-reused | 0.889 / 0.908; 1.579 / 1.642 | 1.158 / 1.165; 1.557 / 1.527 | 0.824 / 0.934; 1.676 / 1.656 |
| indexed-update-reused | 0.906 / 0.912; 1.352 / 1.336 | 1.237 / 1.218; 1.285 / 1.263 | 1.217 / 1.221; 1.488 / 1.372 |
| mixed-result-batch-reused | 0.903 / 0.916; 1.540 / 1.543 | 1.129 / 1.148; 1.579 / 1.592 | 0.771 / 0.915; 1.524 / 1.547 |
| write-transaction-1-normal | 1.237 / 1.303; 1.085 / 1.130 | 2.989 / 2.818; 1.270 / 1.100 | 1.827 / 1.927; 1.183 / 1.149 |
| write-transaction-50-normal | 1.082 / 1.117; 1.115 / 1.150 | 1.995 / 1.913; 1.186 / 1.082 | 1.504 / 1.552; 1.252 / 1.238 |
| write-transaction-1-full | 0.997 / 1.102; 0.953 / 0.919 | 1.196 / 1.389; 1.085 / 1.062 | 1.261 / 1.520; 1.299 / 1.008 |
| write-transaction-50-full | 1.136 / 1.128; 1.071 / 1.085 | 1.203 / 1.338; 0.984 / 1.107 | 1.298 / 1.501; 1.316 / 1.050 |

## Consumer, ownership and storage costs

Values below are **provider/Microsoft** in the default runtime. The same consumer body is used on each backend; changing its semantics to reduce the ratio is not an accepted optimization.

| Scenario | macOS | Windows | Ubuntu |
| --- | ---: | ---: | ---: |
| consumer-dapper-point | 1.021 / 1.054 | 0.993 / 1.434 | 1.040 / 1.034 |
| consumer-dapper-stream-1000 | 0.578 / 0.562 | 0.593 / 0.610 | 0.422 / 0.441 |
| consumer-datatable-1000 | 1.894 / 1.879 | 1.993 / 1.998 | 1.645 / 1.998 |
| reader-narrow-typed-1000 | 0.535 / 0.518 | 0.707 / 0.561 | 0.443 / 0.475 |
| reader-wide-typed-1000 | 0.468 / 0.442 | 0.557 / 0.485 | 0.379 / 0.380 |
| reader-schema-table | 4.108 / 4.039 | 4.470 / 4.192 | 3.985 / 3.888 |
| parameter-mutable-blob-1048576 | 3.438 / 3.187 | 0.522 / 0.458 | 5.781 / 10.012 |
| callback-scalar-1000 | 0.821 / 0.809 | 0.940 / 0.880 | 0.923 / 0.996 |
| callback-aggregate-1000 | 0.906 / 0.879 | 1.074 / 1.083 | 0.764 / 0.774 |
| callback-collation-1000 | 1.490 / 1.485 | 1.657 / 1.545 | 1.435 / 1.447 |
| blob-random-write-128-of-1048576 | 8.266 / 8.082 | 12.718 / 9.846 | 11.049 / 6.074 |
| backup-1048576-page512 | 4.840 / 5.005 | 4.071 / 5.063 | 8.312 / 8.433 |
| backup-1048576-page4096 | 2.856 / 2.808 | 3.949 / 2.881 | 5.430 / 5.791 |

Existing code explains several large gaps:

- File opens include managed engine initialization; provider/direct is close to one for unpooled opens. Pool rentals retain file-identity validation. On Windows, `WindowsFile.HasMoved` opens a temporary metadata handle, queries identity and closes it, unlike the reference pool fast path. Pooled timing is therefore not a cold-open comparison, and actual reuse is independently verified.
- `GetSchemaTable` retains the reference’s per-column uniqueness and most-common-runtime-type queries, plus DataTable construction. Those SQL/metadata paths and allocations also affect DataTable consumers; replacing the answers with declared types would violate tested mixed/empty-column semantics.
- Mutable parameter buffers must be owned by the engine. Full-range 1-MiB BLOB writes cross the existing 1-MiB private undo budget, including record/overflow overhead. The public VFS test distinguishes touched-page I/O from whole-value replacement; wrapper/direct timings locate most of that cost in the engine.
- Backup retains atomic staging and rollback guarantees. Page-512 large copies allocate much more than larger-page copies. Near-one wrapper/direct ratios do not make the slower end-to-end result disappear.
- Scalar parameter and callback conversion still costs more than direct typed engine calls, even where the complete operation is faster than Microsoft. Owned callback values and virtual dispatch must remain intact.

## First use and async-shaped checks

Fresh-process first open + SELECT in milliseconds, untiered. These include assembly/JIT initialization and are outside the warmed fixture timers.

| Host | Microsoft ms | Provider ms | Direct engine ms |
| --- | ---: | ---: | ---: |
| macos | 18.991 / 18.798 | 98.002 / 98.207 | 82.912 / 82.898 |
| windows | 29.251 / 28.648 | 165.466 / 163.841 | 137.036 / 138.926 |
| linux | 105.054 / 107.587 | 453.754 / 457.430 | 367.935 / 371.865 |

The five default-runtime async-shaped checks are separate from both 42 and 448. They follow the pinned provider’s synchronous execution, cancellation and typed/base task contracts; these are not queued PumaDB.Async measurements.

| Scenario | macOS / Microsoft | Windows / Microsoft | Ubuntu / Microsoft |
| --- | ---: | ---: | ---: |
| async-control-scalar-sync | 0.719 / 0.716 | 0.827 / 0.781 | 0.576 / 0.582 |
| async-scalar | 0.799 / 0.751 | 0.811 / 0.791 | 0.650 / 0.769 |
| async-reader-base | 0.883 / 0.877 | 0.858 / 0.908 | 0.732 / 0.745 |
| async-reader-typed | 0.799 / 0.906 | 0.888 / 0.837 | 0.679 / 0.677 |
| async-open-memory | 0.682 / 0.781 | 0.802 / 0.813 | 0.929 / 0.896 |

## Regression review and provenance

The only engine source difference from frozen M19 is the earlier M20.5–.9
`BlobHandle.RefreshAfterRollback` error/length correction. M20.10–.14 adds no
engine changes. Old/current engine controls use identical current harness bytes
and byte-verified native dependencies, in AB/BA order. Independent macOS and Windows IL audits each compare
**10,205 uniquely named methods**, including nested types: exactly that rollback
method differs; the other 10,204 IL bodies match. This does not claim equal JIT
machine-code addresses, process layout or GC history.

The provider before/after controls load the same driver and current engine with
the earlier and completed provider DLLs. All 13 protected operations are checked
in both runtime modes on each host. The provider fixes affect BUSY-open retry,
temporary DataSource, physical close failures and abandoned-owner pool clearing;
ordinary successful rental does not gain work. The original long pool stress
and file/handle lifetime tests are retained.

### macOS

Historical screening flags ten cases at >5%, four at >10%, and twelve cases lose
at least one threshold pass. None of these original observations is discarded.
Both 28-case common-engine controls and both 13-case common-provider controls
have **no repeated >5% time or ratio flag**. The 179-case codec/query/FTS/maintenance
paired cohort does not reproduce the historical large common-rowid or crisis
insert losses. For example, crisis inserts move **−4.69% / +0.95%** in time
and **−0.88% / +4.12%** in normalized ratio.

That paired cohort creates three new >10% FTS flags. A 141-case identical-current-
binary control itself produces four >5% flags, including two >10% normalized
flags; it is evidence of process/native-denominator variability, not a reason
to suppress measurements. The second paired 141-case check has **no repeated
>10% flag**; the earlier rare-small and common LIMIT column/rowid losses do not
reproduce. Eleven >5% watch flags remain in that follow-up across codecs, FTS and
maintenance; they are recorded below and remain future measurement targets.
There is no demonstrated new algorithmic loss in those unchanged method bodies,
and no accepted loss on protected common operations.

### Windows

Historical screening flags five cases at >5%, three at >10%, and thirteen lose
at least one threshold pass. The 28 untiered common-engine controls have no
repeated >5% flag. Default-runtime scanning changes only **+1.14% / +0.94%** in
managed time but **+14.27% / +23.02%** in ratio as the native denominator falls.
Both an identical-current-binary scan control and a new paired scan control
have no repeated >5% flag; the original flag remains recorded. All 13 provider
controls have no repeated >5% flag in either runtime mode.

The 116-case prepare/FTS paired cohort does not reproduce the large historical
24-index UTF-8 preparation or default NORMAL insertion loss. It flags a new
memory/detail-column case at **+14.96% / +24.37%** in time, requiring the separately
recorded identical-binary and paired FTS follow-ups. The 72-case identical-binary
run produces three >5% flags. The second 72-case paired run has six >5% flags,
including three >10% cases (update-commits, common-desc-scan, cached-desc-scan).
The detail-column >10% flag does not repeat across both observations there;
the new flags are investigated rather than silently dropped.

Existing per-sample GC telemetry explains the maintenance flags. Detail-column
allocates **54,299.92 B/op** in both engines: baseline medians are
**4.095 / 4.003 ms** with median GC pause **0 / 0**, current medians
**4.708 / 4.979 ms** with GC pause **0.709 / 0.914 ms**. Median per-sample time
minus measured GC pause is **4.095 / 3.960 → 4.010 / 4.045 ms**. For update-commits,
that diagnostic is **4.018 / 3.990 → 3.994 / 4.081 ms**, again with identical
allocation. GC time is real application cost; these subtractions explain the
sampling shift and **do not replace any reported latency or threshold count**.
The same current binary produces either GC-heavy or GC-free medians in the
identical-binary control. The sample-level attribution (`artifacts/m20-completion/windows-gc-attribution-v4.json`)
retains every original input hash.

Separately labelled existing-driver selectors isolate the flagged lookup/update
workloads, and the existing pre-timing-GC switch tests heap-history sensitivity.
Those controls leave original fixture bodies, seven samples, native code and
production defaults unchanged. **All three isolated maintenance cases, the same
three with pre-timing GC, and both isolated descending-lookup cases have no
repeated >5% time or ratio flag.** This supports prior-case heap history as the
remaining FTS flag's cause, alongside identical allocations and method IL; it is
not a claim that GC cost disappears in real applications. The original full-history
flags remain in the record and their allocation-heavy paths remain optimization
targets. No new engine algorithm change or higher default memory budget was
introduced to obtain this diagnostic result.

### Ubuntu

Linux retains the lower-priority **repeated >30%** investigation threshold.
The complete fresh 448 sweep has **no repeated >30% managed-time or normalized-
ratio flag** versus the historical M19 candidate. Smaller flags and every lost
threshold pass remain in the full Linux review; they do not trigger additional
engine changes or broad reruns under the agreed lower-priority Linux policy. Disk and process startup variability are
not treated as engine improvements. No result from one host substitutes for
another host's confirmation.

The provider controls flag a separate default-runtime 50-write FULL case at
**+51.63% / +52.82%** elapsed time (**0.654 / 0.780 → 0.991 / 1.193 ms**),
which does cross Linux's investigation threshold. Its engine, driver, VFS shim
and native bundle are byte-identical in the two candidates; only the provider
assembly/symbols differ. The input audit (`artifacts/m20-completion/linux-provider-input-audit-v3.json`)
records that check. Both allocate **15,280 B/op**.

The identical-current-provider control has no repeated >5% loss in any of the
13 scenarios, yet that same FULL case moves **1.336 / 1.361 → 1.045 / 0.713 ms**
(**−21.76% / −47.64%**) with exactly the same binaries. This demonstrates substantial
host/storage/history sensitivity at the small five-iteration FULL batch size.
The default warmup is time-based and leaves each database's WAL/checkpoint history
in place. That is a possible contributor, not a measured checkpoint attribution;
no storage setting or default durability is changed. The paired default-runtime follow-up has **no repeated >5% time or ratio
flag in any of the 13 scenarios**, including the FULL transaction and the earlier
indexed-update, mixed-batch and NORMAL flags. The untiered unpooled-open and
NORMAL watch flags remain recorded below the Linux 30% trigger; their unchanged
allocations and successful-path source review do not establish a new causal
provider loss. This closes the significant-regression investigation without
changing code, durability or the original benchmark population. Original provider and 448 observations remain unchanged.

## Remaining optimization targets

These are future work, not completed performance goals:

1. **Pool validation and physical open:** profile the Windows metadata-handle
   identity probe and the managed initialization/ownership path. Preserve file
   replacement detection, leak reclamation and WAL durability. A bounded
   platform capability optimization needs its own rename/replacement tests;
   removing correctness checks to match a native pool microbenchmark is not a fix.
2. **Metadata/DataTable:** reduce repeated engine metadata and SQL work while
   preserving reference uniqueness, runtime storage-class, aliases, views,
   generated columns, error ordering and derived-reader dispatch. Reuse existing
   engine APIs; avoid a second catalog or global result cache.
3. **Owned values and callbacks:** reduce avoidable conversions/temporary boxes,
   retaining owned mutable parameters, returned values, callback lifetime and
   virtual dispatch. Compare with both direct-engine cost and complete Microsoft
   timing; a small ratio against one denominator can conceal a large other cost.
4. **Large BLOB undo and backup:** improve existing spill/page/staging paths with
   bounded memory, partial-failure atomicity and native integrity tests. Keep
   page sizes and undo budgets explicit; do not silently enlarge them.
5. **Indexed reads and engine residuals:** revisit existing query/FTS/codec targets
   using the fixed 448 identities and all protected point/indexed writes and
   NORMAL/FULL controls. Generic shared-owner churn retains a different ownership
   contract from the native microcase. A broad <1.2× claim remains unjustified.

The raw reports contain hashes of driver/engine/native inputs and per-process
results. [Source/package/host receipts](../testing/m20-provider-completion.md)
locate the final snapshots, archive verification and exact supported RIDs. The
source-aligned native provider comparison is an attribution control, not a new
shipping backend. No unchanged historical result is silently rebased.

## Complete follow-up ledger

Each linked manifest preserves both engines, process order, raw samples and hashes.
A flag is repeated >5% managed time **or** normalized ratio; it is a screening rule,
not proof of a causal code regression. Diagnostic rows are never substituted for
original 448 observations. The tables retain unfavorable follow-ups too.

| Engine control | Cases | >5% flags | >10% flags | Evidence |
| --- | ---: | ---: | ---: | --- |
| macOS common untiered | 28 | 0 | 0 | manifest (`benchmarks/results/m20-completion-macos-engine-common-untiered-v2-manifest.json`), review (`benchmarks/results/m20-completion-macos-engine-common-untiered-v2-review.json`) |
| macOS common default | 28 | 0 | 0 | manifest (`benchmarks/results/m20-completion-macos-engine-common-default-v2-manifest.json`), review (`benchmarks/results/m20-completion-macos-engine-common-default-v2-review.json`) |
| macOS flagged families | 179 | 9 | 3 | manifest (`benchmarks/results/m20-completion-macos-engine-flags-v2-manifest.json`), review (`benchmarks/results/m20-completion-macos-engine-flags-v2-review.json`) |
| macOS identical binary | 141 | 4 | 2 | manifest (`benchmarks/results/m20-completion-macos-engine-identical-v2-manifest.json`), review (`benchmarks/results/m20-completion-macos-engine-identical-v2-review.json`) |
| macOS paired follow-up | 141 | 11 | 0 | manifest (`benchmarks/results/m20-completion-macos-engine-flags-followup-v2-manifest.json`), review (`benchmarks/results/m20-completion-macos-engine-flags-followup-v2-review.json`) |
| Windows common untiered | 28 | 0 | 0 | manifest (`benchmarks/results/m20-completion-windows-engine-common-untiered-v2-manifest.json`), review (`benchmarks/results/m20-completion-windows-engine-common-untiered-v2-review.json`) |
| Windows common default | 28 | 1 | 1 | manifest (`benchmarks/results/m20-completion-windows-engine-common-default-v2-manifest.json`), review (`benchmarks/results/m20-completion-windows-engine-common-default-v2-review.json`) |
| Windows flagged families | 116 | 7 | 1 | manifest (`benchmarks/results/m20-completion-windows-engine-flags-v2-manifest.json`), review (`benchmarks/results/m20-completion-windows-engine-flags-v2-review.json`) |
| Windows scan identical | 2 | 0 | 0 | manifest (`benchmarks/results/m20-completion-windows-engine-scan-identical-default-v3-manifest.json`), review (`benchmarks/results/m20-completion-windows-engine-scan-identical-default-v3-review.json`) |
| Windows scan paired | 2 | 0 | 0 | manifest (`benchmarks/results/m20-completion-windows-engine-scan-paired-default-v3-manifest.json`), review (`benchmarks/results/m20-completion-windows-engine-scan-paired-default-v3-review.json`) |
| Windows FTS identical | 72 | 3 | 0 | manifest (`benchmarks/results/m20-completion-windows-engine-fts-identical-v3-manifest.json`), review (`benchmarks/results/m20-completion-windows-engine-fts-identical-v3-review.json`) |
| Windows FTS paired | 72 | 6 | 3 | manifest (`benchmarks/results/m20-completion-windows-engine-fts-paired-v3-manifest.json`), review (`benchmarks/results/m20-completion-windows-engine-fts-paired-v3-review.json`) |
| Windows maintenance isolated | 3 | 0 | 0 | manifest (`benchmarks/results/m20-completion-windows-engine-maintenance-isolated-v4-manifest.json`), review (`benchmarks/results/m20-completion-windows-engine-maintenance-isolated-v4-review.json`) |
| Windows maintenance pre-GC | 3 | 0 | 0 | manifest (`benchmarks/results/m20-completion-windows-engine-maintenance-gc-v4-manifest.json`), review (`benchmarks/results/m20-completion-windows-engine-maintenance-gc-v4-review.json`) |
| Windows lookup isolated | 2 | 0 | 0 | manifest (`benchmarks/results/m20-completion-windows-engine-lookup-isolated-v4-manifest.json`), review (`benchmarks/results/m20-completion-windows-engine-lookup-isolated-v4-review.json`) |

All >5% flags in these engine controls:

| Cohort | Scenario | Managed time change % | Ratio change % | Repeated >10% |
| --- | --- | ---: | ---: | --- |
| macOS flagged families | decimal_affinity_utf16le | 5.22 / 14.86 | 2.74 / 14.06 | False |
| macOS flagged families | rare-small | 21.19 / 24.52 | 21.19 / -4.78 | True |
| macOS flagged families | detail-column | 5.10 / 10.51 | 5.10 / -1.77 | False |
| macOS flagged families | common-limit-column | 13.96 / 11.30 | 0.28 / 6.67 | True |
| macOS flagged families | common-limit-rowid | 18.04 / 8.32 | 10.66 / 11.93 | True |
| macOS flagged families | common-desc-segments | 2.28 / 6.46 | 9.59 / 12.16 | False |
| macOS flagged families | common-desc-no-index | 11.71 / 9.38 | 11.71 / 5.26 | False |
| macOS flagged families | step-none / WAL/NORMAL | 8.32 / 11.73 | 9.05 / 7.00 | False |
| macOS flagged families | backup_1024_to_4096 | 1.30 / -1.88 | 9.96 / 5.44 | False |
| macOS identical binary | mixed_1_9_byte_encode | -3.93 / -0.06 | 10.32 / 13.78 | True |
| macOS identical binary | declared_affinity_blob | -0.02 / 0.01 | 8.31 / 33.34 | False |
| macOS identical binary | absent-cold | 6.92 / 6.61 | 6.91 / 6.61 | False |
| macOS identical binary | resume-native / WAL/NORMAL | -31.22 / 8.74 | 20.92 / 17.47 | True |
| macOS paired follow-up | varint_encode_decode | -0.87 / -1.16 | 10.09 / 6.09 | False |
| macOS paired follow-up | mixed_1_9_byte_encode_decode | 7.78 / 8.21 | 7.71 / 7.38 | False |
| macOS paired follow-up | record_wide_all_nulls_encode_owned | 8.52 / 8.11 | 5.85 / 0.96 | False |
| macOS paired follow-up | prefix-cold | 2.48 / 1.00 | 7.14 / 5.60 | False |
| macOS paired follow-up | contentless-deleted | 9.54 / 15.11 | -0.89 / 2.99 | False |
| macOS paired follow-up | common-desc-rowid | 9.63 / 0.10 | 14.27 / 5.82 | False |
| macOS paired follow-up | step-1 / WAL/NORMAL | -1.54 / 16.58 | 8.74 / 13.81 | False |
| macOS paired follow-up | step-none / WAL/NORMAL | 13.46 / 5.75 | -2.45 / 13.04 | False |
| macOS paired follow-up | backup_same_4096 | 6.54 / 5.70 | 2.13 / 18.31 | False |
| macOS paired follow-up | backup_1024_to_4096 | 3.75 / -1.74 | 5.89 / 21.80 | False |
| macOS paired follow-up | generated_stored_transfer | 16.44 / 8.91 | 5.74 / -8.34 | False |
| Windows common default | scan / execute | 1.14 / 0.94 | 14.27 / 23.02 | True |
| Windows flagged families | detail-column / memory | 14.96 / 24.37 | 14.61 / 23.32 | True |
| Windows flagged families | wal-update-batch / WAL/FULL | -2.48 / 26.48 | 5.75 / 26.62 | False |
| Windows flagged families | wal-update-commits / WAL/FULL | -0.81 / 1.73 | 5.23 / 5.19 | False |
| Windows flagged families | common-limit-warm | 0.35 / 4.14 | 7.11 / 7.61 | False |
| Windows flagged families | common-desc-warm | 0.42 / 0.24 | 5.56 / 11.50 | False |
| Windows flagged families | default-inserts-full / WAL/FULL | 9.83 / 8.06 | 9.82 / 8.34 | False |
| Windows flagged families | crisis-inserts / WAL/NORMAL | 3.15 / -0.95 | 9.61 / 9.89 | False |
| Windows FTS identical | prefix-cold | 1.04 / 3.06 | 6.57 / 7.44 | False |
| Windows FTS identical | step-tombstones / WAL/NORMAL | 6.90 / 9.68 | 14.50 / 8.46 | False |
| Windows FTS identical | crisis-inserts / WAL/NORMAL | -0.66 / -2.43 | 7.99 / 7.13 | False |
| Windows FTS paired | update-batch / memory | 10.40 / 6.24 | 15.62 / 7.35 | False |
| Windows FTS paired | update-commits / memory | 14.42 / 17.01 | 14.60 / 19.72 | True |
| Windows FTS paired | common-desc-scan | 10.03 / 14.50 | 13.65 / 16.43 | True |
| Windows FTS paired | cached-none | 3.68 / 12.63 | 6.63 / 6.98 | False |
| Windows FTS paired | cached-desc-scan | 8.73 / 21.87 | 10.55 / 21.20 | True |
| Windows FTS paired | crisis-inserts / WAL/NORMAL | 0.27 / 2.32 | 8.54 / 10.20 | False |

Provider old/current controls, with the same current engine and driver:

| Host / runtime | Cases | Repeated >5% flags | Evidence |
| --- | ---: | --- | --- |
| macos / untiered | 13 | None | manifest (`benchmarks/results/m20-completion-controls-untiered-v2-manifest.json`) |
| macos / default | 13 | None | manifest (`benchmarks/results/m20-completion-controls-default-v2-manifest.json`) |
| windows / untiered | 13 | None | manifest (`benchmarks/results/m20-completion-windows-controls-untiered-v2-manifest.json`) |
| windows / default | 13 | None | manifest (`benchmarks/results/m20-completion-windows-controls-default-v2-manifest.json`) |
| linux / untiered | 13 | open-file-unpooled (time 14.69 / 25.44%; ratio 17.18 / 21.34%); write-transaction-50-normal (time 5.32 / 6.19%; ratio 11.01 / 5.20%) | manifest (`benchmarks/results/m20-completion-linux-controls-untiered-v2-manifest.json`) |
| linux / default | 13 | indexed-update-reused (time 10.02 / 3.13%; ratio 8.22 / 5.53%); mixed-result-batch-reused (time 11.21 / -0.41%; ratio 11.08 / 6.53%); write-transaction-50-full (time 51.63 / 52.82%; ratio 21.67 / 36.50%); write-transaction-50-normal (time 5.42 / 6.00%; ratio 11.26 / 6.91%) | manifest (`benchmarks/results/m20-completion-linux-controls-default-v2-manifest.json`) |

Linux default-runtime provider follow-ups preserve the same 13 scenarios:

| Control | Repeated >5% flags | FULL 50-write time change % | Evidence |
| --- | --- | ---: | --- |
| identical | None | -21.76 / -47.64 | manifest (`benchmarks/results/m20-completion-linux-controls-default-identical-v3-manifest.json`) |
| paired | None | 73.16 / -4.76 | manifest (`benchmarks/results/m20-completion-linux-controls-default-paired-v3-manifest.json`) |
