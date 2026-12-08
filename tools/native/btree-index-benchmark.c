/* Included by btree-benchmark.c: benchmark-only original SQLite index APIs. */
typedef struct PumaIndexBench {
  sqlite3 *db;
  Btree *tree;
  KeyInfo *key;
  BtCursor cursor;
  int cursorOpen;
} PumaIndexBench;

/* SQL constructs the shared physical fixture outside the measured region. */
int pumadb_btree_index_fixture(const char *path, unsigned rows){
  sqlite3 *db=pumadb_pager_open(path,1);
  sqlite3_stmt *stmt=0;
  int rc=db ? SQLITE_OK : SQLITE_CANTOPEN;
  if(rc==SQLITE_OK) rc=sqlite3_exec(db,
    "CREATE TABLE t(v INTEGER); CREATE INDEX ix ON t(v); BEGIN;",0,0,0);
  if(rc==SQLITE_OK) rc=sqlite3_prepare_v2(db,
    "INSERT INTO t(rowid,v) VALUES(?1,?2)",-1,&stmt,0);
  for(unsigned id=1; id<=rows && rc==SQLITE_OK; id++){
    rc=sqlite3_bind_int64(stmt,1,id);
    if(rc==SQLITE_OK) rc=sqlite3_bind_int64(stmt,2,(sqlite3_int64)id*3);
    if(rc==SQLITE_OK){rc=sqlite3_step(stmt); if(rc==SQLITE_DONE) rc=SQLITE_OK;}
    if(rc==SQLITE_OK) rc=sqlite3_reset(stmt);
  }
  sqlite3_finalize(stmt);
  if(rc==SQLITE_OK) rc=sqlite3_exec(db,"COMMIT",0,0,0);
  if(rc==SQLITE_OK) rc=sqlite3_wal_checkpoint_v2(db,0,SQLITE_CHECKPOINT_TRUNCATE,0,0);
  if(db){int closeRc=sqlite3_close(db); if(rc==SQLITE_OK) rc=closeRc;}
  return rc;
}

void *pumadb_btree_index_open(const char *path){
  PumaIndexBench *state=sqlite3_malloc64(sizeof(*state));
  if(!state) return 0;
  memset(state,0,sizeof(*state));
  state->db=pumadb_pager_open(path,1);
  if(!state->db){sqlite3_free(state);return 0;}
  state->tree=state->db->aDb[0].pBt;
  sqlite3_mutex_enter(state->db->mutex); sqlite3BtreeEnter(state->tree);
  int rc=sqlite3BtreeBeginTrans(state->tree,0,0);
  if(rc==SQLITE_OK){
    state->key=sqlite3KeyInfoAlloc(state->db,1,1);
    if(!state->key) rc=SQLITE_NOMEM;
  }
  if(rc==SQLITE_OK){
    /* Integer-only fixture; NULL collation pointers select binary comparison. */
    rc=sqlite3BtreeCursor(state->tree,3,0,state->key,&state->cursor);
    if(rc==SQLITE_OK) state->cursorOpen=1;
  }
  if(rc!=SQLITE_OK){
    if(state->cursorOpen) sqlite3BtreeCloseCursor(&state->cursor);
    sqlite3KeyInfoUnref(state->key);
    sqlite3BtreeCommit(state->tree);
  }
  sqlite3BtreeLeave(state->tree); sqlite3_mutex_leave(state->db->mutex);
  if(rc!=SQLITE_OK){sqlite3_close(state->db);sqlite3_free(state);return 0;}
  return state;
}

/* The cursor and KeyInfo are retained across the warmup and measured batches. */
sqlite3_uint64 pumadb_btree_index_seek(void *handle, unsigned rows, unsigned count){
  PumaIndexBench *state=handle;
  Mem value; UnpackedRecord record; unsigned char bytes[32];
  sqlite3_uint64 sum=0; int rc=SQLITE_OK,res=0;
  if(!rows) return UINT64_MAX;
  memset(&value,0,sizeof(value)); memset(&record,0,sizeof(record));
  value.flags=MEM_Int; value.db=state->db;
  record.pKeyInfo=state->key; record.aMem=&value; record.nField=1;
  record.default_rc=0;
  sqlite3_mutex_enter(state->db->mutex); sqlite3BtreeEnter(state->tree);
  for(unsigned i=0; i<count && rc==SQLITE_OK; i++){
    sqlite3_int64 id=((sqlite3_uint64)i*7919)%rows+1;
    value.u.i=id*3; record.eqSeen=0;
    rc=sqlite3BtreeIndexMoveto(&state->cursor,&record,&res);
    if(rc==SQLITE_OK && res!=0) rc=SQLITE_CORRUPT;
    if(rc==SQLITE_OK){
      unsigned length=sqlite3BtreePayloadSize(&state->cursor);
      if(!length || length>sizeof(bytes)){rc=SQLITE_CORRUPT;break;}
      rc=sqlite3BtreePayload(&state->cursor,0,length,bytes);
      if(rc==SQLITE_OK) sum+=id+length+bytes[0]+bytes[length/2]+bytes[length-1];
    }
  }
  sqlite3BtreeLeave(state->tree); sqlite3_mutex_leave(state->db->mutex);
  return rc==SQLITE_OK ? sum : UINT64_MAX;
}

/* Additional malloc-owned payload control; original seeks remain unchanged. */
sqlite3_uint64 pumadb_btree_index_seek_owned(void *handle, unsigned rows, unsigned count){
  PumaIndexBench *state=handle;
  Mem value; UnpackedRecord record; unsigned char *bytes;
  sqlite3_uint64 sum=0; int rc=SQLITE_OK,res=0;
  if(!rows) return UINT64_MAX;
  memset(&value,0,sizeof(value)); memset(&record,0,sizeof(record));
  value.flags=MEM_Int; value.db=state->db;
  record.pKeyInfo=state->key; record.aMem=&value; record.nField=1;
  record.default_rc=0;
  sqlite3_mutex_enter(state->db->mutex); sqlite3BtreeEnter(state->tree);
  for(unsigned i=0; i<count && rc==SQLITE_OK; i++){
    sqlite3_int64 id=((sqlite3_uint64)i*7919)%rows+1;
    value.u.i=id*3; record.eqSeen=0;
    rc=sqlite3BtreeIndexMoveto(&state->cursor,&record,&res);
    if(rc==SQLITE_OK && res!=0) rc=SQLITE_CORRUPT;
    if(rc==SQLITE_OK){
      unsigned length=sqlite3BtreePayloadSize(&state->cursor);
      if(!length || length>32){rc=SQLITE_CORRUPT;break;}
      bytes=malloc(length); if(!bytes){rc=SQLITE_NOMEM;break;}
      rc=sqlite3BtreePayload(&state->cursor,0,length,bytes);
      if(rc==SQLITE_OK) sum+=id+length+bytes[0]+bytes[length/2]+bytes[length-1];
      __asm__ __volatile__("" : : "r"(bytes) : "memory"); free(bytes);
    }
  }
  sqlite3BtreeLeave(state->tree); sqlite3_mutex_leave(state->db->mutex);
  return rc==SQLITE_OK ? sum : UINT64_MAX;
}

/* Outside timing, validate every complete record and the exact record count. */
int pumadb_btree_index_verify(void *handle, unsigned rows,
  const unsigned char *expected, const int *offsets, int totalBytes
){
  PumaIndexBench *state=handle;
  unsigned char bytes[32]; unsigned row=0; int rc,res=0;
  if(totalBytes<0 || offsets[0]!=0 || offsets[rows]!=totalBytes) return SQLITE_MISUSE;
  sqlite3_mutex_enter(state->db->mutex); sqlite3BtreeEnter(state->tree);
  rc=sqlite3BtreeFirst(&state->cursor,&res);
  while(rc==SQLITE_OK && !res){
    if(row>=rows){rc=SQLITE_CORRUPT;break;}
    int length=offsets[row+1]-offsets[row];
    if(offsets[row]<0 || length<=0 || length>sizeof(bytes) || offsets[row+1]>totalBytes
      || sqlite3BtreePayloadSize(&state->cursor)!=(unsigned)length){rc=SQLITE_CORRUPT;break;}
    rc=sqlite3BtreePayload(&state->cursor,0,length,bytes);
    if(rc==SQLITE_OK && memcmp(bytes,expected+offsets[row],length)!=0) rc=SQLITE_CORRUPT;
    row++;
    if(rc==SQLITE_OK){rc=sqlite3BtreeNext(&state->cursor,0);if(rc==SQLITE_DONE){rc=SQLITE_OK;break;}}
  }
  if(rc==SQLITE_OK && row!=rows) rc=SQLITE_CORRUPT;
  Mem value; UnpackedRecord key;
  memset(&value,0,sizeof(value)); memset(&key,0,sizeof(key));
  value.flags=MEM_Int; value.db=state->db;
  key.pKeyInfo=state->key; key.aMem=&value; key.nField=1;
  for(unsigned i=0; i<rows && rc==SQLITE_OK; i++){
    unsigned id=(unsigned)(((sqlite3_uint64)i*7919)%rows+1);
    int length=offsets[id]-offsets[id-1];
    value.u.i=(sqlite3_int64)id*3; key.eqSeen=0;
    rc=sqlite3BtreeIndexMoveto(&state->cursor,&key,&res);
    if(rc==SQLITE_OK && (res!=0 || sqlite3BtreePayloadSize(&state->cursor)!=(unsigned)length)) rc=SQLITE_CORRUPT;
    if(rc==SQLITE_OK) rc=sqlite3BtreePayload(&state->cursor,0,length,bytes);
    if(rc==SQLITE_OK && memcmp(bytes,expected+offsets[id-1],length)!=0) rc=SQLITE_CORRUPT;
  }
  sqlite3BtreeLeave(state->tree); sqlite3_mutex_leave(state->db->mutex);
  return rc;
}

int pumadb_btree_index_close(void *handle){
  PumaIndexBench *state=handle;
  sqlite3_mutex_enter(state->db->mutex); sqlite3BtreeEnter(state->tree);
  sqlite3BtreeCloseCursor(&state->cursor);
  int rc=sqlite3BtreeCommit(state->tree);
  sqlite3KeyInfoUnref(state->key);
  sqlite3BtreeLeave(state->tree); sqlite3_mutex_leave(state->db->mutex);
  int closeRc=sqlite3_close(state->db);
  sqlite3_free(state);
  return rc==SQLITE_OK ? closeRc : rc;
}
