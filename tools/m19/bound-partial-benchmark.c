/* Supplemental M19 harness. The original M8 timing/checksum loop is retained;
** only bound-parameter setup and the explicitly named rebind workload differ.
** There is one native connection at a time in this isolated benchmark process.
*/
#define pumadb_query_prepare m19_unbound_prepare
#define pumadb_query_run m19_original_run
#define pumadb_query_plan m19_unbound_plan
#include "../native/query-benchmark.c"
#undef pumadb_query_prepare
#undef pumadb_query_run
#undef pumadb_query_plan

static int m19_rebind;
void pumadb_query_rebind(int enabled){m19_rebind=enabled;}

int pumadb_query_prepare(void *handle,const char *sql){
  int rc=m19_unbound_prepare(handle,sql);
  PumaQuery *h=handle;
  if(!rc && sqlite3_bind_parameter_count(h->stmt))
    rc=sqlite3_bind_int64(h->stmt,1,45);
  return rc;
}

int pumadb_query_run(void *handle,int count,int prepareOnly,
    sqlite3_uint64 *checksum,sqlite3_int64 *rows){
  if(prepareOnly || !m19_rebind)
    return m19_original_run(handle,count,prepareOnly,checksum,rows);
  PumaQuery *h=handle;
  sqlite3_uint64 sum=0;sqlite3_int64 n=0;int rc=SQLITE_OK;
  for(int i=0;i<count && !rc;i++){
    sqlite3_uint64 hash=0;sqlite3_int64 read=0;
    rc=sqlite3_bind_int64(h->stmt,1,45);
    if(!rc)rc=m19_original_run(handle,1,0,&hash,&read);
    sum+=hash;n+=read;
  }
  *checksum=sum;*rows=n;return rc;
}

char *pumadb_query_plan(void *handle){
  PumaQuery *h=handle;
  char *sql=sqlite3_mprintf("EXPLAIN QUERY PLAN %s",h->sql);sqlite3_stmt *s=0;
  int rc=sqlite3_prepare_v2(h->db,sql,-1,&s,0);sqlite3_free(sql);
  if(!rc && sqlite3_bind_parameter_count(s))rc=sqlite3_bind_int64(s,1,45);
  sqlite3_str *text=sqlite3_str_new(h->db);
  if(!rc)while(sqlite3_step(s)==SQLITE_ROW)
    sqlite3_str_appendf(text,"%d|%d|%s\n",sqlite3_column_int(s,0),
      sqlite3_column_int(s,1),sqlite3_column_text(s,3));
  sqlite3_finalize(s);return sqlite3_str_finish(text);
}
