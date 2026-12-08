/* Included by codec-benchmark.c after the unmodified SQLite amalgamation.
 * Record encoding executes SQLite's actual OP_MakeRecord; decoding calls its
 * actual sqlite3VdbeRecordUnpack. Both return independent owned data, matching
 * RecordCodec's public contract rather than comparing it with ephemeral Mem.
 */
typedef struct PumaRecordFixture {
  sqlite3 *db;
  Vdbe *vm;
  KeyInfo *key;
  unsigned char *record;
  int bytes;
  int fields;
} PumaRecordFixture;

SQLITE_API void *pumadb_record_open(const unsigned char *record, int bytes, int fields){
  PumaRecordFixture *f = calloc(1, sizeof(*f));
  Parse parse;
  UnpackedRecord unpacked;
  if( !f || sqlite3_open(":memory:", &f->db)!=SQLITE_OK ) { fprintf(stderr,"record helper failed at line %d: %s\n",__LINE__, f && f->db ? sqlite3_errmsg(f->db) : "no db"); abort(); }
  f->record = malloc(bytes);
  if( !f->record ) { fprintf(stderr,"record helper failed at line %d: %s\n",__LINE__, f && f->db ? sqlite3_errmsg(f->db) : "no db"); abort(); }
  memcpy(f->record, record, bytes);
  f->bytes = bytes;
  f->fields = fields;
  f->key = sqlite3KeyInfoAlloc(f->db, fields, 0);
  if( !f->key ) { fprintf(stderr,"record helper failed at line %d: %s\n",__LINE__, f && f->db ? sqlite3_errmsg(f->db) : "no db"); abort(); }
  f->key->enc = SQLITE_UTF8;
  memset(&parse, 0, sizeof(parse));
  parse.db = f->db;
  f->vm = sqlite3VdbeCreate(&parse);
  if( !f->vm ) { fprintf(stderr,"record helper failed at line %d: %s\n",__LINE__, f && f->db ? sqlite3_errmsg(f->db) : "no db"); abort(); }
  sqlite3VdbeAddOp3(f->vm, OP_MakeRecord, 1, fields, fields+1);
  sqlite3VdbeAddOp2(f->vm, OP_ResultRow, fields+1, 1);
  sqlite3VdbeAddOp2(f->vm, OP_Goto, 0, 1);
  sqlite3VdbeSetNumCols(f->vm, 1);
  parse.nMem = fields+1;
  sqlite3VdbeMakeReady(f->vm, &parse);
  memset(&unpacked, 0, sizeof(unpacked));
  unpacked.nField = (u16)fields;
  unpacked.pKeyInfo = f->key;
  unpacked.aMem = &f->vm->aMem[1];
  /* Bind byte-bearing registers to this context's owned copy. */
  sqlite3VdbeRecordUnpack(bytes, f->record, &unpacked);
  if( unpacked.nField!=fields ) { fprintf(stderr,"record helper failed at line %d: %s\n",__LINE__, f && f->db ? sqlite3_errmsg(f->db) : "no db"); abort(); }
  if( sqlite3_step((sqlite3_stmt*)f->vm)!=SQLITE_ROW ) { fprintf(stderr,"record helper failed at line %d: %s\n",__LINE__, f && f->db ? sqlite3_errmsg(f->db) : "no db"); abort(); }
  if( f->vm->aMem[fields+1].n!=bytes || memcmp(f->vm->aMem[fields+1].z,record,bytes) ) { fprintf(stderr,"record helper failed at line %d: %s\n",__LINE__, f && f->db ? sqlite3_errmsg(f->db) : "no db"); abort(); }
  return f;
}

static sqlite3_uint64 pumadb_record_bytes_sum(const unsigned char *bytes, int count){
  return (sqlite3_uint64)count + (count ? bytes[0]+bytes[count/2]+bytes[count-1] : 0);
}

SQLITE_API sqlite3_uint64 pumadb_record_batch(void *context, int operations, int mode){
  PumaRecordFixture *f = context;
  sqlite3_uint64 sum = 0;
  int i, column;
  for(i=0; i<operations; i++){
    if( mode==0 ){
      unsigned char *owned;
      Mem *out;
      if( sqlite3_step((sqlite3_stmt*)f->vm)!=SQLITE_ROW ) { fprintf(stderr,"record helper failed at line %d: %s\n",__LINE__, f && f->db ? sqlite3_errmsg(f->db) : "no db"); abort(); }
      out = &f->vm->aMem[f->fields+1];
      owned = malloc(out->n);
      if( !owned ) { fprintf(stderr,"record helper failed at line %d: %s\n",__LINE__, f && f->db ? sqlite3_errmsg(f->db) : "no db"); abort(); }
      memcpy(owned, out->z, out->n);
      __asm__ volatile("" : : "r"(owned) : "memory");
      sum += pumadb_record_bytes_sum(owned,out->n);
      free(owned);
    }else{
      UnpackedRecord unpacked;
      Mem *values = malloc(sizeof(Mem)*f->fields);
      if( !values ) { fprintf(stderr,"record helper failed at line %d: %s\n",__LINE__, f && f->db ? sqlite3_errmsg(f->db) : "no db"); abort(); }
      memset(&unpacked,0,sizeof(unpacked));
      unpacked.nField = (u16)f->fields;
      unpacked.pKeyInfo = f->key;
      unpacked.aMem = values;
      sqlite3VdbeRecordUnpack(f->bytes,f->record,&unpacked);
      /* Materialize the complete independently owned row before consuming it,
       * matching the lifetime of every array returned by RecordCodec.Decode. */
      for(column=0; column<unpacked.nField; column++){
        Mem *value = &values[column];
        if( value->flags & (MEM_Str|MEM_Blob) ){
          unsigned char *owned = malloc(value->n ? value->n : 1);
          if( !owned ) { fprintf(stderr,"record helper failed at line %d: %s\n",__LINE__, f && f->db ? sqlite3_errmsg(f->db) : "no db"); abort(); }
          memcpy(owned,value->z,value->n);
          __asm__ volatile("" : : "r"(owned) : "memory");
          value->z = (char*)owned;
          value->flags = (value->flags & ~MEM_Ephem) | MEM_Dyn;
          value->xDel = free;
        }
      }
      sum += unpacked.nField;
      for(column=0; column<unpacked.nField; column++){
        Mem *value = &values[column];
        if( value->flags & MEM_Int ) sum += (sqlite3_uint64)value->u.i;
        else if( value->flags & MEM_Real ){
          sqlite3_uint64 bits;
          memcpy(&bits,&value->u.r,sizeof(bits));
          sum += bits;
        }else if( value->flags & (MEM_Str|MEM_Blob) ){
          sum += pumadb_record_bytes_sum((const unsigned char*)value->z,value->n);
        }
      }
      for(column=0; column<unpacked.nField; column++){
        Mem *value = &values[column];
        if( value->flags & MEM_Dyn ) value->xDel(value->z);
      }
      free(values);
    }
  }
  return sum;
}

SQLITE_API void pumadb_record_close(void *context){
  PumaRecordFixture *f = context;
  sqlite3_finalize((sqlite3_stmt*)f->vm);
  sqlite3KeyInfoUnref(f->key);
  sqlite3_close(f->db);
  free(f->record);
  free(f);
}
