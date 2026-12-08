# Windows VFS

The Windows x64 port uses `WindowsVfs` through `PlatformVfs.Default`. Persistent
databases, attached databases, temporary pagers, sort/aggregate/window spills and
maintenance files use the same host selection. Explicit VFS injection and private
memory databases retain their existing contracts. Production code calls Win32;
SQLite DLLs are reference engines for tests and benchmarks only.

The source comparison is against the pinned, unmodified
[`os_win.c`](../../vendor/sqlite/source/src/os_win.c), particularly `winOpen`,
`winRead`, `winWrite`, `winSync`, `winLock`, `winUnlock`, `winCheckReservedLock`,
`winLockSharedMemory`, `winZeroSharedMemory` and `winShmMap`. The implementation
is in [WindowsVfs.cs](../../src/PumaDB/Platform/WindowsVfs.cs) and the generated
interop declarations in [WindowsNative.cs](../../src/PumaDB/Platform/WindowsNative.cs).

## I/O and identity

| Concern | Implementation and SQLite comparison |
| --- | --- |
| Open/path encoding | `CreateFileW`, UTF-16 extended-length paths, Unicode and UNC conversion. Canonical names come from `GetFinalPathNameByHandleW`; volume serial/file index identify local aliases. |
| Sharing | Read/write sharing, no delete sharing, as in `winOpen`. Closing a sibling handle cannot release another handle's locks. File rename/deletion while open fails on the tested NTFS host. |
| Reads/writes | Synchronous `ReadFile`/`WriteFile` with explicit OVERLAPPED offsets. Reads zero-fill short tails; writes finish the input or report a SQLite-style I/O error with the original Win32 error. |
| WAL frame writes | Combine a small header/page pair in stack storage, use `ArrayPool` above 8 KiB, issue one buffered write. `WriteFileGather` requires a different unbuffered/aligned contract. Crash-observer paths retain separate header/payload operations. |
| Length/truncation | `GetFileSizeEx` and `SetFileInformationByHandle(FileEndOfFileInfo)`. Shrinking a mapped file reports `ERROR_USER_MAPPED_FILE`; ordinary truncation never silently succeeds. |
| Durability | `FlushFileBuffers` implements both VFS NORMAL/FULL synchronization, like `winSync`. The WAL layer determines when to sync for the SQL durability mode. Windows has no directory-fsync equivalent in SQLite's VFS, so `SyncDirectory` validates its path and performs no flush. |
| Identity changes | `HasMoved` checks the current canonical path against the open file's identity using a temporary metadata handle. This keeps PumaDB's contract, although SQLite's Windows VFS has no `SQLITE_FCNTL_HAS_MOVED` timing control. |
| Error/lifetime handling | `SafeFileHandle` owns file handles; views own mapping lifetimes. Disk-full errors map to FULL; other errors retain primary/extended result and Win32 detail. Handles are not inherited by children. |

The identity registry is process-local. Cross-process writers should use one
canonical database name; arbitrary independent hard-link names cannot establish
one shared sidecar name across processes. Network filesystems are not qualified.

## Locks

Windows locks belong to handles. `LockFileEx` uses nonblocking shared/exclusive
requests; `UnlockFileEx` requires the **exact original interval**. POSIX-style
partial unlock therefore needs a small per-owner range table. Exact acquisition,
already-held requests and exact unlock avoid temporary collections. Database
SHARED acquisition observes the pending byte and then locks the 510-byte shared
range. It does not reuse a sibling's process lock as the macOS/POSIX adapter can.

Shared splits/downgrades acquire all replacement shared ranges before releasing
the old intervals. Windows permits a handle's shared lock to overlap its own
exclusive lock. Exclusive promotion/repartition requires releasing and reacquiring
affected intervals, as native `winLock` does for promotion. On contention the
adapter restores prior ownership; if restoration or a lock operation fails, it
closes and invalidates the handle and throws. It must never report ownership that
the kernel no longer holds. Generic exclusive-range repartition is not an atomic
transaction, and adversarial conversion races remain a specific M12 stress target.

`QueryLock` is advisory. Windows has no `F_GETLK`: known local owners are combined
with nonblocking probes of ranges the calling handle does not own. An external
shared lock entirely underneath the caller's own shared range cannot be enumerated
without releasing protection. Synchronization always uses `TryLock`; WAL deadman
initialization queries an unowned range. Probe failures also invalidate the handle.

Win32 semantics are documented in Microsoft's
[LockFileEx](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-lockfileex)
and [UnlockFileEx](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-unlockfileex)
references. Windows-specific native-process tests accompany the shared randomized
range model and the full engine storage/concurrency tests.

## WAL mappings and recovery

The SQLite WAL-index layout and byte-range protocol are unchanged: locks at
120–127 and deadman lock at 128. `CreateFileMappingW`/`MapViewOfFile` align view
offsets to **allocation granularity** (64 KiB on the host), while presenting the
requested subspan, including 32 KiB WAL-index regions. Existing views remain
valid when later regions grow the file. Closing the section handle after mapping
is safe because the view retains its section reference; see
[CreateFileMappingW](https://learn.microsoft.com/en-us/windows/win32/api/memoryapi/nf-memoryapi-createfilemappingw).
Publication barriers remain full CPU barriers, separate from disk persistence.

An orphaned section may outlive the process/handle that held its deadman lock.
`IVfsFile.ResetSharedMemory` normally truncates the stale index under the exclusive
deadman lock. Windows handles `ERROR_USER_MAPPED_FILE` by zeroing the first eight
header bytes, matching `winZeroSharedMemory`, so normal WAL recovery rebuilds the
index. The ordinary `Truncate` contract remains strict. Custom forwarding VFS
decorators should forward `ResetSharedMemory` to preserve this platform override.

## Numeric parity and validation boundary

SQLite's percentile interpolation uses `first + (upper-first)*fraction`. The
pinned ARM64 native build fuses the final multiply/add, while the baseline x64
build uses separate operations. PumaDB matches those host arithmetic choices.
Exact-bit native comparisons remain enabled; independent rank-selection tests
use native interpolation of the independently sorted adjacent ranks.

The [Windows development guide](../testing/windows-development.md) records full
engine/parity results, NativeAOT/trimmed execution, benchmark reproduction and
remaining scope. Evidence covers this Windows x64/NTFS host and macOS arm64.
The subsequent [Linux adapter](linux-vfs.md) has separate qualification evidence.
This Windows report does not establish power-loss behavior, network storage, Windows arm64,
all callback/lifetime schedules under trimming, or the full M12 stress/fuzz matrix.
