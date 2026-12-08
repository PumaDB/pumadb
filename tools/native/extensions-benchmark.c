/* Test-only reference: batch timing stays inside C, without per-row interop. */
#include "../../vendor/sqlite/amalgamation/sqlite3.c"
#include <time.h>
#include <sys/stat.h>
static double ext_now(void){struct timespec t;clock_gettime(CLOCK_MONOTONIC,&t);return t.tv_sec*1000.0+t.tv_nsec/1000000.0;}
int pumadb_extensions_run(const char *setup,const char *query,int count,double *ms,sqlite3_int64 *sum){
  sqlite3 *db=0;sqlite3_stmt *s=0;int rc=sqlite3_open(":memory:",&db);*sum=0;
  if(rc==SQLITE_OK)rc=sqlite3_exec(db,setup,0,0,0);
  if(rc==SQLITE_OK)rc=sqlite3_exec(db,"BEGIN",0,0,0);
  if(rc==SQLITE_OK)rc=sqlite3_prepare_v2(db,query,-1,&s,0);
  double start=ext_now();
  for(int i=0;i<count && rc==SQLITE_OK;i++){
    while((rc=sqlite3_step(s))==SQLITE_ROW)*sum+=sqlite3_column_int64(s,0);
    if(rc==SQLITE_DONE)rc=sqlite3_reset(s);
  }
  /* Include extension xSync/index flush, but no disk sync for this memory fixture. */
  if(rc==SQLITE_OK)rc=sqlite3_exec(db,"COMMIT",0,0,0);
  *ms=ext_now()-start;
  if(rc!=SQLITE_OK)fprintf(stderr,"extensions: %s\n",sqlite3_errmsg(db));
  sqlite3_finalize(s);sqlite3_close(db);return rc;
}

int pumadb_extensions_run2(const char *path,const char *setup,const char *query,
    const char *verify,int count,int durability,int single,double *ms,
    sqlite3_int64 *sum,sqlite3_int64 *verified){
  sqlite3 *db=0;sqlite3_stmt *s=0;int rc=sqlite3_open(path,&db);*sum=0;*verified=0;
  if(rc==SQLITE_OK && durability)rc=sqlite3_exec(db,durability==1?
      "PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;PRAGMA wal_autocheckpoint=0":
      "PRAGMA journal_mode=WAL;PRAGMA synchronous=FULL;PRAGMA wal_autocheckpoint=0",0,0,0);
  if(rc==SQLITE_OK)rc=sqlite3_exec(db,setup,0,0,0);
  if(rc==SQLITE_OK && !single)rc=sqlite3_exec(db,"BEGIN",0,0,0);
  if(rc==SQLITE_OK)rc=sqlite3_prepare_v2(db,query,-1,&s,0);
  int bind=s?sqlite3_bind_parameter_count(s):0;
  double start=ext_now();
  for(int i=0;i<count && rc==SQLITE_OK;i++){
    if(bind)rc=sqlite3_bind_int64(s,1,i+1);
    if(rc==SQLITE_OK){
      while((rc=sqlite3_step(s))==SQLITE_ROW)*sum+=sqlite3_column_int64(s,0);
      if(rc==SQLITE_DONE)rc=sqlite3_reset(s);
    }
  }
  if(rc==SQLITE_OK && !single)rc=sqlite3_exec(db,"COMMIT",0,0,0);
  *ms=ext_now()-start;sqlite3_finalize(s);s=0;
  /* Verify final data and MATCH/spatial results outside the timed region. */
  if(rc==SQLITE_OK)rc=sqlite3_prepare_v2(db,verify,-1,&s,0);
  if(rc==SQLITE_OK){while((rc=sqlite3_step(s))==SQLITE_ROW)*verified+=sqlite3_column_int64(s,0);if(rc==SQLITE_DONE)rc=SQLITE_OK;}
  if(rc!=SQLITE_OK)fprintf(stderr,"extensions: %s\n",sqlite3_errmsg(db));
  sqlite3_finalize(s);sqlite3_close(db);return rc;
}

typedef struct ExtMaintenance {
  double ms, p50, p95, max;
  sqlite3_int64 checksum, walBytes, indexBytes, segments, tombstoneBytes;
} ExtMaintenance;
static int ext_compare_double(const void *a,const void *b){double x=*(const double*)a,y=*(const double*)b;return (x>y)-(x<y);}
typedef struct ExtLookup { double ms, first, p95; sqlite3_int64 checksum; } ExtLookup;
int pumadb_fts_lookup_fixture(const char *path,const char *sql){
  sqlite3 *db=0;int rc=sqlite3_open(path,&db);
  if(rc==SQLITE_OK)rc=sqlite3_exec(db,sql,0,0,0);
  if(rc!=SQLITE_OK)fprintf(stderr,"lookup fixture: %s\n",sqlite3_errmsg(db));
  sqlite3_close(db);return rc;
}
int pumadb_fts_lookup(const char *path,const char *query,int count,int rows,int rotating,ExtLookup *out){
  sqlite3 *db=0;sqlite3_stmt *s=0;int rc=sqlite3_open(path,&db);memset(out,0,sizeof(*out));
  double *times=malloc(sizeof(double)*count);if(!times){sqlite3_close(db);return SQLITE_NOMEM;}
  if(rc==SQLITE_OK)rc=sqlite3_exec(db,"PRAGMA cache_size=483;BEGIN",0,0,0);
  if(rc==SQLITE_OK)rc=sqlite3_prepare_v2(db,query,-1,&s,0);
  int bind=s?sqlite3_bind_parameter_count(s):0;double start=ext_now();
  for(int i=0;i<count && rc==SQLITE_OK;i++){
    double op=ext_now();if(bind)rc=sqlite3_bind_int64(s,1,rotating?1+(i*7919%rows):rows/2);
    if(rc==SQLITE_OK){while((rc=sqlite3_step(s))==SQLITE_ROW)out->checksum+=sqlite3_column_int64(s,0);if(rc==SQLITE_DONE)rc=sqlite3_reset(s);}
    times[i]=ext_now()-op;
  }
  out->ms=ext_now()-start;
  if(rc==SQLITE_OK){out->first=times[0];qsort(times,count,sizeof(double),ext_compare_double);out->p95=times[(count*95-1)/100];}
  else fprintf(stderr,"lookup: %s\n",sqlite3_errmsg(db));
  free(times);sqlite3_finalize(s);sqlite3_close(db);return rc;
}
static int ext_scalar(sqlite3 *db,const char *sql,sqlite3_int64 *out){
  sqlite3_stmt *s=0;int rc=sqlite3_prepare_v2(db,sql,-1,&s,0);
  if(rc==SQLITE_OK){rc=sqlite3_step(s);if(rc==SQLITE_ROW){*out=sqlite3_column_int64(s,0);rc=SQLITE_OK;}}
  sqlite3_finalize(s);return rc;
}
typedef struct ExtMerge {
  double ms, first, p95, max;
  sqlite3_int64 checksum, walBytes, indexBytes, steps, segments;
} ExtMerge;
int pumadb_fts_merge(const char *path,const char *query,int mode,int work,int count,int durability,ExtMerge *out){
  sqlite3 *db=0;sqlite3_stmt *s=0;int rc=sqlite3_open(path,&db);memset(out,0,sizeof(*out));
  double times[4096];
  if(rc==SQLITE_OK)rc=sqlite3_exec(db,durability==1?
      "PRAGMA cache_size=483;PRAGMA synchronous=NORMAL;PRAGMA wal_autocheckpoint=0":
      "PRAGMA cache_size=483;PRAGMA synchronous=FULL;PRAGMA wal_autocheckpoint=0",0,0,0);
  if(rc==SQLITE_OK)rc=sqlite3_wal_checkpoint_v2(db,0,SQLITE_CHECKPOINT_TRUNCATE,0,0);
  if(rc==SQLITE_OK)rc=sqlite3_prepare_v2(db,query,-1,&s,0);
  int bind=s?sqlite3_bind_parameter_count(s):0;double start=ext_now();
  for(int i=0;i<4096 && rc==SQLITE_OK;i++){
    double op=ext_now();
    if(bind)rc=sqlite3_bind_int64(s,1,mode==2?i+1:i==0?work:work<0?-work:work);
    if(rc==SQLITE_OK){rc=sqlite3_step(s);if(rc==SQLITE_DONE)rc=sqlite3_reset(s);}
    times[i]=ext_now()-op;out->steps=i+1;
    if(mode==1){if(rc==SQLITE_OK)rc=ext_scalar(db,"SELECT count(DISTINCT segid) FROM t_idx",&out->segments);if(out->segments<=1)break;}
    else if(i+1>=count)break;
  }
  out->ms=ext_now()-start;
  if(out->steps==4096 && mode==1 && out->segments>1)rc=SQLITE_ERROR;
  if(rc==SQLITE_OK && out->steps){int n=(int)out->steps;out->first=times[0];qsort(times,n,sizeof(double),ext_compare_double);out->p95=times[(n*95-1)/100];out->max=times[n-1];}
  sqlite3_finalize(s);
  if(rc==SQLITE_OK){char *wal=sqlite3_mprintf("%s-wal",path);struct stat st;if(stat(wal,&st)==0)out->walBytes=st.st_size;sqlite3_free(wal);}
  if(rc==SQLITE_OK)rc=ext_scalar(db,"SELECT coalesce(sum(rowid),0) FROM t WHERE t MATCH 'common OR replacement'",&out->checksum);
  if(rc==SQLITE_OK)rc=ext_scalar(db,"SELECT coalesce(sum(length(block)),0) FROM t_data",&out->indexBytes);
  if(rc==SQLITE_OK)rc=ext_scalar(db,"SELECT count(DISTINCT segid) FROM t_idx",&out->segments);
  if(rc==SQLITE_OK)rc=sqlite3_exec(db,"INSERT INTO t(t) VALUES('integrity-check')",0,0,0);
  if(rc!=SQLITE_OK)fprintf(stderr,"merge: %s\n",sqlite3_errmsg(db));
  sqlite3_close(db);return rc;
}
int pumadb_fts_maintenance(const char *path,const char *setup,const char *query,
    const char *verify,int count,int durability,int single,ExtMaintenance *out){
  sqlite3 *db=0;sqlite3_stmt *s=0;int rc=sqlite3_open(path,&db);memset(out,0,sizeof(*out));
  double *times=malloc(sizeof(double)*count);if(!times){sqlite3_close(db);return SQLITE_NOMEM;}
  if(rc==SQLITE_OK && durability)rc=sqlite3_exec(db,durability==1?
      "PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;PRAGMA wal_autocheckpoint=0":
      "PRAGMA journal_mode=WAL;PRAGMA synchronous=FULL;PRAGMA wal_autocheckpoint=0",0,0,0);
  if(rc==SQLITE_OK)rc=sqlite3_exec(db,setup,0,0,0);
  if(rc==SQLITE_OK && durability)rc=sqlite3_wal_checkpoint_v2(db,0,SQLITE_CHECKPOINT_TRUNCATE,0,0);
  if(rc==SQLITE_OK && !single)rc=sqlite3_exec(db,"BEGIN",0,0,0);
  if(rc==SQLITE_OK)rc=sqlite3_prepare_v2(db,query,-1,&s,0);
  double start=ext_now();
  for(int i=0;i<count && rc==SQLITE_OK;i++){
    double op=ext_now();rc=sqlite3_bind_int64(s,1,i+1);
    if(rc==SQLITE_OK){rc=sqlite3_step(s);if(rc==SQLITE_DONE)rc=sqlite3_reset(s);}
    times[i]=ext_now()-op;
  }
  if(rc==SQLITE_OK && !single)rc=sqlite3_exec(db,"COMMIT",0,0,0);
  out->ms=ext_now()-start;sqlite3_finalize(s);s=0;
  if(rc==SQLITE_OK){qsort(times,count,sizeof(double),ext_compare_double);out->p50=times[count/2];out->p95=times[(count*95-1)/100];out->max=times[count-1];}
  if(rc==SQLITE_OK && durability){
    char *wal=sqlite3_mprintf("%s-wal",path);struct stat info;
    if(stat(wal,&info)==0)out->walBytes=info.st_size;else rc=SQLITE_IOERR_FSTAT;sqlite3_free(wal);
  }
  if(rc==SQLITE_OK)rc=ext_scalar(db,verify,&out->checksum);
  if(rc==SQLITE_OK)rc=ext_scalar(db,"SELECT coalesce(sum(length(block)),0) FROM t_data",&out->indexBytes);
  if(rc==SQLITE_OK)rc=ext_scalar(db,"SELECT count(DISTINCT segid) FROM t_idx",&out->segments);
  if(rc==SQLITE_OK)rc=ext_scalar(db,"SELECT coalesce(sum(length(block)),0) FROM t_data WHERE id>=9007199254740992",&out->tombstoneBytes);
  if(rc!=SQLITE_OK)fprintf(stderr,"fts maintenance: %s\n",sqlite3_errmsg(db));
  free(times);sqlite3_close(db);return rc;
}
