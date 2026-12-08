/* Fixed Linux ABI bridge: no SQLite code or database policy. Use the target's
 * stat/flock definitions rather than embedding x64 layouts in managed code. */
#define _GNU_SOURCE
#define _FILE_OFFSET_BITS 64
#include <errno.h>
#include <fcntl.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <unistd.h>

struct puma_stat { uint64_t device, inode; int64_t size; uint32_t mode; };
struct puma_lock { int64_t start, length; int32_t pid; int16_t type, whence; };
_Static_assert(sizeof(off_t) == 8, "64-bit file offsets required");
_Static_assert(sizeof(struct puma_stat) == 32, "managed stat ABI");
_Static_assert(sizeof(struct puma_lock) == 24, "managed lock ABI");

int pumadb_open(const char *path, int flags, int mode) {
    return open(path, flags, (mode_t)mode);
}

int pumadb_fstat(int fd, struct puma_stat *result) {
    struct stat info;
    int rc;
    do { rc = fstat(fd, &info); } while (rc != 0 && errno == EINTR);
    if (rc == 0) {
        result->device = info.st_dev;
        result->inode = info.st_ino;
        result->size = info.st_size;
        result->mode = info.st_mode;
    }
    return rc;
}

int pumadb_path_identity(const char *path, uint64_t *device, uint64_t *inode) {
    /* Opening and closing the pathname would release existing process locks. */
    struct stat info;
    int rc = stat(path, &info);
    if (rc == 0) { *device = info.st_dev; *inode = info.st_ino; }
    return rc;
}

int pumadb_getpath(int fd, char *path, size_t capacity) {
    char link[64];
    snprintf(link, sizeof(link), "/proc/self/fd/%d", fd);
    ssize_t count;
    do { count = readlink(link, path, capacity); } while (count < 0 && errno == EINTR);
    if (count < 0) return -1;
    if ((size_t)count >= capacity) { errno = ENAMETOOLONG; return -1; }
    path[count] = 0;
    return 0;
}

int pumadb_realpath(const char *path, char *result, size_t capacity) {
    /* Fallback for a restricted namespace without /proc. realpath uses path
     * metadata/readlink operations and does not close a database descriptor. */
    char *resolved = realpath(path, NULL);
    if (resolved == NULL) return -1;
    size_t count = strlen(resolved);
    if (count >= capacity) { free(resolved); errno = ENAMETOOLONG; return -1; }
    memcpy(result, resolved, count + 1);
    free(resolved);
    return 0;
}

int pumadb_fcntl_lock(int fd, int command, struct puma_lock *value) {
    /* Stable bridge kinds: 1=shared, 2=unlocked, 3=exclusive. Commands: 0=query,
     * 1=set. These are not Linux ABI constants. Keep process-owned F_SETLK
     * semantics for interoperability with SQLite's unix-posix VFS. */
    if ((command != 0 && command != 1) || value->type < 1 || value->type > 3 || value->whence != 0) {
        errno = EINVAL;
        return -1;
    }
    struct flock lock = {0};
    lock.l_start = value->start;
    lock.l_len = value->length;
    lock.l_whence = SEEK_SET;
    lock.l_type = value->type == 1 ? F_RDLCK : value->type == 2 ? F_UNLCK : F_WRLCK;
    int rc = fcntl(fd, command == 0 ? F_GETLK : F_SETLK, &lock);
    if (rc == 0 && command == 0) {
        value->type = lock.l_type == F_RDLCK ? 1 : lock.l_type == F_UNLCK ? 2 : 3;
        value->start = lock.l_start;
        value->length = lock.l_len;
        value->pid = lock.l_pid;
        value->whence = lock.l_whence;
    }
    return rc;
}
