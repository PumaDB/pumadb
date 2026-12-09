# Documentation

Milestone reports record the measurements made during development. Paths under
`artifacts/`, `benchmarks/results/` and `docs/testing/results/` refer to local
run outputs. The [benchmark guide](../benchmarks/README.md) describes how to
collect new measurements.

M22 tracks the four blockers for v1, from parameter binding and foreign-key
enforcement to packaging and three-platform qualification. [Active release roadmap](todo.md)

M21 investigated performance improvements and completed three-platform
qualification. Its numerical goal remains open. [Archived M21 roadmap](archive/todo-m21-2026-12-08.md) · [Final M21 report](performance/performance-m21-final.md)

The [source review and candidate directions](performance/performance-m21-plan.md)
and [448-case planning inventory](performance/performance-m21-planning-inventory.md)
prioritize work while protecting basic reads/writes, fast scenarios and code simplicity.
The completed [M21.0–M21.1 foundation](performance/performance-m21-foundation.md)
adds the fresh macOS baseline, [448-case opportunity ledger](performance/performance-m21-foundation-ledger.md)
and [experiment/memory contracts](performance/performance-m21-experiments.md).
Its cumulative counts below 1× / 1.2× / 1.6× / 2× / 5× are
**74 / 152 / 255 / 328 / 441**; the engine is unchanged from M20.

The completed [M21.4–M21.5 execution/JSON work](performance/performance-m21-execution-json.md)
follows [M21.2 preparation changes](performance/performance-m21-preparation.md).
Its matched macOS counts are **75 / 162 / 261 / 337 / 441**, with all
448 scenarios measured. [Gains, losses and regression follow-ups](performance/performance-m21-execution-json-review.md)
record the outcome at that checkpoint.

The [M21.6–M21.8 FTS work](performance/performance-m21-fts.md) is followed by
[M21.9–M21.10 RTREE/BLOB locality work](performance/performance-m21-locality.md).
The matched macOS counts at M21.10 were **78 / 163 / 263 / 337 / 441** across all
448 scenarios, versus **77 / 163 / 260 / 339 / 441** for its simultaneous baseline.
The [regression and threshold review](performance/performance-m21-locality-review.md)
retains losses, default-runtime history, memory experiments and confirmations.

The [M20 completion record](testing/m20-provider-completion.md) covers the thin
`PumaDB.Data.Sqlite` ADO.NET wrapper, complete provider source-case reconciliation,
consumer migration and three-platform qualification. The
[migration profile](design/m20-provider-migration.md) names native/binary,
engine-profile and EF Core boundaries; this is not unrestricted replacement.
The [M20 provider performance overview](performance/performance-m20-provider-completion.md)
separates 42 synchronous provider scenarios, five async-shaped checks and the
unchanged 448 engine identities. Both observations must be strictly below each
reported threshold. The [M19.14 record](testing/m19-three-platform-qualification.md)
retains the earlier full public-corpus/Tcl qualification.

The [archived M20 roadmap](archive/todo-m20-2026-11-02.md), [provider design](design/data-sqlite-provider-plan.md)
and [adapter architecture](design/data-sqlite-provider-architecture.md) describe
implementation scope and the remaining broader compatibility/performance goals.

The [archived M18–M19 roadmap](archive/todo-m18-m19-2026-11-01.md) preserves all
task states. M18 targets at least 361/448 below 1.6× and 241/448 below 1.2×;
**the numerical gate remains open**. Earlier performance reports preserve their
original engine identities. The [M0–M17 roadmap](archive/todo-m0-m17-2026-10-21.md)
retains earlier work and unresolved goals.

The [original public-test audit](testing/sqlite-public-test-audit.md) explains why
M19 was opened. [Whole-corpus reconciliation](testing/m19-permutations-reconciliation.md)
accounts for pinned sources, owners, exclusions, runtime permutations and public
workloads. M19.14 adds actual-host execution and the complete final test join;
its [Tcl port record](testing/m19-tcl-cross-platform.md) documents the platform
contracts and fixes.

| Folder | Contents |
| --- | --- |
| [design/](design/) | Engine design, architecture and SQL front end |
| [reference/](reference/) | Managed API contracts and API/feature inventories |
| [milestones/](milestones/) | Implementation coverage, source mappings and validation evidence |
| [performance/](performance/) | Benchmark methodology, investigations and optimization reports |
| [testing/](testing/) | Fixtures, reproducibility and test instructions |
| [releases/](releases/) | Preview packaging, support boundaries and release audits |
| [examples/](examples/) | Compiled API usage examples |
| [archive/](archive/) | Historical roadmaps with their original task states and evidence |

## Design

- [Engine design and scope](design/design.md)
- [Architecture and module boundaries](design/architecture.md)
- [SQL front end](design/sql-front-end.md)
- [Windows VFS and SQLite source comparison](design/windows-vfs.md)
- [Linux VFS and SQLite source comparison](design/linux-vfs.md)
- [PumaDB.Async API and architecture (M14)](design/async-api.md)
- [Async feasibility and original execution-model decision](design/async-api-feasibility.md)
- [PumaDB.Data.Sqlite thin-wrapper plan and alternative-source review](design/data-sqlite-provider-plan.md)
- [PumaDB.Data.Sqlite ownership, pooling and execution](design/data-sqlite-provider-architecture.md)
- [PumaDB.Data.Sqlite migration profile and exact compatibility boundaries](design/m20-provider-migration.md)

## Reference and examples

- [Managed API contract](reference/api-contract.md)
- [Native API inventory and managed mappings](reference/api-matrix.md)
- [Feature inventory](reference/feature-matrix.md)
- [Compiled API examples](examples/ApiExamples.cs)
- [26 runnable console samples and porting decisions](../samples/README.md)

## Implementation evidence

| Milestones | Documents |
| --- | --- |
| M0–M3 | [Foundation, primitives, VFS and pager](milestones/milestones-m0-m3.md) |
| M4 | [B-tree storage](milestones/milestones-m4-storage.md) |
| M5–M7 | [SQL implementation](milestones/milestones-m5-m7.md), [schema and maintenance](milestones/milestones-m7-schema.md) |
| M8 | [Advanced queries](milestones/milestones-m8.md) |
| M9 | [Built-ins and configuration](milestones/milestones-m9.md) |
| M10 | [Managed API](milestones/milestones-m10.md) |
| M11 | [FTS4, FTS5 and RTREE](milestones/milestones-m11.md) |
| M12 | [Cross-platform qualification, fault/fuzz coverage and deployment lifetimes](testing/m12-qualification.md) |
| M13 | [Performance/release audit](releases/m13-release-audit.md), [local preview package and recovery guidance](releases/m13-package.md) |
| M14 async API | [PumaDB.Async implementation and contracts](design/async-api.md), [tests and qualification](testing/m14-async.md) |
| M20 completed provider | [All source cases, three-platform checks and packages](testing/m20-provider-completion.md), [migration boundaries](design/m20-provider-migration.md) |
| M20.0–M20.4 provider | [Pinned references and coverage inventory](testing/data-sqlite-reference.md), [qualification, fixes and skips](testing/m20-provider-qualification.md) |

## Performance

Benchmark execution instructions are in [benchmarks/README.md](../benchmarks/README.md).
Reports retain their original filenames and historical measurements.

| Scope | Reports |
| --- | --- |
| M21 planning | [Source review, previous experiments and candidate mechanisms](performance/performance-m21-plan.md), [all 448 identities, five counts and target distances](performance/performance-m21-planning-inventory.md), [archived tasks and open target](archive/todo-m21-2026-12-08.md) |
| M21.9–M21.10 implementation | [RTREE/BLOB changes, runtime history, memory and validation](performance/performance-m21-locality.md), [SQLite attribution and decisions](performance/performance-m21-locality-attribution.md), [all 448 results](performance/performance-m21-locality-full-scenarios.md), [regression review](performance/performance-m21-locality-review.md) |
| M21.6–M21.8 implementation | [FTS reads, pending-store decisions and merge work](performance/performance-m21-fts.md), [regression review](performance/performance-m21-fts-review.md) |
| M21.4–M21.5 implementation | [Execution/JSON changes, memory experiments and validation](performance/performance-m21-execution-json.md), [all 448 results](performance/performance-m21-ej-full-scenarios.md), [gains/losses and regression review](performance/performance-m21-execution-json-review.md) |
| M20 provider foundation | [Microsoft/direct-engine comparisons, runtime controls and remaining costs](performance/performance-m20-provider-foundation.md) |
| Current M20 state | [Provider, engine, regression controls and remaining targets](performance/performance-m20-provider-completion.md) |
| Historical M19 state | [Performance overview](performance/performance-status.md), [M19.14 qualification](testing/m19-three-platform-qualification.md) |
| M20 provider inventories | [macOS](performance/performance-m20-provider-macos-scenarios.md), [Windows](performance/performance-m20-provider-windows-scenarios.md), [Ubuntu](performance/performance-m20-provider-linux-scenarios.md) |
| M19.14 historical platform inventories | [macOS](performance/performance-m19-final-macos-scenarios.md), [Windows](performance/performance-m19-final-windows-scenarios.md), [Ubuntu](performance/performance-m19-final-linux-scenarios.md) |
| M19.5–M19.6 macOS qualification | [Built-ins/API changes, all 448 scenarios and regression follow-ups](performance/performance-m19-builtins-api.md), [scenario groups and threshold movement](performance/performance-m19-builtins-c162-review.md) |
| Historical corrected M19.3–M19.4 qualification | [All 448 scenarios, matched controls and regression history](performance/performance-m19-reopened.md) |
| Historical M19 C143 inventory | [448 scenarios on macOS, Windows and Ubuntu; times and regression follow-ups](performance/performance-fresh448-20261024-platforms.md) |
| M18.8–M18.11 final confirmation | [Implementation, rejected pilots and remaining numerical gate](performance/performance-m18.md), [all platform populations and times](performance/performance-m18-platforms.md), [macOS](performance/performance-m18-final-macos-regressions.md) / [Windows](performance/performance-m18-final-windows-regressions.md) / [Ubuntu](performance/performance-m18-final-linux-regressions.md) regression reviews |
| M18.4–M18.7 implementation | [JSON ownership, FTS positions/phrases, RTREE and validation](performance/performance-m18-json-search.md), [all 448 scenarios](performance/performance-m18-r13-full-scenarios.md), [lost passes, startup costs and regression review](performance/performance-m18-r13-regressions.md) |
| M18.0–M18.3 implementation | [Preparation, virtual setup, aggregate execution and qualification](performance/performance-m18-preparation-execution.md), [all 448 scenarios](performance/performance-m18-c6-full-scenarios.md), [lost passes and regression review](performance/performance-m18-c6-regressions.md) |
| M18 planning | [Ranked source review and complexity/regression constraints](performance/performance-m18-plan.md), [all 448 target distances and opportunity groups](performance/performance-m18-planning-inventory.md), [archived tasks and open gate](archive/todo-m18-m19-2026-11-01.md) |
| M14 implementation | [Synchronous native comparisons and basic async verification](performance/performance-m14.md); [original feasibility measurements](performance/performance-m14-feasibility.md) |
| M14 macOS optimization | [Async before/after measurements, sync protection and remaining targets](performance/performance-m14-async-optimization.md) |
| M13 release watchlist | [Fresh 28-case package measurements, dispersion, retained 448 counts and transaction tails](performance/performance-m13.md), [release audit](releases/m13-release-audit.md) |
| M12 three-platform qualification | [All five counts, common/indexed operations, every family and regression rechecks](performance/performance-m12.md), [reliability and deployment evidence](testing/m12-qualification.md) |
| Ubuntu 24.04 test VM | [Setup, full validation and five cumulative counts](testing/ubuntu24-vm.md), [all 448 scenarios](performance/performance-ubuntu24-vm-20261021-c1-scenarios.md) |
| Windows x64 port | [Initial native comparisons and macOS regression controls](performance/performance-windows-port.md), [development and validation](testing/windows-development.md) |
| M17 revisit and common-operation protection | [Retained FTS change, six pilots and current state](performance/performance-m17-revisit.md), [all populations](performance/performance-m17-revisit-c5-overview.md), [448-case ledger](performance/performance-m17-revisit-c5-ledger.md), [regression histories and follow-ups](performance/performance-m17-revisit-c5-regressions.md), [identical-image FTS I/O](performance/performance-m17-revisit-c5-fts-io-io.md) |
| M17.12–M17.14 lock ownership, bounded codecs and qualification | [Implementation, experiments and four open gates](performance/performance-m17-qualification.md), [all 22 populations](performance/performance-m17-finish-c3-overview.md), [448-case ledger](performance/performance-m17-finish-c3-ledger.md), [regressions and full follow-up](performance/performance-m17-finish-c3-regressions.md), [kernel versus VFS observations](performance/performance-m17-finish-c3-syscalls.md), [pager work](performance/performance-m17-finish-c3-pager.md), [codec ablation](performance/performance-m17-finish-c3-codecs-scenarios.md) |
| M17.9–M17.11 RTREE, callbacks and maintenance | [Completed tasks, native comparison and residual risks](performance/performance-m17-late.md), [all 22 populations](performance/performance-m17-late-c23-overview.md), [14 original targets](performance/performance-m17-late-c23-targets.md), [448-case ledger](performance/performance-m17-late-c23-ledger.md), [API and spatial controls](performance/performance-m17-late-c23-metrics.md), [regression histories](performance/performance-m17-late-c23-regressions.md), [work counters](performance/performance-m17-late-c23-work.md), [maintenance phases](performance/performance-m17-late-c23-maintenance-clean.md) |
| M17.6–M17.8 FTS reads, mutation and completion | [Implementation and source comparison](performance/performance-m17-fts.md), [all 22 populations](performance/performance-m17-fts-c16-overview.md), [57 assigned targets](performance/performance-m17-fts-c16-fixed-fts-targets.md), [latency/GC/ownership](performance/performance-m17-fts-c16-metrics.md), [regression histories](performance/performance-m17-fts-c16-regressions.md), [work counters](performance/performance-m17-fts-c16-work.md), [live pending/undo](performance/performance-m17-fts-c16-ownership.md) |
| M17.3–M17.5 ownership, JSON and query execution | [Implementation, gains and open gates](performance/performance-m17-execution.md), [all 22 populations](performance/performance-m17-mid-c21-overview.md), [32 targets](performance/performance-m17-mid-c21-targets.md), [ownership/GC](performance/performance-m17-mid-c21-ownership.md), [regressions and cold costs](performance/performance-m17-mid-c21-regressions.md), [query/JSON work](performance/performance-m17-mid-c21-attribution-mid.md) |
| M17.0–M17.2 preparation and regression attribution | [Changes, measurements and open gates](performance/performance-m17-preparation.md), [all 22 cohorts](performance/performance-m17-c12-overview.md), [all 57 preparation targets](performance/performance-m17-c12-preparation-targets.md), [regression dispositions](performance/performance-m17-regressions.md), [source comparison](performance/performance-m17-source-review.md), [fixed 448 target inventory](performance/performance-m17-inventory-ledger.md) |
| M16.11–M16.15 writes, preparation, FTS and pager | [Implementation, measured gains and remaining gates](performance/performance-m16-tail-completion.md), [all 22 cohorts and original families](performance/performance-m16-tail-c10-overview.md), [regression/history review](performance/performance-m16-tail-regressions.md), [work profiles](performance/performance-m16-tail-c10-work.md), [pager profiles](performance/performance-m16-tail-c10-pager-phases.md), [source comparison](performance/performance-m16-tail-source-review.md), [checkpoint and rejected-pilot log](performance/performance-m16-tail-transfers.md), [pending-posting experiment](performance/performance-m16-tail-pending.md) |
| M16.6–M16.10 execution and storage | [Completion, gains and regression dispositions](performance/performance-m16-execution-completion.md), [all cohorts and families](performance/performance-m16-execution-c24-overview.md), [work attribution](performance/performance-m16-execution-c24-work.md), [checkpoint/experiment log](performance/performance-m16-execution-transfers.md) |
| M16 alternative-engine review and implementation | [M16.0–M16.5 historical completion and measurements](performance/performance-m16-completion.md), [source comparison and transfer priorities](performance/performance-m16-alternative-review.md), [implementation checkpoints](performance/performance-m16-read-transfers.md), [tasks](archive/todo-m0-m17-2026-10-21.md#m16--transfer-verified-ideas-from-the-alternative-engine) |
| M15.9–M15.12 optimization revisit | [FTS packing/ranking, RTREE mutation and shared REPLACE changes](performance/performance-m15-extension-revisit.md) |
| M15.5–M15.8 optimization revisit | [Spill, percentile, JSON and callback changes; transfer and maintenance findings](performance/performance-m15-query-revisit.md) |
| M15.9–M15.12 optimization work | [FTS writes/streams/seek indexes, RTREE and regression coverage](performance/performance-m15-extensions.md) |
| M15.5–M15.8 optimization work | [Query, transfer, built-in, API and maintenance changes](performance/performance-m15-query-engine.md) |
| M15.0–M15.4 optimization revisit | [Measured fixes, historical attribution and remaining gates](performance/performance-m15-foundations-revisit.md), [all original scenarios](performance/performance-m15-revisit-completion-scenarios.md) |
| M15.1–M15.4 original optimization work | [Implementation, measurements and remaining gates](performance/performance-m15-foundations.md) |
| Linux port baseline | [All five cumulative counts, common operations and macOS regressions](performance/performance-linux-port.md), [all 448 Linux scenarios](performance/performance-linux-port-20261021-c1-scenarios.md) |
| M15 gap-closure baseline | [Current slowdowns and priorities](performance/performance-m15-baseline.md), [all 448 scenarios](performance/performance-m15-baseline-scenarios.md), [implementation tasks](archive/todo-m0-m17-2026-10-21.md#m15--close-the-native-performance-gap-on-local-macos) |
| Median and generated transfer | [Optimization and validation](performance/performance-median-transfer.md), [all measured scenarios](performance/performance-median-transfer-scenarios.md) |
| Restored parity features | [Measurements and regression checks](performance/performance-parity-features.md), [all control scenarios](performance/performance-parity-features-scenarios.md) |
| Benchmark methods | [Primitives](performance/primitive-benchmark.md), [pager and WAL](performance/pager-benchmark.md) |
| Earlier investigations | [Slowdown investigation](performance/performance-investigation.md), [implemented improvements](performance/performance-improvements.md) |
| M1–M7 audit | [Sequential reanalysis](performance/performance-reanalysis.md), [1.2× target](performance/performance-target12.md), [round 27](performance/performance-round27.md) |
| M4–M7 | [B-tree and SQL measurements](performance/performance-m4-m7.md) |
| M8 | [Completion](performance/performance-m8.md), [optimization 1](performance/performance-m8-optimization.md), [optimization 2](performance/performance-m8-optimization-2.md), [optimization 3](performance/performance-m8-optimization-3.md) |
| M9 | [Completion](performance/performance-m9.md), [optimization 1](performance/performance-m9-optimization-1.md), [optimization 2](performance/performance-m9-optimization-2.md) |
| M10 completion | [Analysis](performance/performance-m10.md), [scenario tables](performance/performance-m10-scenarios.md) |
| M10 optimization 1 | [Analysis](performance/performance-m10-optimization-1.md), [scenario tables](performance/performance-m10-optimization-1-scenarios.md) |
| M11 completion | [Analysis](performance/performance-m11.md), [scenario tables](performance/performance-m11-scenarios.md) |
| M11 optimization 1 | [Analysis](performance/performance-m11-optimization-1.md), [scenario tables](performance/performance-m11-optimization-1-scenarios.md) |
| M11 optimization 2 | [Analysis](performance/performance-m11-optimization-2.md), [scenario tables](performance/performance-m11-optimization-2-scenarios.md) |
| M11 optimization 3 | [Analysis](performance/performance-m11-optimization-3.md), [scenario tables](performance/performance-m11-optimization-3-scenarios.md) |
| M11 optimization 4 | [Analysis](performance/performance-m11-optimization-4.md), [scenario tables](performance/performance-m11-optimization-4-scenarios.md) |
| M11 optimization 5 | [Analysis](performance/performance-m11-optimization-5.md), [scenario tables](performance/performance-m11-optimization-5-scenarios.md) |

## Testing

- [M20 completed provider: all source mappings, exclusions, host and deployment checks](testing/m20-provider-completion.md)
- [M20 provider references, API/test inventories and reproducible acquisition](testing/data-sqlite-reference.md)
- [M20.0–M20.4 provider qualification and named boundaries](testing/m20-provider-qualification.md)
- [M20.5–M20.9 provider features, source-case coverage and skipped tests](testing/m20-provider-features-qualification.md)
- [M20.5–M20.9 provider performance and engine regression controls](performance/performance-m20-provider-features.md)
- [Current-code Windows/Ubuntu validation, portability fixes and disk reserves (2026-10-29)](testing/windows-linux-current-20261029.md)
- [M18 final three-platform correctness, exclusions and package audit](testing/validation-m18.md)

- [Sample programs: dedicated tests and three-platform validation](testing/samples.md)
- [M12 qualification on macOS, Windows and Ubuntu](testing/m12-qualification.md)
- [Dedicated Ubuntu 24.04 VM: access, lifecycle, toolchain and validation](testing/ubuntu24-vm.md)
- [Linux development and validation](testing/linux-development.md)
- [Windows development environment, commands and remaining platform gaps](testing/windows-development.md)
- [Fixtures, reproducibility and test attribution](testing/fixtures.md)
- [Imported SQLite parity suite and exclusions](testing/sqlite-parity.md)
- [Public SQLite corpus coverage audit and M19 gaps](testing/sqlite-public-test-audit.md)
- [M19.0–M19.2 verification: corpus, complete ownership and scope reconciliation](testing/m19-foundation-verification-20261024.md)
- [M19.3–M19.4 verification: missing source populations and reopened work](testing/m19-query-schema-verification-20261024.md)
- [M19.3–M19.4 corrected implementation and validation](testing/m19-reopened-implementation.md)
- [M19.5–M19.6 built-ins/API implementation and validation](testing/m19-builtins-api-implementation.md)
- [Restored parity features and verification](testing/sqlite-parity-features.md)

- [M14 async tests and qualification](testing/m14-async.md)
- [M14 synchronous regression metrics and basic async verification](performance/performance-m14.md)
