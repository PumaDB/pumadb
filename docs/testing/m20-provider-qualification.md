# M20.0–M20.4 provider qualification

Validated locally on macOS arm64. **Release: 211 passed, 7 upstream skips, zero
failures. Debug: 211 passed, 7 upstream skips, zero failures.** The 218 discovered
cases include 131 ported upstream command/builder cases and 87 additional cases.
No Windows or Linux execution is claimed; three-platform qualification belongs
to the end of M20. Local free disk space remained above 25%, exceeding the 20% floor.

Evidence: Release TRX (`artifacts/m20-tests/m20-release-complete.trx`),
Debug TRX (`artifacts/m20-tests/m20-debug-complete.trx`),
[reference inventory and reproduction](data-sqlite-reference.md),
[performance report](../performance/performance-m20-provider-foundation.md).
The slice evidence manifest (`benchmarks/results/m20-foundation-evidence.json`)
records final source hashes, both test receipts and all timing series.
Earlier failed runs remain in `artifacts/m20-tests/`; they are not passing receipts.

## Completed slice

- API comparison checks all 420 reference contract rows, excluding exactly the
  five declared native-signature rows. It includes protected members, generic
  constraints, attributes, nullability, typed tasks and virtual dispatch.
- The same typed/base-class consumer body compiles and executes against different
  assemblies. Factory registration and production dependency checks pass.
- Connection tests cover builder aliases/defaults/validation, URI mode and cache
  precedence, Unicode paths, DataDirectory, private memory and temporary databases,
  failed/missing/permission-denied opens, reopen, state-handler exceptions,
  multi-connection WAL visibility, read-only WAL, immutable access and native
  integrity after managed writes.
- Pool tests prove physical reuse, exact keys, independent concurrent leases,
  bounded idle handles/key groups, FIFO eviction, active/idle clear generations,
  reference TEMP/ATTACH/PRAGMA persistence, callback removal/reopen, file replacement/deletion,
  outstanding statement/BLOB ownership and interrupt/failure disposal.
- Command tests cover prepare without side effects, batch/scalar/changes behavior,
  UTF-8 tails and semicolons, deferred errors, RETURNING, draining on reader close,
  prepared statement identity, parameter renames, interleaved commands, external
  schema changes, callback invalidation, failure/retry and derived dispatch.
- Fault fixtures inject WAL write I/O and disk-full failures through MemoryVfs;
  errors remain provider exceptions, uncommitted changes roll back and retry works.
  Streaming children scan 20,000 1-KiB rows with less than 8 MiB retained managed
  growth, against both providers.

An isolated pool-resource child churns 320 distinct file-backed keys, exceeding
the 32-key retention bound repeatedly. Release descriptor counts are 57 after
initial cleanup, 153 after each of two 128-key phases, and 57 after clearing.
Retained managed memory is 2,458,640 then 2,527,944 bytes at the two plateaus,
returning to 1,091,360 bytes after clearing versus a 1,097,384-byte baseline.
The test checks OS handles and post-GC retained memory, in addition to the
24-concurrent-lease test's four-idle-handle bound. macOS uses `/dev/fd` because
Process.HandleCount reports zero there; this correction is confined to the test.

One upstream command test is private in its source; the NUnit port makes it public
so it is actually executed. xUnit assertions/attributes are translated through a
small test-only adapter. The source's native length-limit call maps to the engine
limit API; a separate stronger test uses the effective 30-byte engine minimum and
requires an oversized bind to fail. Upstream bodies and identities remain in the
immutable vendor snapshot.

## Issues found and corrected

The initial implementation exposed several adapter mistakes: rollback-hook removal
inside a restricted engine callback, repeated/incorrect pool resets, interrupt
cleanup attempting more work on a poisoned handle, accidental eviction of a newly
inserted dictionary key, missing NUL/no-progress preparation guards, and foreign-key
defaults differing from the pinned native bundle. These are corrected and covered
by regression tests. All fixes stay in the provider; **no engine source changes**
were required.

Two reproducible issues are in the pinned **Microsoft.Data.Sqlite provider**, not
the SQLite C engine:

| Boundary | Reference observation | PumaDB behavior |
| --- | --- | --- |
| `M20-NUL-TAIL` | `ExecuteScalar` on `SELECT 1\0;SELECT 2` repeatedly prepares the NUL tail; also reproduced with a leading NUL and NUL after a semicolon. Isolated workers announce execution, fail to finish in the bounded probe, and are terminated. | Stop at the NUL, consistent with the native SQL terminator. A no-progress empty tail also exits. |
| `M20-PREPARE-ACTIVE-READER` | Calling Prepare with an active reader before the prepared iterator has completed disposes its statement. The cached first Read may succeed; later Read/Dispose throws ObjectDisposedException. | Reject that Prepare with InvalidOperationException and preserve the reader. Already prepared commands retain the reference no-op behavior. |

The first issue's watchdog evidence is retained in
the isolated run (`artifacts/m20-tests/m20-lifecycle-isolated.trx`).
Current worker tests prevent the reference hang from wedging the suite. Neither
issue has been submitted upstream as part of this task.

Other explicit boundaries remain: .NET 10 only; package/namespace source migration
rather than signed binary identity; no SQLitePCLRaw connection/statement handles;
no native extension loading, custom native VFS or encryption; no shared cache,
rollback-journal modes or read-uncommitted PRAGMA. `Vfs=pumadb` selects the existing
platform engine VFS. The provider reports its actual engine version. Bounded pool
retention and file replacement checks are additional resource/safety policies,
with their cost disclosed in the performance report.

## Retained upstream skips

These seven expanded cases are disabled by the pinned upstream test source with
reason `#35585`. They remain skipped, not counted as passing:

1. `SqliteCommandTest.ExecuteReader_retries_when_locked(true)`
2. `SqliteCommandTest.ExecuteReader_retries_when_locked(false)`
3. `SqliteCommandTest.ExecuteReader_retries_when_busy`
4. `SqliteCommandTest.ExecuteReader_throws_when_busy_with_returning`
5. `SqliteCommandTest.ExecuteReader_throws_when_busy_with_returning_while_draining`
6. `SqliteCommandTest.ExecuteScalar_throws_when_busy_with_returning`
7. `SqliteCommandTest.ExecuteNonQuery_throws_when_busy_with_returning`

The busy/timeout/error matrix still belongs to M20.7; skipped shared-cache cases
also cross the declared engine boundary. The remaining inventoried upstream and
supplied tests are assigned to their later milestone owners. Implemented basic
parameter/reader/transaction/callback/BLOB surface is not a claim that M20.5–M20.14
qualification is complete or that unrestricted provider replacement is certified.
