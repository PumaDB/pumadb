/* Included after the unmodified SQLite amalgamation. The production engine
 * never calls this helper; tests and benchmarks use its actual walChecksumBytes. */
SQLITE_API void pumadb_wal_checksum(
  const unsigned char *bytes, int length, int bigEndian,
  unsigned int s1, unsigned int s2, unsigned int *output
){
  int offset = 0;
  if( length<0 || (length&7) ) abort();
  output[0] = s1;
  output[1] = s2;
  /* Native only accepts positive chunks up to one maximum-size page. Empty
   * spans preserve the seed; larger managed spans are the same recurrence. */
  while( offset<length ){
    int count = length-offset;
    if( count>65536 ) count = 65536;
    walChecksumBytes(bigEndian==(SQLITE_BYTEORDER==4321),
      (u8*)bytes+offset,count,output,output);
    offset += count;
  }
}

SQLITE_API sqlite3_uint64 pumadb_wal_checksum_batch(
  const unsigned char *bytes, int length, int bigEndian, int operations
){
  unsigned int state[2] = { 0x12345678U, 0x9abcdef0U };
  int i;
  if( length<8 || length>65536 || (length&7) || operations<0 ) abort();
  for(i=0; i<operations; i++){
    walChecksumBytes(bigEndian==(SQLITE_BYTEORDER==4321),
      (u8*)bytes,length,state,state);
  }
  return ((sqlite3_uint64)state[0]<<32) | state[1];
}
