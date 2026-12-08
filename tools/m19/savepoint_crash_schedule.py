"""Complete savepoint4 loops at independent WAL crash/sync positions."""
import json
from native_crash_child import admit_instance
import re
from admission import ROOT, STATE, sha, sha_text
from port_reopened_schedules import patches

PRELUDE = r'''
set m19_savepoint_serial 0
set m19_savepoint_last {}
rename crashsql m19_savepoint_original_crashsql
proc crashsql {args} {
  array set options [lrange $args 0 end-1]
  if {[lsort [array names options]] ne {-delay -file}} {error {Unexpected savepoint crash arguments}}
  set old [signature]
  # A power loss cannot leave a parent's cached pages or WAL index alive.
  # Establish a durable preimage using the real pager, then relinquish every
  # parent handle before the simulated device starts buffering child writes.
  set checkpoint [db eval {PRAGMA wal_checkpoint(TRUNCATE)}]
  if {[lindex $checkpoint 0] != 0} {error {Savepoint baseline checkpoint was busy}}
  db close
  set sql [lindex $args end]
  set release [string last {RELEASE one;} $sql]
  if {$release<0} {error {Missing outer savepoint release}}
  set prefix [string range $sql 0 $release-1]
  set suffix [string range $sql $release end]
  set expectedFile [file join [pwd] m19-savepoint-expected-[incr ::m19_savepoint_serial].txt]
  if {[file exists $expectedFile]} {error {Do not overwrite a prospective image receipt}}
  set body [list db eval "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY);$prefix"]
  append body "\nset expectedFile " [list $expectedFile] "\n"
  append body {set f [open $expectedFile {WRONLY CREAT EXCL}]
puts $f [db eval {SELECT count(*),md5sum(x) FROM t1}]
close $f
}
  append body [list db eval $suffix] "\n"
  if {$options(-file) eq "test.db"} {append body "db eval {PRAGMA wal_checkpoint(FULL)}\n"}
  append body "db close\n"
  set ret [m19_savepoint_original_crashsql -delay $options(-delay) -file $options(-file) -tclbody $body {}]
  set cut [lindex $ret 0]
  if {$cut && [lindex $ret 1] ne "child process exited abnormally"} {error "Unexpected savepoint child failure: $ret"}
  set candidate {}
  if {[file exists $expectedFile]} {
    set f [open $expectedFile]; set candidate [string trim [read $f]]; close $f
    if {![regexp {^[0-9]+ [a-f0-9]{32}$} $candidate]} {error {Invalid prospective image signature}}
  }
  # Recover a separate copy with SQLite before the owned parent sees the cut.
  # Comparing against a pre-commit signature permits complete old/new WAL
  # states without accepting whatever happened to survive the crash.
  foreach suffix {{} -wal -shm} {file delete -force m19-savepoint-native.db$suffix}
  foreach suffix {{} -wal} {
    if {[file exists test.db$suffix]} {file copy test.db$suffix m19-savepoint-native.db$suffix}
  }
  if {$::m19_backend eq "puma"} {
    m19_native_sqlite3 __m19_savepoint_reference m19-savepoint-native.db
  } else {
    sqlite_orig __m19_savepoint_reference m19-savepoint-native.db
  }
  set integrity [__m19_savepoint_reference eval {PRAGMA integrity_check}]
  set recovered [__m19_savepoint_reference eval {SELECT count(*),md5sum(x) FROM t1}]
  __m19_savepoint_reference close
  if {$integrity ne "ok"} {error "Native savepoint recovery: $integrity"}
  sqlite3 db test.db
  db eval {PRAGMA cache_size=10}
  set observed [signature]
  if {!$cut && ($candidate eq "" || $observed ne $candidate || $recovered ne $candidate)} {
    error "Terminal savepoint mismatch: $observed / $recovered / $candidate"
  }
  if {$cut && (($observed ne $old && $observed ne $candidate) || ($recovered ne $old && $recovered ne $candidate))} {
    error "Partial savepoint image: $observed / $recovered, expected $old or $candidate"
  }
  if {![regexp {^savepoint4-([12])\.([0-9]+)\.1\.([0-9]+)$} $::m19_case -> phase round position] ||
      $position!=$options(-delay)} {error {Savepoint position identity mismatch}}
  set file $options(-file); set delay $options(-delay)
  set ::m19_savepoint_last [__m19_json one {
    SELECT json_object('phase',CAST($phase AS INTEGER),'round',CAST($round AS INTEGER),
      'position',CAST($delay AS INTEGER),'file',$file,'cut',CAST($cut AS INTEGER),
      'old',$old,'candidate',$candidate,'observed',$observed,'native',$recovered,'integrity',$integrity)
  }]
  m19_emit storage-savepoint-position $::m19_case $::m19_savepoint_last
  return $ret
}
proc m19_savepoint_signature {ret} {
  if {$::m19_savepoint_last eq ""} {error {Missing savepoint position proof}}
  return 1
}
'''


def modern_source(source):
    result = source.replace('source $testdir/tester.tcl\n', 'source $testdir/tester.tcl\n'+PRELUDE)
    result = result.replace('test.db-journal', 'test.db-wal')
    before = '      signature\n    } $::sig'
    assert result.count(before) == 1
    result = result.replace(before, '      m19_savepoint_signature $ret\n    } {1}')
    before = '''      if {$crashed} {
        signature
      } else {
        set ::sig
      }
    } $::sig'''
    assert result.count(before) == 1
    result = result.replace(before, '      m19_savepoint_signature $ret\n    } {1}')
    return result


def record():
    path = 'test/savepoint4.test'
    source = (ROOT/'vendor/sqlite/source'/path).read_text()
    modern = modern_source(source)
    return dict(path=path,sourceSha256=sha_text(source),modernSourceSha256=sha_text(modern),
        patches=patches(source,modern),timeoutSeconds=3600,
        adaptation='All 169 lines, 25 first-phase and thirteen second-phase rounds, original 1024/256-row '
            '10..400-character fixtures, cache sizes, index and all nested insert/delete/update/rollback/release '
            'operations remain. Original rollback-journal sync positions run independently on native SQLite. '
            'Retained WAL positions enumerate every actual sync through terminal success in each phase, including '
            'both WAL and main-file targets for phase two. A child records its full prospective count/MD5 before '
            'the outer release; both parent and independent native recovery must equal the complete old or '
            'prospective committed image. A terminal run must equal the prospective image. This explicit WAL '
            'atomicity rule replaces rollback-only old-image expectations. No crash or population is sampled. '
            'Main-file trials force an actual full checkpoint before close. Managed cuts use real processes '
            'and test6.c-style buffered write/omit/tear simulation, with independent receipt and cleanup validation. '
            'Each trial checkpoints its preimage and closes the parent before starting the simulated device; '
            'recovery opens new handles, since actual power loss invalidates all process caches and WAL indexes.')


def positions(events, managed):
    position_events = [r for r in events if r['kind'] == 'storage-savepoint-position']
    process_events = [r for r in events if r['kind'] == 'storage-savepoint-process']
    rows = [json.loads(r['detail']) for r in position_events]
    processes = [json.loads(r['detail']) for r in process_events]
    expected = [(1, r, 'test.db-wal') for r in range(1, 26)] + [
        (2, r, name) for r in range(1, 14) for name in ('test.db-wal', 'test.db')]
    group = 0; next_position = 1
    for event, row in zip(position_events, rows):
        assert group < len(expected) and (row['phase'], row['round'], row['file']) == expected[group]
        assert row['position'] == next_position
        assert event['id'] == f"savepoint4-{row['phase']}.{row['round']}.1.{next_position}"
        next_position += 1
        assert re.fullmatch(r'\d+ [a-f0-9]{32}', row['old'])
        assert not row['candidate'] or re.fullmatch(r'\d+ [a-f0-9]{32}', row['candidate'])
        assert row['integrity'] == 'ok' and row['cut'] in (0, 1)
        for reader in ('observed', 'native'):
            assert row[reader] in ((row['old'], row['candidate']) if row['cut'] else (row['candidate'],))
        if row['phase'] == 1 and row['candidate']: assert row['candidate'] == row['old']
        if not row['cut']:
            assert row['candidate']
            group += 1; next_position = 1
    assert group == len(expected) and next_position == 1, 'Incomplete savepoint round/file/terminal population'
    if not managed:
        assert not processes
    else:
        assert len(processes) == len(rows)
        pids = set()
        for seed, (process, row) in enumerate(zip(processes, rows), 1):
            observed = process_events[seed - 1]
            assert observed['id'] == position_events[seed - 1]['id']
            assert (position_events[seed - 2]['sequence'] if seed > 1 else 0) < observed['sequence'] < position_events[seed - 1]['sequence']
            admit_instance(pids, process['ProcessId'], process['ProcessStartTimeUtcTicks'])
            assert process['Seed'] == seed and process['SectorSize'] == 4096 and process['Characteristics'] == 0
            assert bool(process.get('Completed')) == (not row['cut'])
            if row['cut']:
                assert process['MatchingSyncs'] == row['position']
                actions = [a['Action'] for a in process['Actions']]
                assert len(actions) == process['PendingEntries'] and not set(actions) - {'write','omit','tear'}
                assert [actions.count(a) for a in ('write','omit','tear')] == [process[k] for k in ('Written','Omitted','Torn')]
            else:
                assert process['MatchingSyncs'] < row['position'] and process['PendingEntries'] == 0
    return dict(roundTargets=len(expected), positions=len(rows), cuts=sum(r['cut'] for r in rows),
                completed=sum(not r['cut'] for r in rows), processes=len(processes))


if __name__ == '__main__':
    (STATE/'storage-savepoint-crash.json').write_text(json.dumps(record(),indent=2)+'\n')
