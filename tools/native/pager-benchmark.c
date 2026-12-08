/* Test/benchmark-only access to the pinned native pager. Never linked to PumaDB. */
#include "../../vendor/sqlite/amalgamation/sqlite3.c"

void *pumadb_pager_open(const char *path, int synchronous){
  sqlite3 *db = 0;
  if(sqlite3_open(path, &db)!=SQLITE_OK) return 0;
  const char *sql = synchronous==2
    ? "PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL; PRAGMA wal_autocheckpoint=0; PRAGMA cache_size=128; PRAGMA mmap_size=0;"
    : "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA wal_autocheckpoint=0; PRAGMA cache_size=128; PRAGMA mmap_size=0;";
  if(sqlite3_exec(db, sql, 0, 0, 0)!=SQLITE_OK){ sqlite3_close(db); return 0; }
  return db;
}

int pumadb_pager_commits(void *handle, unsigned count){
  sqlite3 *db = handle;
  Btree *tree = db->aDb[0].pBt;
  Pager *pager = sqlite3BtreePager(tree);
  int rc=SQLITE_OK;
  sqlite3_mutex_enter(db->mutex);
  sqlite3BtreeEnter(tree);
  for(unsigned i=0; i<count && rc==SQLITE_OK; ++i){
    DbPage *page=0;
    rc=sqlite3BtreeBeginTrans(tree, 1, 0);
    if(rc==SQLITE_OK) rc=sqlite3PagerGet(pager, 1, &page, 0);
    if(rc==SQLITE_OK) rc=sqlite3PagerWrite(page);
    if(rc==SQLITE_OK) sqlite3Put4byte((u8*)sqlite3PagerGetData(page)+60, i+1);
    sqlite3PagerUnref(page);
    if(rc==SQLITE_OK) rc=sqlite3BtreeCommit(tree);
    else sqlite3BtreeRollback(tree, SQLITE_OK, 0);
  }
  sqlite3BtreeLeave(tree);
  sqlite3_mutex_leave(db->mutex);
  return rc;
}

sqlite3_uint64 pumadb_pager_reads(void *handle, unsigned count){
  sqlite3 *db=handle;
  Btree *tree=db->aDb[0].pBt;
  Pager *pager=sqlite3BtreePager(tree);
  sqlite3_uint64 sum=0;
  sqlite3_mutex_enter(db->mutex);
  sqlite3BtreeEnter(tree);
  int owned=sqlite3BtreeTxnState(tree)==SQLITE_TXN_NONE;
  int rc=owned ? sqlite3BtreeBeginTrans(tree, 0, 0) : SQLITE_OK;
  for(unsigned i=0; i<count && rc==SQLITE_OK; ++i){
    DbPage *page=0;
    rc=sqlite3PagerGet(pager, 1, &page, 0);
    if(rc==SQLITE_OK) sum+=sqlite3Get4byte((u8*)sqlite3PagerGetData(page)+60);
    sqlite3PagerUnref(page);
  }
  if(owned) sqlite3BtreeCommit(tree);
  sqlite3BtreeLeave(tree);
  sqlite3_mutex_leave(db->mutex);
  return rc==SQLITE_OK ? sum : UINT64_MAX;
}

int pumadb_pager_begin_read(void *handle){
  sqlite3 *db=handle;
  Btree *tree=db->aDb[0].pBt;
  sqlite3_mutex_enter(db->mutex);
  sqlite3BtreeEnter(tree);
  int rc=sqlite3BtreeBeginTrans(tree, 0, 0);
  DbPage *page=0;
  if(rc==SQLITE_OK) rc=sqlite3PagerGet(sqlite3BtreePager(tree),1,&page,0);
  sqlite3PagerUnref(page);
  sqlite3BtreeLeave(tree);
  sqlite3_mutex_leave(db->mutex);
  return rc;
}
int pumadb_pager_end_read(void *handle){
  sqlite3 *db=handle;
  Btree *tree=db->aDb[0].pBt;
  sqlite3_mutex_enter(db->mutex);
  sqlite3BtreeEnter(tree);
  int rc=sqlite3BtreeCommit(tree);
  sqlite3BtreeLeave(tree);
  sqlite3_mutex_leave(db->mutex);
  return rc;
}

int pumadb_pager_checkpoint(void *handle){
  return sqlite3_wal_checkpoint_v2((sqlite3*)handle, 0, SQLITE_CHECKPOINT_TRUNCATE, 0, 0);
}
int pumadb_pager_close(void *handle){ return sqlite3_close((sqlite3*)handle); }

/* Establish one unchanged statement savepoint outside the measured batch. */
int pumadb_pager_begin_unchanged_savepoint(void *handle){
  sqlite3 *db=handle;
  Btree *tree=db->aDb[0].pBt;
  sqlite3_mutex_enter(db->mutex);
  sqlite3BtreeEnter(tree);
  int rc=sqlite3BtreeBeginTrans(tree,1,0);
  if(rc==SQLITE_OK) rc=sqlite3BtreeBeginStmt(tree,1);
  sqlite3BtreeLeave(tree);
  sqlite3_mutex_leave(db->mutex);
  return rc;
}

int pumadb_pager_unchanged_savepoint_rollbacks(void *handle, unsigned count){
  sqlite3 *db=handle;
  Btree *tree=db->aDb[0].pBt;
  sqlite3_mutex_enter(db->mutex);
  sqlite3BtreeEnter(tree);
  int rc=sqlite3BtreeTxnState(tree)==SQLITE_TXN_WRITE ? SQLITE_OK : SQLITE_MISUSE;
  for(unsigned i=0;i<count && rc==SQLITE_OK;i++)
    rc=sqlite3BtreeSavepoint(tree,SAVEPOINT_ROLLBACK,0);
  sqlite3BtreeLeave(tree);
  sqlite3_mutex_leave(db->mutex);
  return rc;
}

int pumadb_pager_end_unchanged_savepoint(void *handle){
  sqlite3 *db=handle;
  Btree *tree=db->aDb[0].pBt;
  sqlite3_mutex_enter(db->mutex);
  sqlite3BtreeEnter(tree);
  int rc=sqlite3BtreeRollback(tree,SQLITE_OK,0);
  sqlite3BtreeLeave(tree);
  sqlite3_mutex_leave(db->mutex);
  return rc;
}
