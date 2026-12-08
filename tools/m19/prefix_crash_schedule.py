"""Full crash4 commit-prefix population with real terminal process receipts."""
import json
from native_crash_child import admit_instance
import re
from admission import ROOT, sha_text
from port_reopened_schedules import patches

PRELUDE = r'''
proc m19_prefix_signature {db} {
  set schema [$db eval {SELECT sql FROM sqlite_schema WHERE type='table' AND name='a'}]
  set rows {}
  if {$schema ne ""} {set rows [$db eval {SELECT id,name FROM a ORDER BY id}]}
  return [md5 [list $schema $rows]]
}
rename crashsql m19_prefix_original_crashsql
proc crashsql {args} {
  array set options [lrange $args 0 end-1]
  if {[lsort [array names options]] ne {-delay -file -seed -tclbody}} {error {Unreviewed prefix crash arguments}}
  # Begin from an empty, established WAL database. SQLite's initial
  # rollback-to-WAL header conversion has its own rollback-journal recovery,
  # which is outside the retained WAL-only policy.
  sqlite3 __m19_prefix_empty test.db
  __m19_prefix_empty eval "PRAGMA journal_mode=WAL; PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"
  __m19_prefix_empty close
  set body "db eval {PRAGMA journal_mode=WAL; PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)}\n$options(-tclbody)"
  # Every reopened child continues to use the simulated device and policy.
  set body [string map [list {sqlite3 db test.db} "sqlite3 db test.db -vfs crash\ndb eval {PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)}"] $body]
  set ret [m19_prefix_original_crashsql -delay $options(-delay) -file $options(-file) -seed $options(-seed) -tclbody $body {}]
  set cut [lindex $ret 0]
  if {$cut && [lindex $ret 1] ne "child process exited abnormally"} {error "Unexpected prefix crash child error: $ret"}
  foreach suffix {{} -wal -shm} {file delete -force m19-prefix-native.db$suffix}
  foreach suffix {{} -wal} {
    if {[file exists test.db$suffix]} {file copy test.db$suffix m19-prefix-native.db$suffix}
  }
  if {$::m19_backend eq "puma"} {
    m19_native_sqlite3 __m19_prefix_reference m19-prefix-native.db
  } else {
    sqlite_orig __m19_prefix_reference m19-prefix-native.db
  }
  set integrity [__m19_prefix_reference eval {PRAGMA integrity_check}]
  set native [m19_prefix_signature __m19_prefix_reference]
  __m19_prefix_reference close
  set nativeIndex [lsearch -exact $::m19_prefix_signatures $native]
  if {$integrity ne "ok" || $nativeIndex<0 || (!$cut && $nativeIndex!=12)} {
    error "Native prefix recovery failed: $integrity / $nativeIndex"
  }
  set iteration $::cnt; set file $options(-file); set delay $options(-delay); set seed $options(-seed)
  m19_emit storage-crash-position $::m19_case [__m19_json one {
    SELECT json_object('iteration',CAST($iteration AS INTEGER),'file',$file,'position',CAST($delay AS INTEGER),
      'seed',CAST($seed AS INTEGER),'cut',CAST($cut AS INTEGER),'nativeIntegrity',$integrity,
      'nativeSignature',$native,'nativePrefix',CAST($nativeIndex AS INTEGER))
  }]
  return $ret
}
'''


def prefix_crash(source):
    marker = 'source $testdir/tester.tcl\n'
    assert source.count(marker) == 1
    source = source.replace(marker, marker + PRELUDE)
    source = source.replace('set crash4_cksum_set {}', 'set crash4_cksum_set {}\nset m19_prefix_signatures {}')
    before = 'lappend crash4_cksum_set [allcksum db]'
    assert source.count(before) == 2
    source = source.replace(before, before + '\n  lappend m19_prefix_signatures [m19_prefix_signature db]')
    source = source.replace('test.db-journal', 'test.db-wal')
    source = source.replace('forcedelete test.db test.db-wal', 'forcedelete test.db test.db-wal test.db-shm')
    return source, ('Review all 102 lines. Keep all twelve original autocommit commands, all thirteen full '
        'prefix checksums, the exact close/reopen before the last update, alternating main/WAL targets, '
        'all fifty original repetitions per sync-delay level and the loop through terminal success. '
        'Establish the empty WAL header before arming cuts; initial rollback-to-WAL conversion is outside '
        'the supported profile. Every original CREATE/INSERT/UPDATE still runs under the crash VFS. '
        'Every reopened child uses the actual simulated VFS and the selected NORMAL/FULL policy. '
        'Original rollback schedules run independently. Managed processes report every real cut or '
        'terminal close; a separate native cold copy must recover with integrity and the exact complete '
        'schema/ordered-row signature of one of the thirteen independently established prefixes, or the '
        'final prefix on terminal success. Parent recovery '
        'retains the original full committed-prefix checksum test. No seed, iteration or SQL statement '
        'is sampled; dynamic counts are qualified independently for each engine/policy.'), {}


def record():
    path = 'test/crash4.test'
    original = (ROOT/'vendor/sqlite/source'/path).read_text()
    modern, note, excluded = prefix_crash(original)
    return dict(path=path,sourceSha256=sha_text(original),modernSourceSha256=sha_text(modern),
        patches=patches(original,modern),timeoutSeconds=3600,adaptation=note,excluded=excluded)


def positions(events, managed):
    observed = [r for r in events if r['kind'] == 'storage-crash-position']
    processes = [r for r in events if r['kind'] == 'storage-crash-process']
    assert len(observed) > 50 and (len(processes) == len(observed) if managed else not processes)
    pids = set()
    for index, event in enumerate(observed, 1):
        row = json.loads(event['detail'])
        assert event['id'] == f'crash4-1.{index}.1'
        assert row['iteration'] == index and row['position'] == index // 50 + 1
        assert row['file'] == ('test.db' if index & 1 else 'test.db-wal')
        assert row['cut'] == (0 if index == len(observed) else 1)
        assert 0 <= row['seed'] < 10000 and row['nativeIntegrity'] == 'ok'
        assert re.fullmatch('[a-f0-9]{32}', row['nativeSignature'])
        assert 0 <= row['nativePrefix'] <= 12 and (row['cut'] or row['nativePrefix'] == 12)
        if managed:
            process = processes[index - 1]; value = json.loads(process['detail'])
            assert process['id'] == event['id'] and (observed[index-2]['sequence'] if index>1 else 0) < process['sequence'] < event['sequence']
            admit_instance(pids, value['ProcessId'], value['ProcessStartTimeUtcTicks'])
            assert value['Seed'] == row['seed'] and value['SectorSize'] == 4096 and value['Characteristics'] == 0
            assert bool(value.get('Completed')) == (not row['cut'])
            if row['cut']:
                assert value['MatchingSyncs'] == row['position']
                actions = [a['Action'] for a in value['Actions']]
                assert len(actions) == value['PendingEntries'] and not set(actions) - {'write','omit','tear'}
                assert [actions.count(a) for a in ('write','omit','tear')] == [value[k] for k in ('Written','Omitted','Torn')]
            else:
                assert value['MatchingSyncs'] < row['position'] and value['PendingEntries'] == 0
    return dict(positions=len(observed),cuts=len(observed)-1,terminal=1,processes=len(processes))
