/* Included by sql-benchmark.c. Original public SQLite maintenance API batches. */
#define PUMA_MAINT_BLOB_BYTES 65536
#define PUMA_MAINT_WRITE_BYTES 32

static const char *pumadb_maintenance_alter_sql[] = {
  "ALTER TABLE t ADD COLUMN extra0 INTEGER DEFAULT 7",
  "ALTER TABLE t ADD COLUMN extra1 INTEGER DEFAULT 7",
  "ALTER TABLE t ADD COLUMN extra2 INTEGER DEFAULT 7",
  "ALTER TABLE t ADD COLUMN extra3 INTEGER DEFAULT 7",
  "ALTER TABLE t ADD COLUMN extra4 INTEGER DEFAULT 7",
  "ALTER TABLE t ADD COLUMN extra5 INTEGER DEFAULT 7",
  "ALTER TABLE t ADD COLUMN extra6 INTEGER DEFAULT 7",
  "ALTER TABLE t ADD COLUMN extra7 INTEGER DEFAULT 7"
};

int pumadb_maintenance_fixture(const char *path,int kind,int rows){
  if(kind<0 || kind>3 || rows<=0) return SQLITE_MISUSE;
  PumaSqlBench *h=pumadb_sql_open(path,1);if(!h) return SQLITE_CANTOPEN;
  int rc=sqlite3_exec(h->db,kind==0 ?
    "CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB);INSERT INTO t VALUES(1,zeroblob(65536))" :
    "CREATE TABLE t(id INTEGER PRIMARY KEY,value INTEGER NOT NULL)",0,0,0);
  sqlite3_stmt *s=0;
  if(rc==SQLITE_OK && kind!=0){
    rc=sqlite3_exec(h->db,"BEGIN IMMEDIATE",0,0,0);
    if(rc==SQLITE_OK) rc=sqlite3_prepare_v2(h->db,"INSERT INTO t VALUES(?1,?2)",-1,&s,0);
    for(int i=1;i<=rows && rc==SQLITE_OK;i++){
      rc=sqlite3_bind_int64(s,1,i);
      if(rc==SQLITE_OK) rc=sqlite3_bind_int64(s,2,(kind==3 ? (sqlite3_int64)i*7919%rows : i)*3);
      if(rc==SQLITE_OK) rc=sqlite3_step(s);
      if(rc==SQLITE_DONE) rc=sqlite3_reset(s);
    }
    int done=sqlite3_finalize(s);if(rc==SQLITE_OK) rc=done;
    if(rc==SQLITE_OK && kind>=2) rc=sqlite3_exec(h->db,
      "CREATE INDEX ix_existing1 ON t(id,value);CREATE INDEX ix_existing2 ON t(value DESC,id)",0,0,0);
    if(rc==SQLITE_OK) rc=sqlite3_exec(h->db,"COMMIT",0,0,0);
  }
  if(rc==SQLITE_OK) rc=sqlite3_wal_checkpoint_v2(h->db,0,SQLITE_CHECKPOINT_TRUNCATE,0,0);
  int close=pumadb_sql_close(h);return rc?rc:close;
}

int pumadb_maintenance_blob_open(void *handle,void **output){
  PumaSqlBench *h=handle;sqlite3_blob *blob=0;*output=0;
  int rc=sqlite3_blob_open(h->db,"main","t","b",1,1,&blob);
  if(rc==SQLITE_OK && sqlite3_blob_bytes(blob)!=PUMA_MAINT_BLOB_BYTES) rc=SQLITE_ERROR;
  if(rc==SQLITE_OK) *output=blob;else if(blob) sqlite3_blob_close(blob);
  return rc;
}
int pumadb_maintenance_blob_close(void *blob){return sqlite3_blob_close(blob);}

int pumadb_maintenance_batch(void *handle,void *blob,int kind,int operations,const unsigned char *data){
  PumaSqlBench *h=handle;int rc=SQLITE_OK;
  if(operations<0 || kind<0 || kind>3 || (kind==1 && operations>8) || (kind>=2 && operations!=1)) return SQLITE_MISUSE;
  for(int i=0;i<operations && rc==SQLITE_OK;i++){
    if(kind==0) rc=sqlite3_blob_write(blob,data,PUMA_MAINT_WRITE_BYTES,(i*251)%(PUMA_MAINT_BLOB_BYTES-PUMA_MAINT_WRITE_BYTES+1));
    else rc=sqlite3_exec(h->db,kind==1 ? pumadb_maintenance_alter_sql[i] : "CREATE INDEX ix_new ON t(value)",0,0,0);
  }
  return rc;
}

static int pumadb_maintenance_verify_rows(sqlite3 *db,const char *sql,int rows,int extras,int shuffled){
  sqlite3_stmt *s=0;int row=0,rc=sqlite3_prepare_v2(db,sql,-1,&s,0);
  while(rc==SQLITE_OK && (rc=sqlite3_step(s))==SQLITE_ROW){
    row++;
    if(row>rows || sqlite3_column_count(s)!=2+extras){rc=SQLITE_ERROR;break;}
    for(int c=0;c<2+extras;c++){
      sqlite3_int64 expected=c==0 ? row : c==1 ? (shuffled ? (sqlite3_int64)row*7919%rows : row)*3 : 7;
      if(sqlite3_column_type(s,c)!=SQLITE_INTEGER || sqlite3_column_int64(s,c)!=expected){rc=SQLITE_ERROR;break;}
    }
    if(rc==SQLITE_ROW) rc=SQLITE_OK;
  }
  if(rc==SQLITE_DONE) rc=row==rows?SQLITE_OK:SQLITE_ERROR;
  int done=sqlite3_finalize(s);return rc?rc:done;
}

int pumadb_maintenance_verify(void *handle,int kind,int rows,int operations){
  PumaSqlBench *h=handle;int rc=SQLITE_OK;sqlite3_stmt *s=0;
  if(kind<0 || kind>3 || operations<0) return SQLITE_MISUSE;
  if(kind==0){
    unsigned char *expected=sqlite3_malloc64(PUMA_MAINT_BLOB_BYTES);
    if(!expected) return SQLITE_NOMEM;
    memset(expected,0,PUMA_MAINT_BLOB_BYTES);
    for(int i=0;i<operations;i++) for(int j=0;j<PUMA_MAINT_WRITE_BYTES;j++)
      expected[(i*251)%(PUMA_MAINT_BLOB_BYTES-PUMA_MAINT_WRITE_BYTES+1)+j]=(unsigned char)(j*7+3);
    rc=sqlite3_prepare_v2(h->db,"SELECT id,b FROM t ORDER BY id",-1,&s,0);
    if(rc==SQLITE_OK) rc=sqlite3_step(s);
    if(rc==SQLITE_ROW) rc=sqlite3_column_type(s,0)==SQLITE_INTEGER && sqlite3_column_int64(s,0)==1 &&
      sqlite3_column_type(s,1)==SQLITE_BLOB && sqlite3_column_bytes(s,1)==PUMA_MAINT_BLOB_BYTES &&
      memcmp(sqlite3_column_blob(s,1),expected,PUMA_MAINT_BLOB_BYTES)==0 ? SQLITE_OK:SQLITE_ERROR;
    if(rc==SQLITE_OK) rc=sqlite3_step(s)==SQLITE_DONE?SQLITE_OK:SQLITE_ERROR;
    int done=sqlite3_finalize(s);s=0;if(rc==SQLITE_OK) rc=done;sqlite3_free(expected);
  }else{
    rc=pumadb_maintenance_verify_rows(h->db,"SELECT * FROM t NOT INDEXED ORDER BY id",rows,kind==1?operations:0,kind==3);
    if(rc==SQLITE_OK && kind>=2) rc=pumadb_maintenance_verify_rows(h->db,"SELECT id,value FROM t INDEXED BY ix_existing1 ORDER BY id",rows,0,kind==3);
    if(rc==SQLITE_OK && kind>=2) rc=pumadb_maintenance_verify_rows(h->db,kind==3 ? "SELECT id,value FROM t INDEXED BY ix_existing2 ORDER BY id" : "SELECT id,value FROM t INDEXED BY ix_existing2 ORDER BY value",rows,0,kind==3);
    if(rc==SQLITE_OK && kind>=2 && operations) rc=pumadb_maintenance_verify_rows(h->db,kind==3 ? "SELECT id,value FROM t INDEXED BY ix_new ORDER BY id" : "SELECT id,value FROM t INDEXED BY ix_new ORDER BY value",rows,0,kind==3);
  }
  if(rc==SQLITE_OK) rc=sqlite3_prepare_v2(h->db,"PRAGMA integrity_check",-1,&s,0);
  if(rc==SQLITE_OK){
    rc=sqlite3_step(s);
    if(rc==SQLITE_ROW) rc=sqlite3_column_type(s,0)==SQLITE_TEXT && !strcmp((const char*)sqlite3_column_text(s,0),"ok") ? SQLITE_OK:SQLITE_CORRUPT;
    if(rc==SQLITE_OK) rc=sqlite3_step(s)==SQLITE_DONE?SQLITE_OK:SQLITE_CORRUPT;
  }
  int done=sqlite3_finalize(s);return rc?rc:done;
}
