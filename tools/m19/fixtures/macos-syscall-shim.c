/* Test-only copy of the host POSIX ABI bridge. The production DLL contains no
 * injection branch. This isolated child resolves PumaDB imports to this copy,
 * so EINTR is returned at the real native open boundary and retried by the
 * unmodified host VFS open loop. All other bridge entry points are unchanged. */
#ifdef __linux__
#define _GNU_SOURCE
#define _FILE_OFFSET_BITS 64
#endif
#include <errno.h>
#define pumadb_open m19_original_open
#ifdef __linux__
#include "../../../src/PumaDB/Platform/Native/pumadb_vfs_linux.c"
#else
#include "../../../src/PumaDB/Platform/Native/pumadb_vfs.c"
#endif
#undef pumadb_open

static int active, remaining, visited, hits;

void m19_open_arm(int position) {
    active = position > 0;
    remaining = position;
    visited = hits = 0;
}

int m19_open_visited(void) { return visited; }
int m19_open_hits(void) { return hits; }

int pumadb_open(const char *path, int flags, int mode) {
    if (active) {
        visited++;
        if (--remaining == 0) {
            hits++;
            errno = EINTR;
            return -1;
        }
    }
    return m19_original_open(path, flags, mode);
}
