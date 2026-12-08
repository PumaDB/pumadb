/* Test-only M9 native oracle. No SQLite linkage in production. */
#include "query-benchmark.c"
int pumadb_builtins_fixture(const char *path){
  int rc=pumadb_query_fixture(path);if(rc) return rc;
  PumaQuery *h=pumadb_query_open(path);if(!h) return SQLITE_CANTOPEN;
  rc=sqlite3_exec(h->db,
    "ALTER TABLE t ADD j TEXT;ALTER TABLE t ADD jb BLOB;"
    "UPDATE t SET j=json_object('n',v,'s',label,'a',json_array(id,k,null));"
    "UPDATE t SET jb=jsonb(j);",0,0,0);
  if(!rc) rc=sqlite3_wal_checkpoint_v2(h->db,0,SQLITE_CHECKPOINT_TRUNCATE,0,0);
  int done=pumadb_query_close(h);return rc?rc:done;
}
