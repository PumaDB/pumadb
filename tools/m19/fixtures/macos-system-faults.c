/* Isolated sysfault.test controller. Only PumaDB's imports resolve here;
 * the runtime, Tcl oracle and production ABI bridge are never interposed.
 * Match test_syscall.c's countdown/persistence and close-before-error rule. */
#ifdef __linux__
#define _GNU_SOURCE
#define _FILE_OFFSET_BITS 64
#define M19_SYMBOL(name) __asm(name)
#else
#define M19_SYMBOL(name) __asm("_" name)
#endif
#include <errno.h>
#include <dlfcn.h>
#include <sys/mman.h>
#include <sys/uio.h>
#include <unistd.h>
#define pumadb_open m19_real_open
#define pumadb_fcntl_lock m19_real_lock
#ifdef __linux__
#define pumadb_fstat m19_real_fixed_fstat
#include "../../../src/PumaDB/Platform/Native/pumadb_vfs_linux.c"
#undef pumadb_fstat
#else
#include "../../../src/PumaDB/Platform/Native/pumadb_vfs.c"
#endif
#undef pumadb_open
#undef pumadb_fcntl_lock

enum { OPEN, CLOSE, FSTAT, TRUNCATE, LOCK, READ, WRITE, MAP, CALLS };
static int selected, active, remaining, persistent, visited, hits, all_locks;
static int errors[CALLS], calls[CALLS], failures[CALLS];

void m19_system_reset(int mask) {
    selected = mask;
    active = visited = hits = all_locks = 0;
    for (int i = 0; i < CALLS; i++) {
        errors[i] = i == OPEN || i == LOCK ? EACCES : i == TRUNCATE ? EIO : 0;
        calls[i] = failures[i] = 0;
    }
}
void m19_system_errno(int operation, int error) { errors[operation] = error; }
int m19_system_errno_value(int operation) { return errors[operation]; }
void m19_system_lock_scope(int all) { all_locks = all; }
void m19_system_arm(int position, int repeat) {
    remaining = position; persistent = repeat; active = position > 0;
    visited = hits = 0;
    for (int i = 0; i < CALLS; i++) calls[i] = failures[i] = 0;
}
void m19_system_stop(void) { active = 0; }
int m19_system_count(int operation, int failed) {
    if (operation < 0) return failed ? hits : visited;
    return failed ? failures[operation] : calls[operation];
}
static int fail(int operation) {
    if (!active || !(selected & (1 << operation))) return 0;
    visited++; calls[operation]++;
    if (--remaining == 0 || (persistent && hits)) {
        hits++; failures[operation]++; errno = errors[operation];
        return 1;
    }
    return 0;
}
int pumadb_open(const char *path, int flags, int mode) {
    return fail(OPEN) ? -1 : m19_real_open(path, flags, mode);
}
#ifdef __linux__
int pumadb_fstat(int fd, struct puma_stat *value) {
    return fail(FSTAT) ? -1 : m19_real_fixed_fstat(fd, value);
}
int pumadb_fcntl_lock(int fd, int command, struct puma_lock *lock) {
    return (all_locks || lock->start >= 0x40000000) && fail(LOCK) ? -1 : m19_real_lock(fd, command, lock);
}
#else
int pumadb_fcntl_lock(int fd, int command, struct flock *lock) {
    /* sysfault-1.3 runs its native body before entering WAL: only main-file
     * locking is injected there. Preserve those boundaries in the WAL port;
     * shared-memory retry/protocol tests have their own storage owners. */
    return (all_locks || lock->l_start >= 0x40000000) && fail(LOCK) ? -1 : m19_real_lock(fd, command, lock);
}

#endif

/* Explicit symbol aliases avoid Darwin header redirects such as
 * fstat$INODE64; the managed imports request the names below exactly. */
int m19_close(int fd) M19_SYMBOL("close");
int m19_close(int fd) {
    int injected = fail(CLOSE);
    int rc = ((int (*)(int))dlsym(RTLD_NEXT, "close"))(fd);
    if (injected) { errno = errors[CLOSE]; return -1; }
    return rc;
}
int m19_fstat(int fd, struct stat *value) M19_SYMBOL("fstat");
int m19_fstat(int fd, struct stat *value) {
    if (fail(FSTAT)) return -1;
    return ((int (*)(int, struct stat *))dlsym(RTLD_NEXT, "fstat"))(fd, value);
}
int m19_fchmod(int fd, mode_t mode) M19_SYMBOL("fchmod");
int m19_fchmod(int fd, mode_t mode) {
    return ((int (*)(int, mode_t))dlsym(RTLD_NEXT, "fchmod"))(fd, mode);
}
ssize_t m19_pread(int fd, void *data, size_t count, off_t offset) M19_SYMBOL("pread");
ssize_t m19_pread(int fd, void *data, size_t count, off_t offset) {
    if (fail(READ)) return -1;
    return ((ssize_t (*)(int, void *, size_t, off_t))dlsym(RTLD_NEXT, "pread"))(fd, data, count, offset);
}
ssize_t m19_pwrite(int fd, const void *data, size_t count, off_t offset) M19_SYMBOL("pwrite");
ssize_t m19_pwrite(int fd, const void *data, size_t count, off_t offset) {
    if (fail(WRITE)) return -1;
    return ((ssize_t (*)(int, const void *, size_t, off_t))dlsym(RTLD_NEXT, "pwrite"))(fd, data, count, offset);
}
ssize_t m19_pwritev(int fd, const struct iovec *vectors, int count, off_t offset) M19_SYMBOL("pwritev");
ssize_t m19_pwritev(int fd, const struct iovec *vectors, int count, off_t offset) {
    if (fail(WRITE)) return -1;
    return ((ssize_t (*)(int, const struct iovec *, int, off_t))dlsym(RTLD_NEXT, "pwritev"))(fd, vectors, count, offset);
}
int m19_ftruncate(int fd, off_t length) M19_SYMBOL("ftruncate");
int m19_ftruncate(int fd, off_t length) {
    if (fail(TRUNCATE)) return -1;
    return ((int (*)(int, off_t))dlsym(RTLD_NEXT, "ftruncate"))(fd, length);
}
int m19_fsync(int fd) M19_SYMBOL("fsync");
int m19_fsync(int fd) { return ((int (*)(int))dlsym(RTLD_NEXT, "fsync"))(fd); }
int m19_unlink(const char *path) M19_SYMBOL("unlink");
int m19_unlink(const char *path) { return ((int (*)(const char *))dlsym(RTLD_NEXT, "unlink"))(path); }
int m19_access(const char *path, int mode) M19_SYMBOL("access");
int m19_access(const char *path, int mode) { return ((int (*)(const char *, int))dlsym(RTLD_NEXT, "access"))(path, mode); }
void *m19_mmap(void *address, size_t size, int protection, int flags, int fd, off_t offset) M19_SYMBOL("mmap");
void *m19_mmap(void *address, size_t size, int protection, int flags, int fd, off_t offset) {
    if (fail(MAP)) return MAP_FAILED;
    return ((void *(*)(void *, size_t, int, int, int, off_t))dlsym(RTLD_NEXT, "mmap"))(address, size, protection, flags, fd, offset);
}
int m19_munmap(void *address, size_t size) M19_SYMBOL("munmap");
int m19_munmap(void *address, size_t size) { return ((int (*)(void *, size_t))dlsym(RTLD_NEXT, "munmap"))(address, size); }

#ifdef __linux__
int m19_fdatasync(int fd) M19_SYMBOL("fdatasync");
int m19_fdatasync(int fd) { return ((int (*)(int))dlsym(RTLD_NEXT, "fdatasync"))(fd); }
#endif
