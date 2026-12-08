/* Test-only fixed ABI wrappers. Variadic sqlite3_test_control/db_config cannot
** be called as fixed-argument function pointers on Apple ARM64. */
#include <assert.h>
#include "../../../vendor/sqlite/source/test/fuzzinvariants.c"
#include "public-fuzz-decode.inc"
#ifdef _WIN32
# define EXPORT __declspec(dllexport)
#else
# define EXPORT __attribute__((visibility("default")))
#endif
EXPORT void pumadb_fuzz_seed(sqlite3 *db){
  sqlite3_test_control(SQLITE_TESTCTRL_PRNG_SEED, 1, db);
}
EXPORT void pumadb_fuzz_optimizations(sqlite3 *db, unsigned mask){
  sqlite3_test_control(SQLITE_TESTCTRL_OPTIMIZATIONS, db, mask);
}
EXPORT int pumadb_fuzz_config(sqlite3 *db, int setting, int value, int *actual){
  return sqlite3_db_config(db, setting, value, actual);
}
EXPORT void pumadb_fuzz_size_limit(sqlite3 *db, sqlite3_int64 maximum){
  sqlite3_file_control(db, "main", SQLITE_FCNTL_SIZE_LIMIT, &maximum);
}
EXPORT char *pumadb_fuzz_invariant_sql(sqlite3_stmt *statement, int ordinal){
  return fuzz_invariant_sql(statement, ordinal);
}
EXPORT int pumadb_fuzz_invariant(sqlite3 *db, sqlite3_stmt *stmt,
  int ordinal, int row, int rows, int *corrupt, unsigned mask){
  return fuzz_invariant(db, stmt, ordinal, row, rows, corrupt, 0, mask);
}
EXPORT int pumadb_fuzz_is_combined(unsigned char *input, int length){
  return isDbSql(input, length);
}
EXPORT int pumadb_fuzz_decode(unsigned char *input, int length,
  unsigned char **image, int *imageLength){
  return decodeDatabase(input, length, image, imageLength);
}
