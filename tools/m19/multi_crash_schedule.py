"""Whole-image WAL cuts with a warm parent and independent attached files."""
from sector_crash_schedule import PRELUDE
from native_crash_child import admit_instance
import json
import re

# Retain the actual native child-exit observer; the workload below has its own
# per-file signatures and does not claim atomic commit across attached files.
NATIVE_CHILD = PRELUDE[:PRELUDE.index('proc m19_sector_image')]

HELPERS = NATIVE_CHILD + r'''
set m19_multi_serial 0
proc m19_multi_image {name {schema main}} {
  set catalog [$name eval "SELECT type,name,tbl_name,rootpage,sql FROM $schema.sqlite_schema ORDER BY name"]
  set contents {}
  foreach table [$name eval "SELECT name FROM $schema.sqlite_schema WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name"] {
    set columns {}
    foreach {cid column type notnull default pk} [$name eval "PRAGMA $schema.table_info('$table')"] {
      lappend columns "quote(\"$column\")"
    }
    set rows [$name eval "SELECT rowid,[join $columns ,] FROM $schema.\"$table\" ORDER BY rowid"]
    lappend contents $table $rows
  }
  return [md5 [list $catalog $contents]]
}
proc m19_multi_open {files} {
  sqlite3 db test.db
  db eval "PRAGMA journal_mode=WAL;PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"
  if {[llength $files]==2} {
    db eval {ATTACH 'test2.db' AS aux}
    db eval "PRAGMA aux.journal_mode=WAL;PRAGMA aux.synchronous=$::env(M19_SCHEDULE_DURABILITY)"
  }
}
proc m19_multi_record {} {
  set values {}
  foreach schema $::m19_multi_schemas {lappend values [m19_multi_image db $schema]}
  set f [open $::m19_multi_prospective a]
  puts $f $values
  close $f
}
proc m19_multi_body {sql prospective schemas} {
  set body [list proc m19_multi_image {name {schema main}} [info body m19_multi_image]]
  append body "\n" [list proc m19_multi_record {} [info body m19_multi_record]] "\n"
  append body [list set ::m19_multi_schemas $schemas] "\n" [list set ::m19_multi_prospective $prospective] "\n"
  append body [list db eval "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"] "\n"
  append body {set f [open $::m19_multi_prospective {WRONLY CREAT EXCL}];close $f} "\n"
  set transaction 0
  set commits 0
  foreach statement [split $sql {;}] {
    set statement [string trim $statement]
    if {$statement eq ""} continue
    if {![regexp -nocase {^(PRAGMA|ATTACH|SELECT|BEGIN|UPDATE|INSERT|ROLLBACK|COMMIT)\M} $statement -> operation]} {error "Unreviewed crash statement: $statement"}
    switch -- [string toupper $operation] {
      BEGIN {if {$transaction} {error {Nested crash BEGIN}};set transaction 1}
      ROLLBACK {if {!$transaction} {error {Crash ROLLBACK without transaction}};set transaction 0}
      COMMIT {
        if {!$transaction} {error {Crash COMMIT without transaction}}
        append body "m19_multi_record\n";incr commits;set transaction 0
      }
      UPDATE - INSERT {
        if {!$transaction} {
          append body [list db eval "BEGIN;$statement"] "\nm19_multi_record\n" [list db eval COMMIT] "\n"
          incr commits
          continue
        }
      }
    }
    append body [list db eval $statement] "\n"
    if {[string toupper $operation] eq "ATTACH"} {
      append body [list db eval "PRAGMA aux.journal_mode=WAL;PRAGMA aux.synchronous=$::env(M19_SCHEDULE_DURABILITY)"] "\n"
    }
  }
  if {$transaction || !$commits} {error {Incomplete crash transaction script}}
  # NORMAL publishes commits before synchronizing. Its final checkpoint is
  # an actual additional boundary, not a per-commit synchronization shortcut.
  foreach schema $schemas {append body [list db eval "PRAGMA $schema.wal_checkpoint(FULL)"] "\n"}
  append body "db close\n"
  return [list $body $commits]
}
rename crashsql m19_multi_original_crashsql
proc crashsql {args} {
  array set options {-delay 1 -file test.db}
  array set options [lrange $args 0 end-1]
  if {[lsort [array names options]] ne {-delay -file}} {error {Unreviewed multi-file crash options}}
  set case $::m19_case
  if {$case ni {crash8-1.2 crash8.2.1 crash8-4.4 crash8-4.7} && ![regexp {^crash8-5\.[1-9]\.[12]$} $case]} {error "Unreviewed crash8 group: $case"}
  set files {test.db};set schemas {main}
  if {[string match crash8-4.* $case]} {lappend files test2.db;lappend schemas aux}
  if {[info commands db] eq ""} {m19_multi_open $files}
  set population [db eval [expr {[llength $files]==2 ? {SELECT count(*) FROM ab} : {SELECT count(*) FROM t1}}]]
  set expected [expr {[string match crash8-5.* $case] ? 64 : [llength $files]==2 ? 7 : 6}]
  if {$population!=$expected} {error {Original crash8 population changed}}
  set old {}
  foreach schema $schemas {
    lappend old [m19_multi_image db $schema]
    if {[lindex [db eval "PRAGMA $schema.wal_checkpoint(TRUNCATE)"] 0]!=0} {error {Crash baseline checkpoint blocked}}
  }
  db close
  foreach file $files {file copy -force $file m19-multi-base-$file}
  for {set position 1} {$position<=256} {incr position} {
    catch {db close}
    foreach file $files {
      foreach suffix {{} -wal -shm} {file delete -force $file$suffix}
      file copy m19-multi-base-$file $file
    }
    m19_multi_open $files
    # Warm every original table in the live parent before the child changes
    # it. Keeping this owner alive is essential to crash8's stale-cache bug.
    foreach schema $schemas digest $old {if {[m19_multi_image db $schema] ne $digest} {error {Warm parent baseline changed}}}
    set ::m19_sector_seed [expr {[incr ::m19_multi_serial]*1009}]
    set prospective [file join [pwd] m19-multi-prefix-$::m19_multi_serial.txt]
    lassign [m19_multi_body [lindex $args end] $prospective $schemas] body commitCount
    set ret [m19_multi_original_crashsql -blocksize 4096 -delay $position -file $options(-file) -seed $::m19_sector_seed -tclbody $body {}]
    set cut [lindex $ret 0]
    if {$cut && [lindex $ret 1] ne "child process exited abnormally"} {error "Unexpected crash child error: $ret"}
    set prefixes {}
    if {[file exists $prospective]} {
      set f [open $prospective];set text [string trim [read $f]];close $f
      if {$text ne ""} {set prefixes [split $text \n]}
    }
    if {[llength $prefixes]>$commitCount || (!$cut && [llength $prefixes]!=$commitCount)} {error {Incomplete crash prefix record}}
    foreach prefix $prefixes {
      if {[llength $prefix]!=[llength $files]} {error {Missing per-file prefix}}
      foreach digest $prefix {if {![regexp {^[a-f0-9]{32}$} $digest]} {error {Invalid crash prefix signature}}}
    }
    set images {[]}
    set observed {}
    set index 0
    foreach file $files schema $schemas before $old {
      set copy m19-multi-native-$file
      foreach suffix {{} -wal -shm} {file delete -force $copy$suffix}
      foreach suffix {{} -wal} {if {[file exists $file$suffix]} {file copy $file$suffix $copy$suffix}}
      if {$::m19_backend eq "puma"} {m19_native_sqlite3 __m19_multi_reference $copy} else {sqlite_orig __m19_multi_reference $copy}
      set integrity [__m19_multi_reference eval {PRAGMA integrity_check}]
      set native [m19_multi_image __m19_multi_reference]
      __m19_multi_reference close
      set warm [m19_multi_image db $schema]
      if {$integrity ne "ok" || [db eval "PRAGMA $schema.integrity_check"] ne "ok" || $warm ne $native} {error {Warm parent/cold native recovery mismatch}}
      set permitted [list $before];set prefixJson {[]}
      foreach prefix $prefixes {
        set digest [lindex $prefix $index];lappend permitted $digest
        set prefixJson [__m19_json one {SELECT json_insert($prefixJson,'$[#]',$digest)}]
      }
      if {$warm ni $permitted || (!$cut && $warm ne [lindex $permitted end])} {error {Partial per-file recovered transaction}}
      set images [__m19_json one {SELECT json_insert($images,'$[#]',json_object('file',$file,'schema',$schema,'old',$before,
        'prefixes',json($prefixJson),'native',$native,'warm',$warm,'integrity',$integrity))}]
      lappend observed $warm
      incr index
    }
    db close
    m19_multi_open $files
    foreach schema $schemas digest $observed {
      if {[m19_multi_image db $schema] ne $digest || [db eval "PRAGMA $schema.integrity_check"] ne "ok"} {error {Fresh parent recovery mismatch}}
    }
    set seed $::m19_sector_seed;set target $options(-file);set delay $options(-delay)
    m19_emit storage-multi-crash-position $case [__m19_json one {SELECT json_object('case',$case,'position',CAST($position AS INTEGER),
      'originalDelay',CAST($delay AS INTEGER),'file',$target,'seed',CAST($seed AS INTEGER),'sector',4096,'cut',CAST($cut AS INTEGER),
      'commitCount',CAST($commitCount AS INTEGER),'rows',CAST($population AS INTEGER),'fresh',1,'images',json($images))}]
    if {!$cut} {return 1}
  }
  error {Multi-file crash enumeration did not reach terminal success}
}
'''


def evidence(rows, managed, windows=False):
    expected=['crash8-1.2','crash8.2.1','crash8-4.4','crash8-4.7']+[
        f'crash8-5.{i}.{stage}'for i in range(1,10)for stage in (1,2)]
    if windows: expected=expected[:4]
    positions=[r for r in rows if r['kind']=='storage-multi-crash-position']
    processes=[r for r in rows if r['kind']==('storage-crash-process' if managed else 'storage-sector-native-process')]
    assert len(positions)==len(processes) and positions
    host_processes=[r for r in rows if r['kind']=='storage-native-host-process']
    assert len(host_processes)==(len(positions) if windows and not managed else 0)
    groups=[];previous=None;pids=set();cuts=0
    for index,(row,process) in enumerate(zip(positions,processes)):
        value=json.loads(row['detail']);case=value['case'];cut=value['cut']
        if previous is None or previous['case']!=case:
            assert previous is None or not previous['cut']
            groups.append(case);position=1
        else:
            assert previous['cut'];position=previous['position']+1
        assert row['id']==process['id']==case and value['position']==position
        assert (positions[index-1]['sequence'] if index else 0)<process['sequence']<row['sequence']
        attached=case.startswith('crash8-4.');repeated=case.startswith('crash8-5.')
        assert value['file']==('test2.db' if attached else 'test.db') and value['sector']==4096
        assert value['rows']==(7 if attached else 64 if repeated else 6) and value['fresh']==1
        assert value['originalDelay']==(1 if attached else int(case.split('.')[1])%2+1 if repeated else 2)
        assert value['seed']==(index+1)*1009 and value['commitCount']==(2 if case in expected[:2] else 1)
        images=value['images']
        assert [(r['file'],r['schema'])for r in images]==([('test.db','main'),('test2.db','aux')]if attached else[('test.db','main')])
        for image in images:
            assert image['integrity']=='ok' and image['native']==image['warm']
            assert len(image['prefixes'])<=value['commitCount']
            for digest in [image['old'],image['native'],*image['prefixes']]:assert re.fullmatch('[a-f0-9]{32}',digest)
            assert image['warm'] in [image['old'],*image['prefixes']]
            if not cut:assert len(image['prefixes'])==value['commitCount'] and image['warm']==image['prefixes'][-1]
        receipt=json.loads(process['detail'])
        if managed:
            admit_instance(pids,receipt['ProcessId'],receipt['ProcessStartTimeUtcTicks'])
            assert receipt['Seed']==value['seed'] and receipt['SectorSize']==4096 and receipt['Characteristics']==0
            assert bool(receipt.get('Completed'))==(not cut)
            if cut:
                assert receipt['MatchingSyncs']==position
                actions=[a['Action']for a in receipt['Actions']]
                assert len(actions)==receipt['PendingEntries'] and not set(actions)-{'write','omit','tear'}
                assert [actions.count(a)for a in ('write','omit','tear')]==[receipt[k]for k in ('Written','Omitted','Torn')]
            else:assert receipt['MatchingSyncs']<position and receipt['PendingEntries']==0
        else:
            assert receipt['cut']==cut and receipt['exitCode']==(255 if cut else 0)
            if windows:
                host=host_processes[index];actual=json.loads(host['detail'])
                assert host['id']==case and host['sequence']<process['sequence']
                assert actual['host']=='win32' and actual['pid']>0
                admit_instance(pids,actual['pid'],actual['creationTime100ns'])
                assert actual['exitCode']==(0xffffffff if cut else 0) and actual['normalizedExitCode']==receipt['exitCode']
                if cut: assert actual['pid']==receipt['pid']
            if cut:
                assert receipt['pid']>0
                if not windows:
                    assert receipt['pid']not in pids;pids.add(receipt['pid'])
            else:assert receipt['pid']==0
        cuts+=bool(cut);previous=value
    assert groups==expected and not previous['cut'] and cuts>=len(expected)
    copies=[(r['id'],r['detail'])for r in rows if r['kind']=='storage-crash8-copy']
    assert copies==([] if windows else [(f'crash8-5.{i}.2','64 57600')for i in range(1,10)])
    return dict(groups=len(groups),positions=len(positions),cuts=cuts)
