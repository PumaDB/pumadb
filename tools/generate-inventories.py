#!/usr/bin/env python3
"""Regenerate scope inventories from pinned headers, source and actual library probes."""
import argparse
import json
import re
from pathlib import Path
from api_m10 import classify as classify_m10

ROOT = Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser()
parser.add_argument("--artifacts-only", action="store_true", help="Keep host-specific probes in artifacts without rewriting reference documentation.")
args = parser.parse_args()
SOURCE = ROOT / "vendor/sqlite/source"
HEADER = ROOT / "vendor/sqlite/amalgamation/sqlite3.h"
OUT = ROOT / "artifacts/inventories"
OUT.mkdir(parents=True, exist_ok=True)
profiles = {name: json.loads((ROOT / f"artifacts/native/{name}/metadata.json").read_text()) for name in ("default", "enabled")}
exports = set(profiles["enabled"]["exports"])


def write_json(name, value):
    (OUT / name).write_text(json.dumps(value, indent=2) + "\n")


def write_reference(name, value):
    if not args.artifacts_only:
        (ROOT / "docs/reference" / name).write_text(value)


def escape(value):
    return str(value).replace("|", "\\|").replace("\n", " ")


def table(columns, rows):
    return "| " + " | ".join(columns) + " |\n| " + " | ".join("---" for _ in columns) + " |\n" + "".join("| " + " | ".join(escape(v) for v in row) + " |\n" for row in rows)


def api_classification(name, declaration, kind):
    # Result-code vocabulary is retained even if a similarly named feature is excluded.
    # BUSY_SNAPSHOT is central WAL behavior, not the optional sqlite3_snapshot API.
    result_pattern = r"SQLITE_(?:OK|ERROR|INTERNAL|PERM|ABORT|BUSY|LOCKED|NOMEM|READONLY|INTERRUPT|IOERR|CORRUPT|NOTFOUND|FULL|CANTOPEN|PROTOCOL|EMPTY|SCHEMA|TOOBIG|CONSTRAINT|MISMATCH|MISUSE|NOLFS|AUTH|FORMAT|RANGE|NOTADB|NOTICE|WARNING|ROW|DONE)(?:_|$)"
    if kind == "constant" and re.match(result_pattern, name):
        return ("retained", "PumaDB.Core.ResultCode (exact numeric value)", "Value", "Primary/extended SQLite error or step status; does not enable a feature", "PrimitiveTests.PinnedResultCodesAndLimits / subsystem errors")
    if name == "SQLITE3_H":
        return ("excluded", "Source-only C header include guard; no managed API", "Not a runtime value", "Not applicable", "Generated header inventory")
    optional_prefixes = ("sqlite3session_", "sqlite3changeset_", "sqlite3changegroup_", "sqlite3rebaser_", "sqlite3_snapshot", "sqlite3_preupdate_", "sqlite3_unlock_notify", "sqlite3_stmt_scanstatus", "sqlite3_session", "sqlite3_changeset_iter", "sqlite3_changegroup", "sqlite3_rebaser", "SQLITE_SESSION_", "SQLITE_CHANGESET", "SQLITE_CHANGEGROUP_", "SQLITE_SCANSTAT_")
    if name.startswith(optional_prefixes) or name == "SQLITE_DBCONFIG_STMT_SCANSTATUS":
        return ("excluded", "None: compile-disabled optional API", "No managed ownership", "UnsupportedCapability", "ScopePolicyTests / source export absence")
    if "SQLITE_DEPRECATED" in declaration or name in ("sqlite3_enable_shared_cache", "sqlite3_load_extension", "sqlite3_enable_load_extension", "sqlite3_auto_extension", "sqlite3_cancel_auto_extension", "sqlite3_reset_auto_extension"):
        return ("excluded", "None: deprecated/shared-cache/native-extension surface", "No managed ownership", "UnsupportedCapability", "ScopePolicyTests")
    if kind == "function" and name in ("sqlite3_win32_set_directory", "sqlite3_win32_set_directory8", "sqlite3_win32_set_directory16"):
        return ("excluded", "None: process-global native directory configuration; IVfs owns storage paths", "No managed ownership", "UnsupportedCapability", "ScopePolicyTests / platform scope")
    if kind == "function" and name not in exports:
        return ("excluded", "None: absent from both required reference profiles", "No managed ownership", "UnsupportedCapability", "Native export inventory")
    if kind == "constant":
        optional_controls = {
            "SQLITE_CONFIG_SQLLOG": "SQLITE_ENABLE_SQLLOG is disabled",
            "SQLITE_CONFIG_SORTERREF_SIZE": "SQLITE_ENABLE_SORTER_REFERENCES is disabled",
            "SQLITE_FCNTL_RBU": "optional RBU extension is excluded",
            "SQLITE_FCNTL_ZIPVFS": "separate ZIPVFS extension is excluded",
            "SQLITE_FCNTL_CKSM_FILE": "separate checksum VFS extension is excluded",
            "SQLITE_FCNTL_BEGIN_ATOMIC_WRITE": "optional batch-atomic-write VFS is excluded",
            "SQLITE_FCNTL_COMMIT_ATOMIC_WRITE": "optional batch-atomic-write VFS is excluded",
            "SQLITE_FCNTL_ROLLBACK_ATOMIC_WRITE": "optional batch-atomic-write VFS is excluded",
            "SQLITE_DBCONFIG_ENABLE_FTS3_TOKENIZER": "pointer-in-BLOB tokenizer registration is excluded; managed tokenizers replace it",
        }
        if name in optional_controls:
            return ("excluded", "None: " + optional_controls[name], "Value", "UnsupportedCapability", "ScopePolicyTests / source guard audit")
        if name in ("SQLITE_OPEN_MASTER_JOURNAL", "SQLITE_OPEN_SUPER_JOURNAL", "SQLITE_OPEN_MAIN_JOURNAL"):
            return ("excluded", "Persistent rollback/super-journal files are excluded", "Value", "UnsupportedCapability", "ScopePolicyTests")
        if name == "SQLITE_OPEN_AUTOPROXY" or name in ("SQLITE_FCNTL_GET_LOCKPROXYFILE", "SQLITE_FCNTL_SET_LOCKPROXYFILE") or name.startswith("SQLITE_FCNTL_WIN32_") or name == "SQLITE_CONFIG_WIN32_HEAPSIZE":
            return ("excluded", "Historical/native platform-specific ABI; managed VFS owns platform details", "Value", "UnsupportedCapability; macOS/Windows/Linux adapters are qualified separately", "ScopePolicyTests / platform scope")
        if name == "SQLITE_CONFIG_ROWID_IN_VIEW":
            return ("managed adaptation", "Capability query reports disabled; enabling SQLITE_ALLOW_ROWID_IN_VIEW is outside scope", "Value", "Preserve disabled default-build result", "M10 capability-reporting tests")
        if any(x in name for x in ("SHAREDCACHE", "LOAD_EXTENSION", "DQS_", "LEGACY_ALTER", "LEGACY_FILE", "READ_UNCOMMITTED")):
            return ("excluded", "Explicit unsupported configuration", "Value", "UnsupportedCapability", "ScopePolicyTests")
        if name.startswith("SQLITE_FCNTL_"):
            return ("managed adaptation", "Internal typed VFS file-control/capability contract (M2/M10); no public pointer escape", "Internal file owner; copy returned values", "SQLite result codes including NotFound for unsupported device controls", "M2/M10 VFS/file-control tests")
        if any(x in name for x in ("CONFIG_MALLOC", "CONFIG_GETMALLOC", "CONFIG_MUTEX", "CONFIG_GETMUTEX", "CONFIG_HEAP", "CONFIG_SCRATCH", "CONFIG_PAGECACHE", "CONFIG_PCACHE", "CONFIG_GETPCACHE", "TESTCTRL", "STATIC", "TRANSIENT", "APICALL", "API", "CDECL", "DEPRECATED", "EXPERIMENTAL")):
            return ("managed adaptation", "Managed lifetime/runtime/build contract; no C ABI", "Value", "Typed configuration or internal contract", "M10 configuration/lifetime tests")
        return ("retained", "Typed enum/constant in matching subsystem (M1–M11)", "Value", "Exact native numeric meaning unless explicitly adapted", "M1/M10 constant and configuration tests")
    if kind == "type":
        return ("managed adaptation", "Typed managed object/record/interface; no binary ABI (M10/M11)", "Owner-scoped; IDisposable for resources", "No borrowed unmanaged pointers", "M10 ownership/callback tests")
    groups = [
        (("sqlite3_open", "sqlite3_close"), "Database.Open / Dispose / Close", "Database owns connection; statements retain parent", "ResultCode or SqliteException", "M6 lifetime tests"),
        (("sqlite3_prepare", "sqlite3_step", "sqlite3_reset", "sqlite3_finalize", "sqlite3_stmt", "sqlite3_sql", "sqlite3_expanded_sql", "sqlite3_normalized_sql", "sqlite3_next_stmt"), "Database.Prepare / Statement lifecycle and inspection", "Statement IDisposable; borrowed row valid until next step", "Row / Done / ResultCode", "M6/M10 statement tests"),
        (("sqlite3_bind", "sqlite3_column", "sqlite3_value", "sqlite3_result"), "Statement.Bind / GetValue; SqlValue / FunctionContext.SetResult", "Copied binding or explicit owner; row/context-scoped views", "Storage class, nullable value, ResultCode", "M1/M6/M10 value tests"),
        (("sqlite3_create_function", "sqlite3_create_window", "sqlite3_create_collation", "sqlite3_collation", "sqlite3_set_auxdata", "sqlite3_get_auxdata", "sqlite3_user_data", "sqlite3_context"), "Database.RegisterFunction / RegisterCollation / FunctionContext", "Registration rooted to connection; deterministic callback disposal", "Managed exceptions translated to SQLite error", "M10 callback tests"),
        (("sqlite3_create_module", "sqlite3_declare_vtab", "sqlite3_vtab", "sqlite3_drop_modules", "sqlite3_overload_function", "sqlite3_rtree"), "VirtualTableModule / planner contracts / RTree callbacks", "Connection/module/cursor owners; typed object associations", "ResultCode and typed planner constraints", "M8/M10/M11 virtual table tests"),
        (("sqlite3_backup", "sqlite3_blob", "sqlite3_serialize", "sqlite3_deserialize"), "Database.Backup / Blob / DatabaseImage", "IDisposable handles; owned image or scoped borrowed memory", "ResultCode plus progress/length", "M7 data movement tests"),
        (("sqlite3_wal", "sqlite3_txn", "sqlite3_get_autocommit", "sqlite3_db_cacheflush"), "Database.Checkpoint / TransactionState / FlushCache", "Connection-scoped state/callback", "ResultCode and exact frame counts/state", "M3/M10 transaction tests"),
        (("sqlite3_malloc", "sqlite3_realloc", "sqlite3_free", "sqlite3_msize", "sqlite3_mutex", "sqlite3_vfs", "sqlite3_memory", "sqlite3_soft_heap", "sqlite3_hard_heap", "sqlite3_release_memory", "sqlite3_db_release_memory"), "Internal buffer pool / resource budget / synchronization / VFS", "Managed leases; no public pointer allocator or native VFS registration", "Typed internal contracts; honest managed memory accounting", "M1/M2/M10 resource tests"),
        (("sqlite3_str", "sqlite3_snprintf", "sqlite3_vsnprintf", "sqlite3_mprintf", "sqlite3_vmprintf", "sqlite3_complete", "sqlite3_incomplete", "sqlite3_keyword", "sqlite3_randomness", "sqlite3_sleep"), "SqliteUtilities / SqlTextBuilder / formatting and lexical helpers", "Owned managed strings/buffers; IDisposable builder if pooled", "Typed return preserving UTF-8 length/SQLite formatting", "M1/M5/M10 utility tests"),
        (("sqlite3_err", "sqlite3_system_errno", "sqlite3_changes", "sqlite3_total_changes", "sqlite3_last_insert", "sqlite3_set_last_insert", "sqlite3_limit", "sqlite3_status", "sqlite3_db_status", "sqlite3_db_config", "sqlite3_config", "sqlite3_file_control"), "Database diagnostics / typed configuration, limits and status", "Connection-owned diagnostics; copied messages", "Exact result/extended codes and Int64 counters", "M1/M6/M10 diagnostics tests"),
        (("sqlite3_libversion", "sqlite3_sourceid", "sqlite3_version", "sqlite3_compileoption", "sqlite3_initialize", "sqlite3_shutdown", "sqlite3_os_init", "sqlite3_os_end", "sqlite3_threadsafe"), "EngineInfo / runtime initialization", "Process-level managed runtime", "Managed version plus pinned upstream identity/capabilities", "M0/M10 engine info tests"),
    ]
    for prefixes, mapping, ownership, result, tests in groups:
        if name.startswith(prefixes):
            return ("managed adaptation", mapping, ownership, result, tests)
    return ("managed adaptation", "Database." + "".join(part.capitalize() for part in name.removeprefix("sqlite3_").split("_")) + " (M10)", "Connection-scoped callback/state; copy returned text; typed object associations", "Preserve documented SQLite codes/values; translate callback exceptions", "M10 API-specific contract test")


header = HEADER.read_text()
clean = re.sub(r"/\*.*?\*/", lambda m: "\n" * m.group().count("\n"), header, flags=re.S)
entries = {}
for match in re.finditer(r"^SQLITE_API\s+[^;]+;", clean, flags=re.M):
    declaration = match.group()
    function = re.search(r"\b(sqlite3\w*)\s*\(", declaration)
    variable = re.search(r"\b(sqlite3\w*)\s*(?:\[|;)", declaration)
    symbol = function or variable
    if symbol:
        name = symbol.group(1)
        entries[name] = {"name": name, "kind": "function" if function else "variable", "declaration": " ".join(declaration.split()), "line": clean[:match.start()].count("\n") + 1}
for match in re.finditer(r"^\s*#\s*define\s+((?:SQLITE\w*|FTS5_\w+))([^\n]*)", clean, flags=re.M):
    name = match.group(1)
    entries[name] = {"name": name, "kind": "constant", "declaration": match.group(2).strip(), "line": clean[:match.start()].count("\n") + 1}
for match in re.finditer(r"\b(?:typedef\s+struct|struct|typedef\s+(?:unsigned\s+)?(?:long\s+long|int|__int64))\s+((?:sqlite3|fts5|Fts5)\w*)", clean):
    name = match.group(1)
    entries.setdefault(name, {"name": name, "kind": "type", "declaration": match.group(), "line": clean[:match.start()].count("\n") + 1})
for match in re.finditer(r"typedef\s+[^;{}]+?\(\s*\*\s*((?:sqlite3|fts5|Fts5)\w*)\s*\)", clean):
    name = match.group(1)
    entries.setdefault(name, {"name": name, "kind": "type", "declaration": match.group(), "line": clean[:match.start()].count("\n") + 1})
for match in re.finditer(r"typedef\s+[^;{}]+?\b((?:sqlite3|sqlite_|fts5|Fts5)\w*)\s*;", clean):
    name = match.group(1)
    entries.setdefault(name, {"name": name, "kind": "type", "declaration": match.group(), "line": clean[:match.start()].count("\n") + 1})
for value in entries.values():
    classification, mapping, ownership, result, tests = api_classification(value["name"], value["declaration"], value["kind"])
    value.update(classification=classification, managed=mapping, ownership=ownership, result=result, verification=tests,
                 nativeExport=value["name"] in exports, implementation="planned" if classification != "excluded" else "excluded")
    value.update(classify_m10(value,(classification,mapping,ownership,result,tests)))
api = sorted(entries.values(), key=lambda e: e["name"])
write_json("api.json", api)
write_reference("api-matrix.md", "# Native API inventory\n\n"
    "The optional **PumaDB.Async** package and its implemented coverage are documented in\n"
    "[the async API and architecture](../design/async-api.md). The native inventory and\n"
    "synchronous API below retain their original meaning; async coverage is tracked by\n"
    "family in that separate contract and [M14 tests](../testing/m14-async.md).\n\n"
    "Generated by `python3 tools/generate-inventories.py` from the pinned `sqlite3.h` and both actual native export sets. "
    f"Covers **{len(api)}** distinct public declarations, types and `SQLITE*`/`FTS5_*` macros; macro declaration values and source lines are in `artifacts/inventories/api.json`. "
    "M10/M11 replace planned mappings with concrete managed API families and explicit adaptations. [M10 coverage](../milestones/milestones-m10.md) explains core configuration and diagnostics; [M11 coverage](../milestones/milestones-m11.md) describes FTS/RTREE registration, ownership and source comparisons. Unknown symbols fail inventory generation. "
    "The header's optional session APIs are inventoried even though neither engine exports them. Callback struct members are carried by their owning type's managed interface. "
    "Native pointer/destructor variants map to explicit managed ownership; no C binary ABI is promised.\n\n" +
    table(["Native symbol", "Kind", "Decision", "Managed equivalent", "Ownership", "Result semantics", "Verification"],
          [[f"`{v['name']}`", v["kind"], v["classification"], v["managed"], v["ownership"], v["result"], v["verification"]] for v in api]))

macros = {}
for profile in profiles:
    macros[profile] = dict(re.findall(r"^#define (\w+)(?:[ \t]+([^\n]*))?", (ROOT / f"artifacts/native/{profile}/macros.txt").read_text(), flags=re.M))
amalgamation = (ROOT / "vendor/sqlite/amalgamation/sqlite3.c").read_text()
guards = sorted(set(re.findall(r"\bSQLITE_(?:ENABLE|OMIT)_[A-Z0-9_]+\b", amalgamation)))
runtime_default_switches = {"SQLITE_ENABLE_QPSG", "SQLITE_ENABLE_URI_00_ERROR", "SQLITE_ENABLE_OVERSIZE_CELL_CHECK", "SQLITE_ENABLE_FTS3_TOKENIZER", "SQLITE_ENABLE_SORTER_MMAP"}
guard_rows = []
guard_references = {guard: [] for guard in guards}
for number, line in enumerate(amalgamation.splitlines(), 1):
    for guard in set(re.findall(r"\bSQLITE_(?:ENABLE|OMIT)_[A-Z0-9_]+\b", line)):
        guard_references[guard].append(number)
for guard in guards:
    present = guard in macros["default"]
    added = guard in macros["enabled"]
    if guard in runtime_default_switches:
        decision = "runtime-default switch; inspect corresponding API/PRAGMA; not evidence of absent code"
    elif guard.startswith("SQLITE_OMIT_"):
        decision = "excluded by compiled omission" if added else "retained code (unless named product exception)"
    elif guard in ("SQLITE_ENABLE_FTS3", "SQLITE_ENABLE_FTS4", "SQLITE_ENABLE_FTS5", "SQLITE_ENABLE_RTREE"):
        decision = "retained requested extension; FTS3 public alias excluded"
    elif guard in ("SQLITE_ENABLE_MATH_FUNCTIONS", "SQLITE_ENABLE_PERCENTILE"):
        decision = "retained requested math/percentile addition"
    else:
        decision = "retained compile configuration" if added else "excluded optional compile branch"
    guard_rows.append({"guard": guard, "defaultDefined": present, "enabledDefined": added, "defaultValue": macros["default"].get(guard), "enabledValue": macros["enabled"].get(guard), "decision": decision,
                       "references": guard_references[guard]})


def grammar_enabled(expression):
    expression = re.sub(r"/\*.*", "", expression).strip()
    expression = re.sub(r"\b[A-Z_]\w*\b", lambda m: str(m.group() in macros["enabled"]), expression)
    expression = expression.replace("&&", " and ").replace("||", " or ").replace("!", " not ")
    return bool(eval(expression, {"__builtins__": {}}, {}))


grammar = []
stack = [True]
conditions = []
for line_number, line in enumerate((SOURCE / "src/parse.y").read_text().splitlines(), 1):
    match = re.match(r"%(ifdef|ifndef|if)\s+(.*)", line)
    if match:
        expression = match.group(2).strip()
        condition = grammar_enabled(expression)
        if match.group(1) == "ifndef": condition = not condition
        conditions.append(condition)
        stack.append(stack[-1] and condition)
    elif line.startswith("%else"):
        stack[-1] = stack[-2] and not conditions[-1]
    elif line.startswith("%endif"):
        stack.pop()
        conditions.pop()
    if "::=" in line and not line.lstrip().startswith(("//", "**")):
        production = line.split("{", 1)[0].strip()
        grammar.append({"line": line_number, "production": production, "decision": "retained" if stack[-1] else "excluded compile-disabled grammar"})

registrations = []
for relative in ("src/func.c", "src/date.c", "src/json.c", "src/window.c"):
    for number, line in enumerate((SOURCE / relative).read_text().splitlines(), 1):
        match = re.search(r"\b([A-Z_]*FUNCTION[A-Z_0-9]*|[A-Z_]*AGGREGATE|WINDOWFUNC[A-Z_]*|LIKEFUNC|INLINE_FUNC|TEST_FUNC|PURE_DATE)\s*\(\s*([^,]+),\s*([^,]+)", line)
        if match and not line.lstrip().startswith("#"):
            registrations.append({"source": relative, "line": number, "registration": match.group(1), "name": match.group(2).strip(), "arity": match.group(3).strip()})

functions = []
default_functions = {tuple(row) for row in profiles["default"]["functions"]}
for row in profiles["enabled"]["functions"]:
    decision = "excluded native-extension loader" if row[0] == "load_extension" else "excluded native pointer registration; managed tokenizer/auxiliary API retained" if row[0] in ("fts3_tokenizer", "fts5") else "retained"
    functions.append({"name": row[0], "builtin": row[1], "kind": row[2], "encoding": row[3], "arity": row[4], "flags": row[5], "profile": "default" if tuple(row) in default_functions else "requested extension", "decision": decision})
modules = [{"name": row[0], "decision": "excluded public legacy alias" if row[0] == "fts3" else "retained", "profile": "default" if row in profiles["default"]["modules"] else "requested extension"} for row in profiles["enabled"]["modules"]]
pragmas = []
excluded_pragmas = {"legacy_alter_table", "legacy_file_format", "read_uncommitted", "case_sensitive_like", "count_changes", "empty_result_callbacks", "short_column_names", "full_column_names"}
for row in profiles["enabled"]["pragmas"]:
    name = row[0]
    decision = "excluded legacy/shared-cache behavior" if name in excluded_pragmas else "retained"
    if name == "lock_proxy_file":
        decision = "excluded exotic VFS: historical macOS proxy locking; local POSIX VFS retained"
    if name in ("soft_heap_limit", "hard_heap_limit"):
        decision = "managed adaptation: live resource-budgeted buffer capacity; not the native allocator or application GC heap"
    if name in ("journal_mode", "synchronous", "locking_mode", "temp_store", "temp_store_directory", "data_store_directory"):
        decision = "managed adaptation: typed storage configuration; WAL + NORMAL/FULL only for persistence" if name not in ("temp_store_directory", "data_store_directory") else "excluded global legacy directory setting"
    pragmas.append({"name": name, "decision": decision})
platform_macros = {profile: {key:value for key,value in macros[profile].items() if key.startswith(("SQLITE_OS_", "SQLITE_DEFAULT_", "SQLITE_DISABLE_"))} for profile in profiles}
source_conditionals = [{"line": number, "expression": line.strip()} for number,line in enumerate(amalgamation.splitlines(), 1) if re.match(r"^\s*#\s*(?:if|ifdef|ifndef|elif)\b", line)]
feature = {"sourceId": profiles["default"]["sourceId"], "guards": guard_rows, "sourceConditionals": source_conditionals, "platformAndDefaultMacros": platform_macros, "grammar": grammar, "functions": functions, "sourceFunctionRegistrations": registrations, "modules": modules, "pragmas": pragmas, "runtimeDefaults": profiles["default"]["runtimeDefaults"]}
write_json("features.json", feature)
text = "# Feature inventory\n\nGenerated by `python3 tools/generate-inventories.py` from source guards, canonical Lemon grammar, function registration macros, and probes of the bare-default and requested-extension libraries. The shell's extra functions do not define scope. Machine-readable source locations and overload flags are in `artifacts/inventories/features.json`; native metadata contains complete runtime defaults. These probes describe the native reference build recorded in metadata; platform-dependent availability must be regenerated on each host. See the [Windows](../testing/windows-development.md) and [Linux](../testing/linux-development.md) guides for separate platform evidence.\n\n"
text += "The lists below are scope requirements, with execution implemented in M4–M11. See [M5–M7 coverage](../milestones/milestones-m5-m7.md), [M9 built-ins](../milestones/milestones-m9.md), [M10 APIs](../milestones/milestones-m10.md) and [M11 extensions](../milestones/milestones-m11.md) for implemented behavior, adaptations and remaining qualification work. The source guard table distinguishes compile configuration from runtime configuration; a missing enable macro alone does not prove that a runtime-off feature is absent. Production defaults deliberately change persistent journal mode to WAL and durability to FULL. Named exclusions override blanket retained entries; shared-cache, hot-journal recovery, DQS fallback, schema formats 1–3, native pointer ABI and FTS3 public alias remain excluded. Default foreign keys, recursive triggers, URI handling, mmap, auto-vacuum, QPSG and worker limits remain runtime-configurable requirements even when initially off.\n\n"
text += "## Runtime defaults\n\n" + table(["Setting", "Bare native value", "Managed decision"], [[k, json.dumps(v), "WAL only" if k == "journal_mode" else "FULL default; NORMAL supported" if k == "synchronous" else "retain unless explicit scope exception"] for k,v in feature["runtimeDefaults"].items()])
text += "\n## Compile guards\n\nDefinedness and values are recorded separately in JSON; a macro defined as zero is not the same as an absent macro, and source `#if` versus `#ifdef` controls which branch executes. All source conditional locations are retained in JSON for audit.\n\n" + table(["Macro", "Bare value (absent = null)", "+extensions value", "Decision"], [[g["guard"], json.dumps(g["defaultValue"]), json.dumps(g["enabledValue"]), g["decision"]] for g in guard_rows])
text += "\n## Platform and default macros\n\nThese values describe only the native build probed for this inventory. Platform VFS implementation and qualification are documented separately; historical macOS VFS/locking alternatives are not required product surfaces. A compiled runtime default does not remove the corresponding configurable capability.\n\n" + table(["Macro", "Bare value", "+extensions value"], [[key,platform_macros["default"].get(key),platform_macros["enabled"].get(key)] for key in sorted(set(platform_macros["default"]) | set(platform_macros["enabled"]))])
text += "\n## Grammar productions\n\nActive syntax does not promise excluded configuration values (for example a PRAGMA can parse before its value is rejected).\n\n" + table(["parse.y line", "Production", "Decision"], [[g["line"], f"`{g['production']}`", g["decision"]] for g in grammar])
text += "\n## Function overloads\n\n" + table(["Function", "Arity", "Kind", "Encoding", "Profile", "Decision"], [[f["name"], f["arity"], f["kind"], f["encoding"], f["profile"], f["decision"]] for f in functions])
text += "\n## Source registrations absent from the enabled library\n\nSource-only registrations are inventoried, not silently added to scope. Internal aliases and compile-disabled functions are distinguished by the native registration list above and source guards.\n\n"
registered_names = {f["name"] for f in functions}
text += table(["Source", "Macro", "Name", "Arity", "Decision"], [[f"{r['source']}:{r['line']}",r["registration"],r["name"],r["arity"],"excluded compile branch or internal-only registration; no public SQL addition"] for r in registrations if r["name"] not in registered_names])
text += "\n## Modules\n\n" + table(["Module", "Profile", "Decision"], [[m["name"],m["profile"],m["decision"]] for m in modules])
text += "\n## PRAGMAs\n\n" + table(["PRAGMA", "Decision"], [[p["name"],p["decision"]] for p in pragmas])
write_reference("feature-matrix.md", text)
print(f"Inventoried {len(api)} API entries, {len(guard_rows)} guards, {len(grammar)} grammar productions, {len(functions)} function overloads, {len(modules)} modules and {len(pragmas)} PRAGMAs.")
