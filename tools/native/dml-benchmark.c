/* Included after sql-benchmark.c. Held-write SQL diagnostics; commit is untimed. */
static int pumadb_dml_kind(int kind){return kind>=0 && kind<=6;}
static int pumadb_dml_update(int kind){return kind==2 || kind==3 || kind==5 || kind==6;}

int pumadb_dml_fixture(const char *path,int kind,int rows){
  if(!pumadb_dml_kind(kind) || rows<=0) return SQLITE_MISUSE;
  PumaSqlBench *h=pumadb_sql_open(path,1);if(!h) return SQLITE_CANTOPEN;
  const char *schema=kind==0 ?
    "CREATE TABLE t(id INTEGER PRIMARY KEY,value INTEGER NOT NULL CHECK(value>0),stamp INTEGER NOT NULL DEFAULT 7,doubled INTEGER GENERATED ALWAYS AS(value*2) STORED) STRICT;CREATE UNIQUE INDEX ix_value ON t(value);" : kind==1 ?
    "CREATE TABLE t(id INTEGER PRIMARY KEY,value INTEGER NOT NULL);CREATE TABLE audit(id INTEGER PRIMARY KEY,value INTEGER NOT NULL);CREATE TRIGGER tr AFTER INSERT ON t BEGIN INSERT INTO audit(id,value) VALUES(new.id,new.value+1);END;" : kind==4 ?
    "CREATE TABLE parent(id INTEGER PRIMARY KEY);CREATE TABLE t(id INTEGER PRIMARY KEY,value INTEGER NOT NULL REFERENCES parent(id));" : kind==6 ?
    "CREATE TABLE t(id INTEGER PRIMARY KEY,value INTEGER NOT NULL,tag INTEGER NOT NULL);CREATE INDEX ix_value ON t(tag);" :
    "CREATE TABLE t(id INTEGER PRIMARY KEY,value INTEGER NOT NULL);CREATE INDEX ix_value ON t(value);";
  int rc=sqlite3_exec(h->db,"PRAGMA foreign_keys=ON",0,0,0);
  if(rc==SQLITE_OK) rc=sqlite3_exec(h->db,schema,0,0,0);
  if(rc==SQLITE_OK && kind>=2){
    sqlite3_stmt *s=0;
    rc=sqlite3_exec(h->db,"BEGIN IMMEDIATE",0,0,0);
    if(rc==SQLITE_OK) rc=sqlite3_prepare_v2(h->db,kind==4 ? "INSERT INTO parent(id) VALUES(?1)" : kind==6 ? "INSERT INTO t(id,value,tag) VALUES(?1,?2,?1*5)" : "INSERT INTO t(id,value) VALUES(?1,?2)",-1,&s,0);
    for(int i=1;i<=rows && rc==SQLITE_OK;i++){
      rc=sqlite3_bind_int64(s,1,i);
      if(rc==SQLITE_OK && kind!=4) rc=sqlite3_bind_int64(s,2,(sqlite3_int64)i*(kind==5?-3:3));
      if(rc==SQLITE_OK) rc=sqlite3_step(s);
      if(rc==SQLITE_DONE) rc=sqlite3_reset(s);
    }
    int done=sqlite3_finalize(s);if(rc==SQLITE_OK) rc=done;
    if(rc==SQLITE_OK) rc=sqlite3_exec(h->db,"COMMIT",0,0,0);
  }
  if(rc==SQLITE_OK) rc=sqlite3_wal_checkpoint_v2(h->db,0,SQLITE_CHECKPOINT_TRUNCATE,0,0);
  int close=pumadb_sql_close(h);return rc?rc:close;
}

int pumadb_dml_prepare(void *handle,const char *sql,int kind,void **output){
  PumaSqlBench *h=handle;sqlite3_stmt *s=0;*output=0;
  if(!pumadb_dml_kind(kind)) return SQLITE_MISUSE;
  int rc=sqlite3_prepare_v2(h->db,sql,-1,&s,0);
  int parameters=kind==3?3:2;
  if(rc==SQLITE_OK && (sqlite3_stmt_readonly(s) || sqlite3_column_count(s)!=0 || sqlite3_bind_parameter_count(s)!=parameters)) rc=SQLITE_ERROR;
  for(int i=1;i<=parameters && rc==SQLITE_OK;i++){
    char expected[8];sqlite3_snprintf(sizeof(expected),expected,"?%d",i);
    const char *name=sqlite3_bind_parameter_name(s,i);
    if(!name || strcmp(name,expected)) rc=SQLITE_ERROR;
  }
  if(rc!=SQLITE_OK) sqlite3_finalize(s);else *output=s;
  return rc;
}

int pumadb_dml_batch(void *statement,int kind,int operations,int seedRows,sqlite3_int64 *changes){
  sqlite3_stmt *s=statement;sqlite3 *db=sqlite3_db_handle(s);
  if(!pumadb_dml_kind(kind) || operations<0 || seedRows<=0) return SQLITE_MISUSE;
  sqlite3_int64 before=sqlite3_total_changes64(db),sum=0;int rc=SQLITE_OK;
  for(int i=0;i<operations && rc==SQLITE_OK;i++){
    sqlite3_int64 id=(kind==2 || kind==5 || kind==6) ? i%seedRows+1 : i+1;
    sqlite3_int64 value=kind==4 ? i%seedRows+1 : ((sqlite3_int64)i+1)*3;
    rc=sqlite3_bind_int64(s,1,id);
    if(rc==SQLITE_OK) rc=sqlite3_bind_int64(s,2,kind==3 ? (sqlite3_int64)seedRows+i+1 : value);
    if(rc==SQLITE_OK && kind==3) rc=sqlite3_bind_int64(s,3,value);
    if(rc==SQLITE_OK) rc=sqlite3_step(s);
    if(rc==SQLITE_DONE) rc=sqlite3_changes64(db)==1 ? SQLITE_OK : SQLITE_ERROR;
    if(rc==SQLITE_OK){sum+=sqlite3_changes64(db);rc=sqlite3_reset(s);}
  }
  if(rc==SQLITE_OK && sqlite3_total_changes64(db)-before!=(sqlite3_int64)operations*(kind==1?2:1)) rc=SQLITE_ERROR;
  if(rc==SQLITE_OK && (kind<2 || kind==4) && sqlite3_last_insert_rowid(db)!=operations) rc=SQLITE_ERROR;
  *changes=sum;return rc;
}

static int pumadb_dml_verify_rows(sqlite3 *db,const char *sql,int kind,int operations,int seedRows,int audit,int parent){
  sqlite3_stmt *s=0;int rc=sqlite3_prepare_v2(db,sql,-1,&s,0),row=0;
  int expectedRows=parent ? seedRows : pumadb_dml_update(kind) ? seedRows : operations;
  while(rc==SQLITE_OK && (rc=sqlite3_step(s))==SQLITE_ROW){
    row++;sqlite3_int64 id=kind==3 && operations ? (sqlite3_int64)operations+row : row;
    sqlite3_int64 value=kind==4 ? (row-1)%seedRows+1 :
      pumadb_dml_update(kind) && operations ? ((sqlite3_int64)operations-seedRows+row)*3 : (sqlite3_int64)row*(kind==5?-3:3);
    if(audit) value++;
    if(parent) id=row;
    int columns=parent?1:kind==0?4:kind==6?3:2;
    sqlite3_int64 expected[]={id,value,kind==6?id*5:7,value*2};
    if(row>expectedRows || sqlite3_column_count(s)!=columns){rc=SQLITE_ERROR;break;}
    for(int column=0;column<columns;column++)
      if(sqlite3_column_type(s,column)!=SQLITE_INTEGER || sqlite3_column_int64(s,column)!=expected[column]){rc=SQLITE_ERROR;break;}
    if(rc==SQLITE_ROW) rc=SQLITE_OK;
  }
  if(rc==SQLITE_DONE) rc=row==expectedRows?SQLITE_OK:SQLITE_ERROR;
  int done=sqlite3_finalize(s);return rc?rc:done;
}

int pumadb_dml_verify(void *handle,int kind,int operations,int seedRows){
  PumaSqlBench *h=handle;
  if(!pumadb_dml_kind(kind) || operations<0 || seedRows<=0 || (pumadb_dml_update(kind) && operations%seedRows)) return SQLITE_MISUSE;
  int rc=pumadb_dml_verify_rows(h->db,kind==0 ? "SELECT id,value,stamp,doubled FROM t NOT INDEXED ORDER BY id" : kind==6 ? "SELECT id,value,tag FROM t NOT INDEXED ORDER BY id" : "SELECT id,value FROM t NOT INDEXED ORDER BY id",kind,operations,seedRows,0,0);
  if(rc==SQLITE_OK && kind==1) rc=pumadb_dml_verify_rows(h->db,"SELECT id,value FROM audit ORDER BY id",kind,operations,seedRows,1,0);
  if(rc==SQLITE_OK && kind==4) rc=pumadb_dml_verify_rows(h->db,"SELECT id FROM parent ORDER BY id",kind,operations,seedRows,0,1);
  if(rc==SQLITE_OK && (kind==0 || pumadb_dml_update(kind))) rc=pumadb_dml_verify_rows(h->db,kind==0 ? "SELECT id,value,stamp,doubled FROM t INDEXED BY ix_value ORDER BY value" : kind==6 ? "SELECT id,value,tag FROM t INDEXED BY ix_value ORDER BY id" : "SELECT id,value FROM t INDEXED BY ix_value ORDER BY id",kind,operations,seedRows,0,0);
  sqlite3_stmt *s=0;
  if(rc==SQLITE_OK) rc=sqlite3_prepare_v2(h->db,"PRAGMA foreign_key_check",-1,&s,0);
  if(rc==SQLITE_OK) rc=sqlite3_step(s)==SQLITE_DONE ? SQLITE_OK : SQLITE_CONSTRAINT_FOREIGNKEY;
  int done=sqlite3_finalize(s);if(rc==SQLITE_OK) rc=done;s=0;
  if(rc==SQLITE_OK) rc=sqlite3_prepare_v2(h->db,"PRAGMA integrity_check",-1,&s,0);
  if(rc==SQLITE_OK){
    rc=sqlite3_step(s);
    if(rc==SQLITE_ROW) rc=sqlite3_column_type(s,0)==SQLITE_TEXT && strcmp((const char*)sqlite3_column_text(s,0),"ok")==0 ? SQLITE_OK : SQLITE_CORRUPT;
    if(rc==SQLITE_OK) rc=sqlite3_step(s)==SQLITE_DONE?SQLITE_OK:SQLITE_CORRUPT;
  }
  done=sqlite3_finalize(s);return rc?rc:done;
}

int pumadb_dml_finalize(void *statement){return sqlite3_finalize(statement);}
