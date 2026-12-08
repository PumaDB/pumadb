/* Isolated diagnostic helper; original qualification libraries are unchanged. */
#include <stdint.h>
#include <time.h>
#include "../../vendor/sqlite/amalgamation/sqlite3.c"

static double milliseconds(void){struct timespec t;clock_gettime(CLOCK_MONOTONIC,&t);return t.tv_sec*1000.0+t.tv_nsec/1e6;}
static sqlite3_int64 io[8];
typedef struct MetricFile{sqlite3_file base;sqlite3_file *real;int wal;}MetricFile;
#define REAL(f) (((MetricFile*)(f))->real)
#define METHOD(f,n) REAL(f)->pMethods->n
static int mc(sqlite3_file*f){return METHOD(f,xClose)(REAL(f));}
static int mr(sqlite3_file*f,void*b,int n,sqlite3_int64 o){io[0]++;io[1]+=n;return METHOD(f,xRead)(REAL(f),b,n,o);}
static int mw(sqlite3_file*f,const void*b,int n,sqlite3_int64 o){io[2]++;io[3]+=n;if(((MetricFile*)f)->wal)io[6]+=n;return METHOD(f,xWrite)(REAL(f),b,n,o);}
static int mt(sqlite3_file*f,sqlite3_int64 n){io[7]++;return METHOD(f,xTruncate)(REAL(f),n);}
static int ms(sqlite3_file*f,int flags){io[4]++;if((flags&0x0f)==SQLITE_SYNC_FULL)io[5]++;return METHOD(f,xSync)(REAL(f),flags);}
static int mz(sqlite3_file*f,sqlite3_int64*n){return METHOD(f,xFileSize)(REAL(f),n);}
static int ml(sqlite3_file*f,int n){return METHOD(f,xLock)(REAL(f),n);}
static int mu(sqlite3_file*f,int n){return METHOD(f,xUnlock)(REAL(f),n);}
static int mk(sqlite3_file*f,int*n){return METHOD(f,xCheckReservedLock)(REAL(f),n);}
static int mf(sqlite3_file*f,int n,void*p){return METHOD(f,xFileControl)(REAL(f),n,p);}
static int msector(sqlite3_file*f){return METHOD(f,xSectorSize)(REAL(f));}
static int mdevice(sqlite3_file*f){return METHOD(f,xDeviceCharacteristics)(REAL(f));}
static int mshmmap(sqlite3_file*f,int a,int b,int c,void volatile**p){return METHOD(f,xShmMap)(REAL(f),a,b,c,p);}
static int mshmlock(sqlite3_file*f,int a,int b,int c){return METHOD(f,xShmLock)(REAL(f),a,b,c);}
static void mbarrier(sqlite3_file*f){METHOD(f,xShmBarrier)(REAL(f));}
static int mshmunmap(sqlite3_file*f,int n){return METHOD(f,xShmUnmap)(REAL(f),n);}
static int mfetch(sqlite3_file*f,sqlite3_int64 o,int n,void**p){return METHOD(f,xFetch)(REAL(f),o,n,p);}
static int munfetch(sqlite3_file*f,sqlite3_int64 o,void*p){return METHOD(f,xUnfetch)(REAL(f),o,p);}
static const sqlite3_io_methods methods={3,mc,mr,mw,mt,ms,mz,ml,mu,mk,mf,msector,mdevice,mshmmap,mshmlock,mbarrier,mshmunmap,mfetch,munfetch};
static sqlite3_vfs vfs,*underlying;
static int metric_open(sqlite3_vfs*v,const char*name,sqlite3_file*f,int flags,int*out){
  MetricFile *m=(MetricFile*)f;memset(m,0,sizeof(*m));m->real=(sqlite3_file*)(m+1);m->wal=(flags&SQLITE_OPEN_WAL)!=0;
  int rc=underlying->xOpen(underlying,name,m->real,flags,out);if(rc==SQLITE_OK)m->base.pMethods=&methods;return rc;
}
void pumadb_m15_metrics(sqlite3_int64*out,int reset){memcpy(out,io,sizeof(io));if(reset)memset(io,0,sizeof(io));}
static void aux(sqlite3_context*c,int n,sqlite3_value**v){
  if(!sqlite3_get_auxdata(c,1)){void*p=sqlite3_malloc(8);if(!p){sqlite3_result_error_nomem(c);return;}sqlite3_set_auxdata(c,1,p,sqlite3_free);}
  sqlite3_result_int64(c,sqlite3_value_int64(v[0]));
}
int pumadb_m15_open(const char*path,sqlite3**db){
  if(!underlying){underlying=sqlite3_vfs_find(0);vfs=*underlying;vfs.zName="puma-metrics";vfs.szOsFile=sizeof(MetricFile)+underlying->szOsFile;vfs.xOpen=metric_open;sqlite3_vfs_register(&vfs,0);}
  int rc=sqlite3_open_v2(path,db,SQLITE_OPEN_READWRITE|SQLITE_OPEN_CREATE,"puma-metrics");
  if(!rc)rc=sqlite3_create_function(*db,"m15_aux",2,SQLITE_UTF8,0,aux,0,0);
  return rc;
}
typedef struct QueryMetrics{double first,total;sqlite3_int64 rows;sqlite3_uint64 hash;sqlite3_int64 peak,steps;}QueryMetrics;
static sqlite3_uint64 hashbyte(sqlite3_uint64 h,unsigned char b){return (h^b)*UINT64_C(1099511628211);}
static sqlite3_uint64 hash64(sqlite3_uint64 h,sqlite3_uint64 v){for(int i=0;i<8;i++){h=hashbyte(h,(unsigned char)v);v>>=8;}return h;}
int pumadb_m15_query(sqlite3_stmt*s,QueryMetrics*out){
  memset(out,0,sizeof(*out));sqlite3_int64 current,peak;sqlite3_status64(SQLITE_STATUS_MEMORY_USED,&current,&peak,1);
  int columns=sqlite3_column_count(s),rc;double start=milliseconds();
  while((rc=sqlite3_step(s))==SQLITE_ROW){
    if(!out->rows)out->first=milliseconds()-start;
    sqlite3_uint64 hash=hash64(UINT64_C(14695981039346656037),(unsigned)columns);out->rows++;
    for(int c=0;c<columns;c++){
      int type=sqlite3_column_type(s,c);hash=hashbyte(hash,(unsigned char)type);
      if(type==SQLITE_INTEGER)hash=hash64(hash,(sqlite3_uint64)sqlite3_column_int64(s,c));
      else if(type==SQLITE_FLOAT){double d=sqlite3_column_double(s,c);sqlite3_uint64 bits;memcpy(&bits,&d,8);hash=hash64(hash,bits);}
      else if(type==SQLITE_TEXT||type==SQLITE_BLOB){const unsigned char*b=type==SQLITE_TEXT?sqlite3_column_text(s,c):sqlite3_column_blob(s,c);int n=sqlite3_column_bytes(s,c);hash=hash64(hash,(unsigned)n);for(int i=0;i<n;i++)hash=hashbyte(hash,b[i]);}
    }
    out->hash+=hash;
  }
  out->total=milliseconds()-start;if(!out->rows)out->first=out->total;
  sqlite3_status64(SQLITE_STATUS_MEMORY_USED,&current,&peak,0);out->peak=peak;
  out->steps=sqlite3_stmt_status(s,SQLITE_STMTSTATUS_VM_STEP,1);
  int done=sqlite3_reset(s);return rc==SQLITE_DONE?done:rc;
}
