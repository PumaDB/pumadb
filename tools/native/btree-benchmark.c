/* Test/benchmark only. Original pinned SQLite internal B-tree calls. */
#include "pager-benchmark.c"
#include "btree-index-benchmark.c"

void *pumadb_btree_open(const char *path, int synchronous){
  sqlite3 *db = pumadb_pager_open(path, synchronous);
  if(db && sqlite3_exec(db, "CREATE TABLE IF NOT EXISTS t(v BLOB)",0,0,0)!=SQLITE_OK){ sqlite3_close(db); return 0; }
  return db;
}
int pumadb_btree_insert(void *handle, unsigned count, const unsigned char *record, int length){
  sqlite3 *db=handle; Btree *tree=db->aDb[0].pBt; BtCursor cursor; int rc;
  memset(&cursor,0,sizeof(cursor)); sqlite3_mutex_enter(db->mutex); sqlite3BtreeEnter(tree);
  rc=sqlite3BtreeBeginTrans(tree,1,0);
  if(rc==SQLITE_OK) rc=sqlite3BtreeCursor(tree,2,1,0,&cursor);
  BtreePayload payload; memset(&payload,0,sizeof(payload)); payload.pData=record; payload.nData=length;
  for(unsigned i=1;i<=count && rc==SQLITE_OK;i++) { payload.nKey=i; rc=sqlite3BtreeInsert(&cursor,&payload,0,0); }
  sqlite3BtreeCloseCursor(&cursor);
  if(rc==SQLITE_OK) rc=sqlite3BtreeCommit(tree); else sqlite3BtreeRollback(tree,SQLITE_OK,0);
  sqlite3BtreeLeave(tree); sqlite3_mutex_leave(db->mutex); return rc;
}
/* Both paths copy the complete record, then consume its length and rowid. */
sqlite3_uint64 pumadb_btree_seek(void *handle, unsigned rows, unsigned count){
  sqlite3 *db=handle; Btree *tree=db->aDb[0].pBt; BtCursor cursor; int rc,res; unsigned char payload[128]; sqlite3_uint64 sum=0;
  memset(&cursor,0,sizeof(cursor)); sqlite3_mutex_enter(db->mutex); sqlite3BtreeEnter(tree);
  rc=sqlite3BtreeBeginTrans(tree,0,0);
  if(rc==SQLITE_OK) rc=sqlite3BtreeCursor(tree,2,0,0,&cursor);
  for(unsigned i=0;i<count && rc==SQLITE_OK;i++){
    sqlite3_int64 key=((sqlite3_uint64)i*7919)%rows+1;
    rc=sqlite3BtreeTableMoveto(&cursor,key,0,&res);
    if(rc==SQLITE_OK && res!=0) rc=SQLITE_CORRUPT;
    if(rc==SQLITE_OK){ unsigned length=sqlite3BtreePayloadSize(&cursor); if(length>sizeof(payload)) rc=SQLITE_TOOBIG;
      else { rc=sqlite3BtreePayload(&cursor,0,length,payload); sum+=key+length; if(length) sum+=payload[0]+payload[length/2]+payload[length-1]; }
    }
  }
  sqlite3BtreeCloseCursor(&cursor); sqlite3BtreeCommit(tree); sqlite3BtreeLeave(tree); sqlite3_mutex_leave(db->mutex);
  return rc==SQLITE_OK ? sum : UINT64_MAX;
}
sqlite3_uint64 pumadb_btree_scan(void *handle, unsigned passes){
  sqlite3 *db=handle; Btree *tree=db->aDb[0].pBt; BtCursor cursor; int rc,res; unsigned char payload[128]; sqlite3_uint64 sum=0;
  memset(&cursor,0,sizeof(cursor)); sqlite3_mutex_enter(db->mutex); sqlite3BtreeEnter(tree);
  rc=sqlite3BtreeBeginTrans(tree,0,0);
  if(rc==SQLITE_OK) rc=sqlite3BtreeCursor(tree,2,0,0,&cursor);
  for(unsigned pass=0;pass<passes && rc==SQLITE_OK;pass++){
    rc=sqlite3BtreeFirst(&cursor,&res);
    while(rc==SQLITE_OK && !res){ unsigned length=sqlite3BtreePayloadSize(&cursor);
      if(length>sizeof(payload)) {rc=SQLITE_TOOBIG;break;}
      rc=sqlite3BtreePayload(&cursor,0,length,payload); sum+=sqlite3BtreeIntegerKey(&cursor)+length; if(length) sum+=payload[0]+payload[length/2]+payload[length-1];
      if(rc==SQLITE_OK){ rc=sqlite3BtreeNext(&cursor,0); if(rc==SQLITE_DONE){rc=SQLITE_OK;break;} }
    }
  }
  sqlite3BtreeCloseCursor(&cursor); sqlite3BtreeCommit(tree); sqlite3BtreeLeave(tree); sqlite3_mutex_leave(db->mutex);
  return rc==SQLITE_OK ? sum : UINT64_MAX;
}

/* Additional ownership control only: retain the original caller-buffer jobs.
** Consume a fresh independently owned payload before releasing it each row.
** The compiler barrier retains the complete copy, as in record-benchmark.c. */
sqlite3_uint64 pumadb_btree_seek_owned(void *handle, unsigned rows, unsigned count){
  sqlite3 *db=handle; Btree *tree=db->aDb[0].pBt; BtCursor cursor; int rc,res; unsigned char *payload; sqlite3_uint64 sum=0;
  memset(&cursor,0,sizeof(cursor)); sqlite3_mutex_enter(db->mutex); sqlite3BtreeEnter(tree);
  rc=sqlite3BtreeBeginTrans(tree,0,0);
  if(rc==SQLITE_OK) rc=sqlite3BtreeCursor(tree,2,0,0,&cursor);
  for(unsigned i=0;i<count && rc==SQLITE_OK;i++){
    sqlite3_int64 key=((sqlite3_uint64)i*7919)%rows+1;
    rc=sqlite3BtreeTableMoveto(&cursor,key,0,&res);
    if(rc==SQLITE_OK && res!=0) rc=SQLITE_CORRUPT;
    if(rc==SQLITE_OK){ unsigned length=sqlite3BtreePayloadSize(&cursor); if(length>128) rc=SQLITE_TOOBIG;
      else { payload=malloc(length ? length : 1); if(!payload){rc=SQLITE_NOMEM;break;}
        rc=sqlite3BtreePayload(&cursor,0,length,payload); sum+=key+length; if(length) sum+=payload[0]+payload[length/2]+payload[length-1];
        __asm__ __volatile__("" : : "r"(payload) : "memory"); free(payload); }
    }
  }
  sqlite3BtreeCloseCursor(&cursor); sqlite3BtreeCommit(tree); sqlite3BtreeLeave(tree); sqlite3_mutex_leave(db->mutex);
  return rc==SQLITE_OK ? sum : UINT64_MAX;
}
sqlite3_uint64 pumadb_btree_scan_owned(void *handle, unsigned passes){
  sqlite3 *db=handle; Btree *tree=db->aDb[0].pBt; BtCursor cursor; int rc,res; unsigned char *payload; sqlite3_uint64 sum=0;
  memset(&cursor,0,sizeof(cursor)); sqlite3_mutex_enter(db->mutex); sqlite3BtreeEnter(tree);
  rc=sqlite3BtreeBeginTrans(tree,0,0);
  if(rc==SQLITE_OK) rc=sqlite3BtreeCursor(tree,2,0,0,&cursor);
  for(unsigned pass=0;pass<passes && rc==SQLITE_OK;pass++){
    rc=sqlite3BtreeFirst(&cursor,&res);
    while(rc==SQLITE_OK && !res){ unsigned length=sqlite3BtreePayloadSize(&cursor);
      if(length>128) {rc=SQLITE_TOOBIG;break;}
      payload=malloc(length ? length : 1); if(!payload){rc=SQLITE_NOMEM;break;}
      rc=sqlite3BtreePayload(&cursor,0,length,payload); sum+=sqlite3BtreeIntegerKey(&cursor)+length; if(length) sum+=payload[0]+payload[length/2]+payload[length-1];
      __asm__ __volatile__("" : : "r"(payload) : "memory"); free(payload);
      if(rc==SQLITE_OK){ rc=sqlite3BtreeNext(&cursor,0); if(rc==SQLITE_DONE){rc=SQLITE_OK;break;} }
    }
  }
  sqlite3BtreeCloseCursor(&cursor); sqlite3BtreeCommit(tree); sqlite3BtreeLeave(tree); sqlite3_mutex_leave(db->mutex);
  return rc==SQLITE_OK ? sum : UINT64_MAX;
}

/* Outside timing: compare every record byte and rowid, not only timed samples. */
int pumadb_btree_verify(void *handle, unsigned count, const unsigned char *record, int length){
  sqlite3 *db=handle; Btree *tree=db->aDb[0].pBt; BtCursor cursor; int rc,res;
  unsigned char payload[128]; unsigned row=0;
  if(length<0 || length>sizeof(payload)) return SQLITE_TOOBIG;
  memset(&cursor,0,sizeof(cursor)); sqlite3_mutex_enter(db->mutex); sqlite3BtreeEnter(tree);
  rc=sqlite3BtreeBeginTrans(tree,0,0);
  if(rc==SQLITE_OK) rc=sqlite3BtreeCursor(tree,2,0,0,&cursor);
  if(rc==SQLITE_OK) rc=sqlite3BtreeFirst(&cursor,&res);
  while(rc==SQLITE_OK && !res){
    if(++row>count || sqlite3BtreeIntegerKey(&cursor)!=row || sqlite3BtreePayloadSize(&cursor)!=length){rc=SQLITE_CORRUPT;break;}
    rc=sqlite3BtreePayload(&cursor,0,length,payload);
    if(rc==SQLITE_OK && memcmp(payload,record,length)!=0) rc=SQLITE_CORRUPT;
    if(rc==SQLITE_OK){rc=sqlite3BtreeNext(&cursor,0);if(rc==SQLITE_DONE){rc=SQLITE_OK;break;}}
  }
  if(rc==SQLITE_OK && row!=count) rc=SQLITE_CORRUPT;
  sqlite3BtreeCloseCursor(&cursor); sqlite3BtreeCommit(tree); sqlite3BtreeLeave(tree); sqlite3_mutex_leave(db->mutex);
  return rc;
}
