/* Included after the pinned amalgamation by codec-benchmark.c. These jobs call
 * the actual value/affinity/translation routines, never a reimplementation. */
SQLITE_API sqlite3_uint64 pumadb_value_fixture(
  sqlite3 *db, const unsigned char *bytes, int length, unsigned int count, int mode, int encoding
){
  sqlite3_uint64 sum = 0;
  unsigned int i;
  for(i=0; i<count; i++){
    Mem value;
    /* The affinity-only case is pure; prohibit loop-invariant hoisting of
     * reads from the externally supplied fixture without emitted CPU work. */
    __asm__ __volatile__("" ::: "memory");
    memset(&value, 0, sizeof(value));
    value.db = db;
    value.flags = MEM_Str|MEM_Static|MEM_Term;
    value.enc = (u8)encoding;
    value.z = (char*)bytes;
    value.n = length;
    if( mode==0 ){
      applyNumericAffinity(&value, 1);
      sum += (sqlite3_uint64)sqlite3VdbeIntValue(&value);
      sum += (value.flags & MEM_Int) ? 1 : (value.flags & MEM_Real) ? 2 : 3;
    }else if( mode==1 ){
      if( sqlite3VdbeMemTranslate(&value, encoding==SQLITE_UTF8 ? SQLITE_UTF16LE : SQLITE_UTF8)!=SQLITE_OK ) return 0;
      sum += (sqlite3_uint64)value.n + (unsigned char)value.z[0] + (unsigned char)value.z[value.n-1];
    }else{
      sum += (sqlite3_uint64)sqlite3AffinityType((const char*)bytes, 0);
    }
    sqlite3VdbeMemRelease(&value);
  }
  return sum;
}
