# Linux VFS

`PlatformVfs.Default` selects [LinuxVfs](../../src/PumaDB/Platform/LinuxVfs.cs)
on Linux. Database files, WAL and shared-memory files, attachments and temporary
query storage use this adapter. Native SQLite remains a test and benchmark
reference; the production bridge contains only operating-system calls.

The source comparison is against the pinned
[`os_unix.c`](../../vendor/sqlite/source/src/os_unix.c): `unixOpen`,
`findInodeInfo`, `unixRead`, `unixWrite`, `unixLock`, `unixUnlock`,
`unixCheckReservedLock`, `full_fsync`, `unixSync`, `unixShmMap` and
`fileHasMoved`. The managed WAL layout and lock-byte protocol are unchanged.

## Native boundary

[LinuxNative.cs](../../src/PumaDB/Platform/LinuxNative.cs) uses generated
`LibraryImport` bindings and SafeHandle ownership. Fixed-signature libc calls
handle positioned reads/writes, vector writes, truncation, synchronization,
unlink and memory mapping. The small
[C bridge](../../src/PumaDB/Platform/Native/pumadb_vfs_linux.c) handles variadic
`open`/`fcntl` and converts native `stat`/`flock` structures to a fixed ABI.
This avoids assuming that x64 and arm64 share native structure layouts.
Device/inode identities and file offsets remain 64-bit.

| Concern | Behavior and comparison with SQLite |
| --- | --- |
| Open | UTF-8 paths, `O_CLOEXEC`, read-only/read-write flags, regular-file validation, mode 0600 subject to umask. Descriptor zero is valid. |
| Canonical path | `/proc/self/fd` resolves the open descriptor; `realpath` is the fallback in namespaces without procfs. Neither opens/closes a second database descriptor. A process-local inode registry coordinates aliases. |
| Read | Explicit-offset `pread`, retries on EINTR, completed-byte count and zero-filled short-read tail. |
| Write | Explicit-offset `pwrite` loops until complete. `pwritev` submits a WAL header and payload without copying and handles partial vector progress. Zero-progress writes report FULL. |
| Identity | Pathname `stat` follows `fileHasMoved` without opening a probe descriptor, which could release live POSIX locks. PumaDB compares both device and inode; SQLite’s check compares inode. Missing paths report moved, while other native errors retain an I/O error. |
| Durability | File synchronization uses `fdatasync` for both VFS request kinds, matching Linux `full_fsync`. WAL/NORMAL and WAL/FULL retain their different sync schedules. Directory synchronization uses `fsync`. |
| Mapping | `MAP_SHARED`, offsets aligned to the host page size, with the requested subspan exposed to callers. Read-only views cannot grow files. Full memory barriers publish WAL-index state; they do not replace persistence calls. |
| Errors | Native errno is retained with the SQLite result/extended result. ENOSPC and Linux EDQUOT map to FULL, ENOMEM to NOMEM and EROFS to READONLY. Interrupted I/O retries; close is never retried because the descriptor may already have been released. |

Both Linux sync request kinds provide the durability operation SQLite expects.
No macOS-specific `F_FULLFSYNC` is issued. Storage hardware, filesystem and failure
models still require M12 qualification; successful process-crash tests are not
evidence of power-loss durability.

## POSIX ownership

`F_SETLK` locks belong to a process. Closing **any** descriptor for an inode can
release that process's locks, including locks requested through another handle.
Every LinuxVfs instance therefore shares the inode registry and logical owner
ranges. Closing an unused or unlocked sibling defers its native close while
another logical owner retains a lock. The final unlock drains deferred closes.

The Linux adapter carries over the tested macOS interval reconciliation and
database SHARED fast paths. Linux registers SQLite’s POSIX adapter as `unix`;
Darwin additionally exposes `unix-posix`. Already-held database locks avoid the registry mutex;
a second complete shared owner reuses the process lock, corresponding to
`unixLock`/`unixUnlock`'s `nShared` paths. Generic byte-range operations retain
their stricter pending-byte contract. Partial unlock/downgrade operations rebuild
only affected intervals. `F_GETLK` supplies external ownership information while
the registry supplies other managed owners in this process.

The two POSIX adapters intentionally retain separate concrete hot paths for this
port. Shared range algorithms remain in `FileLocks`; consolidating all native
dispatch must demonstrate equivalent ownership and timing before replacing them.
Changes to either adapter's ownership algorithm must be checked against the other.
The process-wide managed registry gate also serializes unrelated inode lock
updates; per-inode coordination is a future contention/profiling target for M12.

Independent native SQLite connections must not access a live managed database
inode **in the same process**: their separate registries cannot coordinate close
and lock lifetimes. Tests use separate processes or sequential handoffs. Processes
must also agree on a canonical database/sidecar name; arbitrary hard-link aliases
across independent processes are not a supported naming scheme.

## Validation boundary

The [Linux development guide](../testing/linux-development.md) records the actual
host, full tests, deployment smoke checks and performance measurements. Coverage
includes POSIX ownership/deferred closes, native-process lock conflicts, hard and
symbolic links, moved files, read-only permissions, WAL snapshots/recovery,
large offsets, long Unicode paths and guarded-page decoding. The C ABI is
designed for Linux x64/arm64; only the supplied x64 host is qualified by this port.
Network filesystems, musl, arm64 and the broader M12 stress/fault matrix remain
separate qualification work.
