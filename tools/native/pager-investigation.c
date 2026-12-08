/* Diagnostic-only companion. Includes the unchanged baseline pager benchmark. */
#include "pager-benchmark.c"

/* Set the main-file device contract when the VFS first opens the file.
** wal.c copies POWERSAFE_OVERWRITE from the database VFS when opening the WAL.
** This deliberately changes only the diagnostic reference, not production code
** or the published default-native baseline. */
void *pumadb_pager_open_psow(const char *path, int synchronous, int psow){
  static const char hex[] = "0123456789ABCDEF";
  sqlite3 *db = 0;
  sqlite3_uint64 size = (sqlite3_uint64)strlen(path);
  char *uri = sqlite3_malloc64(size*3+32);
  if(!uri) return 0;
  memcpy(uri, "file:", 5);
  char *next = uri+5;
  for(const unsigned char *p=(const unsigned char*)path; *p; ++p){
    unsigned char c = *p;
    if((c>='A' && c<='Z') || (c>='a' && c<='z') || (c>='0' && c<='9')
        || c=='/' || c=='-' || c=='_' || c=='.' || c=='~'){
      *next++ = (char)c;
    }else{
      *next++ = '%'; *next++ = hex[c>>4]; *next++ = hex[c&15];
    }
  }
  memcpy(next, psow ? "?psow=1" : "?psow=0", 8);
  int rc = sqlite3_open_v2(uri, &db,
      SQLITE_OPEN_READWRITE|SQLITE_OPEN_CREATE|SQLITE_OPEN_URI, 0);
  sqlite3_free(uri);
  if(rc!=SQLITE_OK){
    if(db) sqlite3_close(db);
    return 0;
  }
  const char *sql = synchronous==2
    ? "PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL; PRAGMA wal_autocheckpoint=0; PRAGMA cache_size=128; PRAGMA mmap_size=0;"
    : "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA wal_autocheckpoint=0; PRAGMA cache_size=128; PRAGMA mmap_size=0;";
  if(sqlite3_exec(db, sql, 0, 0, 0)!=SQLITE_OK){
    sqlite3_close(db);
    return 0;
  }
  return db;
}

int pumadb_pager_database_device_characteristics(void *handle){
  sqlite3 *db = handle;
  Pager *pager = sqlite3BtreePager(db->aDb[0].pBt);
  return sqlite3OsDeviceCharacteristics(pager->fd);
}

int pumadb_pager_wal_device_characteristics(void *handle){
  sqlite3 *db = handle;
  Pager *pager = sqlite3BtreePager(db->aDb[0].pBt);
  return pager->pWal ? sqlite3OsDeviceCharacteristics(pager->pWal->pWalFd) : -1;
}

int pumadb_pager_wal_sector_size(void *handle){
  sqlite3 *db = handle;
  Pager *pager = sqlite3BtreePager(db->aDb[0].pBt);
  return pager->pWal ? sqlite3SectorSize(pager->pWal->pWalFd) : -1;
}

int pumadb_pager_wal_padding_enabled(void *handle){
  sqlite3 *db = handle;
  Pager *pager = sqlite3BtreePager(db->aDb[0].pBt);
  return pager->pWal ? pager->pWal->padToSectorBoundary : -1;
}

int pumadb_pager_wal_header_sync_enabled(void *handle){
  sqlite3 *db = handle;
  Pager *pager = sqlite3BtreePager(db->aDb[0].pBt);
  return pager->pWal ? pager->pWal->syncHeader : -1;
}
