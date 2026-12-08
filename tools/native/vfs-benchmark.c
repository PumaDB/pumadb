/* Test-only batches through the pinned SQLite unix-posix VFS methods. */
#include "../../vendor/sqlite/amalgamation/sqlite3.c"

typedef struct PumaVfsFixture {
  sqlite3_file *file;
  sqlite3_file *peer;
  char *path;
} PumaVfsFixture;

static void fixture_page(unsigned char *page, int index){
  for(int j=0;j<4096;j++) page[j]=(unsigned char)(j*17+index*31);
}

void *pumadb_vfs_open(const char *path, int *result){
  *result=sqlite3_initialize();
  if(*result!=SQLITE_OK) return 0;
  sqlite3_vfs *vfs=sqlite3_vfs_find(
#ifdef _WIN32
    "win32"
#elif defined(__APPLE__)
    "unix-posix"
#else
    "unix" /* Linux's default registration already uses posixIoFinder. */
#endif
  );
  if(!vfs){ *result=SQLITE_NOTFOUND; return 0; }
  PumaVfsFixture *p=sqlite3_malloc64(sizeof(*p));
  if(!p){ *result=SQLITE_NOMEM; return 0; }
  memset(p,0,sizeof(*p));
  p->file=sqlite3_malloc64(vfs->szOsFile);
  p->peer=sqlite3_malloc64(vfs->szOsFile);
  if(p->file) memset(p->file,0,vfs->szOsFile);
  if(p->peer) memset(p->peer,0,vfs->szOsFile);
  p->path=sqlite3_malloc64(strlen(path)+4);
  if(!p->file || !p->peer || !p->path){ *result=SQLITE_NOMEM; goto fail; }
  memset(p->path,0,strlen(path)+4); memcpy(p->path,path,strlen(path));
  int flags=SQLITE_OPEN_READWRITE|SQLITE_OPEN_CREATE|SQLITE_OPEN_MAIN_DB;
  *result=vfs->xOpen(vfs,p->path,p->file,flags,0);
  if(*result!=SQLITE_OK) goto fail;
  *result=vfs->xOpen(vfs,p->path,p->peer,flags,0);
  if(*result!=SQLITE_OK) goto fail;
  *result=p->file->pMethods->xTruncate(p->file,16*4096);
  for(int i=0;i<16 && *result==SQLITE_OK;i++){
    unsigned char page[4096]; fixture_page(page,i);
    *result=p->file->pMethods->xWrite(p->file,page,4096,(sqlite3_int64)i*4096);
  }
  if(*result==SQLITE_OK) return p;
fail:
  if(p->peer && p->peer->pMethods) p->peer->pMethods->xClose(p->peer);
  if(p->file && p->file->pMethods) p->file->pMethods->xClose(p->file);
  sqlite3_free(p->peer); sqlite3_free(p->file); sqlite3_free(p->path); sqlite3_free(p);
  return 0;
}

int pumadb_vfs_hold(void *handle, int held){
  PumaVfsFixture *p=handle;
  return held ? p->file->pMethods->xLock(p->file,SQLITE_LOCK_SHARED)
              : p->file->pMethods->xUnlock(p->file,SQLITE_LOCK_NONE);
}

int pumadb_vfs_run(void *handle, int mode, unsigned count, sqlite3_uint64 *checksum){
  PumaVfsFixture *p=handle;
  sqlite3_file *file=p->file;
  const sqlite3_io_methods *io=file->pMethods;
  unsigned char page[4096]; fixture_page(page,0);
  sqlite3_uint64 sum=0;
  int rc=SQLITE_OK;
  for(unsigned i=0;i<count && rc==SQLITE_OK;i++){
    switch(mode){
      case 0:
        rc=io->xRead(file,page,4096,(sqlite3_int64)(i&15)*4096);
        sum+=page[(i*17)&4095]; break;
      case 1:
        rc=io->xWrite(file,page,4096,(sqlite3_int64)(i&15)*4096);
        sum+=page[(i*17)&4095]; break;
      case 2: {
        sqlite3_int64 length=0; rc=io->xFileSize(file,&length); sum+=length; break;
      }
      case 3:
        rc=io->xLock(file,SQLITE_LOCK_SHARED);
        if(rc==SQLITE_OK) rc=io->xUnlock(file,SQLITE_LOCK_NONE);
        sum++; break;
      case 4:
        rc=io->xLock(file,SQLITE_LOCK_SHARED); sum++; break;
      case 5:
        rc=p->peer->pMethods->xLock(p->peer,SQLITE_LOCK_SHARED);
        if(rc==SQLITE_OK) rc=p->peer->pMethods->xUnlock(p->peer,SQLITE_LOCK_NONE);
        sum++; break;
      case 6: {
        int moved=-1; rc=io->xFileControl(file,SQLITE_FCNTL_HAS_MOVED,&moved);
        if(moved) rc=SQLITE_ERROR; sum++; break;
      }
      default: rc=SQLITE_MISUSE; break;
    }
  }
  *checksum=sum;
  return rc;
}

int pumadb_vfs_verify(void *handle, int written){
  PumaVfsFixture *p=handle;
  unsigned char actual[4096], expected[4096];
  for(int i=0;i<16;i++){
    fixture_page(expected,written?0:i);
    int rc=p->file->pMethods->xRead(p->file,actual,4096,(sqlite3_int64)i*4096);
    if(rc!=SQLITE_OK) return rc;
    if(memcmp(actual,expected,4096)) return SQLITE_CORRUPT;
  }
  return SQLITE_OK;
}

int pumadb_vfs_close(void *handle){
  PumaVfsFixture *p=handle;
  int peer=p->peer->pMethods->xClose(p->peer);
  int file=p->file->pMethods->xClose(p->file);
  sqlite3_free(p->peer); sqlite3_free(p->file); sqlite3_free(p->path); sqlite3_free(p);
  return peer==SQLITE_OK ? file : peer;
}
