/* Benchmark-only broader workloads. The diagnostic companion includes the
** unchanged pager-benchmark.c and provides the conservative psow=0 opener. */
#include "pager-investigation.c"

int pumadb_workload_fixture(const char *path, unsigned tables, unsigned *roots){
  sqlite3 *db = pumadb_pager_open(path, 1);
  if(!db) return SQLITE_CANTOPEN;
  int rc = sqlite3_exec(db, "BEGIN", 0, 0, 0);
  for(unsigned i=0; i<tables && rc==SQLITE_OK; i++){
    char sql[128];
    sqlite3_snprintf(sizeof(sql), sql, "CREATE TABLE page_%03u(value)", i);
    rc = sqlite3_exec(db, sql, 0, 0, 0);
  }
  if(rc==SQLITE_OK) rc = sqlite3_exec(db, "COMMIT", 0, 0, 0);
  sqlite3_stmt *statement = 0;
  if(rc==SQLITE_OK) rc = sqlite3_prepare_v2(db,
    "SELECT rootpage FROM sqlite_schema WHERE type='table' ORDER BY name", -1, &statement, 0);
  unsigned count=0;
  if(rc==SQLITE_OK){
    while((rc=sqlite3_step(statement))==SQLITE_ROW && count<tables)
      roots[count++]=(unsigned)sqlite3_column_int(statement, 0);
    rc = rc==SQLITE_DONE && count==tables ? SQLITE_OK : SQLITE_ERROR;
  }
  sqlite3_finalize(statement);
  if(rc==SQLITE_OK) rc=pumadb_pager_checkpoint(db);
  int closed=sqlite3_close(db);
  return rc==SQLITE_OK ? closed : rc;
}

void *pumadb_workload_open(const char *path, int synchronous, int psow, unsigned cache){
  sqlite3 *db = psow<0 ? pumadb_pager_open(path, synchronous) : pumadb_pager_open_psow(path, synchronous, psow);
  if(db){
    char sql[64];
    sqlite3_snprintf(sizeof(sql), sql, "PRAGMA cache_size=%u", cache);
    if(sqlite3_exec(db, sql, 0, 0, 0)!=SQLITE_OK){ sqlite3_close(db); return 0; }
  }
  return db;
}

sqlite3_uint64 pumadb_workload_reads(void *handle, const unsigned *roots, unsigned pages, unsigned count){
  sqlite3 *db=handle;
  Btree *tree=db->aDb[0].pBt;
  Pager *pager=sqlite3BtreePager(tree);
  sqlite3_uint64 sum=0;
  int rc=SQLITE_OK;
  sqlite3_mutex_enter(db->mutex);
  sqlite3BtreeEnter(tree);
  for(unsigned i=0; i<count && rc==SQLITE_OK; i++){
    DbPage *page=0;
    rc=sqlite3PagerGet(pager, roots[i%pages], &page, 0);
    if(rc==SQLITE_OK) sum+=sqlite3Get4byte((u8*)sqlite3PagerGetData(page)+100);
    sqlite3PagerUnref(page);
  }
  sqlite3BtreeLeave(tree);
  sqlite3_mutex_leave(db->mutex);
  return rc==SQLITE_OK ? sum : UINT64_MAX;
}

int pumadb_workload_commits(void *handle, const unsigned *roots, unsigned pages, unsigned count){
  sqlite3 *db=handle;
  Btree *tree=db->aDb[0].pBt;
  Pager *pager=sqlite3BtreePager(tree);
  int rc=SQLITE_OK;
  sqlite3_mutex_enter(db->mutex);
  sqlite3BtreeEnter(tree);
  for(unsigned i=0; i<count && rc==SQLITE_OK; i++){
    rc=sqlite3BtreeBeginTrans(tree, 1, 0);
    for(unsigned j=0; j<pages && rc==SQLITE_OK; j++){
      DbPage *page=0;
      rc=sqlite3PagerGet(pager, roots[j], &page, 0);
      if(rc==SQLITE_OK) rc=sqlite3PagerWrite(page);
      /* All fixture roots are empty table leaves. Byte 100 is unused space,
      ** well past the eight-byte leaf header and before any cell content. */
      if(rc==SQLITE_OK) sqlite3Put4byte((u8*)sqlite3PagerGetData(page)+100, i+1);
      sqlite3PagerUnref(page);
    }
    if(rc==SQLITE_OK) rc=sqlite3BtreeCommit(tree);
    else sqlite3BtreeRollback(tree, SQLITE_OK, 0);
  }
  sqlite3BtreeLeave(tree);
  sqlite3_mutex_leave(db->mutex);
  return rc;
}

int pumadb_workload_verify(const char *path, const unsigned *roots, unsigned tables, unsigned updated, unsigned expected){
  sqlite3 *db=pumadb_pager_open(path, 1);
  if(!db) return SQLITE_CANTOPEN;
  sqlite3_stmt *statement=0;
  int rc=sqlite3_prepare_v2(db, "PRAGMA integrity_check", -1, &statement, 0);
  if(rc==SQLITE_OK){
    rc=sqlite3_step(statement);
    rc=rc==SQLITE_ROW && strcmp((const char*)sqlite3_column_text(statement, 0), "ok")==0 ? SQLITE_OK : SQLITE_CORRUPT;
  }
  sqlite3_finalize(statement);
  if(rc==SQLITE_OK) rc=pumadb_pager_begin_read(db);
  for(unsigned i=0; i<tables && rc==SQLITE_OK; i++){
    sqlite3_uint64 value=pumadb_workload_reads(db, roots+i, 1, 1);
    if(value!=(i<updated ? expected : 0)) rc=SQLITE_MISMATCH;
  }
  int ended=pumadb_pager_end_read(db);
  int closed=pumadb_pager_close(db);
  return rc ? rc : ended ? ended : closed;
}

/* Separate latency diagnostic: one complete transaction per clock interval,
** including the ordinary db/Btree mutex boundaries, with no interop per sample. */
int pumadb_workload_latencies(void *handle, const unsigned *roots, unsigned pages, unsigned count, double *milliseconds){
  for(unsigned i=0; i<count; i++){
    struct timespec start, finish;
    if(clock_gettime(CLOCK_MONOTONIC, &start)!=0) return SQLITE_ERROR;
    int rc=pumadb_workload_commits(handle, roots, pages, 1);
    if(clock_gettime(CLOCK_MONOTONIC, &finish)!=0) return SQLITE_ERROR;
    if(rc!=SQLITE_OK) return rc;
    milliseconds[i]=(finish.tv_sec-start.tv_sec)*1000.0 + (finish.tv_nsec-start.tv_nsec)/1000000.0;
  }
  return SQLITE_OK;
}
