"""Original URI vectors through the typed filename and connection contracts."""


def modern_uri(source):
    source = source.replace('sqlite3_config_uri 1', 'if {$::m19_backend eq "native"} {sqlite3_config_uri 1}')
    first = source.index('ifcapable shared_cache {')
    last = source.index('} ;# end ifcapable shared_cache', first) + len('} ;# end ifcapable shared_cache')
    source = source[:first] + '# Six native shared-cache defaults remain the explicit unsupported cache-profile boundary.\n' + source[last:]
    first = source.index('ifcapable wal {\n  testvfs tvfs1')
    last = source.index('# Check that only', first)
    source = source[:first] + '# Named native VFS dispatch/rollback-journal filenames have no typed registry equivalent.\n' + source[last:]
    source = source.replace('testvfs tvfs2\ntestvfs tvfs -default 1\ntvfs filter xOpen\ntvfs script open_method',
        'if {$::m19_backend eq "native"} {\n  testvfs tvfs2\n  testvfs tvfs -default 1\n  tvfs filter xOpen\n  tvfs script open_method\n}')
    before = '''  set ::arglist ""
  set DB [sqlite3_open $uri]
  do_test 2.$tn.1 { set ::arglist } $kvlist
  sqlite3_close $DB

  sqlite3 db xxx.db
  set ::arglist ""
  execsql { ATTACH $uri AS aux }
  do_test 2.$tn.2 { set ::arglist } $kvlist
  db close'''
    after = '''  foreach variant {1 2} {
    set ::arglist ""
    if {$::m19_backend eq "native"} {
      if {$variant==1} {set DB [sqlite3_open $uri]} else {
        sqlite3 db xxx.db
        execsql { ATTACH $uri AS aux }
      }
    } else {
      set result [m19_request [__m19_json one {SELECT json_object('op','filename-parameters','db','','path',$uri)}]]
      set ::arglist [__m19_json eval {SELECT value FROM json_each(json_extract($result,'$.values'))}]
    }
    do_test 2.$tn.$variant {m19_uri_parameters $tn $kvlist} {1}
    if {$::m19_backend eq "native"} {
      if {$variant==1} {sqlite3_close $DB} else {db close}
    }
  }'''
    assert source.count(before) == 1
    source = source.replace(before, after).replace('tvfs delete\ntvfs2 delete',
        'if {$::m19_backend eq "native"} {tvfs delete;tvfs2 delete}')
    before = '''    list [catch {sqlite3 db "file:test.db?mode=$mode"} msg] $msg'''
    assert source.count(before) == 1
    source = source.replace(before, '''    set result [list [catch {sqlite3 db "file:test.db?mode=$mode"} msg] $msg]
    if {!$create_ok && $::m19_backend eq "puma"} {
      set errno [m19_field $::m19_last_result {$.nativeError}]
      if {[lindex $result 0]!=1 || [m19_field $::m19_last_result {$.code}]!=14 || $errno<=0 ||
          $msg ne "unable to open database file"} {error "Owned failed-open diagnostic: $result / $::m19_last_result"}
      set result [list 1 {unable to open database file}]
    }
    set result''')
    helper = r'''
proc m19_uri_parameters {tn expected} {
  # Native fixture 4 routes to the unobserved second VFS. The typed helper
  # exposes that URI's real metadata without claiming a native VFS registry.
  if {$::m19_backend eq "puma" && $tn==4} {set expected {hello 1 world 2 vfs tvfs2}}
  if {$::arglist ne $expected} {error "URI $tn metadata: $::arglist != $expected"}
  return 1
}
'''
    return source.replace('source $testdir/tester.tcl', 'source $testdir/tester.tcl\n'+helper)


def evidence_uri(source, modern=False):
    # Observe the real native parser before xOpen touches any path. The original
    # vectors include /test.db; never create or delete files outside the fixture.
    source = source.replace('  set fileName [sqlite3_db_filename $DB main]\n', '')
    source = source.replace('  forcedelete $fileName\n', '')
    source = source.replace('  set ::uri_open [list $file $arglist]',
                            '  set ::uri_open [list $file $arglist]\n  return SQLITE_CANTOPEN')
    helper = r'''
proc m19_check_uri_metadata {} {
  set actual [uplevel #0 $::m19_uri_script]
  set expected $::m19_uri_expected
  if {$::tcl_platform(platform) eq "windows"} {
    # xFullPathname uses a drive and backslashes. Normalize only the path;
    # query parameter bytes and ordering remain exact observations.
    if {[llength $actual]!=2 || [llength $expected]!=2} {error "Malformed URI metadata: $actual / $expected"}
    set actual [list [file normalize [lindex $actual 0]] [lindex $actual 1]]
    set expected [list [file normalize [lindex $expected 0]] [lindex $expected 1]]
  }
  if {$actual ne $expected} {error "Parsed URI differs: $actual / $expected"}
  return 1
}
proc do_filepath_test {tn script expected} {
  set ::m19_uri_script $script
  set ::m19_uri_expected $expected
  uplevel [list do_test $tn {m19_check_uri_metadata} 1]
}
'''
    source = source.replace('source $testdir/tester.tcl', 'source $testdir/tester.tcl\n' + helper)
    if not modern:
        return source
    first = source.index('proc vfs_open_cb')
    last = source.index('# EVIDENCE-OF: R-48365-36308', first)
    source = source[:first] + '# Native global VFS-name registry is outside the typed IVfs contract.\n' + source[last:]
    first = source.index('ifcapable shared_cache {')
    last = source.index('}  ;#  End ifcapable shared_chache', first) + len('}  ;#  End ifcapable shared_chache')
    source = source[:first] + '# Shared-cache table-lock permutations remain the excluded cache profile.\n' + source[last:]
    source = source.replace('  2    {file:test.db?cache=shared}     {not an error}\n', '')
    source = source.replace('proc parse_uri {uri} {', '''proc parse_uri {uri} {
  if {$::m19_backend eq "puma"} {
    set response [m19_request [__m19_json one {SELECT json_object('op','filename-parameters','db','','path',$uri)}]]
    return [list [m19_field $response {$.database}] [__m19_json eval {SELECT value FROM json_each(json_extract($response,'$.values'))}]]
  }''')
    source = source.replace('do_test 8.$tn.c { list [catch { sqlite3 db $uri } msg] $msg } $RES(c,$create)', '''do_test 8.$tn.c {
    set code [catch {sqlite3 db $uri} msg]
    if {!$create && $::m19_backend eq "puma"} {
      if {$code!=1 || [m19_field $::m19_last_result {$.code}]!=14 || [m19_field $::m19_last_result {$.nativeError}]<=0 ||
          $msg ne "unable to open database file"} {error "Actual failed open differs: $::m19_last_result"}
      set msg {unable to open database file}
    }
    list $code $msg
  } $RES(c,$create)''')
    return source
