/* Investigation only: use the exact pinned native codecs; no production linkage. */
#include "../../vendor/sqlite/amalgamation/sqlite3.c"
SQLITE_API sqlite3_uint64 pumadb_codec_investigation(
  const sqlite3_uint64 *values, const unsigned char *encoded,
  unsigned int count, unsigned int rounds, int mode
){
  sqlite3_uint64 sum=0, decoded;
  unsigned char bytes[9];
  unsigned int r,i;
  for(r=0;r<rounds;r++){
    for(i=0;i<count;i++){
      if(mode==0){
        unsigned char *destination=(unsigned char *)encoded+i*9;
        int length=sqlite3PutVarint(destination,values[i]);
        sum+=length+destination[length-1];
      }else if(mode==1){
        sqlite3GetVarint(encoded+i*9,&decoded);
        sum+=decoded;
      }else{
        sqlite3PutVarint(bytes,values[i]);
        sqlite3GetVarint(bytes,&decoded);
        sum+=decoded;
      }
    }
  }
  return sum;
}
SQLITE_API int pumadb_investigation_put(unsigned char *bytes, sqlite3_uint64 value){
  return sqlite3PutVarint(bytes,value);
}
SQLITE_API int pumadb_investigation_get(const unsigned char *bytes, sqlite3_uint64 *value){
  return sqlite3GetVarint(bytes,value);
}
