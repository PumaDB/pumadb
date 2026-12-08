#!/usr/bin/env python3
"""Register reviewed source patches with independent original/modern goldens."""
import argparse
import collections
import ctypes
from tcl_runtime import library as tcl_library
import difflib
import hashlib
import json
import re
from pathlib import Path
import subprocess
import reopened_plans

ROOT = Path(__file__).resolve().parents[2]
STATE = ROOT / 'tests/PumaDB.SqliteParityTests/UpstreamM19'
OWNER = 'tests/PumaDB.SqliteParityTests/Cases/M19ReopenedScheduleTests.cs'
sha = lambda value: hashlib.sha256(value.encode()).hexdigest()


def native_source(name, source):
    if name == 'collate1':
        first = source.index('do_faultsim_test 9.1')
        last = source.index('\n# 2020-01-03', first)
        source = source[:first] + '# OOM injection schedule 9.1 remains M19.10.\n' + source[last:]
    elif name == 'misc7':
        # Independent complete sections; API/fault/VFS contracts retain their
        # original source and explicit later routes, not passing SQL credit.
        parts = [
            source[:source.index('if {[clang_sanitize_address]')],
            source[source.index('execsql { CREATE TABLE abc'):source.index('if {$tcl_platform(platform) ne "windows"}')],
            source[source.index('sqlite3 db test.db\nexecsql {\n  DELETE FROM abc'):source.index('# Test that the sqlite3_busy_timeout')],
            source[source.index('do_test misc7-7.1'):source.index('# Test the UTF-16 version')],
            source[source.index('do_test misc7-9'):source.index('# Improve coverage for vtab')],
            source[source.index('db close\nforcedelete test.db\nforcedelete test.db-journal\nsqlite3 db test.db\n\nifcapable explain'):
                   source.index('do_ioerr_test misc7-16')],
            source[source.index('# Ticket #2470'):source.index('# Testing boundary conditions on sqlite3_status')],
            source[source.index('do_test misc7-22.1'):source.index('do_test misc7-22.3')],
            '\nfinish_test\n'
        ]
        source = '\n'.join(parts)
    return source


def patches(before, after):
    lines, changed = before.split('\n'), after.split('\n')
    return [dict(startLine=i+1, old=lines[i:j], replacement=changed[a:b])
            for tag, i, j, a, b in difflib.SequenceMatcher(a=lines, b=changed, autojunk=False).get_opcodes() if tag != 'equal']


def modern_source(name, source):
    def replace(old, new, count=1):
        nonlocal source
        assert source.count(old) == count, (name, old, source.count(old))
        source = source.replace(old, new)
    if name == 'tkt3841':
        replace('sqlite3_db_config db SQLITE_DBCONFIG_DQS_DML 1', '# Standard string literals retain the complete correlated aggregate fixture.')
        for value, count in [('a', 4), ('b', 4), ('alist', 1), ('blist', 1)]:
            replace('"'+value+'"', "'"+value+"'", count)
        note = 'Replace only ten legacy DQS string literals with standard literals. All eight inserts, both correlated aggregates, native original golden and complete modern rows remain.'
    elif name == 'tkt-c48d99d690':
        replace('PRAGMA count_changes = 1;', '')
        replace('execsql { INSERT INTO t2 SELECT * FROM t1 }', 'execsql { INSERT INTO t2 SELECT * FROM t1; SELECT changes() }')
        note = 'Read the actual changes() result after the unchanged four-row INSERT; remove legacy count_changes result-row mode. Retain complete original native count golden and subsequent VACUUM.'
    elif name == 'tkt3718':
        replace('PRAGMA count_changes = 1;', '')
        replace('execsql {pragma count_changes=0}', 'execsql {}')
        replace("  db eval {INSERT INTO t2 SELECT a+5, b||'+5' FROM t1} {\n    catch { db eval {SELECT f2('three')} } msg\n  }",
                "  set m19_returning_callback 0\n  db eval {INSERT INTO t2 SELECT a+5, b||'+5' FROM t1 RETURNING a} {\n    if {[incr m19_returning_callback]==1} {\n      catch { db eval {SELECT f2('three')} } msg\n    }\n  }")
        note = 'Keep the entire original nested-callback/rollback schedule. Replace legacy count_changes suspension with RETURNING; invoke the original failing nested callback exactly once while INSERT is suspended, then consume the complete RETURNING stream. All original final-row goldens remain unchanged.'
    elif name == 'tkt1644':
        replace('sqlite3_prepare $::DB', 'sqlite3_prepare_v2 $::DB', 3)
        replace('SQLITE_ERROR SQLITE_SCHEMA', 'SQLITE_ERROR SQLITE_ERROR', 3)
        note = 'Retain all TEMP table/view invalidations and prepared statement lifetimes. Modern prepare_v2 automatically reprepares and reports the real missing-object ERROR at Step and Finalize; original legacy prepare ERROR/SCHEMA goldens execute independently.'
    elif name == 'quote':
        replace('sqlite3_db_config db SQLITE_DBCONFIG_DQS_DML 1', '# Standard literals below retain the schema-reload and mutation contracts.')
        # The first occurrence of each expression must still reject DQS in DDL.
        start = source.index('do_execsql_test 2.2')
        head, tail = source[:start], source[start:]
        for literal in ('null', 'abc', 'w', ''):
            tail = tail.replace('"'+literal+'"', "'"+literal+"'")
        source = head + tail
        replace('sqlite3_db_config db SQLITE_DBCONFIG_DQS_DDL 1', '# The modern schema uses a standard string literal.')
        replace('"a"||"x"', '"a"||\'x\'')
        note = 'Retain all 29 original assertions, including single-quoted qualified identifiers and strict DDL errors. The legacy writable-schema DQS literals in sections 2.2 onward and 3.5 become standard literals, with exact CHECK-error/schema-SQL goldens updated to match. Original DQS native goldens execute independently.'
    elif name == 'temptrigger':
        replace('!trigger || !shared_cache', '!trigger')
        # Keep the entire observer schedule, using isolated WAL connections.
        replace('set ::enable_shared_cache [sqlite3_enable_shared_cache]', '# Private-cache WAL observers retain all TEMP-trigger SQL assertions.')
        replace('sqlite3_enable_shared_cache 1', '')
        replace('sqlite3_enable_shared_cache $::enable_shared_cache', '')
        note = 'All 76 original assertions remain. Sections 1/2 run on real separate WAL connections instead of shared-cache handles; TEMP triggers must remain connection-local across the complete original observer/schema-reload sequence. The original shared-cache native run remains an independent golden; shared-cache internals are outside the product profile.'
    elif name == 'collate1':
        source = native_source(name, source)
        replace('sqlite3_db_config db SQLITE_DBCONFIG_DQS_DML 1', '# The standalone string uses standard literal syntax below.')
        replace('SELECT """""""";', '''SELECT '\"\"\"';''')
        note = 'Retain every ordinary SQL assertion and all custom collation, NULL, FK, nested COLLATE and malformed-view fixtures. Only the standalone legacy DQS string in 6.1 uses standard literal syntax. The exact OOM-injection block 9.1 remains M19.10 and is omitted from both selected native and modern schedules; adjacent 9.0 and 10.0 still execute.'
    elif name == 'descidx1':
        replace('SELECT d FROM t2 ORDER BY a;', 'SELECT d FROM t2 ORDER BY a,b DESC,c;')
        replace('sqlite3_db_config db LEGACY_FILE_FORMAT 1', 'sqlite3_db_config db LEGACY_FILE_FORMAT 0', 2)
        # The modern API supports setting format 4, not creating format 1.
        source = source.replace('sqlite3_db_config db LEGACY_FILE_FORMAT\n', 'sqlite3_db_config db LEGACY_FILE_FORMAT 0\n')
        replace('} {1}\ndo_test descidx1-6.3', '} {0}\ndo_test descidx1-6.3')
        replace('} {1}\nifcapable vacuum', '} {4}\nifcapable vacuum')
        replace('  } {1}\n}\ndo_test descidx1-6.4', '  } {4}\n}\ndo_test descidx1-6.4')
        note = 'All descending-index SQL, sort/no-sort controls, mixed affinity values, VACUUMs and headers remain. One ORDER BY a query gives formerly unspecified ties the same explicit b DESC,c order as its original golden. Legacy format-1 creation/configuration assertions have modern format-4 controls; original native format-1 goldens execute independently and are not claimed as supported product behavior.'
    elif name == 'main':
        start = source.index('if {[permutation] == ""} {')
        end = source.index('\n# Here are some tests', start)
        source = source[:start] + '# Corrupt-file open timing (main-2.0) is routed to M19.6.\n' + source[end:]
        start = source.index('puts [db one {SELECT \'VERSION: \'')
        end = source.index('}]', start)+2
        source = source[:start] + '# Product version banners are separate API metadata, not SQL assertions.' + source[end:]
        note = 'Retain all 93 original completeness, tokenizer, binding and numeric assertions, including repeated IDs. Corrupt-file open timing (main-2.0) is routed to M19.6; original native execution still checks its original deferred-open golden. The unasserted version banner stays in original native execution only; product identity is also an M19.6 API contract.'
    elif name == 'tkt3757':
        replace('  lappend r scan [db status step] sort [db status sort]',
            '  if {[db status step]>2 || [db status sort]!=0} {error "IN query exceeded both one-row inputs or sorted: [db status step] / [db status sort]"}\n  return $r')
        replace('} {1 2 three scan 0 sort 0}', '} {1 2 three}')
        note = 'Retain both original assertions, fake-statistics rows and complete IN query. Original native FullScanSteps=0 remains independently checked; managed counters include the first visit to each one-row input, so the modern bound is two visits and zero sorts. A separate scaled fixture checks indexed access as the outer input grows; no native/private count is fabricated.'
    elif name == 'tkt-2a5629202f':
        replace('  if {[db status sort]} {set x sort} {set x nosort}', '''  # The empty result is still checked. Populate an independent savepoint
  # to require real sort work where SQLite counts an empty sorter opening.
  execsql {SAVEPOINT probe;
    INSERT INTO t2 VALUES(10,1,9),(10,2,8),(NULL,10,3),(NULL,10,1),
                         (NULL,20,2),(1,10,4),(2,10,5)}
  execsql $sql
  if {[db status sort]} {set x sort} {set x nosort}
  execsql {ROLLBACK TO probe; RELEASE probe}''')
        note = 'Preserve all eight original SQL/assertions, including the empty t2 queries and NULL-bearing unique indexes. In the modern cksort helper, repeat each empty query on the same seven-row savepoint fixture before checking the actual sort counter, then restore emptiness. This distinguishes empty-sorter allocation from sorting work without inventing counters; both engines must produce identical typed companion rows.'
    elif name in ('existsexpr', 'merge1', 'tkt3442', 'tkt-99378177930f87bd'):
        if name == 'existsexpr':
            replace('optimization_control db exists-to-join 0', 'optimization_control db all 0', 2)
        if name == 'merge1':
            replace('optimization_control db balanced-merge off', 'optimization_control db all off')
        if name == 'tkt3442':
            replace('sqlite3_db_config db SQLITE_DBCONFIG_DQS_DML 1', '# Both string forms below use standard single-quoted literals.')
            replace('WHERE id="5000" LIMIT', "WHERE id='5000' LIMIT")
        source = reopened_plans.install(source)
        note = 'Every original assertion and complete generated fixture remains. Exact native EQP/VDBE graph assertions execute independently; modern owners execute the underlying original SQL with frozen native typed-row/Tcl goldens and real bounded scan/sort work. Unmapped EXISTS-to-join/balanced-merge mask permutations use actual all-supported-optimizations-off controls, with all SQL repetitions retained. Native graph layouts and those individual unmapped masks are architecture exclusions, not missing SQL owners.'
    elif name == 'tempdb':
        replace('  set sqlite_open_file_count\n} [expr 1 + (0==$jrnl_in_memory)]',
                '  list [db eval {SELECT * FROM t1 ORDER BY a}] [db eval {SELECT * FROM t2 ORDER BY a}]\n} {{1 2 3 4 5 6} {1 2 3 4 5 6 7 8 9}}', 2)
        # The second schedule starts after ROLLBACK and has no (7,8,9) row.
        last = source.index('do_test tempdb-2.3')
        source = source[:last] + source[last:].replace('{1 2 3 4 5 6 7 8 9}}', '{1 2 3 4 5 6}}')
        note = 'All five original statements and rollback schedules remain, including test_error result code 11. Original native file-handle goldens remain independently checked. Modern owners check exact complete post-failure rows in both temp-store modes; native journal/subjournal descriptor counts are an M19.10 I/O representation contract.'
    elif name == 'fordelete':
        replace('  uplevel [list do_test $tn [list analyze_delete_program $sql] [list {*}$res]]',
                '  uplevel [list m19_fixed_work_case $tn [list m19_work_delete $sql]]')
        source = reopened_plans.install(source)
        helper = r'''
proc m19_work_delete {sql} {
  set table [lindex $sql 2]
  execsql {SAVEPOINT delete_probe}
  if {$table eq "t1"} {
    execsql {WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<128)
      INSERT INTO t1 SELECT x,x%7 FROM n}
  } else {
    execsql {WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<128)
      INSERT INTO t2 SELECT x,x%7,x%9 FROM n}
  }
  set first 42
  set second 0
  regsub {[?]} $sql {$first} sql
  regsub {[?]} $sql {$second} sql
  execsql $sql
  set changes [db changes]
  set bound [expr {[string match {*WHERE +a=*} $sql] ? 128 : 0}]
  if {[db status step]>$bound || [db status sort]!=0} {error {DELETE access work exceeded original index invariant}}
  set rows [execsql "SELECT * FROM $table ORDER BY a"]
  set integrity [execsql {PRAGMA integrity_check}]
  execsql {ROLLBACK TO delete_probe; RELEASE delete_probe}
  list $changes $rows $integrity
}
'''
        replace('set m19_work_occurrences {}', 'set m19_work_occurrences {}\n'+helper)
        old = '  set bt [btree_from_db db]\n  set csr [btree_cursor $bt $root 1]\n  btree_insert $csr %s "\\000"\n  btree_close_cursor $csr'
        for rowid in (5, 6):
            replace(old % rowid, f'  m19_raw_record db $root {rowid} 00')
        note = 'All 19 original identities and independent native opcode/record goldens remain. Nine private deletion-flag assertions have complete 128-row indexed/unindexed DELETE equivalents with actual scan/sort bounds, exact affected rows, integrity and rollback. Both original one-byte zero records are inserted through actual B-tree writers, never represented as SQL NULL inserts. Trigger/FK sections remain unchanged.'
    elif name == 'tkt-f67b41381a':
        start = source.index('  set res 1\n')
        end = source.index('\n}', start)
        replace(source[start:end], '  m19_fixed_work_case 2.$tn [list m19_work_transfer]')
        source = reopened_plans.install(source)
        helper = r'''
proc m19_work_transfer {} {
  execsql {SAVEPOINT transfer_probe; INSERT INTO t2(a) VALUES(7),(8)}
  execsql {INSERT INTO t1 SELECT * FROM t2}
  if {[db status step]>2 || [db status sort]!=0} {error {Transfer exceeded its two-row input or sorted}}
  set count [db changes]
  set values [execsql {SELECT * FROM t1 ORDER BY a}]
  set ok [execsql {PRAGMA integrity_check}]
  execsql {ROLLBACK TO transfer_probe; RELEASE transfer_probe}
  list $count $values $ok
}
'''
        replace('set m19_work_occurrences {}', 'set m19_work_occurrences {}\n'+helper)
        note = 'All nine original assertions and eight exact schema pairs remain. Original native Column-opcode transfer eligibility goldens execute independently. Each modern work owner transfers two nonempty rows with omitted b values, checks original default propagation, real linear scan/no-sort work, integrity and rollback. The original ALTER-added short-record transfer assertion remains unchanged; native raw-copy eligibility is not claimed as a managed opcode contract.'
    elif name == 'trans':
        replace('SELECT md5sum(type,name,tbl_name,rootpage,sql) FROM sqlite_master',
                'SELECT md5sum(type,name,tbl_name,sql) FROM (SELECT type,name,tbl_name,sql FROM sqlite_master ORDER BY type,name)', 8)
        start = source.index('set fd [open test.tcl w]')
        end = source.index('# In the following sequence of tests', start)
        source = source[:start] + '# Section 8 process-abort/recovery schedules remain M19.10.\n' + source[end:]
        replace('  set sqlite_sync_count 0\n  set sqlite_fullsync_count 0', '# Native sync-call counters are retained in the independent original run.')
        start = source.index('    if {$tcl_platform(platform)=="unix"} {', source.index('for {set i 2} {$i<=$limit}'))
        end = source.index('\n  }\n\n  wal_check_journal_mode', start)
        source = source[:start] + '    # Sync/fullfsync call-count assertions remain M19.10.' + source[end:]
        replace('  set ::pager_old_format 0', '# Legacy pager-format test flag does not configure the modern WAL engine.')
        note = 'Preserve the entire 40-iteration randomized rollback/growth schedule, all generated rows and observer/transaction-state assertions. SQL random() and randstr fixtures use explicit shared seeds, not sampled data. Modern schema signatures hash every logical catalog field in stable type/name order; original native signatures also retain physical root-page values. Process-abort section 8 and native sync/fullfsync counts remain M19.10. Every adjacent mutation and logical signature still has both WAL owners.'
    elif name == 'misc7':
        source = native_source(name, source)
        replace('PRAGMA omit_readlock = 1;', '-- Obsolete no-op pragma; retain the original ATTACH/readonly schedule.', 2)
        replace('expr {[file size test.db]>10240}',
                'expr {[db one {PRAGMA page_count}]*[db one {PRAGMA page_size}]>10240}')
        source = reopened_plans.install(source)
        note = 'Retain complete independent SQL sections 7.1/7.2/both 7.3, 9, 14, 15, 18 and 22.1/22.2 with their original fixtures. Sections 1-4,8,10-13,19-21 are API/virtual-table M19.6; descriptor exhaustion, I/O faults, permissions and malformed-root schedules 6,12,16,17,23,24 remain M19.10; journal-specific 5,7.0,22.3/22.4 are outside WAL scope. Obsolete omit_readlock does not gate ATTACH. Cache-pressure size uses actual logical pages so WAL placement cannot hide the full 256-row payload.'
    elif name == 'savepoint':
        replace('source $testdir/malloc_common.tcl', '''source $testdir/malloc_common.tcl
# Select WAL while retaining every non-journal-specific original branch.
set ::SETUP_SQL {PRAGMA journal_mode=WAL;}
proc wal_set_journal_mode {{db db}} {$db eval {PRAGMA journal_mode=WAL}; return {}}
wal_set_journal_mode''')
        replace('  if {[wal_is_wal_mode]} {', '  if {1} {')
        start = source.index('if {[wal_is_wal_mode]==0} {', source.index('# The following tests - savepoint-13.'))
        end = source.index('do_multiclient_test tn {\n  do_test savepoint-16.', start)
        source = source[:start] + '# Journal-OFF and rollback-journal reader-blocked commits (13-15) are outside WAL scope.\ndb close\ndelete_file test.db\n' + source[end:]
        replace('set templockstate [lindex [db eval {PRAGMA lock_status}] 3]',
                'set templockstate [lindex [m19_transaction_states] 3]')
        source, mapped = re.subn(r'execsql\s*\{([^{}]*?)PRAGMA lock_status;?([^{}]*)\}',
            lambda m: 'execsql {'+m[1]+m[2]+'}; m19_transaction_states', source)
        assert mapped == 12, mapped
        replace('set ::SETUP_SQL {PRAGMA journal_mode=WAL;}', '''set ::SETUP_SQL {PRAGMA journal_mode=WAL;}
proc m19_transaction_states {} {
  set states {}
  foreach schema {main temp aux1 aux2} {
    set state [sqlite3_txn_state db $schema]
    if {$state>=0} {lappend states $schema $state}
  }
  return $states
}''')
        source = source.replace('main unlocked', 'main 0').replace('main reserved', 'main 2')
        source = source.replace('temp closed', 'temp 0')
        for schema in ('aux1', 'aux2'):
            source = source.replace(schema+' unlocked', schema+' 0').replace(schema+' reserved', schema+' 2')
        note = 'Retain every ordinary nested-savepoint, callback/BLOB, generated 1024-row, cache/vacuum, schema, conflict, ATTACH and two-permutation multi-client section. Original native rollback-mode goldens run independently. Sections 3/10 retain all SQL with actual public transaction states replacing private reserved-lock strings; 5.4 uses the original WAL success branch. Only explicitly journal-OFF section 13 and rollback-reader-blocked commit sections 14/15 are outside the WAL profile.'
    else:
        raise ValueError(name)
    return source, note


def assertions(path):
    result = {}; counts = collections.Counter(); last = None
    for line in path.open():
        event = json.loads(line); last = event
        assert event['kind'] not in ('unsupported', 'source-error', 'transport-error'), event
        if event['kind'] == 'assertion-end':
            assert event['status'] == 'passed', event
            counts[event['id']] += 1
            result[event['id'], counts[event['id']]] = json.loads(event['detail'])
    assert last['kind'] == 'complete' and last['status'] == 'passed'
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--output', required=True)
    parser.add_argument('sources', nargs='+')
    args = parser.parse_args()
    output = ROOT / args.output
    output.mkdir(parents=True, exist_ok=False)
    tcl = tcl_library()
    tcl.Tcl_CommandComplete.argtypes = [ctypes.c_char_p]; tcl.Tcl_CommandComplete.restype = ctypes.c_int
    ledger = json.loads((STATE / 'manual-equivalents.json').read_text())
    selected = {'test/'+name+'.test' for name in args.sources}
    ledger['files'] = [f for f in ledger['files'] if not (f['owner'] == OWNER and f['path'] in selected)]
    for name in args.sources:
        path = 'test/'+name+'.test'; original = (ROOT / 'vendor/sqlite/source' / path).read_text()
        modern, note = modern_source(name, original)
        def run(kind, script):
            folder = output / name / kind; folder.mkdir(parents=True)
            (folder / 'tester.tcl').write_text('set testdir {'+str(ROOT / 'vendor/sqlite/source/test')+'}\nsource $testdir/tester.tcl\n')
            source = folder / (name+'.test'); source.write_text(script)
            events = folder / 'events.jsonl'
            with (folder / 'run.log').open('w') as log:
                subprocess.run([str(ROOT / 'artifacts/native/m19-testfixture/testfixture'), str(ROOT / 'tools/m19/runner.tcl'),
                    str(ROOT), str(source), 'native', str(events),
                    str(ROOT / 'tests/PumaDB.SqliteParityTests/Worker/bin/Release/net10.0/PumaDB.SqliteParityWorker.dll')],
                    cwd=folder, stdout=log, stderr=subprocess.STDOUT, timeout=60, check=True)
            return assertions(events)
        if 'set m19_work_goldens {}' in modern:
            exploratory = modern.replace('set m19_work_goldens {}', 'set m19_work_goldens {}\nset m19_discover_goldens 1', 1)
            modern = reopened_plans.freeze(modern, run('native-work-discovery', exploratory))
        lines = original.split('\n')
        def span(first, last):
            return dict(startLine=first, endLine=last, sha256=sha('\n'.join(lines[first-1:last])+'\n'))
        native = native_source(name, original)
        native_lines = {new + k + 1: old + k + 1
                        for old, new, size in difflib.SequenceMatcher(a=lines, b=native.split('\n'), autojunk=False).get_matching_blocks()
                        for k in range(size)}
        populations = []
        for kind, script in [('original', native), ('modern', modern)]:
            populations.append(run(kind, script))
        old, new = populations
        expected_missing = {('main-2.0', 1)} if name == 'main' else (
            {key for key in old if re.match(r'trans-9\.\d+\.[45]-|trans-8\.', key[0])} if name == 'trans' else (
            {key for key in old if re.match(r'savepoint-1[345]\.', key[0])} if name == 'savepoint' else set()))
        assert old.keys() - new.keys() == expected_missing and not new.keys() - old.keys(), name
        cases = []
        for (identity, occurrence), detail in new.items():
            prior = old[identity, occurrence]; first = last = native_lines[prior['line']]
            while not tcl.Tcl_CommandComplete(('\n'.join(lines[first-1:last])+'\n').encode()): last += 1
            cases.append(dict(id=identity, occurrence=occurrence, span=span(first, last),
                commandSha256=sha(prior['command']), originalExpected=prior['expected'],
                modernCommandSha256=sha(detail['command']), modernExpected=detail['expected'],
                parameters=[dict(durability=mode, managedTest=f'M19Equivalent[{name}/{identity}/{occurrence}:{mode}]')
                            for mode in ('Normal', 'Full')]))
        ledger['files'].append(dict(path=path, sourceSha256=sha(original), owner=OWNER,
            setup=[span(1, len(original.splitlines()))], helpers=[], originalCount=len(old), retainedCount=len(new),
            patches=patches(original, modern), nativePatches=patches(original, native), nativeSourceSha256=sha(native),
            modernSourceSha256=sha(modern), guard='Complete selected original native schedule plus complete modern WAL/NORMAL and WAL/FULL schedules; exact source patches identify any separately routed sections, never sampling.',
            adaptation=note, cases=cases))
        print(name, len(cases), flush=True)
    (STATE / 'manual-equivalents.json').write_text(json.dumps(ledger, indent=2)+'\n')


if __name__ == '__main__': main()
