/* Thin Darwin ABI bridge. open/fcntl are variadic: Apple arm64 passes their
 * variadic arguments on the stack, unlike a fixed-signature managed import.
 * No SQLite code or database behavior belongs in this library. */
#include <fcntl.h>
#include <sys/types.h>
#include <sys/stat.h>
#include <stdint.h>

int pumadb_open(const char *path, int flags, int mode) {
    return open(path, flags, (mode_t)mode);
}

int pumadb_fcntl_lock(int fd, int command, struct flock *lock) {
    return fcntl(fd, command, lock);
}

int pumadb_fullfsync(int fd) {
    return fcntl(fd, F_FULLFSYNC);
}

int pumadb_getpath(int fd, char *path) {
    return fcntl(fd, F_GETPATH, path);
}

/* stat by pathname does not open/close a descriptor, which would drop this
 * process's POSIX locks if the path still names an already locked inode. */
int pumadb_path_identity(const char *path, int *device, uint64_t *inode) {
    struct stat info;
    int rc = stat(path, &info);
    if (rc == 0) {
        *device = info.st_dev;
        *inode = info.st_ino;
    }
    return rc;
}
