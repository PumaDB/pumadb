/* Test/benchmark shim only. Production PumaDB never links native SQLite.
 * Includes the unmodified pinned amalgamation so these are SQLite's actual
 * internal codecs, with loop/interop costs amortized over a matching batch.
 */
#include "../../vendor/sqlite/amalgamation/sqlite3.c"

SQLITE_API sqlite3_uint64 pumadb_varint_batch(unsigned int rounds, unsigned int count){
  sqlite3_uint64 sum = 0;
  unsigned char bytes[9];
  unsigned int r, i;
  for(r=0; r<rounds; r++){
    for(i=0; i<count; i++){
      sqlite3_uint64 value = (sqlite3_uint64)i * 2000000003ULL;
      sqlite3_uint64 decoded;
      sqlite3PutVarint(bytes, value);
      sqlite3GetVarint(bytes, &decoded);
      sum += decoded;
    }
  }
  return sum;
}

SQLITE_API double pumadb_atof(const char *text){
  double result;
  sqlite3AtoF(text, &result);
  return result;
}

SQLITE_API int pumadb_get_varint(const unsigned char *bytes, sqlite3_uint64 *value){
  return sqlite3GetVarint(bytes, value);
}

SQLITE_API int pumadb_put_varint(unsigned char *bytes, sqlite3_uint64 value){
  return sqlite3PutVarint(bytes, value);
}

/* Production codec benchmark fixtures: offsets allow packed record headers as
 * well as padded slots. Every input contains a complete, validated varint. */
SQLITE_API sqlite3_uint64 pumadb_varint_fixture(
  const sqlite3_uint64 *values, unsigned char *bytes, const int *offsets,
  unsigned int count, unsigned int rounds, int mode
){
  sqlite3_uint64 sum = 0;
  unsigned int r, i;
  unsigned char scratch[9];
  if( mode==0 ){
    for(r=0; r<rounds; r++) for(i=0; i<count; i++){
      unsigned char *out = bytes + offsets[i];
      int n = sqlite3PutVarint(out, values[i]);
      sum += (sqlite3_uint64)(n + out[n-1]);
    }
  }else if( mode==1 ){
    for(r=0; r<rounds; r++) for(i=0; i<count; i++){
      sqlite3_uint64 value;
      sqlite3GetVarint(bytes + offsets[i], &value);
      sum += value;
    }
  }else{
    for(r=0; r<rounds; r++) for(i=0; i<count; i++){
      sqlite3_uint64 value;
      sqlite3PutVarint(scratch, values[i]);
      sqlite3GetVarint(scratch, &value);
      sum += value;
    }
  }
  return sum;
}

#include "record-benchmark.c"

#include "value-benchmark.c"

#include "comparison-benchmark.c"

#include "checksum-benchmark.c"
