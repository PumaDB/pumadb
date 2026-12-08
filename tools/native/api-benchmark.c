/* Public API reference batches. SQLite remains unmodified; setup and checking are outside timing. */
#include "../../vendor/sqlite/amalgamation/sqlite3.c"
#include <time.h>

static double api_now(void){struct timespec ts;clock_gettime(CLOCK_MONOTONIC,&ts);return ts.tv_sec*1000.0+ts.tv_nsec/1e6;}
static void api_twice(sqlite3_context *c,int n,sqlite3_value **v){(void)n;sqlite3_result_int64(c,2*sqlite3_value_int64(v[0]));}
static void api_sum_step(sqlite3_context *c,int n,sqlite3_value **v){(void)n;sqlite3_int64 *s=sqlite3_aggregate_context(c,sizeof(*s));if(s)*s+=sqlite3_value_int64(v[0]);}
static void api_sum_inverse(sqlite3_context *c,int n,sqlite3_value **v){(void)n;sqlite3_int64 *s=sqlite3_aggregate_context(c,sizeof(*s));if(s)*s-=sqlite3_value_int64(v[0]);}
static void api_sum_value(sqlite3_context *c){sqlite3_int64 *s=sqlite3_aggregate_context(c,0);sqlite3_result_int64(c,s?*s:0);}
static int api_compare(void *p,int na,const void *a,int nb,const void *b){(void)p;int x=memcmp(b,a,na<nb?na:nb);return x?x:nb-na;}
static int api_trace(unsigned event,void *p,void *s,void *x){(void)event;(void)s;(void)x;(*(sqlite3_int64*)p)++;return 0;}
static int api_progress(void *p){(*(sqlite3_int64*)p)++;return 0;}
static const char *api_sql[]={
 "SELECT m10_twice(?1)","SELECT m10_sum(v) FROM t",
 "SELECT m10_sum(v) OVER(ORDER BY id ROWS BETWEEN 2 PRECEDING AND CURRENT ROW) FROM t",
 "SELECT v FROM t ORDER BY label COLLATE m10_reverse LIMIT 16",
 "SELECT ?1,?2,?3","SELECT v,label FROM t","SELECT v FROM t","SELECT v FROM t",0,0,
 "SELECT count(DISTINCT label COLLATE m10_reverse) FROM t",
 "SELECT m10_twice(v) FROM t",
 "SELECT m10_sum(v) OVER(ORDER BY id ROWS 2 PRECEDING)+m10_sum(v) OVER(ORDER BY id ROWS 4 PRECEDING) FROM t",
 "SELECT row_number() OVER(PARTITION BY label COLLATE m10_reverse ORDER BY id) FROM t"
};
__attribute__((visibility("default"))) int pumadb_api_run(int kind,int count,double *ms,sqlite3_int64 *sum,sqlite3_int64 *hooks){
 sqlite3 *db=0;sqlite3_stmt *s=0,*insert=0;int rc=sqlite3_open(":memory:",&db);*sum=*hooks=0;
 if(rc)goto done;
 sqlite3_create_function_v2(db,"m10_twice",1,SQLITE_UTF8,0,api_twice,0,0,0);
 sqlite3_create_window_function(db,"m10_sum",1,SQLITE_UTF8,0,api_sum_step,api_sum_value,api_sum_value,api_sum_inverse,0);
 sqlite3_create_collation(db,"m10_reverse",SQLITE_UTF8,0,api_compare);
 rc=sqlite3_exec(db,"CREATE TABLE t(id INTEGER PRIMARY KEY,v INTEGER,label TEXT);BEGIN",0,0,0);if(rc)goto done;
 rc=sqlite3_prepare_v2(db,"INSERT INTO t VALUES(?1,?2,?3)",-1,&insert,0);if(rc)goto done;
 for(int i=0;i<1000;i++){char text[16];sqlite3_snprintf(sizeof(text),text,"%04d",i);sqlite3_bind_int(insert,1,i);sqlite3_bind_int(insert,2,i);sqlite3_bind_text(insert,3,text,-1,SQLITE_TRANSIENT);rc=sqlite3_step(insert);if(rc!=SQLITE_DONE)goto done;sqlite3_reset(insert);}
 sqlite3_finalize(insert);insert=0;rc=sqlite3_exec(db,"COMMIT",0,0,0);if(rc)goto done;
 if(kind<0 || kind>=14){rc=SQLITE_RANGE;goto done;}
 if(kind!=8 && kind!=9){rc=sqlite3_prepare_v2(db,api_sql[kind],-1,&s,0);if(rc)goto done;}
 if(kind==6)sqlite3_trace_v2(db,SQLITE_TRACE_STMT|SQLITE_TRACE_ROW|SQLITE_TRACE_PROFILE,api_trace,hooks);
 if(kind==7)sqlite3_progress_handler(db,100,api_progress,hooks);
 if(kind==8)sqlite3_set_clientdata(db,"key",(void*)1,0);
 double start=api_now();
 for(int i=0;i<count;i++){
  if(kind==8){rc=sqlite3_set_clientdata(db,"key",(void*)1,0);if(rc)goto done;*sum+=(intptr_t)sqlite3_get_clientdata(db,"key");continue;}
  if(kind==9){char *value=sqlite3_mprintf("%08d:%Q",i,"a'b");if(!value){rc=SQLITE_NOMEM;goto done;}*sum+=strlen(value);sqlite3_free(value);continue;}
  if(kind==5){*sum+=strlen(sqlite3_column_name(s,0))+strlen(sqlite3_column_decltype(s,0))+strlen(sqlite3_column_name(s,1))+strlen(sqlite3_column_decltype(s,1));continue;}
  if(kind==0)sqlite3_bind_int(s,1,i);
  if(kind==4){sqlite3_bind_int(s,1,i);sqlite3_bind_text(s,2,"caf\303\251",-1,SQLITE_TRANSIENT);sqlite3_bind_blob(s,3,"blob",4,SQLITE_TRANSIENT);}
  while((rc=sqlite3_step(s))==SQLITE_ROW){*sum+=sqlite3_column_int64(s,0);if(kind==4){*sum+=sqlite3_column_bytes(s,1)+sqlite3_column_bytes(s,2);}}
  if(rc!=SQLITE_DONE)goto done;rc=sqlite3_reset(s);if(rc)goto done;
 }
 *ms=api_now()-start;rc=SQLITE_OK;
done:sqlite3_finalize(insert);sqlite3_finalize(s);sqlite3_close(db);return rc;
}
