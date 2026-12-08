/* Test-only trace observer. Uses the public SQLite column API; no engine
 * implementation is replaced. SQLite 3.54 test1.c uses opaque pointer tokens,
 * while tclsqlite.c trace_v2 supplies an integer statement address. */
#include <tcl.h>
#include <sqlite3.h>
#include <stdint.h>
#include <inttypes.h>
#include <stdio.h>
#include <string.h>
#ifdef _WIN32
#include <windows.h>
#endif

/* test1.c resolves both Tcl connection names and opaque fixture handles. */
extern int getDbPointer(Tcl_Interp *, const char *, sqlite3 **);
extern void *sqlite3TestTextToPtr(const char *);

/* Keep Tcl 8.5's modified UTF-8 and lone UTF-16 surrogate code units out of
 * the JSON byte stream without replacing them. JSON escapes retain each
 * code unit, while supplementary UTF-8 becomes a surrogate pair. */
static int json_ascii(sqlite3_str *out, const unsigned char *text, int count, int quote, int raw_errors) {
  if (quote) sqlite3_str_appendchar(out, 1, '"');
  for (int i = 0; i < count; ) {
    int first = i;
    unsigned cp = text[i++];
    if (cp < 128) {
      if (cp < 32) sqlite3_str_appendf(out, "\\u%04x", cp);
      else {
        if (quote && (cp == '"' || cp == '\\')) sqlite3_str_appendchar(out, 1, '\\');
        sqlite3_str_appendchar(out, 1, (char)cp);
      }
      continue;
    }
    if (cp < 0xc0 || cp >= 0xf5) goto invalid_byte;
    int remaining = cp < 0xe0 ? 1 : cp < 0xf0 ? 2 : 3;
    cp &= remaining == 1 ? 31 : remaining == 2 ? 15 : 7;
    for (int j = 0; j < remaining; j++) {
      if (i >= count || (text[i] & 0xc0) != 0x80) {
        /* The Tcl protocol never accepts arbitrary malformed byte strings
         * as metadata. Raw SQL/value bytes have their own hex transport. */
        goto invalid_byte;
      }
      cp = (cp << 6) | (text[i++] & 63);
    }
    if (cp > 0x10ffff) goto invalid_byte;
    if (cp <= 0xffff) sqlite3_str_appendf(out, "\\u%04x", cp);
    else {
      cp -= 0x10000;
      sqlite3_str_appendf(out, "\\u%04x\\u%04x", 0xd800 + (cp >> 10), 0xdc00 + (cp & 1023));
    }
    continue;
invalid_byte:
    if (!raw_errors) return 0;
    /* A corrupt on-disk identifier can occur verbatim in sqlite3_errmsg.
     * Surrogate-escape that byte; never drop the observation or replace it
     * with U+FFFD. This mode is only used for diagnostics/golden results. */
    sqlite3_str_appendf(out, "\\u%04x", 0xdc00 + text[first]);
    i = first + 1;
  }
  if (quote) sqlite3_str_appendchar(out, 1, '"');
  return 1;
}

static int json_ascii_command(ClientData unused, Tcl_Interp *interp, int argc, Tcl_Obj *const argv[]) {
  (void)unused;
  if (argc != 2) return TCL_ERROR;
  int count;
  const char *text = Tcl_GetStringFromObj(argv[1], &count);
  sqlite3_str *out = sqlite3_str_new(0);
  int valid = json_ascii(out, (const unsigned char *)text, count, 0, 0);
  char *result = sqlite3_str_finish(out);
  if (!result || !valid) {sqlite3_free(result); Tcl_SetResult(interp, "Invalid UTF-8 in JSON metadata", TCL_STATIC); return TCL_ERROR;}
  Tcl_SetObjResult(interp, Tcl_NewStringObj(result, -1));
  sqlite3_free(result);
  return TCL_OK;
}

static int json_lossless_string(ClientData unused, Tcl_Interp *interp, int argc, Tcl_Obj *const argv[]) {
  (void)unused;
  if (argc != 2) return TCL_ERROR;
  int count;
  const char *text = Tcl_GetStringFromObj(argv[1], &count);
  sqlite3_str *out = sqlite3_str_new(0);
  json_ascii(out, (const unsigned char *)text, count, 1, 1);
  char *result = sqlite3_str_finish(out);
  if (!result) return TCL_ERROR;
  Tcl_SetObjResult(interp, Tcl_NewStringObj(result, -1));
  sqlite3_free(result);
  return TCL_OK;
}

static int copy_object(ClientData unused, Tcl_Interp *interp, int argc, Tcl_Obj *const argv[]) {
  (void)unused;
  if (argc != 2) return TCL_ERROR;
  Tcl_SetObjResult(interp, Tcl_DuplicateObj(argv[1]));
  return TCL_OK;
}

/* Tcl 8.5's execution-leave trace stringifies a command's result before
 * invoking its observer. That changes a pure bytearray into a TEXT binding
 * on the next sqlite command. Observe leave through the object interface,
 * preserving the original result and connection ClientData exactly. */
typedef struct CommandObserver {
  Tcl_Interp *interp;
  Tcl_CmdInfo original;
  struct CommandObserver *next;
} CommandObserver;
static CommandObserver *command_observers;

static void command_observer_delete(ClientData data) {
  CommandObserver *owner = data;
  CommandObserver **entry = &command_observers;
  while (*entry && *entry != owner) entry = &(*entry)->next;
  if (*entry) *entry = owner->next;
  if (owner->original.deleteProc) owner->original.deleteProc(owner->original.deleteData);
  Tcl_Free((char *)owner);
}

static int command_observer_call(ClientData data, Tcl_Interp *interp, int argc, Tcl_Obj *const argv[]) {
  CommandObserver *owner = command_observers;
  while (owner && (owner->interp != interp || owner->original.objClientData != data)) owner = owner->next;
  if (!owner) {Tcl_SetResult(interp, "Missing native command observer", TCL_STATIC); return TCL_ERROR;}
  const char *method = argc > 1 ? Tcl_GetString(argv[1]) : "";
  int observe = !strcmp(method,"eval") || !strcmp(method,"one") || !strcmp(method,"onecolumn")
    || !strcmp(method,"exists") || !strcmp(method,"transaction") || !strcmp(method,"trace")
    || !strcmp(method,"trace_v2") || !strcmp(method,"profile");
  /* close may delete owner; do not dereference it after the real command. */
  Tcl_ObjCmdProc *procedure = owner->original.objProc;
  int code = procedure(data, interp, argc, argv);
  if (observe) {
    Tcl_Obj *result = Tcl_GetObjResult(interp);
    Tcl_IncrRefCount(result);
    Tcl_InterpState saved = Tcl_SaveInterpState(interp, code);
    Tcl_Obj *call[] = {Tcl_NewStringObj("m19_native_sql_event",-1), argv[0],
      Tcl_NewListObj(argc,argv), Tcl_NewIntObj(code), result, Tcl_NewStringObj("leave",-1)};
    for (int i=0;i<6;i++) Tcl_IncrRefCount(call[i]);
    int observed = Tcl_EvalObjv(interp,6,call,0);
    if (observed != TCL_OK) {
      Tcl_Obj *failure[] = {Tcl_NewStringObj("m19_emit",-1), Tcl_NewStringObj("transport-error",-1),
        Tcl_NewStringObj("",0), Tcl_DuplicateObj(Tcl_GetObjResult(interp)), Tcl_NewStringObj("failed",-1)};
      for (int i=0;i<5;i++) Tcl_IncrRefCount(failure[i]);
      Tcl_EvalObjv(interp,5,failure,0);
      for (int i=0;i<5;i++) Tcl_DecrRefCount(failure[i]);
    }
    for (int i=0;i<6;i++) Tcl_DecrRefCount(call[i]);
    Tcl_RestoreInterpState(interp,saved);
    Tcl_DecrRefCount(result);
  }
  return code;
}

static int command_observer_install(ClientData unused, Tcl_Interp *interp, int argc, Tcl_Obj *const argv[]) {
  (void)unused;
  Tcl_CmdInfo info;
  if (argc!=2 || !Tcl_GetCommandInfo(interp,Tcl_GetString(argv[1]),&info) || !info.objProc) return TCL_ERROR;
  if (info.objProc==command_observer_call) return TCL_OK;
  CommandObserver *owner=(CommandObserver *)Tcl_Alloc(sizeof(*owner));
  owner->interp=interp;owner->original=info;owner->next=command_observers;command_observers=owner;
  info.objProc=command_observer_call;info.deleteProc=command_observer_delete;info.deleteData=owner;
  if (!Tcl_SetCommandInfo(interp,Tcl_GetString(argv[1]),&info)) {command_observers=owner->next;Tcl_Free((char *)owner);return TCL_ERROR;}
  return TCL_OK;
}

static int statement_address(ClientData unused, Tcl_Interp *interp, int argc, Tcl_Obj *const argv[]) {
  (void)unused;
  if (argc != 2) return TCL_ERROR;
  Tcl_SetObjResult(interp, Tcl_NewWideIntObj((Tcl_WideInt)(uintptr_t)sqlite3TestTextToPtr(Tcl_GetString(argv[1]))));
  return TCL_OK;
}

static int total_changes(ClientData unused, Tcl_Interp *interp, int argc, Tcl_Obj *const argv[]) {
  sqlite3 *database;
  (void)unused;
  if (argc != 2 || getDbPointer(interp, Tcl_GetString(argv[1]), &database)) return TCL_ERROR;
  Tcl_SetObjResult(interp, Tcl_NewWideIntObj(sqlite3_total_changes64(database)));
  return TCL_OK;
}

/* Independent, explicitly seeded generator for the complete fpconv1 workloads.
 * The managed fixture implements these integer operations separately. Neither
 * side delegates SQL execution or floating-point conversion to the other. */
typedef struct NumericRandom {
  uint64_t state, count, digest;
} NumericRandom;
static void numeric_random(sqlite3_context *context, int argc, sqlite3_value **argv) {
  NumericRandom *p = sqlite3_user_data(context);
  (void)argc; (void)argv;
  p->state ^= p->state >> 12; p->state ^= p->state << 25; p->state ^= p->state >> 27;
  uint64_t raw = p->state * UINT64_C(2685821657736338717);
  sqlite3_int64 result = (sqlite3_int64)(raw & INT64_MAX);
  if (raw >> 63) result = -result;
  uint64_t bytes = (uint64_t)result;
  for (int i = 0; i < 8; i++) { p->digest = (p->digest ^ (bytes & 255)) * UINT64_C(1099511628211); bytes >>= 8; }
  p->count++;
  sqlite3_result_int64(context, result);
}
static void numeric_random_state(sqlite3_context *context, int argc, sqlite3_value **argv) {
  NumericRandom *p = sqlite3_user_data(context);
  char text[64];
  (void)argc; (void)argv;
  snprintf(text, sizeof text, "%" PRIu64 ":%016" PRIx64, p->count, p->digest);
  sqlite3_result_text(context, text, -1, SQLITE_TRANSIENT);
}
static int numeric_random_install(ClientData unused, Tcl_Interp *interp, int argc, Tcl_Obj *const argv[]) {
  sqlite3 *database;
  Tcl_WideInt seed;
  (void)unused;
  if (argc != 3 || getDbPointer(interp, Tcl_GetString(argv[1]), &database) ||
      Tcl_GetWideIntFromObj(interp, argv[2], &seed) != TCL_OK || seed == 0) return TCL_ERROR;
  NumericRandom *p = sqlite3_malloc(sizeof(*p));
  if (!p) return TCL_ERROR;
  p->state = (uint64_t)seed; p->count = 0; p->digest = UINT64_C(14695981039346656037);
  if (sqlite3_create_function_v2(database, "_m19_random", 0, SQLITE_UTF8, p,
       numeric_random, 0, 0, sqlite3_free) != SQLITE_OK) return TCL_ERROR;
  if (sqlite3_create_function_v2(database, "_m19_random_state", 0, SQLITE_UTF8, p,
       numeric_random_state, 0, 0, 0) != SQLITE_OK) return TCL_ERROR;
  return TCL_OK;
}

static int expanded_sql(ClientData unused, Tcl_Interp *interp, int argc, Tcl_Obj *const argv[]) {
  Tcl_WideInt address;
  (void)unused;
  if (argc != 2 || Tcl_GetWideIntFromObj(interp, argv[1], &address) != TCL_OK) return TCL_ERROR;
  char *sql = sqlite3_expanded_sql((sqlite3_stmt *)(uintptr_t)address);
  if (!sql) return TCL_ERROR;
  Tcl_SetObjResult(interp, Tcl_NewStringObj(sql, -1));
  sqlite3_free(sql);
  return TCL_OK;
}

/* ptrchng.test's public content counterpart. Observe each real representation
 * before another API may invalidate its pointer; never compare C addresses. */
static void conversion_hex(sqlite3_str *text, sqlite3_value *value, const char *method) {
  const unsigned char *bytes;
  int length;
  if (strcmp(method, "text16") == 0) {
    bytes = sqlite3_value_text16(value); length = sqlite3_value_bytes16(value);
  } else if (strcmp(method, "text") == 0) {
    bytes = sqlite3_value_text(value); length = sqlite3_value_bytes(value);
  } else {
    bytes = sqlite3_value_blob(value); length = sqlite3_value_bytes(value);
  }
  for (int i = 0; i < length; i++) sqlite3_str_appendf(text, "%02X", bytes[i]);
}
static void conversion_content(sqlite3_context *context, int argc, sqlite3_value **argv) {
  (void)argc;
  sqlite3_str *text = sqlite3_str_new(sqlite3_context_db_handle(context));
  conversion_hex(text, argv[0], (const char *)sqlite3_value_text(argv[1]));
  const char *middle = (const char *)sqlite3_value_text(argv[2]);
  int count = strcmp(middle, "bytes") == 0 ? sqlite3_value_bytes(argv[0]) :
              strcmp(middle, "bytes16") == 0 ? sqlite3_value_bytes16(argv[0]) : -1;
  sqlite3_str_append(text, "/", 1);
  conversion_hex(text, argv[0], (const char *)sqlite3_value_text(argv[3]));
  sqlite3_str_appendf(text, "/%d", count);
  sqlite3_result_text(context, sqlite3_str_finish(text), -1, sqlite3_free);
}
static int conversion_install(ClientData unused, Tcl_Interp *interp, int argc, Tcl_Obj *const argv[]) {
  sqlite3 *database;
  (void)unused;
  if (argc != 2 || getDbPointer(interp, Tcl_GetString(argv[1]), &database)) return TCL_ERROR;
  return sqlite3_create_function(database, "m19_conversion_content", 4, SQLITE_UTF8, 0,
      conversion_content, 0, 0) == SQLITE_OK ? TCL_OK : TCL_ERROR;
}

static int extended_code(ClientData unused, Tcl_Interp *interp, int argc, Tcl_Obj *const argv[]) {
  sqlite3 *database;
  (void)unused;
  if (argc != 2 || getDbPointer(interp, Tcl_GetString(argv[1]), &database)) return TCL_ERROR;
  /* sqlite3ErrName() does not name every extended code (including PINNED).
   * Observe the public numeric API before that test-only formatter loses bits. */
  Tcl_SetObjResult(interp, Tcl_NewIntObj(sqlite3_extended_errcode(database)));
  return TCL_OK;
}

static int utf8_string(ClientData unused, Tcl_Interp *interp, int argc, Tcl_Obj *const argv[]) {
  int bytes;
  (void)unused;
  if (argc != 2) return TCL_ERROR;
  const unsigned char *data = Tcl_GetByteArrayFromObj(argv[1], &bytes);
  /* tclsqlite.c dbEvalColumnValue uses a NUL-terminated string. The separate
   * typed observer retains every byte, so this façade cannot hide lost data. */
  const unsigned char *end = memchr(data, 0, (size_t)bytes);
  if (end) bytes = (int)(end - data);
  Tcl_SetObjResult(interp, Tcl_NewStringObj((const char *)data, bytes));
  return TCL_OK;
}

static int copy_string(ClientData unused, Tcl_Interp *interp, int argc, Tcl_Obj *const argv[]) {
  (void)unused;
  if (argc != 2) return TCL_ERROR;
  /* Match tclsqlite.c's fresh NULL display value, without inheriting the
   * caller's cached integer, byte-array or Tcl "string" representation. */
  Tcl_SetObjResult(interp, Tcl_NewStringObj(Tcl_GetString(argv[1]), -1));
  return TCL_OK;
}

static int utf8_counted(ClientData unused, Tcl_Interp *interp, int argc, Tcl_Obj *const argv[]) {
  int bytes;
  (void)unused;
  if (argc != 2) return TCL_ERROR;
  const unsigned char *data = Tcl_GetByteArrayFromObj(argv[1], &bytes);
  /* FTS tokenizer helpers use counted strings, including tokendata NULs. */
  Tcl_SetObjResult(interp, Tcl_NewStringObj((const char *)data, bytes));
  return TCL_OK;
}

static int observe(ClientData unused, Tcl_Interp *interp, int argc, Tcl_Obj *const argv[]) {
  Tcl_WideInt address;
  (void)unused;
  if (argc != 2 || Tcl_GetWideIntFromObj(interp, argv[1], &address) != TCL_OK) return TCL_ERROR;
  sqlite3_stmt *statement = (sqlite3_stmt *)(uintptr_t)address;
  Tcl_Obj *columns = Tcl_NewListObj(0, 0), *cells = Tcl_NewListObj(0, 0);
  sqlite3_str *column_json = sqlite3_str_new(0);
  sqlite3_str_appendchar(column_json, 1, '[');
  for (int i = 0; i < sqlite3_column_count(statement); i++) {
    const char *type;
    Tcl_Obj *value;
    char bits[17];
    switch (sqlite3_column_type(statement, i)) {
      case SQLITE_INTEGER: type = "integer"; value = Tcl_NewWideIntObj(sqlite3_column_int64(statement, i)); break;
      case SQLITE_FLOAT: {
        type = "real";
        double number = sqlite3_column_double(statement, i);
        uint64_t representation;
        memcpy(&representation, &number, sizeof representation);
        snprintf(bits, sizeof bits, "%016" PRIx64, representation);
        value = Tcl_NewStringObj(bits, 16);
        break;
      }
      case SQLITE_TEXT: type = "text-utf8"; value = Tcl_NewByteArrayObj(sqlite3_column_text(statement, i), sqlite3_column_bytes(statement, i)); break;
      case SQLITE_BLOB: type = "blob"; value = Tcl_NewByteArrayObj(sqlite3_column_blob(statement, i), sqlite3_column_bytes(statement, i)); break;
      default: type = "null"; value = Tcl_NewStringObj("", 0); break;
    }
    Tcl_Obj *pair[] = {Tcl_NewStringObj(type, -1), value};
    Tcl_ListObjAppendElement(interp, columns, Tcl_NewStringObj(sqlite3_column_name(statement, i), -1));
    const char *column = sqlite3_column_name(statement, i);
    if (i) sqlite3_str_appendchar(column_json, 1, ',');
    if (!json_ascii(column_json, (const unsigned char *)column, (int)strlen(column), 1, 0)) {
      sqlite3_free(sqlite3_str_finish(column_json));
      Tcl_SetResult(interp, "Invalid UTF-8 in column metadata", TCL_STATIC);
      return TCL_ERROR;
    }
    Tcl_ListObjAppendElement(interp, cells, Tcl_NewListObj(2, pair));
  }
  const char *sql = sqlite3_sql(statement);
  sqlite3_str_appendchar(column_json, 1, ']');
  char *names = sqlite3_str_finish(column_json);
  if (!names) return TCL_ERROR;
  Tcl_Obj *result[] = {columns, cells, Tcl_NewStringObj(sql ? sql : "", -1), Tcl_NewStringObj(names, -1)};
  sqlite3_free(names);
  Tcl_SetObjResult(interp, Tcl_NewListObj(4, result));
  return TCL_OK;
}

/* A test's trace registration must not displace the independent typed-row
 * observer. Use the public event tag rather than guessing whether a pointer
 * denotes a statement (ROW) or its connection (CLOSE). */
typedef struct TraceHub {
  sqlite3 *database;
  Tcl_Interp *interp;
  Tcl_Obj *name;
  struct TraceHub *next;
} TraceHub;
static TraceHub *trace_hubs;
static void trace_destroy(void *context) {
  TraceHub *hub = context;
  /* main.c destroys client data when close_v2 makes a zombie, before its
   * statements finish. Detach this observer before releasing its context. */
  sqlite3_trace_v2(hub->database, 0, 0, 0);
  TraceHub **entry = &trace_hubs;
  while (*entry && *entry != hub) entry = &(*entry)->next;
  if (*entry) *entry = hub->next;
  if (hub->name) Tcl_DecrRefCount(hub->name);
  Tcl_Free((char *)hub);
}
static int trace_event(unsigned type, void *context, void *pointer, void *extra) {
  TraceHub *hub = context;
  Tcl_Interp *interp = hub->interp;
  Tcl_InterpState saved = Tcl_SaveInterpState(interp, TCL_OK);
  Tcl_Obj *command = Tcl_NewListObj(0, 0);
  Tcl_IncrRefCount(command);
  Tcl_ListObjAppendElement(interp, command, Tcl_NewStringObj("m19_native_trace_event", -1));
  Tcl_ListObjAppendElement(interp, command, hub->name);
  Tcl_ListObjAppendElement(interp, command, Tcl_NewIntObj((int)type));
  Tcl_ListObjAppendElement(interp, command, Tcl_NewWideIntObj((Tcl_WideInt)(uintptr_t)pointer));
  Tcl_Obj *data = type == SQLITE_TRACE_PROFILE
    ? Tcl_NewWideIntObj(*(sqlite3_int64 *)extra)
    : Tcl_NewStringObj(type == SQLITE_TRACE_STMT ? (const char *)extra : "", -1);
  Tcl_ListObjAppendElement(interp, command, data);
  const char *sql = type == SQLITE_TRACE_CLOSE ? "" : sqlite3_sql((sqlite3_stmt *)pointer);
  Tcl_ListObjAppendElement(interp, command, Tcl_NewStringObj(sql ? sql : "", -1));
  if (Tcl_EvalObjEx(interp, command, TCL_EVAL_GLOBAL) != TCL_OK) {
    Tcl_Obj *failure = Tcl_NewListObj(0, 0);
    Tcl_IncrRefCount(failure);
    Tcl_ListObjAppendElement(interp, failure, Tcl_NewStringObj("m19_emit", -1));
    Tcl_ListObjAppendElement(interp, failure, Tcl_NewStringObj("transport-error", -1));
    Tcl_ListObjAppendElement(interp, failure, Tcl_NewStringObj("", -1));
    Tcl_ListObjAppendElement(interp, failure, Tcl_DuplicateObj(Tcl_GetObjResult(interp)));
    Tcl_ListObjAppendElement(interp, failure, Tcl_NewStringObj("failed", -1));
    Tcl_EvalObjEx(interp, failure, TCL_EVAL_GLOBAL);
    Tcl_DecrRefCount(failure);
  }
  Tcl_DecrRefCount(command);
  Tcl_RestoreInterpState(interp, saved);
  return SQLITE_OK;
}
static int trace_install(ClientData unused, Tcl_Interp *interp, int argc, Tcl_Obj *const argv[]) {
  sqlite3 *database;
  int mask;
  (void)unused;
  if (argc != 3 || getDbPointer(interp, Tcl_GetString(argv[1]), &database) ||
      Tcl_GetIntFromObj(interp, argv[2], &mask) != TCL_OK) return TCL_ERROR;
  TraceHub *hub = trace_hubs;
  while (hub && hub->database != database) hub = hub->next;
  if (!hub) {
    hub = (TraceHub *)Tcl_Alloc(sizeof(*hub));
    hub->database = database; hub->interp = interp; hub->name = 0;
    hub->next = trace_hubs; trace_hubs = hub;
    /* main.c emits TRACE_CLOSE before sqlite3_close checks for BUSY.
     * Client data survives BUSY but is released when close_v2 makes a zombie. */
    if (sqlite3_set_clientdata(database, "m19.trace.owner", hub, trace_destroy) != SQLITE_OK)
      return TCL_ERROR; /* SQLite invokes trace_destroy on allocation failure. */
  }
  if (hub->name) Tcl_DecrRefCount(hub->name);
  hub->name = Tcl_DuplicateObj(argv[1]); Tcl_IncrRefCount(hub->name);
  /* Legacy profile is dispatched through the same public PROFILE event. */
  sqlite3_profile(database, 0, 0);
  sqlite3_trace_v2(database, (unsigned)mask | SQLITE_TRACE_ROW | SQLITE_TRACE_CLOSE, trace_event, hub);
  return TCL_OK;
}

/* An upstream script may leave BLOB channels open. Tcl closes them while
 * deleting the interpreter, after script commands and output channels have
 * gone away. Detach our observer after the complete receipt, before that
 * teardown can invoke a callback on the dying interpreter. */
static int trace_shutdown(ClientData unused, Tcl_Interp *interp, int argc, Tcl_Obj *const argv[]) {
  (void)unused; (void)argv;
  if (argc != 1) return TCL_ERROR;
  TraceHub *hub = trace_hubs;
  while (hub) {
    TraceHub *next = hub->next;
    if (hub->interp == interp) {
      sqlite3_trace_v2(hub->database, 0, 0, 0);
      sqlite3_set_clientdata(hub->database, "m19.trace.owner", 0, 0);
    }
    hub = next;
  }
  return TCL_OK;
}

/* Register the actual upstream language-aware tokenizer through SQLite's
 * native module API. This avoids exposing a process-specific pointer as a
 * purported managed SQL value in the modern schedule. */
static int fts4_test_tokenizer_install(ClientData unused, Tcl_Interp *interp, int argc, Tcl_Obj *const argv[]) {
  sqlite3 *database;
  sqlite3_stmt *statement = 0;
  (void)unused;
  if (argc != 2 || getDbPointer(interp, Tcl_GetString(argv[1]), &database)) return TCL_ERROR;
  if (Tcl_EvalEx(interp, "fts3_test_tokenizer", -1, TCL_EVAL_GLOBAL) != TCL_OK) return TCL_ERROR;
  Tcl_Obj *module = Tcl_GetObjResult(interp);
  Tcl_IncrRefCount(module);
  int bytes = 0, enabled = 0;
  unsigned char *pointer = Tcl_GetByteArrayFromObj(module, &bytes);
  int rc = sqlite3_db_config(database, SQLITE_DBCONFIG_ENABLE_FTS3_TOKENIZER, -1, &enabled);
  if (rc == SQLITE_OK) rc = sqlite3_db_config(database, SQLITE_DBCONFIG_ENABLE_FTS3_TOKENIZER, 1, 0);
  if (rc == SQLITE_OK) rc = sqlite3_prepare_v2(database, "SELECT fts3_tokenizer('testtokenizer',?1)", -1, &statement, 0);
  if (rc == SQLITE_OK) rc = sqlite3_bind_blob(statement, 1, pointer, bytes, SQLITE_STATIC);
  if (rc == SQLITE_OK) { rc = sqlite3_step(statement); if (rc == SQLITE_ROW) rc = SQLITE_OK; }
  int finished = sqlite3_finalize(statement);
  if (rc == SQLITE_OK) rc = finished;
  sqlite3_db_config(database, SQLITE_DBCONFIG_ENABLE_FTS3_TOKENIZER, enabled, 0);
  Tcl_DecrRefCount(module);
  if (rc != SQLITE_OK) { Tcl_SetObjResult(interp, Tcl_NewStringObj(sqlite3_errmsg(database), -1)); return TCL_ERROR; }
  Tcl_ResetResult(interp);
  return TCL_OK;
}

#ifdef _WIN32
/* Abruptly cut only the child PID obtained from an owned Tcl pipe. No managed
 * finally/disposal code runs; the subsequent Tcl close verifies exit 137. */
static int terminate_process(ClientData unused, Tcl_Interp *interp, int argc, Tcl_Obj *const argv[]) {
  Tcl_WideInt pid;
  (void)unused;
  if (argc != 2 || Tcl_GetWideIntFromObj(interp, argv[1], &pid) != TCL_OK) return TCL_ERROR;
  if (pid <= 0 || pid > UINT32_MAX || pid == GetCurrentProcessId()) return TCL_ERROR;
  HANDLE child = OpenProcess(PROCESS_TERMINATE | SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION, FALSE, (DWORD)pid);
  if (!child) return TCL_ERROR;
  DWORD code = 0;
  int ok = TerminateProcess(child, 137) && WaitForSingleObject(child, 5000) == WAIT_OBJECT_0
    && GetExitCodeProcess(child, &code) && code == 137;
  CloseHandle(child);
  if (!ok) return TCL_ERROR;
  Tcl_SetObjResult(interp, Tcl_NewIntObj((int)code));
  return TCL_OK;
}
#endif

int M19observer_Init(Tcl_Interp *interp) {
#ifdef _WIN32
  Tcl_CreateObjCommand(interp, "m19_terminate_process", terminate_process, 0, 0);
#endif
  Tcl_CreateObjCommand(interp, "m19_native_fts4_test_tokenizer", fts4_test_tokenizer_install, 0, 0);
  Tcl_CreateObjCommand(interp, "m19_native_command_observer", command_observer_install, 0, 0);
  Tcl_CreateObjCommand(interp, "m19_json_ascii", json_ascii_command, 0, 0);
  Tcl_CreateObjCommand(interp, "m19_json_lossless_string", json_lossless_string, 0, 0);
  Tcl_CreateObjCommand(interp, "m19_copy_object", copy_object, 0, 0);
  Tcl_CreateObjCommand(interp, "m19_native_statement_address", statement_address, 0, 0);
  Tcl_CreateObjCommand(interp, "m19_native_total_changes", total_changes, 0, 0);
  Tcl_CreateObjCommand(interp, "m19_native_conversion_install", conversion_install, 0, 0);
  Tcl_CreateObjCommand(interp, "m19_native_trace_install", trace_install, 0, 0);
  Tcl_CreateObjCommand(interp, "m19_native_trace_shutdown", trace_shutdown, 0, 0);
  Tcl_CreateObjCommand(interp, "m19_native_random_install", numeric_random_install, 0, 0);
  Tcl_CreateObjCommand(interp, "m19_sql_row", observe, 0, 0);
  Tcl_CreateObjCommand(interp, "m19_expanded_sql", expanded_sql, 0, 0);
  Tcl_CreateObjCommand(interp, "m19_native_extended_code", extended_code, 0, 0);
  Tcl_CreateObjCommand(interp, "m19_utf8_string", utf8_string, 0, 0);
  Tcl_CreateObjCommand(interp, "m19_copy_string", copy_string, 0, 0);
  Tcl_CreateObjCommand(interp, "m19_utf8_counted", utf8_counted, 0, 0);
  return TCL_OK;
}
