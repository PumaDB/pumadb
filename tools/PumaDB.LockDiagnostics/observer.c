/* Isolated attribution helper. Never replaces the frozen native timing shim. */
#include "../native/vfs-benchmark.c"
#include <libproc.h>
#include <sys/proc_info.h>

static const sqlite3_io_methods *observed_io;
static sqlite3_uint64 observed_locks, observed_unlocks;

static int counted_lock(sqlite3_file *file, int kind){
  observed_locks++;
  return observed_io->xLock(file, kind);
}
static int counted_unlock(sqlite3_file *file, int kind){
  observed_unlocks++;
  return observed_io->xUnlock(file, kind);
}

int m17_counted_run(void *handle, int mode, unsigned count,
                    sqlite3_uint64 *checksum, sqlite3_uint64 *locks,
                    sqlite3_uint64 *unlocks){
  PumaVfsFixture *p = handle;
  const sqlite3_io_methods *file_io = p->file->pMethods;
  const sqlite3_io_methods *peer_io = p->peer->pMethods;
  if(file_io != peer_io) return SQLITE_MISUSE;
  sqlite3_io_methods wrapper = *file_io;
  observed_io = file_io;
  observed_locks = observed_unlocks = 0;
  wrapper.xLock = counted_lock;
  wrapper.xUnlock = counted_unlock;
  p->file->pMethods = p->peer->pMethods = &wrapper;
  int rc = pumadb_vfs_run(handle, mode, count, checksum);
  p->file->pMethods = file_io;
  p->peer->pMethods = peer_io;
  *locks = observed_locks;
  *unlocks = observed_unlocks;
  return rc;
}

int m17_kernel_syscalls(int pid, unsigned *unix_calls, unsigned *mach_calls){
  struct proc_taskinfo info;
  int size = proc_pidinfo(pid, PROC_PIDTASKINFO, 0, &info, sizeof(info));
  if(size != sizeof(info)) return -1;
  *unix_calls = (unsigned)info.pti_syscalls_unix;
  *mach_calls = (unsigned)info.pti_syscalls_mach;
  return 0;
}
