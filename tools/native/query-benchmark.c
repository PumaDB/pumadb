/* Test-only M8 harness. Production never links to SQLite. */
#include <stdint.h>
#include "../../vendor/sqlite/amalgamation/sqlite3.c"

typedef struct PumaQuery { sqlite3 *db; sqlite3_stmt *stmt; char *sql; } PumaQuery;

void *pumadb_query_open(const char *path){
  PumaQuery *h=sqlite3_malloc64(sizeof(*h));
  if(!h) return 0;
  memset(h,0,sizeof(*h));
  int rc=sqlite3_open(path,&h->db);
  if(!rc) rc=sqlite3_db_config(h->db,SQLITE_DBCONFIG_DQS_DML,0,0);
  if(!rc) rc=sqlite3_db_config(h->db,SQLITE_DBCONFIG_NO_CKPT_ON_CLOSE,1,0);
  if(!rc) rc=sqlite3_exec(h->db,"PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;PRAGMA cache_size=128;PRAGMA mmap_size=0;PRAGMA wal_autocheckpoint=0;",0,0,0);
  if(!rc) return h;
  sqlite3_close(h->db);sqlite3_free(h);return 0;
}
int pumadb_query_close(void *handle){
  PumaQuery *h=handle; int rc=sqlite3_finalize(h->stmt);
  sqlite3_free(h->sql);int done=sqlite3_close(h->db);sqlite3_free(h);return rc?rc:done;
}
const char *pumadb_query_error(void *handle){return sqlite3_errmsg(((PumaQuery*)handle)->db);}
int pumadb_query_fixture(const char *path){
  PumaQuery *h=pumadb_query_open(path);if(!h) return SQLITE_CANTOPEN;
  int rc=sqlite3_exec(h->db,
    "CREATE TABLE t(id INTEGER PRIMARY KEY,k INT,v INT,label TEXT COLLATE NOCASE);"
    "CREATE TABLE u(id INTEGER PRIMARY KEY,k INT,w INT);"
    "WITH RECURSIVE n(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<2048) "
    "INSERT INTO t SELECT i,i%32,(i*7919)%10007,printf('tag-%02d',i%47) FROM n;"
    "WITH RECURSIVE n(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<64) "
    "INSERT INTO u SELECT i,i%32,i*7 FROM n;"
    "CREATE INDEX t_k_v ON t(k,v);CREATE INDEX t_expr ON t(v%17);"
    "CREATE INDEX t_partial ON t(v) WHERE k>8;CREATE INDEX u_k ON u(k);",0,0,0);
  if(!rc) rc=sqlite3_wal_checkpoint_v2(h->db,0,SQLITE_CHECKPOINT_TRUNCATE,0,0);
  int done=pumadb_query_close(h);return rc?rc:done;
}
int pumadb_query_prepare(void *handle,const char *sql){
  PumaQuery *h=handle;sqlite3_finalize(h->stmt);h->stmt=0;sqlite3_free(h->sql);
  h->sql=sqlite3_mprintf("%s",sql);if(!h->sql) return SQLITE_NOMEM;
  int rc=sqlite3_exec(h->db,"BEGIN",0,0,0);
  if(!rc) rc=sqlite3_prepare_v2(h->db,h->sql,-1,&h->stmt,0);
  return rc;
}
static sqlite3_uint64 query_hash_byte(sqlite3_uint64 hash,unsigned byte){return (hash^(byte&255))*UINT64_C(1099511628211);}
static sqlite3_uint64 query_hash_u64(sqlite3_uint64 hash,sqlite3_uint64 value){
  for(int i=0;i<8;i++){hash=query_hash_byte(hash,(unsigned)value);value>>=8;}return hash;
}
int pumadb_query_run(void *handle,int count,int prepareOnly,sqlite3_uint64 *checksum,sqlite3_int64 *rows){
  PumaQuery *h=handle;sqlite3_uint64 sum=0;sqlite3_int64 n=0;int rc=SQLITE_OK;
  for(int repeat=0;repeat<count && !rc;repeat++){
    if(prepareOnly){
      sqlite3_stmt *s=0;rc=sqlite3_prepare_v2(h->db,h->sql,-1,&s,0);
      if(!rc) sum+=(unsigned)sqlite3_column_count(s);
      int done=sqlite3_finalize(s);if(!rc) rc=done;
    }else{
      int columns=sqlite3_column_count(h->stmt);
      while((rc=sqlite3_step(h->stmt))==SQLITE_ROW){
        sqlite3_uint64 hash=query_hash_u64(UINT64_C(14695981039346656037),(unsigned)columns);n++;
        for(int c=0;c<columns;c++){
          int type=sqlite3_column_type(h->stmt,c);hash=query_hash_byte(hash,(unsigned)type);
          if(type==SQLITE_INTEGER) hash=query_hash_u64(hash,(sqlite3_uint64)sqlite3_column_int64(h->stmt,c));
          else if(type==SQLITE_FLOAT){double v=sqlite3_column_double(h->stmt,c);sqlite3_uint64 bits;memcpy(&bits,&v,8);hash=query_hash_u64(hash,bits);}
          else if(type==SQLITE_TEXT || type==SQLITE_BLOB){
            const unsigned char *bytes=type==SQLITE_TEXT?sqlite3_column_text(h->stmt,c):sqlite3_column_blob(h->stmt,c);
            int length=sqlite3_column_bytes(h->stmt,c);hash=query_hash_u64(hash,(unsigned)length);
            for(int i=0;i<length;i++) hash=query_hash_byte(hash,bytes[i]);
          }
        }
        sum+=hash; /* multiset checksum preserves duplicates without imposing unordered row order */
      }
      if(rc==SQLITE_DONE) rc=sqlite3_reset(h->stmt);
    }
  }
  *checksum=sum;*rows=n;return rc;
}
char *pumadb_query_plan(void *handle){
  PumaQuery *h=handle;char *sql=sqlite3_mprintf("EXPLAIN QUERY PLAN %s",h->sql);sqlite3_stmt *s=0;
  int rc=sqlite3_prepare_v2(h->db,sql,-1,&s,0);sqlite3_free(sql);sqlite3_str *text=sqlite3_str_new(h->db);
  if(!rc) while(sqlite3_step(s)==SQLITE_ROW) sqlite3_str_appendf(text,"%d|%d|%s\n",sqlite3_column_int(s,0),sqlite3_column_int(s,1),sqlite3_column_text(s,3));
  sqlite3_finalize(s);return sqlite3_str_finish(text);
}
void pumadb_query_free(void *p){sqlite3_free(p);}
