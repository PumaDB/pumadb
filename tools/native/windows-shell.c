/* Test-only CLI launcher. Keep the pinned shell.c and sqlite3.c unchanged.
** shell.c's UTF-16 wmain adapter excludes __MINGW32__. Use the same Windows
** argument conversion for LLVM-MinGW so reference tests accept Unicode paths.
** Source comparison: shell.c, "Use the wmain() entry point on Windows".
*/
#define main pumadb_shell_main
#include "../../vendor/sqlite/amalgamation/shell.c"
#undef main

int wmain(int argc, wchar_t **wide_argv){
  int i, result = EXIT_FAILURE;
  char **argv = calloc((size_t)argc + 1, sizeof(char*));
  DWORD mode = 0;
  HANDLE output = GetStdHandle(STD_OUTPUT_HANDLE);
  if( argv==0 ) return EXIT_FAILURE;
  for(i=0; i<argc; i++){
    int bytes = WideCharToMultiByte(CP_UTF8, 0, wide_argv[i], -1, 0, 0, 0, 0);
    if( bytes==0 || (argv[i]=malloc((size_t)bytes))==0 ) goto cleanup;
    if( WideCharToMultiByte(CP_UTF8, 0, wide_argv[i], -1, argv[i], bytes, 0, 0)==0 ){
      goto cleanup;
    }
  }
  if( GetConsoleMode(output, &mode) ){
    SetConsoleMode(output, mode | ENABLE_VIRTUAL_TERMINAL_PROCESSING);
  }
  _setmode(_fileno(stdout), _O_BINARY);
  result = pumadb_shell_main(argc, argv);
cleanup:
  for(i=0; i<argc; i++) free(argv[i]);
  free(argv);
  return result;
}
