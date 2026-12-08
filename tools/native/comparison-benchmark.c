/* Included after the pinned amalgamation; exercise actual sqlite3MemCompare. */
typedef struct PumaComparisonFixture PumaComparisonFixture;
struct PumaComparisonFixture { Mem values[7]; };

SQLITE_API void *pumadb_comparison_open(void){
  static const unsigned char firstBlob[] = {1,2,3};
  static const unsigned char secondBlob[] = {9,8,7};
  PumaComparisonFixture *fixture = sqlite3_malloc64(sizeof(*fixture));
  int i;
  if( fixture==0 ) return 0;
  memset(fixture, 0, sizeof(*fixture));
  for(i=0; i<7; i++) fixture->values[i].enc = SQLITE_UTF8;
  fixture->values[0].flags = MEM_Null;
  fixture->values[1].flags = MEM_Int;
  fixture->values[1].u.i = -42;
  fixture->values[2].flags = MEM_Real;
  fixture->values[2].u.r = 1.5;
  fixture->values[3].flags = MEM_Str|MEM_Static|MEM_Term;
  fixture->values[3].z = "a";
  fixture->values[3].n = 1;
  fixture->values[4].flags = MEM_Str|MEM_Static|MEM_Term;
  fixture->values[4].z = "z";
  fixture->values[4].n = 1;
  fixture->values[5].flags = MEM_Blob|MEM_Static;
  fixture->values[5].z = (char*)firstBlob;
  fixture->values[5].n = sizeof(firstBlob);
  fixture->values[6].flags = MEM_Blob|MEM_Static;
  fixture->values[6].z = (char*)secondBlob;
  fixture->values[6].n = sizeof(secondBlob);
  return fixture;
}

SQLITE_API void pumadb_comparison_close(void *fixture){ sqlite3_free(fixture); }

SQLITE_API sqlite3_uint64 pumadb_comparison_batch(
  PumaComparisonFixture *fixture, const int *left, const int *right,
  unsigned int count, unsigned int rounds
){
  sqlite3_uint64 sum = 0;
  unsigned int round, i;
  for(round=0; round<rounds; round++) for(i=0; i<count; i++){
    int result = sqlite3MemCompare(&fixture->values[left[i]], &fixture->values[right[i]], 0);
    sum += ((result>0) - (result<0) + 1) * (left[i]+1);
  }
  return sum;
}
