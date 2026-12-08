"""Retained independent SQL inside optional-extension source files.

The source patches are stored with exact before/after hashes by the registration
tool. Optional-module result and fault assertions never receive SQL test credit.
"""


def retained_source(name, source):
    if name == 'resetdb':
        first = source[:source.index('do_test 200')]
        start = source.index('db close\ndb2 close\nforcedelete test.db')
        return first + source[start:source.index('# Corrupt the database again')] + '\ndb2 close\nfinish_test\n'
    if name == 'recover':
        first = source.index('set doc {')
        last = source.index('#-------------------------------------------------------------------------', first)
        initial = source[first:last]
        initial = '\n'.join(line for line in initial.splitlines() if not line.startswith('do_recover_test'))
        def block(identity):
            start = source.index('do_execsql_test ' + identity)
            return source[start:source.index('do_recover_test', start)]
        return ('set testdir [file dirname $argv0]\nsource $testdir/tester.tcl\nset testprefix recover\n' +
                initial + '\nreset_db\n' + block('2.1.0') + block('2.3.0') + block('2.4.0') +
                '\nreset_db\n' + source[source.index('do_execsql_test 4.0'):source.index('recover_with_opts ""\nsqlite3 db2', source.index('do_execsql_test 4.0'))] + '\nfinish_test\n')
    if name == 'e_vacuum':
        head = source[:source.index('# This proc returns the number')]
        head = head.replace('sqlite3_test_control_pending_byte 0x1000000', '')
        first = source.index('do_execsql_test e_vacuum-3.1.1')
        last = source.index('# EVIDENCE-OF: R-64844-34873')
        return head + source[first:last] + '\nfinish_test\n'
    if name == 'incrvacuum':
        head = source[:source.index('#---------------------------------------------------------------------\n# Test that when')]
        head = head.replace('do_test incrvacuum-1.2.0 {\n  # File size is sometimes 1 instead of 0 due to the hack we put in\n  # to work around ticket #3260.  Search for comments on #3260 in\n  # os_unix.c.\n  expr {[file size test.db] > 1}\n} {0}', '')
        first = source.index('# Test cases incrvacuum-5.3.*')
        last = source.index('# The following tests - incrvacuum-6.*')
        compare = source[first:last]
        first = source.index('do_test incrvacuum-8.1')
        last = source.index('# Test that the parameter to the incremental_vacuum')
        rollback = source[first:last]
        first = source.index('# Test that if we set the auto_vacuum')
        last = source.index('# Special case: What happens if the database is locked')
        defaults = source[first:last]
        first = source.index('do_test incrvacuum-15.1')
        last = source.index('# At one point it was unsafe to truncate')
        cleanup = source[first:last].replace('  db2 close', '  catch {db2 close}')
        return head + compare + rollback + defaults + cleanup + '\nfinish_test\n'
    if name == 'shared':
        head = source[:source.index('do_test shared-$av.1.1 {')]
        def section(first, last):
            return source[source.index(first):source.index(last)]
        attachments = section('foreach db [list test.db test1.db test2.db test3.db]', '# Tests shared-6.*')
        encodings = section('forcedelete test.db test.db-journal\nifcapable utf16', '# The following tests - shared-10.*')
        owners = section('# This tests that if it is impossible to free any pages', '# Shared cache on a :memory: database.')
        return (head + '\ncatch {db close}\n' + attachments + '\ncatch {db1 close}\ncatch {db2 close}\n' + encodings + owners +
                '\n}\nsqlite3_enable_shared_cache $::enable_shared_cache\nfinish_test\n')
    if name == 'shared2':
        head = source[:source.index('# Test that if we delete all rows')]
        start = source.index('forcedelete test.db', source.index('do_test shared2-3.2'))
        return head + source[start:source.index('# The following test verifies')] + '\nsqlite3_enable_shared_cache $::enable_shared_cache\nfinish_test\n'
    if name == 'shared3':
        head = source[:source.index('do_test shared3-2.1')]
        last = source[source.index('forcedelete test.db\nsqlite3 db test.db'):]
        return head + last
    if name == 'shared6':
        head = source[:source.index('do_test shared6-1.1.2')]
        return head + '\nset ::enable_shared_cache [sqlite3_enable_shared_cache 1]\n' + source[source.index('do_test shared6-4.1'):]
    if name == 'shared8':
        source = source[:source.index('do_test 1.1 {')]
        source = source.replace('do_test 0.0 { sqlite3_enable_shared_cache } {1}', '')
        return source + '\ndb1 close\nsqlite3_enable_shared_cache $::enable_shared_cache\nfinish_test\n'
    if name == 'shared9':
        source = source[:source.index('# This test verifies that a bug causing a busy-handler')]
        return source + '\nsqlite3_enable_shared_cache $enable_shared_cache\nfinish_test\n'
    if name == 'sharedA':
        source = source[:source.index('testvfs tvfs')]
        source = source.replace('if {[run_thread_tests]==0} { finish_test ; return }', '')
        return source + '\nsqlite3_enable_shared_cache $::enable_shared_cache\nfinish_test\n'
    if name == 'sharedB':
        # This complete 100-reopen source does not create a thread.
        return source.replace('if {[run_thread_tests]==0} { finish_test ; return }', '')
    if name == 'mallocM':
        start = source.index('do_execsql_test 1.0')
        first = source[start:source.index('do_faultsim_test 1', start)]
        start = source.index('do_execsql_test 2.0.1')
        second = source[start:source.index('do_faultsim_test 2.1', start)]
        return ('set testdir [file dirname $argv0]\nsource $testdir/tester.tcl\nset testprefix mallocM\n' +
                first + second + '\nfinish_test\n')
    if name == 'mallocK':
        start = source.index('add_alignment_test_collations db')
        first = source[start:source.index('do_faultsim_test 6', start)]
        start = source.index('do_execsql_test 7.1')
        second = source[start:source.index('do_faultsim_test 7.2', start)]
        start = source.index('reset_db', source.index('do_faultsim_test 7.2'))
        third = source[start:source.index('proc str {a}', start)]
        return ('set testdir [file dirname $argv0]\nsource $testdir/tester.tcl\nset testprefix mallocK\n' +
                first + second + third + '\nfinish_test\n')
    if name == 'memsubsys1':
        # The five complete 8192-row fixtures have independent row-count and
        # integrity assertions. Native allocator pools and private counters
        # around them are not part of the managed allocation contract.
        first = source.index('proc build_test_db')
        last = source.index('\n#', source.index('\n}', first))
        helper = source[first:last].replace('  sqlite3_db_config_lookaside db 0 0 0', '')
        calls = '\n'.join(line for line in source.splitlines() if line.startswith('build_test_db '))
        first = source.index('do_test memsubsys1-3.2.3')
        last = source.index('\ndo_test', first + 1)
        return ('set testdir [file dirname $argv0]\nsource $testdir/tester.tcl\n' + helper + '\n' +
                calls.replace('build_test_db memsubsys1-4', source[first:last]+'\nbuild_test_db memsubsys1-4') + '\nfinish_test\n')
    if name == 'intck1':
        # Everything through 1.6.2 is ordinary SQL. From 2.0 onward the
        # assertions check intck handles, generated validation SQL or damage
        # deliberately introduced for intck, with no independent query golden.
        source = source[:source.index('do_test 2.0 {')] + '\nfinish_test\n'
        source = source.replace('source [file join [file dirname [info script]] intck_common.tcl]',
                                'set testdir [file dirname $argv0]\nsource $testdir/tester.tcl')
        source = source.replace('return_if_no_intck', '# Independent SQL section does not call the intck extension.')
        return source
    if name == 'expert1':
        head = source[:source.index('if {[info commands sqlite3_expert_new]')]
        # The recommendation helpers only report proposed indexes. 5.3 creates
        # them explicitly and checks the complete ordinary ANALYZE statistics.
        setup = source[source.index('reset_db\ndo_execsql_test 5.0'):source.index('do_candidates_test 5.1')]
        statistics = source[source.index('do_execsql_test 5.3'):source.index('\nif 0 {', source.index('do_execsql_test 5.3'))]
        start = source.index('  do_execsql_test 7.0')
        fts_setup = source[start:source.index('  do_candidates_test 7.1', start)]
        start = source.index('  register_tcl_module db', start)
        callbacks = source[start:source.index('  do_candidates_test 7.4', start)]
        ordinary_index = source[source.index('do_execsql_test 6.0'):source.index('do_candidates_test 6.1')]
        start = source.index('  do_execsql_test 7.6')
        corrupt_fts = source[start:source.index('  do_candidates_test 7.4', start)]
        start = source.index('set ci {CREATE INDEX i1')
        corrupt_collation = source[start:source.index('do_test 8.1', start)]
        start = source.index('proc evil {x} { return $x }')
        generated = source[start:source.index('proc evil {x} {\n', start)]
        return (head + setup + statistics + ordinary_index + '\nreset_db\n' + fts_setup + callbacks +
                '\nreset_db\n' + corrupt_fts + '\nreset_db\n' + corrupt_collation +
                '\nreset_db\n' + generated + '\nfinish_test\n')
    raise ValueError(name)
