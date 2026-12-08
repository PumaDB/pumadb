# Windows port: performance and regression evidence

The Windows x64 baseline compares PumaDB with the same pinned SQLite source on
the same Windows host. macOS before/after controls use the pre-port local commit
`18f9c46611ba7fb18f1a739d94d7f14ed6e77267`. Cross-machine timings are not treated
as regressions or improvements. Both use Release .NET 10 with tiered compilation
disabled; each harness alternates native/managed runs and verifies its results.

## Windows x64 baseline

Host: AMD Ryzen 7 255 / Windows 11 build 26300.9711 / local NTFS, .NET SDK
10.0.401 and runtime 10.0.12. The reference compiler is LLVM-MinGW Clang 23.1.3,
`-O3 -DNDEBUG`, with the retained extension flags recorded per helper. No MSVC
SQLite performance comparison is claimed; MSVC/SDK provide the NativeAOT linker.

The matrix ran twice in reverse family order, with no concurrent tests/builds or
profiling on the host. All 56 raw reports pass checksum/count/ratio/hash validation.
The 448 original identities comprise **447 measured cases** and one unavailable
`canonical_path_has_moved` control: SQLite `os_win.c` lacks that file control.

| Cumulative threshold | Windows cases passing in both runs |
| --- | ---: |
| <1× | 77 |
| <1.2× | 127 |
| <1.6× | 230 |
| <2× | 313 |
| <5× | 441 |

Counts overlap, use unrounded ratios, include labelled subsystem/ownership
controls, and are not usage-weighted. Six measured cases remain at/above 5×;
134 do not pass the <2× gate in both runs. The unavailable case is not a pass.

| Family | Cases | Slowdown range across both runs | <2× in both |
| --- | ---: | ---: | ---: |
| m1-codecs | 1 | 0.880–0.889× | 1 |
| m1-codecs-representative | 12 | 0.557–2.246× | 11 |
| m1-codecs-records | 16 | 0.333–1.250× | 16 |
| m1-codecs-values | 27 | 0.393–1.363× | 27 |
| m1-codecs-comparisons | 1 | 1.454–1.454× | 1 |
| m1-codecs-checksums | 12 | 0.947–4.700× | 6 |
| m2-vfs | 9 | 1.012–4.704× | 7 |
| m3-pager-basic | 5 | 1.260–3.262× | 3 |
| m3-savepoints | 1 | 0.299–0.302× | 1 |
| m3-pager | 13 | 1.029–3.175× | 11 |
| m4-btree | 6 | 0.710–2.263× | 5 |
| m4-indexes | 1 | 1.213–1.303× | 1 |
| m4-indexes-owned | 1 | 0.958–0.971× | 1 |
| m5-prepare | 44 | 0.567–2.977× | 34 |
| m6-execution | 7 | 0.457–1.687× | 7 |
| m7-dml | 10 | 1.229–2.101× | 9 |
| m7-dml-long | 7 | 1.368–2.293× | 6 |
| m7-maintenance | 5 | 0.734–1.389× | 5 |
| sql | 6 | 1.015–1.865× | 6 |
| queries | 38 | 0.379–3.517× | 16 |
| builtins | 60 | 1.122–3.763× | 36 |
| api | 14 | 0.540–2.377× | 11 |
| extensions | 39 | 0.709–6.987× | 24 |
| fts-maintenance | 12 | 1.289–5.805× | 2 |
| fts-lookup | 49 | 0.170–3.652× | 33 |
| fts-merge | 11 | 1.333–6.501× | 7 |
| parity-functions | 28 | 0.692–4.057× | 14 |
| parity-maintenance | 12 | 0.947–1.863× | 12 |

### Common SQL and indexed DML

These are the initial Windows/native ratios, not a before/after Windows claim.

| Scenario | Run 1 | Run 2 |
| --- | ---: | ---: |
| strict_checked_generated_unique_insert / NORMAL | 1.884× | 1.868× |
| after_insert_trigger_audit / NORMAL | 1.753× | 1.725× |
| indexed_update_same_rowid / NORMAL | 1.558× | 1.579× |
| indexed_update_changed_rowid / NORMAL | 1.635× | 1.662× |
| foreign_key_parent_lookup_insert / NORMAL | 1.500× | 1.580× |
| indexed_update_interior_pages / NORMAL | 1.229× | 1.243× |
| indexed_update_moving_rowids / NORMAL | 1.510× | 1.479× |
| indexed_update_all_values_changed / NORMAL | 1.679× | 1.689× |
| indexed_update_interior_all_values_changed / NORMAL | 1.656× | 1.675× |
| update_with_unaffected_index / NORMAL | 2.101× | 2.082× |
| prepare_finalize / NORMAL | 1.048× | 1.015× |
| prepared_primary_key_lookup / NORMAL | 1.271× | 1.252× |
| batched_insert / NORMAL | 1.177× | 1.234× |
| batched_insert / FULL | 1.148× | 1.213× |
| single_insert_commits / NORMAL | 1.685× | 1.865× |
| single_insert_commits / FULL | 1.213× | 1.179× |

### Storage controls and next profiling targets

Warm 4 KiB positional I/O measures **1.012–1.032×**; file length **1.041–1.065×**.
Generic shared-owner churn is **1.116–1.121×** on Windows, where both adapters
use handle-owned kernel locks. This is a new platform comparison and does not
replace the earlier macOS process-lock/ownership-contract measurements.
Already-held shared-lock calls remain **3.601–3.602×** for the database operation
and **4.702–4.704×** for the generic operation; monitor/range bookkeeping versus
native `winLock` early returns is a concrete CPU profiling target.

NORMAL single-insert commits measure **1.685–1.865×**, while FULL measures
**1.179–1.214×**. Profile identity probes, lock bookkeeping and commit publication
on Windows before changing their contracts. The default adapter retains pathname
identity checks even though Windows SQLite has no `HAS_MOVED` control. Common
indexed updates are mostly below 2×, but `update_with_unaffected_index` remains
**2.082–2.101×** and needs its own comparison of work and allocation.

The largest observed gaps are:

| Scenario | Run 1 | Run 2 |
| --- | ---: | ---: |
| fts5 / insert / memory / one batch transaction | 6.987× | 6.952× |
| crisis-inserts / WAL/NORMAL | 6.427× | 6.501× |
| fts5 / delete / memory / one batch transaction | 5.793× | 5.903× |
| update-batch / memory | 5.805× | 5.750× |
| default-inserts-normal / WAL/NORMAL | 5.737× | 5.673× |
| fts4 / rowid-point / memory / one batch transaction | 5.358× | 5.335× |

These FTS paths are existing engine algorithms newly measured on Windows. Future
optimization should compare pending/segment work, allocation and generated code
with the same native reference, while retaining point-read/write and indexed-DML
controls. No cross-platform regression is inferred from their different ratios.

All 447 scenario pairs (`docs/performance/performance-windows-port-20261021-c2-scenarios.md`),
derived summary (`benchmarks/results/windows-port-20261021-c2-summary.json`),
and manifest/source hashes (`benchmarks/results/windows-port-20261021-c2-manifest.json`)
retain the complete evidence. The incomplete first attempt is retained under
remote `artifacts/performance/windows-port-20261021`; it stopped on a macOS-only
CPU metadata command after SQL timing. Fixing that probe produced the fresh
`c2` archive used here. No partial timings were substituted into the final matrix.


## macOS common-operation regression controls

Two independent before/after runs were taken in opposite outer order. The change
column compares the median of the two managed batch medians. Native slowdown
ranges are shown independently so native timing movement remains visible.

| Scenario | Before slowdown | After slowdown | Managed time change |
| --- | ---: | ---: | ---: |
| prepare_finalize / NORMAL | 1.022–1.032× | 1.087–1.093× | +2.4% |
| prepared_primary_key_lookup / NORMAL | 1.039–1.088× | 1.052–1.057× | +0.6% |
| batched_insert / NORMAL | 1.075–1.081× | 1.046–1.125× | +2.6% |
| batched_insert / FULL | 1.122–1.131× | 1.044–1.059× | -5.5% |
| single_insert_commits / NORMAL | 1.256–1.322× | 1.253–1.303× | +6.2% |
| single_insert_commits / FULL | 1.216–1.248× | 1.215–1.229× | -0.3% |
| strict_checked_generated_unique_insert / NORMAL | 1.116–1.131× | 1.121–1.142× | -0.3% |
| after_insert_trigger_audit / NORMAL | 1.073–1.103× | 1.066–1.091× | +0.2% |
| indexed_update_same_rowid / NORMAL | 0.964–0.997× | 0.976–1.044× | +2.1% |
| indexed_update_changed_rowid / NORMAL | 1.139–1.144× | 1.128–1.145× | -0.5% |
| foreign_key_parent_lookup_insert / NORMAL | 0.969–0.974× | 0.930–0.933× | -1.7% |
| indexed_update_interior_pages / NORMAL | 0.901–0.918× | 0.919–0.920× | +0.2% |
| indexed_update_moving_rowids / NORMAL | 1.090–1.106× | 1.104–1.148× | +1.0% |
| indexed_update_all_values_changed / NORMAL | 1.030–1.054× | 1.036–1.072× | +0.3% |
| indexed_update_interior_all_values_changed / NORMAL | 1.182–1.207× | 1.133–1.143× | -4.7% |
| update_with_unaffected_index / NORMAL | 1.183–1.198× | 1.191–1.195× | -2.0% |

The point-read control changed by +0.6%. Indexed DML controls range from −4.7%
to +2.1%. NORMAL single-insert commits increased by 6.2% in absolute managed
time, while the native slowdown intervals overlap. No common control increased
by 10%; these short paired controls do not establish a statistically significant
improvement or guarantee every macOS scenario is unchanged. The historical
448-case macOS inventory has not been replaced by this subset.

Raw controls and derived changes (`benchmarks/results/windows-port-20261021/macos-regression.json`)
retain the input hashes and all 16 comparisons. The adjacent `macos-*.json` files
retain seven per-harness measured samples and original metadata for every run.

## Validation evidence

Windows full-test counters, skipped engine cases and TRX hashes (`benchmarks/results/windows-port-20261021/windows-validation.json`),
macOS full-test counters (`benchmarks/results/windows-port-20261021/macos-validation.json`),
and the adjacent AOT/trimmed logs record the validation runs. Both hosts passed
13,611 parity cases with the unchanged 188 explicit exclusions and a successful
ownership audit. Windows passed 4,018 engine cases (24 Darwin-only skips); macOS
passed 4,033 (nine Windows-only skips). The final solutions build without warnings
or errors. Windows NativeAOT and trimmed executables exercise the real engine and
callbacks in both durability modes.

Implementation and scope are in the [Windows guide](../testing/windows-development.md)
and [Win32 source comparison](../design/windows-vfs.md). M12 remains open for
broader stress, fuzz, storage failure, API/lifetime and additional-host qualification.
