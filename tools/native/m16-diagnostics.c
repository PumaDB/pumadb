#include "benchmark-clock.h"
/* Separate M16 helper. Preserve all M15 qualification binaries and inputs. */
#include "m15-diagnostics.c"

int pumadb_m16_query_batch(sqlite3_stmt *s,int operations,QueryMetrics *out){
  memset(out,0,sizeof(*out));
  uint64_t start=puma_bench_uptime_ns();
  for(int iteration=0;iteration<operations;iteration++){
    uint64_t first=puma_bench_uptime_ns();
    sqlite3_int64 rows=0;sqlite3_uint64 total=0;int rc,columns=sqlite3_column_count(s);
    while((rc=sqlite3_step(s))==SQLITE_ROW){
      if(rows++==0)out->first+=(puma_bench_uptime_ns()-first)/1e6;
      sqlite3_uint64 hash=hash64(UINT64_C(14695981039346656037),(unsigned)columns);
      for(int c=0;c<columns;c++){
        int type=sqlite3_column_type(s,c);hash=hashbyte(hash,(unsigned char)type);
        if(type==SQLITE_INTEGER)hash=hash64(hash,(sqlite3_uint64)sqlite3_column_int64(s,c));
        else if(type==SQLITE_FLOAT){double d=sqlite3_column_double(s,c);sqlite3_uint64 bits;memcpy(&bits,&d,8);hash=hash64(hash,bits);}
        else if(type==SQLITE_TEXT||type==SQLITE_BLOB){const unsigned char*b=type==SQLITE_TEXT?sqlite3_column_text(s,c):sqlite3_column_blob(s,c);int n=sqlite3_column_bytes(s,c);hash=hash64(hash,(unsigned)n);for(int i=0;i<n;i++)hash=hashbyte(hash,b[i]);}
      }
      total+=hash;
    }
    if(!rows)out->first+=(puma_bench_uptime_ns()-first)/1e6;
    if(rc!=SQLITE_DONE){sqlite3_reset(s);return rc;}
    rc=sqlite3_reset(s);if(rc)return rc;
    if(iteration && (out->rows!=rows || out->hash!=total))return SQLITE_MISMATCH;
    out->rows=rows;out->hash=total;
  }
  out->total=(puma_bench_uptime_ns()-start)/1e6;
  out->steps=sqlite3_stmt_status(s,SQLITE_STMTSTATUS_VM_STEP,1);
  out->peak=sqlite3_stmt_status(s,SQLITE_STMTSTATUS_MEMUSED,0);
  return SQLITE_OK;
}

int pumadb_m16_exec_batch(sqlite3 *db,const char *sql,int operations,double *elapsed){
  uint64_t start=puma_bench_uptime_ns();
  for(int i=0;i<operations;i++){
    sqlite3_stmt *s=0;int rc=sqlite3_prepare_v2(db,sql,-1,&s,0);
    if(rc)return rc;
    rc=sqlite3_step(s);int done=sqlite3_finalize(s);
    if(rc!=SQLITE_DONE)return rc;if(done)return done;
  }
  *elapsed=(puma_bench_uptime_ns()-start)/1e6;return SQLITE_OK;
}
