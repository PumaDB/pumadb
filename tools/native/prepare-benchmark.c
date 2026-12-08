/* Included by sql-benchmark.c. Prepare/finalize only; no measured sqlite3_step. */
static sqlite3_uint64 pumadb_prepare_hash_byte(sqlite3_uint64 hash, unsigned char value){
  return (hash ^ value) * UINT64_C(1099511628211);
}
static sqlite3_uint64 pumadb_prepare_hash_int(sqlite3_uint64 hash, unsigned value){
  for(int i=0;i<4;i++){hash=pumadb_prepare_hash_byte(hash,(unsigned char)value);value>>=8;}
  return hash;
}
static sqlite3_uint64 pumadb_prepare_hash_name(sqlite3_uint64 hash, const char *name){
  hash=pumadb_prepare_hash_byte(hash,name ? 1 : 0);
  if(name){
    while(*name) hash=pumadb_prepare_hash_byte(hash,(unsigned char)*name++);
    hash=pumadb_prepare_hash_byte(hash,0);
  }
  return hash;
}

int pumadb_prepare_validate(void *handle, const char *sql, int sqlBytes,
  int parameters, int columns, int consumedBytes, sqlite3_uint64 expectedMetadata
){
  PumaSqlBench *h=handle; sqlite3_stmt *statement=0; const char *tail=0;
  int rc=sqlite3_prepare_v2(h->db,sql,sqlBytes,&statement,&tail);
  if(rc==SQLITE_OK && (!statement || sqlite3_bind_parameter_count(statement)!=parameters
    || sqlite3_column_count(statement)!=columns || tail-sql!=consumedBytes
    || !sqlite3_stmt_readonly(statement))) rc=SQLITE_ERROR;
  if(rc==SQLITE_OK){
    sqlite3_uint64 hash=UINT64_C(14695981039346656037);
    hash=pumadb_prepare_hash_int(hash,(unsigned)parameters);
    for(int i=1;i<=parameters;i++) hash=pumadb_prepare_hash_name(hash,sqlite3_bind_parameter_name(statement,i));
    hash=pumadb_prepare_hash_int(hash,(unsigned)columns);
    for(int i=0;i<columns;i++) hash=pumadb_prepare_hash_name(hash,sqlite3_column_name(statement,i));
    if(hash!=expectedMetadata) rc=SQLITE_ERROR;
  }
  int done=sqlite3_finalize(statement);
  return rc==SQLITE_OK ? done : rc;
}

int pumadb_prepare_batch(void *handle, const char *sql, int sqlBytes, int count,
  int parameters, int columns, int consumedBytes, sqlite3_uint64 *checksum
){
  PumaSqlBench *h=handle; int rc=SQLITE_OK; sqlite3_uint64 sum=0;
  for(int i=0;i<count && rc==SQLITE_OK;i++){
    sqlite3_stmt *statement=0; const char *tail=0;
    rc=sqlite3_prepare_v2(h->db,sql,sqlBytes,&statement,&tail);
    if(rc==SQLITE_OK){
      int p=statement ? sqlite3_bind_parameter_count(statement) : -1;
      int c=statement ? sqlite3_column_count(statement) : -1;
      if(p!=parameters || c!=columns || tail-sql!=consumedBytes) rc=SQLITE_ERROR;
      else sum+=(sqlite3_uint64)p*31+(unsigned)c+(unsigned)consumedBytes;
    }
    int done=sqlite3_finalize(statement);
    if(rc==SQLITE_OK) rc=done;
  }
  *checksum=sum;return rc;
}

int pumadb_prepare_checkpoint(void *handle){
  return sqlite3_wal_checkpoint_v2(((PumaSqlBench*)handle)->db,0,SQLITE_CHECKPOINT_TRUNCATE,0,0);
}
