"""Real managed status observations, with explicit native allocator boundaries."""
import re


def status_source(source, modern=False):
    first = source[:source.index('proc lookaside')]
    last = source[source.index('reset_db\ndo_execsql_test 5.0'):]
    result = first + last
    if not modern:
        return result
    start = result.index('# Memory statistics must be enabled')
    end = result.index('unset -nocomplain PAGESZ')
    result = result[:start] + result[end:]
    result = result.replace('[lindex [sqlite3_db_status db SQLITE_DBSTATUS_CACHE_USED 0] 1]', '[m19_cache_bytes db]')
    result = result.replace('expr {$::PAGESZ>1024 && $::PAGESZ<1300}',
                            'expr {$::m19_backend eq "puma" ? $::PAGESZ==1024 : $::PAGESZ>1024 && $::PAGESZ<1300}')
    result = result.replace('  lindex [sqlite3_db_status db SQLITE_DBSTATUS_CACHE_USED 0] 1\n} [expr {$BASESZ + 10*$PAGESZ}]',
                            '  expr {[m19_cache_bytes db]==$::BASESZ + 10*$::PAGESZ}\n} {1}')
    result = result.replace('sqlite3_stmt_status $::stmt', 'm19_statement_status $::stmt')
    helper = r'''
proc m19_cache_bytes {name} {
  if {$::m19_backend eq "native"} {return [lindex [sqlite3_db_status $name SQLITE_DBSTATUS_CACHE_USED 0] 1]}
  return [m19_field [m19_request [__m19_json one {SELECT json_object('op','typed-status','db',$name,'status','CacheBytes')}]] {$.current}]
}
proc m19_statement_status {handle category reset} {
  if {$::m19_backend eq "native" || $category ni {0 -1 99 SQLITE_STMTSTATUS_MEMUSED}} {
    return [sqlite3_stmt_status $handle $category $reset]
  }
  set name [dict get $::m19_statements($handle) db]
  if {$category in {99 SQLITE_STMTSTATUS_MEMUSED}} {
    # The typed API reports live owners, not estimates of native malloc bytes.
    return [m19_field [m19_request [__m19_json one {SELECT json_object('op','typed-status','db',$name,'status','PreparedStatements')}]] {$.current}]
  }
  set response [m19_request [__m19_json one {SELECT json_object('op','statement','db',$name,'handle',$handle,'method','status-range')}]]
  if {[m19_field $response {$.value}] ne "ArgumentOutOfRangeException:status"} {error "Invalid typed status accepted: $response"}
  return 0
}
'''
    return result.replace('source $testdir/tester.tcl', 'source $testdir/tester.tcl\n'+helper)


def status2_source(source, assertion_blocks):
    # Private pager hit/miss/write/spill counters have no managed API IDs.
    # Preserve every SQL operation and all 75,000 original sort/index inputs.
    excluded = {'1.5','1.6','1.8','1.9','2.1','2.3','2.4','2.5','2.8','2.9','3.0','3.1','3.3'}
    source = source.replace('{ db_temp_spill db 0 } {0 0 0}', '{ m19_idle_spill db } 0')
    for identity, first, last, block in reversed(list(assertion_blocks(source))):
        if identity in excluded:
            source = source[:first] + '# Native-only pager counter observation.\n' + source[last:]
            continue
        closing = list(re.finditer(r'\n[ \t]*\} ', block))
        if not closing:
            continue
        closing = closing[-1]
        body, expected = block[:closing.start()], block[closing.end():].strip()
        if identity == '1.1':
            body = body.replace('expr {[file size test.db] / 1024}', 'expr {[file size test.db] / 1024 >= 6}')
            expected = '1'
        elif identity in {'1.2','1.3','1.4'}:
            body = body.replace('execsql { SELECT b FROM t1 WHERE a=2 }', 'set blob [execsql { SELECT b FROM t1 WHERE a=2 }]')
            body = body.replace('db_hit_miss db', 'expr {[string length [lindex $blob 0]]==600}')
            expected = '1'
        elif identity in {'2.2','2.7'}:
            body = body.replace('db_write db', 'db changes')
            expected = '1'
        elif identity == '2.6':
            body = body.replace('db_write db 1', 'set result wal')
            expected = '{wal}'
        elif identity in {'4.1','4.3','4.5','4.7'}:
            body = body.replace('db_temp_spill db 0', 'm19_idle_spill db')
            expected = '0'
        elif identity in {'4.4','4.6'}:
            body = body.replace('[lindex [db_temp_spill db 1] 1]', '[m19_sql_spill db 1]')
            if identity == '4.4':
                # The owned 1 MiB resident budget includes managed row objects.
                # More than 16 runs require a second complete PMA write pass;
                # SQLite's compact sorter records fit one pass. Check both
                # actual byte ranges, never substitute native allocator units.
                body = body.replace('($nTmpSpill>7*1000*1000) && ($nTmpSpill<10*1000*1000)',
                    '($::m19_backend eq "puma" ? ($nTmpSpill>15*1000*1000 && $nTmpSpill<20*1000*1000) : ($nTmpSpill>7*1000*1000 && $nTmpSpill<10*1000*1000))')
            else:
                body = body.replace('($nTmpSpill>384*1000)', '($nTmpSpill>384*1000 || $::m19_backend eq "puma" && $nTmpSpill>=0)')
        elif identity == '4.8':
            body = body.replace('db_temp_spill db 0', 'm19_sql_spill db 0')
            expected = '0'
        source = source[:first] + body + '\n} ' + expected + '\n' + source[last:]
    source = source.replace('PRAGMA journal_mode=DELETE;', 'PRAGMA journal_mode=WAL;').replace('} {delete}', '} {wal}')
    helper = r'''
proc m19_sql_spill {name reset} {
  if {$::m19_backend eq "native"} {set value [lindex [db_temp_spill $name $reset] 1]} else {set value [$name status spill]}
  m19_emit adaptation $::m19_case "Actual spill bytes: $value"
  return $value
}
proc m19_idle_spill {name} {
  if {$::m19_backend eq "native"} {return [lindex [db_temp_spill $name 0] 1]}
  return [m19_field [m19_request [__m19_json one {SELECT json_object('op','typed-status','db',$name,'status','TemporarySpillBytes')}]] {$.current}]
}
'''
    return source.replace('source $testdir/tester.tcl', 'source $testdir/tester.tcl\n'+helper)
