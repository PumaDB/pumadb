/* Standalone native baselines. The library under test is the pinned amalgamation. */
#include "sqlite3.h"
#include <stdio.h>
#include <stdlib.h>
#include <time.h>
#include <unistd.h>

static void check(int rc, sqlite3 *db){
  if(rc!=SQLITE_OK && rc!=SQLITE_DONE && rc!=SQLITE_ROW){
    fprintf(stderr,"SQLite %d: %s\n",rc,sqlite3_errmsg(db)); exit(1);
  }
}
static void exec(sqlite3 *db,const char *sql){ check(sqlite3_exec(db,sql,0,0,0),db); }
static double now(void){ struct timespec t; clock_gettime(CLOCK_MONOTONIC,&t); return t.tv_sec*1000.0+t.tv_nsec/1000000.0; }
static sqlite3_stmt *prepare(sqlite3 *db,const char *sql){sqlite3_stmt *s=0;check(sqlite3_prepare_v2(db,sql,-1,&s,0),db);return s;}
static void sample(const char *name,const char *mode,int repeat,int operations,double ms,double checkpoint){
  printf("{\"workload\":\"%s\",\"mode\":%s,\"repeat\":%d,\"operations\":%d,\"elapsedMs\":%.9f,\"checkpointMs\":%.9f}\n",name,mode,repeat,operations,ms,checkpoint);
}
int main(int argc,char **argv){
  if(argc!=2){fprintf(stderr,"Expected unique temporary database pathname\n");return 1;}
  sqlite3 *db=0;check(sqlite3_open(":memory:",&db),db);
  exec(db,"CREATE TABLE t(id INTEGER PRIMARY KEY,v INTEGER NOT NULL); WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<4096) INSERT INTO t SELECT x,x*3 FROM s;");
  sqlite3_stmt *lookup=prepare(db,"SELECT v FROM t WHERE id=?1");
  for(int r=-1;r<7;r++){
    sqlite3_int64 sum=0;double start=now();
    for(int i=0;i<20000;i++){
      check(sqlite3_bind_int(lookup,1,(i%4096)+1),db);check(sqlite3_step(lookup),db);
      sum+=sqlite3_column_int64(lookup,0);check(sqlite3_reset(lookup),db);
    }
    double elapsed=now()-start;sqlite3_int64 expected=0;
    for(int i=0;i<20000;i++) expected+=((i%4096)+1)*3;
    if(sum!=expected)return 2;
    if(r>=0)sample("prepared_lookup","null",r,20000,elapsed,0);
  }
  sqlite3_finalize(lookup);
  sqlite3_stmt *scan=prepare(db,"SELECT sum(v) FROM t");
  for(int r=-1;r<7;r++){
    sqlite3_int64 sum=0;double start=now();
    for(int i=0;i<100;i++){check(sqlite3_step(scan),db);sum+=sqlite3_column_int64(scan,0);check(sqlite3_reset(scan),db);}
    double elapsed=now()-start;
    if(sum!=100LL*3*4096*4097/2)return 3;
    if(r>=0)sample("scan_aggregate","null",r,100,elapsed,0);
  }
  sqlite3_finalize(scan);check(sqlite3_close(db),db);
  for(int mode=0;mode<2;mode++){
    unlink(argv[1]);check(sqlite3_open(argv[1],&db),db);
    exec(db,"PRAGMA page_size=4096; PRAGMA journal_mode=WAL; PRAGMA cache_size=-2000; PRAGMA mmap_size=0; PRAGMA wal_autocheckpoint=0; CREATE TABLE t(id INTEGER PRIMARY KEY,v INTEGER NOT NULL);");
    exec(db,mode?"PRAGMA synchronous=FULL":"PRAGMA synchronous=NORMAL");
    sqlite3_stmt *insert=prepare(db,"INSERT INTO t(v) VALUES(?1)");
    for(int workload=0;workload<2;workload++)for(int r=-1;r<7;r++){
      exec(db,"DELETE FROM t; PRAGMA wal_checkpoint(TRUNCATE);");
      int n=workload?40:2000;double start=now();
      if(!workload)exec(db,"BEGIN IMMEDIATE");
      for(int i=0;i<n;i++){
        if(workload)exec(db,"BEGIN IMMEDIATE");
        check(sqlite3_bind_int(insert,1,i),db);check(sqlite3_step(insert),db);check(sqlite3_reset(insert),db);
        if(workload)exec(db,"COMMIT");
      }
      if(!workload)exec(db,"COMMIT");
      double elapsed=now()-start,checkpointStart=now();
      exec(db,"PRAGMA wal_checkpoint(TRUNCATE)");double checkpoint=now()-checkpointStart;
      sqlite3_stmt *count=prepare(db,"SELECT count(*),sum(v) FROM t");check(sqlite3_step(count),db);
      if(sqlite3_column_int(count,0)!=n||sqlite3_column_int64(count,1)!=(sqlite3_int64)n*(n-1)/2)return 4;
      sqlite3_finalize(count);
      if(r>=0)sample(workload?"single_commit":"batched_write",mode?"\"FULL\"":"\"NORMAL\"",r,n,elapsed,checkpoint);
    }
    sqlite3_finalize(insert);check(sqlite3_close(db),db);unlink(argv[1]);
  }
  return 0;
}
