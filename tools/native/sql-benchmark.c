/* Test-only C batch harness. The engine under test is the unmodified pinned amalgamation.
** Never linked from the production managed library. */
#include "../../vendor/sqlite/amalgamation/sqlite3.c"

typedef struct PumaSqlBench { sqlite3 *db; sqlite3_stmt *lookup; sqlite3_stmt *insert; } PumaSqlBench;
void *pumadb_sql_open(const char *path,int mode){
  PumaSqlBench *h=sqlite3_malloc64(sizeof(*h));
  if(!h) return 0;
  memset(h,0,sizeof(*h));
  int rc=sqlite3_open(path,&h->db);
  if(rc==SQLITE_OK) rc=sqlite3_db_config(h->db,SQLITE_DBCONFIG_DQS_DML,0,0);
  if(rc==SQLITE_OK) rc=sqlite3_db_config(h->db,SQLITE_DBCONFIG_DQS_DDL,0,0);
  if(rc==SQLITE_OK) rc=sqlite3_db_config(h->db,SQLITE_DBCONFIG_NO_CKPT_ON_CLOSE,1,0);
  const char *sql=mode==2?
    "PRAGMA journal_mode=WAL;PRAGMA synchronous=FULL;PRAGMA wal_autocheckpoint=0;PRAGMA cache_size=128;PRAGMA mmap_size=0;":
    "PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;PRAGMA wal_autocheckpoint=0;PRAGMA cache_size=128;PRAGMA mmap_size=0;";
  if(rc==SQLITE_OK) rc=sqlite3_exec(h->db,sql,0,0,0);
  if(rc==SQLITE_OK) return h;
  if(h->db) sqlite3_close(h->db);
  sqlite3_free(h);return 0;
}
int pumadb_sql_close(void *handle){
  PumaSqlBench *h=handle;
  int a=sqlite3_finalize(h->lookup),b=sqlite3_finalize(h->insert),c=sqlite3_close(h->db);
  sqlite3_free(h);return a?a:b?b:c;
}
const char *pumadb_sql_error(void *handle){return sqlite3_errmsg(((PumaSqlBench*)handle)->db);}
int pumadb_sql_exec(void *handle,const char *sql){return sqlite3_exec(((PumaSqlBench*)handle)->db,sql,0,0,0);}
int pumadb_sql_prepare_workload(void *handle,int lookup){
  PumaSqlBench *h=handle;
  return sqlite3_prepare_v2(h->db,lookup?"SELECT value FROM t WHERE id=?1":"INSERT INTO t(id,value) VALUES(?1,?2)",-1,lookup?&h->lookup:&h->insert,0);
}
int pumadb_sql_lookup(void *handle,int count,int rows,sqlite3_int64 *checksum){
  PumaSqlBench *h=handle;int rc=SQLITE_OK;sqlite3_int64 sum=0;
  for(int i=0;i<count && rc==SQLITE_OK;i++){
    rc=sqlite3_bind_int64(h->lookup,1,1+(i*7919)%rows);
    if(rc==SQLITE_OK) rc=sqlite3_step(h->lookup);
    if(rc!=SQLITE_ROW) break;
    sum+=sqlite3_column_int64(h->lookup,0);
    rc=sqlite3_step(h->lookup);
    if(rc!=SQLITE_DONE) break;
    rc=sqlite3_reset(h->lookup);
  }
  *checksum=sum;return rc;
}
int pumadb_sql_insert(void *handle,int count,int batched){
  PumaSqlBench *h=handle;int rc=batched?sqlite3_exec(h->db,"BEGIN",0,0,0):SQLITE_OK;
  for(int i=1;i<=count && rc==SQLITE_OK;i++){
    rc=sqlite3_bind_int64(h->insert,1,i);
    if(rc==SQLITE_OK) rc=sqlite3_bind_int64(h->insert,2,(sqlite3_int64)i*3);
    if(rc==SQLITE_OK) rc=sqlite3_step(h->insert);
    if(rc!=SQLITE_DONE) break;
    rc=sqlite3_reset(h->insert);
  }
  if(batched && rc==SQLITE_OK) rc=sqlite3_exec(h->db,"COMMIT",0,0,0);
  return rc;
}
int pumadb_sql_prepares(void *handle,int count){
  PumaSqlBench *h=handle;int rc=SQLITE_OK;
  for(int i=0;i<count && rc==SQLITE_OK;i++){
    sqlite3_stmt *statement=0;
    rc=sqlite3_prepare_v2(h->db,"SELECT ?1+?2*3",-1,&statement,0);
    if(rc==SQLITE_OK && sqlite3_bind_parameter_count(statement)!=2) rc=SQLITE_ERROR;
    int done=sqlite3_finalize(statement);if(rc==SQLITE_OK) rc=done;
  }
  return rc;
}
int pumadb_sql_verify(void *handle,int count,sqlite3_int64 expected){
  PumaSqlBench *h=handle;sqlite3_stmt *s=0;
  int rc=sqlite3_prepare_v2(h->db,"SELECT count(*),coalesce(sum(value),0) FROM t",-1,&s,0);
  if(rc==SQLITE_OK) rc=sqlite3_step(s);
  if(rc==SQLITE_ROW) rc=sqlite3_column_int64(s,0)==count && sqlite3_column_int64(s,1)==expected?SQLITE_OK:SQLITE_ERROR;
  sqlite3_finalize(s);if(rc!=SQLITE_OK) return rc;
  rc=sqlite3_prepare_v2(h->db,"PRAGMA integrity_check",-1,&s,0);
  if(rc==SQLITE_OK) rc=sqlite3_step(s);
  if(rc==SQLITE_ROW) rc=strcmp((const char*)sqlite3_column_text(s,0),"ok")==0?SQLITE_OK:SQLITE_CORRUPT;
  sqlite3_finalize(s);return rc;
}
int pumadb_sql_fixture(const char *path,int rows){
  PumaSqlBench *h=pumadb_sql_open(path,1);if(!h) return SQLITE_CANTOPEN;
  int rc=sqlite3_exec(h->db,"CREATE TABLE t(id INTEGER PRIMARY KEY,value INTEGER NOT NULL)",0,0,0);
  if(rc==SQLITE_OK) rc=pumadb_sql_prepare_workload(h,0);
  if(rc==SQLITE_OK && rows) rc=pumadb_sql_insert(h,rows,1);
  sqlite3_finalize(h->insert);h->insert=0;
  if(rc==SQLITE_OK) rc=sqlite3_wal_checkpoint_v2(h->db,0,SQLITE_CHECKPOINT_TRUNCATE,0,0);
  int close=pumadb_sql_close(h);return rc?rc:close;
}

#include "prepare-benchmark.c"
#include "execution-benchmark.c"
#include "dml-benchmark.c"
#include "maintenance-benchmark.c"
