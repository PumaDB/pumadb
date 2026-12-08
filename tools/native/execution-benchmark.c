/* Included after sql-benchmark.c. Prepared, read-only SQL execution batches. */
static int pumadb_execution_columns(int kind){return kind==0 ? 2 : kind==3 ? 16 : 1;}
static int pumadb_execution_parameters(int kind){return kind==0 ? 2 : kind==1 ? 1 : 0;}

int pumadb_execution_metadata(void *handle, int kind){
  sqlite3_stmt *statement=handle;
  if(kind<0 || kind>3 || !statement) return SQLITE_MISUSE;
  int columns=pumadb_execution_columns(kind), parameters=pumadb_execution_parameters(kind);
  if(sqlite3_column_count(statement)!=columns || sqlite3_bind_parameter_count(statement)!=parameters
    || !sqlite3_stmt_readonly(statement)) return SQLITE_ERROR;
  for(int i=1;i<=parameters;i++){
    const char *name=sqlite3_bind_parameter_name(statement,i);
    if(!name || strcmp(name,i==1 ? "?1" : "?2")) return SQLITE_ERROR;
  }
  for(int i=0;i<columns;i++){
    const char *name=sqlite3_column_name(statement,i); char wide[8];
    const char *expected="value";
    if(kind==0) expected=i==0 ? "result" : "difference";
    if(kind==3){sqlite3_snprintf(sizeof(wide),wide,"c%02d",i);expected=wide;}
    if(!name || strcmp(name,expected)) return SQLITE_ERROR;
  }
  return SQLITE_OK;
}

int pumadb_execution_prepare(void *handle, const char *sql, int kind, void **output){
  PumaSqlBench *h=handle; sqlite3_stmt *statement=0;
  int rc=sqlite3_prepare_v2(h->db,sql,-1,&statement,0);
  if(rc==SQLITE_OK) rc=pumadb_execution_metadata(statement,kind);
  if(rc!=SQLITE_OK){sqlite3_finalize(statement);statement=0;}
  *output=statement;return rc;
}

static int pumadb_execution_run(sqlite3_stmt *statement, int kind, int executions,
  int seedRows, int verify, sqlite3_int64 *checksum
){
  if(kind<0 || kind>3 || executions<0 || seedRows<=0) return SQLITE_MISUSE;
  int rc=SQLITE_OK,columns=pumadb_execution_columns(kind);sqlite3_int64 sum=0;
  for(int i=0;i<executions && rc==SQLITE_OK;i++){
    sqlite3_int64 left=i%1000+1, right=((sqlite3_int64)i*7)%101+1;
    sqlite3_int64 id=((sqlite3_int64)i*7919)%seedRows+1;
    if(kind==0){
      rc=sqlite3_bind_int64(statement,1,left);
      if(rc==SQLITE_OK) rc=sqlite3_bind_int64(statement,2,right);
    }else if(kind==1) rc=sqlite3_bind_int64(statement,1,id);
    int row=0;
    while(rc==SQLITE_OK && (rc=sqlite3_step(statement))==SQLITE_ROW){
      row++;
      for(int column=0;column<columns;column++){
        sqlite3_int64 value=sqlite3_column_int64(statement,column);
        if(verify){
          sqlite3_int64 expected=kind==0 ? (column==0 ? left+right*3 : left-right)
            : kind==1 ? id*3 : (sqlite3_int64)row*3+(kind==3 ? column+1 : 0);
          if(sqlite3_column_type(statement,column)!=SQLITE_INTEGER || value!=expected){rc=SQLITE_ERROR;break;}
        }
        sum+=value;
      }
      if(rc==SQLITE_ROW) rc=SQLITE_OK;
    }
    if(rc==SQLITE_DONE) rc=row==(kind<=1 ? 1 : seedRows) ? SQLITE_OK : SQLITE_ERROR;
    int reset=sqlite3_reset(statement);if(rc==SQLITE_OK) rc=reset;
  }
  *checksum=sum;return rc;
}

int pumadb_execution_batch(void *statement, int kind, int executions, int rows, sqlite3_int64 *checksum){
  return pumadb_execution_run(statement,kind,executions,rows,0,checksum);
}
int pumadb_execution_verify(void *statement, int kind, int executions, int rows, sqlite3_int64 *checksum){
  int rc=pumadb_execution_metadata(statement,kind);
  return rc==SQLITE_OK ? pumadb_execution_run(statement,kind,executions,rows,1,checksum) : rc;
}
int pumadb_execution_finalize(void *statement){return sqlite3_finalize(statement);}

int pumadb_execution_parameter_validate(void *handle){
  sqlite3_stmt *s=handle;
  if(!s || sqlite3_bind_parameter_count(s)!=101 || sqlite3_column_count(s)!=5 || !sqlite3_stmt_readonly(s)) return SQLITE_ERROR;
  const int indices[]={1,2,100,101};const char *names[]={"?1",":named","?100",":tail"};
  for(int i=0;i<4;i++){
    const char *name=sqlite3_bind_parameter_name(s,indices[i]);
    if(!name || strcmp(name,names[i]) || sqlite3_bind_parameter_index(s,names[i])!=indices[i]) return SQLITE_ERROR;
  }
  if(sqlite3_bind_parameter_name(s,3)!=0 || sqlite3_bind_parameter_index(s,"?01")!=0) return SQLITE_ERROR;
  for(int i=0;i<5;i++){
    const char *name=sqlite3_column_name(s,i);
    if(!name || name[0]!='a'+i || name[1]!=0) return SQLITE_ERROR;
  }
  return SQLITE_OK;
}
int pumadb_execution_parameter_prepare(void *handle, const char *sql, void **output){
  PumaSqlBench *h=handle;sqlite3_stmt *s=0;
  int rc=sqlite3_prepare_v2(h->db,sql,-1,&s,0);
  if(rc==SQLITE_OK) rc=pumadb_execution_parameter_validate(s);
  if(rc!=SQLITE_OK){sqlite3_finalize(s);s=0;}
  *output=s;return rc;
}
int pumadb_execution_parameter_batch(void *handle, int count, sqlite3_int64 *checksum){
  sqlite3_stmt *s=handle;sqlite3_int64 sum=0;
  for(int i=0;i<count;i++){
    const char *name=sqlite3_bind_parameter_name(s,100);
    int index=sqlite3_bind_parameter_index(s,":tail");
    if(!name || strcmp(name,"?100") || index!=101) return SQLITE_ERROR;
    sum+=index+strlen(name);
  }
  *checksum=sum;return SQLITE_OK;
}
