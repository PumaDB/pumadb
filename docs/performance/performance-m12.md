# M12: final performance on macOS, Windows and Ubuntu

These are paired PumaDB/native SQLite slowdown ratios on each host, with .NET 10.0.12 / SDK 10.0.401 Release, tiered compilation disabled and the pinned SQLite 3.54.0 oracle. They compare engines on the same hardware; they are not cross-machine throughput comparisons.

[Qualification, defects, fault/fuzz bounds and hardware limits](../testing/m12-qualification.md) describe what was tested. Each full sweep retains all 448 original identities. Windows has 447 measurements and one unavailable `canonical_path_has_moved` native control; the unavailable case is never a pass.

## Five cumulative groups

Both **unrounded** ratios must be strictly below each threshold. These groups overlap and have no workload-frequency weighting.

| Host | <1× | <1.2× | <1.6× | <2× | <5× | Measured |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| macOS arm64 | 81 | 183 | 261 | 346 | 440 | 448 / 448 |
| Windows x64 | 74 | 131 | 224 | 312 | 441 | 447 / 448 |
| Ubuntu 24.04 VM x64 | 69 | 111 | 203 | 256 | 432 | 448 / 448 |

The corresponding before-run counts are retained below. Count movement includes timing variability and does not establish a broad speedup from the reliability fixes.

| Before anchor | <1× | <1.2× | <1.6× | <2× | <5× |
| --- | ---: | ---: | ---: | ---: | ---: |
| `m12-macos-before` | 80 | 174 | 254 | 337 | 441 |
| `m12-windows-before` | 71 | 128 | 227 | 311 | 441 |
| `ubuntu24-vm-20261021-c1` | 66 | 113 | 205 | 253 | 433 |

## Common operations

Each cell retains the two independent native/managed ratios, in sweep order.

| Operation | macOS | Windows | Ubuntu VM |
| --- | ---: | ---: | ---: |
| prepare finalize / NORMAL | 1.033× / 0.994× | 1.017× / 1.048× | 0.907× / 0.890× |
| prepared primary key lookup / NORMAL | 1.063× / 1.043× | 1.234× / 1.233× | 1.322× / 1.267× |
| batched insert / NORMAL | 1.204× / 1.090× | 1.143× / 1.136× | 1.433× / 1.274× |
| batched insert / FULL | 1.089× / 1.048× | 1.117× / 1.156× | 1.176× / 1.165× |
| single insert commits / NORMAL | 1.470× / 1.434× | 1.780× / 1.892× | 1.449× / 1.461× |
| single insert commits / FULL | 1.299× / 1.327× | 1.171× / 1.193× | 1.168× / 1.250× |

## Indexed and constrained writes

Short and long fixtures remain separate. These preserve the same indexes, constraints, rowids, transaction boundaries and durability across engines.

| Fixture / operation | macOS | Windows | Ubuntu VM |
| --- | ---: | ---: | ---: |
| short / strict checked generated unique insert / NORMAL | 1.151× / 1.147× | 1.721× / 1.743× | 2.018× / 1.961× |
| short / after insert trigger audit / NORMAL | 1.113× / 1.072× | 1.701× / 1.695× | 2.293× / 2.362× |
| short / indexed update same rowid / NORMAL | 1.008× / 0.984× | 1.575× / 1.561× | 2.302× / 2.305× |
| short / indexed update changed rowid / NORMAL | 1.125× / 1.141× | 1.605× / 1.615× | 2.148× / 2.159× |
| short / foreign key parent lookup insert / NORMAL | 1.042× / 1.076× | 1.500× / 1.479× | 1.575× / 1.542× |
| short / indexed update interior pages / NORMAL | 0.901× / 0.922× | 1.243× / 1.244× | 1.801× / 1.807× |
| short / indexed update moving rowids / NORMAL | 1.110× / 1.100× | 1.470× / 1.474× | 2.149× / 2.199× |
| short / indexed update all values changed / NORMAL | 1.055× / 1.033× | 1.712× / 1.695× | 2.518× / 2.530× |
| short / indexed update interior all values changed / NORMAL | 1.178× / 1.174× | 1.638× / 1.673× | 2.490× / 2.551× |
| short / update with unaffected index / NORMAL | 1.177× / 1.196× | 2.016× / 2.102× | 2.120× / 2.272× |
| long / indexed update same rowid / NORMAL | 1.061× / 1.060× | 1.645× / 1.642× | 2.232× / 2.345× |
| long / indexed update changed rowid / NORMAL | 1.137× / 1.148× | 1.566× / 1.579× | 2.016× / 2.086× |
| long / indexed update interior pages / NORMAL | 1.030× / 1.049× | 1.534× / 1.514× | 2.205× / 2.368× |
| long / indexed update moving rowids / NORMAL | 0.996× / 0.996× | 1.373× / 1.355× | 1.977× / 1.991× |
| long / indexed update all values changed / NORMAL | 1.042× / 1.083× | 1.651× / 1.640× | 2.244× / 2.377× |
| long / indexed update interior all values changed / NORMAL | 1.053× / 1.092× | 1.549× / 1.542× | 2.282× / 2.444× |
| long / update with unaffected index / NORMAL | 1.160× / 1.151× | 2.339× / 2.297× | 2.044× / 2.088× |

## All scenario families

Each cell is the **median / maximum** of the larger of the two slowdown ratios per scenario. This conservative view matches the cumulative gate; it is not an aggregate elapsed-time ratio.

| Family | Scenarios (Mac / Windows / Linux) | macOS median / max | Windows median / max | Ubuntu median / max |
| --- | ---: | ---: | ---: | ---: |
| m1-codecs | 1 / 1 / 1 | 0.510× / 0.510× | 0.884× / 0.884× | 0.649× / 0.649× |
| m1-codecs-representative | 12 / 12 / 12 | 0.971× / 2.533× | 0.969× / 2.228× | 1.247× / 3.496× |
| m1-codecs-records | 16 / 16 / 16 | 0.843× / 1.349× | 0.759× / 1.499× | 1.056× / 1.864× |
| m1-codecs-values | 27 / 27 / 27 | 0.989× / 1.347× | 0.934× / 1.405× | 1.035× / 2.026× |
| m1-codecs-comparisons | 1 / 1 / 1 | 1.005× / 1.005× | 1.456× / 1.456× | 1.950× / 1.950× |
| m1-codecs-checksums | 12 / 12 / 12 | 1.017× / 1.346× | 2.045× / 4.693× | 1.431× / 1.694× |
| m2-vfs | 10 / 9 / 10 | 1.091× / 57.085× | 1.135× / 4.803× | 1.208× / 57.621× |
| m3-pager-basic | 5 / 5 / 5 | 1.545× / 1.840× | 1.877× / 3.298× | 1.453× / 2.837× |
| m3-savepoints | 1 / 1 / 1 | 0.232× / 0.232× | 0.309× / 0.309× | 0.408× / 0.408× |
| m3-pager | 13 / 13 / 13 | 1.097× / 1.871× | 1.256× / 3.194× | 1.165× / 1.989× |
| m4-btree | 6 / 6 / 6 | 1.008× / 1.494× | 1.144× / 2.275× | 1.389× / 4.897× |
| m4-indexes | 1 / 1 / 1 | 1.437× / 1.437× | 1.239× / 1.239× | 1.496× / 1.496× |
| m4-indexes-owned | 1 / 1 / 1 | 1.160× / 1.160× | 0.987× / 0.987× | 1.379× / 1.379× |
| m5-prepare | 44 / 44 / 44 | 1.183× / 1.655× | 1.292× / 2.936× | 1.187× / 1.780× |
| m6-execution | 7 / 7 / 7 | 1.079× / 1.136× | 1.180× / 1.661× | 1.298× / 1.608× |
| m7-dml | 10 / 10 / 10 | 1.112× / 1.196× | 1.644× / 2.102× | 2.235× / 2.551× |
| m7-dml-long | 7 / 7 / 7 | 1.083× / 1.160× | 1.579× / 2.339× | 2.345× / 2.444× |
| m7-maintenance | 5 / 5 / 5 | 0.947× / 1.092× | 1.132× / 1.233× | 1.122× / 2.237× |
| sql | 6 / 6 / 6 | 1.146× / 1.470× | 1.174× / 1.892× | 1.286× / 1.461× |
| queries | 38 / 38 / 38 | 1.887× / 4.186× | 2.094× / 3.537× | 2.197× / 4.006× |
| builtins | 60 / 60 / 60 | 1.852× / 5.112× | 1.884× / 3.667× | 2.297× / 5.536× |
| api | 14 / 14 / 14 | 1.436× / 1.972× | 1.626× / 2.243× | 1.723× / 2.639× |
| extensions | 39 / 39 / 39 | 1.787× / 6.964× | 1.855× / 7.016× | 2.751× / 12.834× |
| fts-maintenance | 12 / 12 / 12 | 2.250× / 6.924× | 2.602× / 5.696× | 4.474× / 8.274× |
| fts-lookup | 49 / 49 / 49 | 2.102× / 3.607× | 1.716× / 3.041× | 2.289× / 3.811× |
| fts-merge | 11 / 11 / 11 | 1.764× / 5.405× | 1.652× / 7.608× | 1.568× / 5.893× |
| parity-functions | 28 / 28 / 28 | 2.078× / 5.053× | 2.030× / 4.038× | 2.438× / 5.204× |
| parity-maintenance | 12 / 12 / 12 | 1.399× / 2.439× | 1.311× / 1.866× | 1.979× / 2.489× |

## Largest remaining ratios

Generic shared-owner churn exercises arbitrary range ownership bookkeeping beyond SQLite's database-lock control; retain it as a contract diagnostic. It does not represent SQL point-read overhead. Existing expensive FTS mutation and cold/planning scenarios remain optimization targets; M12's changes address qualification defects.

| Host | Scenario | Both ratios |
| --- | --- | ---: |
| macOS arm64 | m2-vfs / shared_owner_churn | 57.053× / 57.085× |
| macOS arm64 | extensions / fts5 / insert / memory / one batch transaction | 6.964× / 6.845× |
| macOS arm64 | fts-maintenance / update-batch / memory | 6.924× / 6.838× |
| macOS arm64 | extensions / fts5 / delete / memory / one batch transaction | 5.646× / 5.620× |
| macOS arm64 | fts-merge / crisis-inserts / WAL/NORMAL | 5.405× / 5.372× |
| macOS arm64 | builtins / json_tree / prepare | 4.948× / 5.112× |
| Windows x64 | fts-merge / crisis-inserts / WAL/NORMAL | 7.608× / 5.714× |
| Windows x64 | extensions / fts5 / insert / memory / one batch transaction | 7.003× / 7.016× |
| Windows x64 | extensions / fts5 / delete / memory / one batch transaction | 5.796× / 5.886× |
| Windows x64 | fts-merge / default-inserts-normal / WAL/NORMAL | 5.722× / 5.531× |
| Windows x64 | fts-maintenance / update-batch / memory | 5.696× / 5.623× |
| Windows x64 | extensions / fts4 / rowid-point / memory / one batch transaction | 5.410× / 5.354× |
| Ubuntu 24.04 VM x64 | m2-vfs / shared_owner_churn | 53.739× / 57.621× |
| Ubuntu 24.04 VM x64 | extensions / fts5 / delete / memory / one batch transaction | 12.625× / 12.834× |
| Ubuntu 24.04 VM x64 | extensions / fts5 / insert / memory / one batch transaction | 12.424× / 11.840× |
| Ubuntu 24.04 VM x64 | extensions / fts4 / rowid-point / memory / one batch transaction | 8.704× / 8.905× |
| Ubuntu 24.04 VM x64 | fts-maintenance / update-batch / memory | 7.888× / 8.274× |
| Ubuntu 24.04 VM x64 | extensions / fts4 / delete / memory / one batch transaction | 7.917× / 7.883× |

## Regression gates and validation

Same-host before/after comparisons retain every absolute native and managed duration, allocation metric and ratio. Initial investigation thresholds are >10% on macOS/Windows and >30% on Linux, requiring increases in both managed duration and native-normalized ratio. Flagged full-sweep observations require matched, alternating frozen-engine rechecks before attribution; isolated timing noise is not silently deleted from the full population.

| Host | Engine passes, each Debug and Release | Parity passes, each Debug and Release | Fuzz inputs | Initial investigation candidates |
| --- | ---: | ---: | ---: | ---: |
| macOS arm64 | 4075 | 13611 | 3072 | 5 |
| Windows x64 | 4060 | 13611 | 3072 | 3 |
| Ubuntu 24.04 VM x64 | 4078 | 13611 | 3072 | 0 |

All hosts pass JIT, NativeAOT and self-contained trimmed deployment checks, including custom virtual modules, tokenizer/FTS/RTREE callbacks and cleanup. Platform exclusions, three explicit diagnostic experiments and 188 parity scope exclusions are recorded separately.

Matched rechecks use the same harness/native binaries with the before and current engine, reversing order between pairs. The table pools every available matched pair for each original flag, including the confirmation batch. The machine-readable assessment (`benchmarks/results/m12-regression-assessment.json`) also retains every additional matched scenario and any remaining candidates.

| Host / initial candidate | Matched pairs | Managed time change | Native-normalized ratio change |
| --- | ---: | ---: | ---: |
| macOS arm64 / database_already_held_shared_lock | 2 | -12.20% | -12.32% |
| macOS arm64 / foreign_key_parent_lookup_insert / NORMAL | 2 | -0.21% | -0.38% |
| macOS arm64 / single_insert_commits / FULL | 2 | -5.27% | +1.57% |
| macOS arm64 / rare-small | 4 | -1.77% | -8.11% |
| macOS arm64 / generated_transfer_small_pages | 4 | -4.31% | -0.76% |
| Windows x64 / record_wide_alternating_nulls_encode_owned | 4 | -0.65% | -0.38% |
| Windows x64 / record_wide_constants_encode_owned | 4 | +0.02% | +1.76% |
| Windows x64 / unicode / execute | 2 | -3.81% | -4.89% |

macOS arm64: **0** remaining matched candidates and **0** unexamined full-sweep candidates at its investigation threshold.

Windows x64: **1** remaining matched candidates and **0** unexamined full-sweep candidates at its investigation threshold.

Ubuntu 24.04 VM x64: **0** remaining matched candidates and **0** unexamined full-sweep candidates at its investigation threshold.

See the qualification document's final performance assessment for interpretation and any limitations.

## Frozen evidence

| Host | Measured UTC interval | Engine SHA-256 | Reports |
| --- | --- | --- | --- |
| macOS arm64 | 2026-10-21T04:40:18.291264+00:00 to 2026-10-21T04:43:59.427893+00:00 | `9d27bd0453ad152bdd975bc2990b5fd4bd6ea2b73bd98f57f88c0400f14689f4` | Every scenario (`docs/performance/performance-m12-macos-final-scenarios.md`), before/after JSON (`benchmarks/results/m12-macos-comparison.json`), qualification evidence (`benchmarks/results/m12-qualification/macos/validation.json`) |
| Windows x64 | 2026-10-21T04:52:57.227218+00:00 to 2026-10-21T04:59:42.845741+00:00 | `319fd4b7750559d601f116f742596274827a925e7e671d777ac1847c6e11d12c` | Every scenario (`docs/performance/performance-m12-windows-final-scenarios.md`), before/after JSON (`benchmarks/results/m12-windows-comparison.json`), qualification evidence (`benchmarks/results/m12-qualification/windows/validation.json`) |
| Ubuntu 24.04 VM x64 | 2026-10-21T05:04:00.728553+00:00 to 2026-10-21T05:28:36.539856+00:00 | `5e0cdda03d53da7b5d4a00b5f09c3f8a24bc524f2fa9287b1c67098d019f94a7` | Every scenario (`docs/performance/performance-m12-linux-final-scenarios.md`), before/after JSON (`benchmarks/results/m12-linux-comparison.json`), qualification evidence (`benchmarks/results/m12-qualification/linux/validation.json`) |

Oracle source ID: `2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3`. Raw per-repeat reports and manifests remain under `benchmarks/results/m12-*`; binaries are frozen under each host's `artifacts/performance/`. Metadata records the actual OS, filesystem, compiler, runtime, source and native-library hashes.
