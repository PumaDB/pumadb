# M14 async qualification

**Later confirmation:** [M18 validation](validation-m18.md) runs the current 72
async tests and 99 sample tests in both configurations on macOS, Windows and the
dedicated Ubuntu 24 VM, with a package-only async consumer and eight separate
async/synchronous overhead checks on each host. The evidence below preserves
M14's original local-only delivery; [M18's report](../performance/performance-m18.md)
records the current platform scope and keeps async outside the 448 synchronous cases.

The optional `PumaDB.Async` library is qualified on local macOS arm64, .NET 10.
It runs the managed engine on bounded blocking workers. The
[implemented contract](../design/async-api.md) defines ownership, cancellation,
commit effects, buffering, callbacks, and disposal. This qualification does not
extend the existing synchronous Windows/Linux evidence to the new async package.

The [macOS optimization follow-up](../performance/performance-m14-async-optimization.md)
passes **72 async tests and 99 sample tests in each of Debug and Release**. The
follow-up manifest (`docs/testing/results/m14-async-optimization/validation.json`) retains those
fresh results, package-only validation and the eight-case async/28-case sync checks.
The core's source and Release bytes are unchanged; engine/parity tests and the full
448 inventory retain the initial evidence below. This gives 17,857 accepted passes
per configuration using composite evidence, not a new full-solution test run.

The eight new tests cover immutable snapshots, bounded streams, later-batch
cancellation, worker availability, prepared-batch partial commits and schema changes,
cached preflight limits/authorizers, and recovery after an input-copy exception.
The optimized local packages are in `artifacts/release/m14-async-opt-final/packages/`;
see their package validation (`docs/testing/results/m14-async-optimization/package-validation.json`).

## Initial delivery results and retained evidence

| Suite | Debug passed | Release passed | Existing skips per configuration |
| --- | ---: | ---: | ---: |
| PumaDB.AsyncTests | 64 | 64 | 0 |
| PumaDB.Tests | 4,075 | 4,075 | 15 |
| PumaDB.SqliteParityTests | 13,611 | 13,611 | 188 |
| PumaDB.SamplesTests | 99 | 99 | 0 |
| Total | 17,849 | 17,849 | 203 |

Full Debug and Release solution runs passed. After final async-only diagnostic
and fault-coverage changes, the async suite was rerun in both configurations; the
other suites use those full-run results with the same core implementation. The
validation manifest (`docs/testing/results/m14/validation.json`) records the original TRX paths,
counts, compressed evidence hashes, source hashes, package proof, and performance
gates. Compressed TRX files are retained beside it. The 203 non-executed cases are
188 existing parity exclusions, 12 platform cases, and three explicit performance
experiments. The CLI summarizes 12 engine skips; the TRX also records the three
unselected explicit experiments. The manifest lists every skipped test by name.
There are no skipped async tests.

The first Release pass exposed an existing M12 test race: transient connection
open can legitimately return BUSY_RECOVERY before the test installs its busy
timeout. `M12ReliabilityTests` now retries only BUSY during that open, bounded to
five seconds. Its snapshot, transaction, and native-integrity assertions are
unchanged. The focused race cases and the full engine suite subsequently passed.
The crash-test helper is explicitly included in the solution so Release tests
execute a Release worker. Earlier failure logs remain under `artifacts/`.

## API implementation and test audit

The synchronous [API inventory](../reference/api-matrix.md) remains authoritative
for the engine. This audit maps the selected async operations to implementation
and tests; it does not relabel native aliases or raw accessors as async APIs.

| Selected API or contract | Implementation | Qualification |
| --- | --- | --- |
| Open/TryOpen, prepare string/UTF-8/options/tail | `AsyncDatabase` | `AsyncApiTests.PreparedSqlBindingsRowsAndTailAreOwned`, empty SQL, invalid-open ownership, pre-cancelled open |
| Bind/value/parameter/metadata access | `AsyncStatement` | Owned bytes and metadata, reset/reuse, expanded SQL, statement status and query-plan adapters |
| Step/Reset/Finalize, Run/RunBatch | `AsyncStatement` | ROW/DONE, partial batch commit, stale-token reuse, RETURNING normal finalization versus cancellation abort |
| Execute/Query, result codes and diagnostics | `AsyncDatabase` | Async/sync/native differential queries, full-script transaction preflight, immutable errors, statement count and tail offsets |
| Stream and owned row lifetime | `AsyncDatabase`, `AsyncStatement` | Early disposal, retained rows, cancelled streams, bounded materialization, snapshot release |
| Sessions, begin/commit/rollback/savepoints | `AsyncSession`, `AsyncTransaction` | Ownership BUSY, nested savepoints, rollback on disposal, unrelated request exclusion, active child cleanup, per-schema publication for attached databases |
| Checkpoint/cache/memory/image APIs | `AsyncMaintenance` | Checkpoint interruption/retry, serialization/deserialization, native-readable data, cache and memory adapters |
| BLOB read/write/reopen/close | `AsyncBlob` | Owned handle and leased-buffer use, row reopening, preserved data, connection lifetime |
| Incremental/convenience backup | `AsyncBackup` | Native integrity, destination content, opposite-direction admission, cancellation/finish and two-owner release |
| Settings/limits/status/file controls/client data | `AsyncConfiguration` | `AsyncAdapterTests.ConfigurationDiagnosticsAndHooksUseSerializedWorkerAccess`, input/limit tests |
| Busy/progress/authorizer/trace/update/commit/rollback/WAL/collation-needed hooks | `AsyncConfiguration` | Adapter counters, authorization rejection, busy retry, CPU interruption, dynamic collation, worker access |
| Scalar/aggregate/window/collation/module/FTS/RTREE/autovacuum registration | `AsyncConfiguration`, `AsyncRegistration` | Extension adapter execution, FTS4/5 maintenance, RTREE queries, registration cleanup |
| Strict/deferred close, child/session/executor disposal | All owning handles | Deferred physical completion, strict BUSY, callback rejection without poisoned state, executor connection count returns to zero |
| Capacity, FIFO, worker sharing | `AsyncExecutor` | One-worker saturation, queue removal on cancellation, eight connections sharing two workers, ordered writes |
| Callback reentrancy and escaped raw handles | Core ownership hooks, executor admission | Nested permitted synchronous callbacks; async reentry and escaped database/statement/limit mutation rejected |
| Cancellation and publication effects | Core pager/VM hooks, worker handoff | Before admission, queued, CPU, busy, blocked VFS, paused ROW, late commit and partial-script outcomes |
| Storage errors and recovery | Existing VFS/pager/WAL, async diagnostics | Short reads, torn checkpoint writes, before/after write and sync errors, post-publication errors, retry and integrity |
| Runnable/package-only consumer | `samples/AsyncUsage`, package tool | Sample catalog tests and isolated local NuGet restore/run against a real file database |

The tests are in [PumaDB.AsyncTests](../../tests/PumaDB.AsyncTests). They exercise
the production library, not the earlier feasibility prototype. The existing core
and parity suites retain the broader SQL, format, short-I/O, extension and platform
contracts delegated to the synchronous engine.

## Deterministic lifetime, failure, and crash checks

Gated callbacks and `BlockingVfs` force suspension without timing-based sleeps.
Cancellation cannot complete while an executing callback or storage call remains
blocked; reuse is checked after cleanup. Per-generation tests cancel old tokens
after reset to detect interrupts accidentally reaching a newer operation. Capacity
tests inspect retained requests and reject before copying oversized input.

MemoryVfs tests inject before/after write and FULL-sync errors, partial reads and
writes, late cancellation, and failures after WAL publication. Both NORMAL and
FULL are exercised. A failed or cancelled operation reports its captured result
and publication effects; it is never assumed to have rolled back merely because
the caller requested cancellation. Partial checkpoints must retry successfully.

Five process-crash cases launch `PumaDB.AsyncWorker`, stop it at an observer
boundary, and terminate the process: FULL commit-synced, NORMAL/FULL
commit-published, and NORMAL/FULL checkpoint-page-written. Native SQLite reopens
the files, checks integrity, and verifies whole transactions. MemoryVfs additionally
models loss of unsynchronized state. These are process-crash and modelled-power-loss
tests; they are not physical power-cut or new hardware qualification.

## Package and reproduction

`tools/package-m14.py` packs matching `PumaDB` and `PumaDB.Async`
`0.1.0-preview.m14` packages. The core package includes this host's VFS shim.
The tool verifies assembly hashes, the dependency, and absence of test/native-SQLite
payloads, then restores an isolated package-only consumer using a private package
cache and only the generated local feed. The consumer creates a file, writes,
reads, and checkpoints using the async package.

Package validation (`docs/testing/results/m14/package-validation.json`) retains package contents,
commands, hashes, and local-only qualification. Final packages are under
`artifacts/release/m14-final-r2/packages/`; nothing is published.

```sh
dotnet build PumaDB.slnx -c Debug --disable-build-servers -m:1
dotnet test PumaDB.slnx -c Debug --no-build --no-restore -m:1
dotnet build PumaDB.slnx -c Release --disable-build-servers -m:1
dotnet test PumaDB.slnx -c Release --no-build --no-restore -m:1
python3 tools/package-m14.py --output artifacts/release/m14-new-run
```

Use a fresh package output path. [Performance evidence](../performance/performance-m14.md)
keeps the established 448 comparisons synchronous and uses eight basic async/sync
checks. Performance runs execute after builds/tests finish.

## Explicit follow-up scope

Windows/Linux execution, existing fault/recovery tests, samples and host package
consumers receive their subsequent confirmation in M18. Awaitable VFS/pager/VM execution, dedicated-thread
affinity, async extension callbacks, and a broader async performance matrix remain
outside this local worker-facade delivery. Raw statement enumeration and tokenizer
leases are intentionally absent because they would expose worker-owned handles;
owned metadata and async registration are the supported alternatives.
