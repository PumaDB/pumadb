"""Full crash2 populations at every reached WAL/checkpoint power-loss position."""
import json
import re
from native_crash_child import admit_instance

PATH = 'test/crash2.test'
PRELUDE = r'''
set m19_sector_serial 0
set m19_sector_last {}
if {$::m19_backend eq "native"} {
  rename exec m19_sector_native_exec
  proc exec {args} {
    if {[lindex $args 0] ne [info nameofexec] || [lindex $args 1] ne "crash.tcl"} {
      return [uplevel 1 [list m19_sector_native_exec {*}$args]]
    }
    set failed [catch {uplevel 1 [list m19_sector_native_exec {*}$args]} message options]
    set pid 0;set exitCode 0
    if {$failed} {
      set status [dict get $options -errorcode]
      if {[lindex $status 0] ne "CHILDSTATUS" || [lindex $status 2]!=255} {
        error "Native sector child failed outside a power-loss cut: $status / $message"
      }
      set pid [lindex $status 1];set exitCode 255
    }
    m19_emit storage-sector-native-process $::m19_case [__m19_json one {
      SELECT json_object('cut',CAST($failed AS INTEGER),'exitCode',CAST($exitCode AS INTEGER),'pid',CAST($pid AS INTEGER))}]
    return -options $options $message
  }
}
proc m19_sector_image {name} {
  set schema [$name eval {SELECT type,name,tbl_name,rootpage,sql FROM sqlite_schema ORDER BY name}]
  set data {}
  foreach {table columns} {abc {a,b,c} def {d,e,f} hij {h,i,j}} {
    if {[$name eval "SELECT count(*) FROM sqlite_schema WHERE name='$table'"]} {
      lappend data $table [$name eval "SELECT count(*),md5sum($columns) FROM $table"]
    }
  }
  return [md5 [list $schema $data]]
}
proc m19_sector_restore {} {
  catch {db close}
  foreach suffix {{} -wal -shm} {file delete -force test.db$suffix}
  file copy m19-sector-base.db test.db
}
rename crashsql m19_sector_original_crashsql
proc crashsql {args} {
  array set options {-delay 1 -blocksize 4096}
  array set options [lrange $args 0 end-1]
  if {[lsort [array names options]] ne {-blocksize -delay -file}} {error {Unreviewed sector crash arguments}}
  set case $::m19_case
  if {![regexp {^crash2-([123])\.([0-9]+)(?:\.([0-9]+))?$} $case -> phase round stage]} {error {Unknown sector crash identity}}
  sqlite3 db test.db
  db eval "PRAGMA journal_mode=WAL;PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"
  set old [m19_sector_image db]
  if {$phase>1 && [db eval {SELECT count(*) FROM abc}]!=32032} {error {Original 32032-row sector population changed}}
  if {[lindex [db eval {PRAGMA wal_checkpoint(TRUNCATE)}] 0]!=0} {error {Sector baseline checkpoint was busy}}
  db close
  file delete -force m19-sector-base.db
  file copy test.db m19-sector-base.db
  set originalSql [lindex $args end]
  set commit [string last {COMMIT;} $originalSql]
  if {$commit>=0} {
    set prefix [string range $originalSql 0 $commit-1]
    set sqlCommit [string range $originalSql $commit end]
  } else {
    # The single CREATE is still one transaction; recording its prospective
    # schema before COMMIT does not add another mutation or commit boundary.
    set prefix "BEGIN; $originalSql"
    set sqlCommit {COMMIT;}
  }
  set first [expr {$case eq "crash2-1.1" ? 500 : 1}]
  for {set position $first} {$position <= [expr {$first==500 ? 500 : 64}]} {incr position} {
    m19_sector_restore
    set ::m19_sector_seed [expr {[incr ::m19_sector_serial]*1009}]
    set prospective [file join [pwd] m19-sector-expected-$::m19_sector_serial.txt]
    if {[file exists $prospective]} {error {Prospective crash receipt already exists}}
    set body [list proc m19_sector_image {name} [info body m19_sector_image]]
    append body "\n" [list db eval "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY);$prefix"] "\n"
    append body [list set expectedFile $prospective] "\n"
    append body {set f [open $expectedFile {WRONLY CREAT EXCL}]
puts $f [m19_sector_image db]
close $f
}
    append body [list db eval $sqlCommit] "\n"
    # NORMAL may defer all commit synchronization. The explicit checkpoint
    # reaches actual WAL/main syncs and preserves their independent positions.
    append body "db eval {PRAGMA wal_checkpoint(FULL)}\ndb close\n"
    set ret [m19_sector_original_crashsql -blocksize $options(-blocksize) -delay $position -file $options(-file) -tclbody $body {}]
    set cut [lindex $ret 0]
    if {$cut && [lindex $ret 1] ne "child process exited abnormally"} {error "Unexpected sector crash child error: $ret"}
    set candidate {}
    if {[file exists $prospective]} {
      set f [open $prospective];set candidate [string trim [read $f]];close $f
      if {![regexp {^[a-f0-9]{32}$} $candidate]} {error {Invalid prospective sector signature}}
    }
    foreach suffix {{} -wal -shm} {file delete -force m19-sector-native.db$suffix}
    foreach suffix {{} -wal} {
      if {[file exists test.db$suffix]} {file copy test.db$suffix m19-sector-native.db$suffix}
    }
    if {$::m19_backend eq "puma"} {
      m19_native_sqlite3 __m19_sector_reference m19-sector-native.db
    } else {
      sqlite_orig __m19_sector_reference m19-sector-native.db
    }
    set integrity [__m19_sector_reference eval {PRAGMA integrity_check}]
    set native [m19_sector_image __m19_sector_reference]
    __m19_sector_reference close
    sqlite3 db test.db
    set managed [m19_sector_image db]
    set check [db eval {PRAGMA integrity_check}]
    if {$integrity ne "ok" || $check ne "ok" || $native ne $managed ||
        ($cut && $managed ne $old && $managed ne $candidate) ||
        (!$cut && ($candidate eq "" || $managed ne $candidate))} {
      error "Partial sector image: $integrity / $check / $old / $candidate / $native / $managed"
    }
    set file $options(-file);set sector $options(-blocksize);set seed $::m19_sector_seed;set originalDelay $options(-delay)
    set ::m19_sector_last [__m19_json one {SELECT json_object('case',$case,'position',CAST($position AS INTEGER),
      'originalDelay',CAST($originalDelay AS INTEGER),'file',$file,'sector',CAST($sector AS INTEGER),
      'seed',CAST($seed AS INTEGER),'cut',CAST($cut AS INTEGER),'old',$old,'candidate',$candidate,
      'native',$native,'managed',$managed,'integrity',$integrity)}]
    m19_emit storage-sector-position $case $::m19_sector_last
    if {!$cut} {return 1}
  }
  error {Sector crash enumeration did not reach terminal success}
}
proc m19_sector_signature {} {
  if {$::m19_sector_last eq ""} {error {Missing sector recovery proof}}
  set expected [__m19_json one {SELECT json_extract($::m19_sector_last,'$.managed')}]
  if {[m19_sector_image db] ne $expected || [db eval {PRAGMA integrity_check}] ne "ok"} {error {Fresh parent sector recovery differs}}
  # Every original random-mutation round begins with all 32032 rows. A WAL
  # checkpoint cut may retain the new commit; restore only after checking it.
  m19_sector_restore
  sqlite3 db test.db
  if {[db eval {SELECT count(*) FROM abc}]!=32032} {error {Sector population restore failed}}
  return 1
}
'''


def modern_source(source):
    marker='source $testdir/tester.tcl\n'
    assert source.count(marker)==1
    source=source.replace(marker,marker+PRELUDE)
    source=source.replace('test.db-journal','test.db-wal')
    marker='  } {ok}\n}'
    assert source.count(marker)==1
    source=source.replace(marker,'''  } {ok}
  execsql {DROP TABLE IF EXISTS hij;PRAGMA wal_checkpoint(TRUNCATE)}
}''')
    assert source.count('  execsql COMMIT')==1
    source=source.replace('  execsql COMMIT','  execsql {COMMIT;PRAGMA wal_checkpoint(TRUNCATE)}')
    assert source.count('} {1 {child process exited abnormally}}')==2
    source=source.replace('} {1 {child process exited abnormally}}','} {1}')
    assert source.count('    signature\n  } $sig')==2
    source=source.replace('    signature\n  } $sig','    m19_sector_signature\n  } {1}')
    return source, (
        'Review all 133 lines and the actual crashsql/test6.c controller. Retain the 3 KiB/2 KiB-sector '
        'unaligned file, all five co-resident-page CREATE rounds, the full 32032-row three-column '
        'population (>450 KiB), all 29 WAL-target and nine main-target mutation rounds, original random '
        'query consumption, 10-byte randstr values, cache=10 and all 1024/2048/4096/8192-byte sectors. '
        'Original rollback sync delays run unchanged on native SQLite; retained WAL rounds enumerate '
        'every reached sync from one to terminal success, recording the original requested delay too. '
        'Each child records the whole prospective schema and all three table count/MD5 signatures before '
        'its sole COMMIT. Independent native cold-copy recovery and a fresh managed parent must agree '
        'on the complete old or prospective image; terminal success requires the prospective image. '
        'Actual checkpoint syncs are included under both policies. Restore the complete baseline only '
        'after validating each cut; every random-mutation round starts with all original rows. '
        'The initial delay=500 terminal-only infrastructure case retains its exact 3072-byte assertion. '
        'No original loop, payload, sector, SQL mutation or assertion is sampled.'), {}


def positions(events, managed, source="crash2"):
    assert source in ("crash2", "crash3", "crash6", "crash7", "walcrash", "pagerfault")
    expected=['crash2-1.1']+[f'crash2-1.2.{i}' for i in range(5)]+[
        f'crash2-{phase}.{i}.1' for phase,maximum in ((2,29),(3,9)) for i in range(1,maximum+1)]
    if source=='crash3':
        expected=[f'crash3-1.{i}.2' for i in range(1,61)]+[
            f'crash3-2.{profile}.{i}' for profile in range(1,9) for i in range(100)]+[
            f'crash3-3.{i}.crash' for i in range(10)]
    if source=='crash6':
        expected=[f'crash6-{phase}.{i}.crash' for phase in (1,2) for i in range(10)]+[
            f'crash6-3.{i}.2' for i in range(30)]
    if source=='crash7':
        expected=2*[f'crash7-1.{i}.crash' for i in range(1,64)]+[f'crash7-2.{i}.1' for i in range(1,21)]
    if source=='walcrash':
        expected=[f'walcrash-{phase}.{round}.{stage}' for phase in (1,2,4,5,6,7)
            for round in range(1,100) for stage in ((1,4) if phase<3 else (1,))]
    if source=='pagerfault': expected=[f'pagerfault-21.crash.{i}.1' for i in range(1,50)]
    positions=[r for r in events if r['kind']=='storage-sector-position']
    processes=[r for r in events if r['kind']=='storage-crash-process']
    native_processes=[r for r in events if r['kind']=='storage-sector-native-process']
    host_processes=[r for r in events if r['kind']=='storage-native-host-process']
    instances=set()
    if host_processes:
        assert not managed and len(host_processes)==len(positions)
        for native, host in zip(native_processes, host_processes):
            receipt=json.loads(native['detail']);actual=json.loads(host['detail'])
            assert host['id']==native['id'] and host['sequence']<native['sequence']
            assert actual['host']=='win32' and actual['pid']>0
            admit_instance(instances,actual['pid'],actual['creationTime100ns'])
            assert actual['exitCode']==(0xffffffff if receipt['cut'] else 0)
            assert actual['normalizedExitCode']==receipt['exitCode']
            if receipt['cut']: assert actual['pid']==receipt['pid']
    assert len(processes)==(len(positions) if managed else 0)
    assert len(native_processes)==(0 if managed else len(positions))
    groups=[];active=None;previous=None;pids=set();cuts=0
    for index,event in enumerate(positions):
        value=json.loads(event['detail']);case=value['case']
        assert event['id']==case
        if case!=active:
            assert previous is None or previous['cut']==0, 'Missing sector terminal position'
            groups.append(case);active=case;position=500 if case=='crash2-1.1' else 1
        else:
            assert previous['cut']==1, 'Extra position after terminal success'
            position=previous['position']+1
        assert value['position']==position
        phase=int(case.split('-')[1].split('.')[0]);round=int(case.split('.')[2 if source=='pagerfault' else 1])
        if source=='crash2':
            sector=2048 if phase==1 else 1024*(1<<(round%4));device=0
            target='test.db-wal' if phase==2 else 'test.db'
            delay=500 if case=='crash2-1.1' else round%5+1 if phase==2 else 1
        elif source=='crash3':
            sector=4096
            device=1 if phase==1 else 3 if phase==3 else 2 if round in (1,3,6,7) else 4
            target='test.db-wal' if phase==1 and round%2==1 or phase==2 and round>2 else 'test.db'
            delay=1 if phase!=2 or round<=4 else 2 if round<=6 else 3
            assert value['device']==device
        elif source=='crash6':
            sector=4096;device=0;target='test.db';delay=2 if phase==1 else 1
            assert value['pageSize']==(4096 if phase==1 else 2048 if phase==2 else 1024*(1<<(round%4)))
            assert len(value['prefixes'])<= (2 if phase==1 else 1)
            assert all(re.fullmatch('[a-f0-9]{32}',digest) for digest in value['prefixes'])
            assert value['candidate']==(value['prefixes'][-1] if value['prefixes'] else '')
            if not value['cut']: assert len(value['prefixes'])==(2 if phase==1 else 1)
        elif source=='walcrash':
            stage=int(case.split('.')[2]);sector=512 if phase in (6,7) else 4096;device=0
            target='test.db' if phase==7 else 'test.db-wal'
            delay=2 if stage==4 else {1:4,2:5,4:4,5:13,6:14,7:3}[phase]
            assert value['pageSize']==((512,1024,2048,4096,8192,16384)[round%6] if phase==7 else 1024)
            commits=2 if stage==4 else {1:4,2:4,4:3,5:11,6:12,7:2}[phase]
            assert value['commitCount']==commits and len(value['prefixes'])<=commits
            assert all(re.fullmatch('[a-f0-9]{32}',digest) for digest in value['prefixes'])
            assert value['candidate']==(value['prefixes'][-1] if value['prefixes'] else '')
            if not value['cut']:assert len(value['prefixes'])==commits
        elif source=='pagerfault':
            sector=4096;device=0;delay=1;target='test.db'
            assert value['reservedBytes']==16
        else:
            sector=4096;device=0;delay=1
            target='test.db-wal' if 63<len(groups)<=126 else 'test.db'
            assert value['pageSize']==(1024*(1<<(round%4)) if phase==1 else 1024)
            assert value['requestedPageSize']==(1024*(1<<((round>>2)%4)) if phase==1 else 1024)
            assert value['rows']==(16*(2 if round&16 else 1)*(2 if round&32 else 1)*(2 if round&8 else 1)*(2 if round&4 else 1) if phase==1 else 8192)
            assert value['originalSeed']==(-1 if phase==1 else round-1)
            assert value['old']==value['candidate']==value['managed']
        assert value['sector']==sector and value['file']==target and value['originalDelay']==delay
        process_id='' if source=='crash3' and phase==3 or source=='crash6' and phase<3 else case
        assert value['seed']==(len(groups) if source=='walcrash' else round if source=='pagerfault' else round-1 if source=='crash7' and phase==2 else (index+1)*1009) and value['integrity']=='ok'
        assert value['native']==value['managed']
        for key in ('old','native','managed'): assert re.fullmatch('[a-f0-9]{32}',value[key])
        assert value['candidate']=='' or re.fullmatch('[a-f0-9]{32}',value['candidate'])
        if value['cut']:
            assert case!='crash2-1.1' and value['managed'] in ([value['old']]+value['prefixes'] if source in ('crash6','walcrash') else (value['old'],value['candidate']));cuts+=1
        else: assert value['candidate']==value['managed']
        if managed:
            process=processes[index];receipt=json.loads(process['detail'])
            assert process['id']==process_id and (positions[index-1]['sequence'] if index else 0)<process['sequence']<event['sequence']
            admit_instance(instances,receipt['ProcessId'],receipt['ProcessStartTimeUtcTicks'])
            assert receipt['Seed']==value['seed'] and receipt['SectorSize']==sector and receipt['Characteristics']==device
            assert bool(receipt.get('Completed'))==(not value['cut'])
            if value['cut']:
                assert receipt['MatchingSyncs']==position
                actions=[a['Action'] for a in receipt['Actions']]
                assert len(actions)==receipt['PendingEntries'] and not set(actions)-{'write','omit','tear'}
                assert [actions.count(a) for a in ('write','omit','tear')]==[receipt[k] for k in ('Written','Omitted','Torn')]
            else: assert receipt['MatchingSyncs']<position and receipt['PendingEntries']==0
        else:
            process=native_processes[index];receipt=json.loads(process['detail'])
            assert process['id']==process_id and (positions[index-1]['sequence'] if index else 0)<process['sequence']<event['sequence']
            assert receipt['cut']==value['cut'] and receipt['exitCode']==(255 if value['cut'] else 0)
            if value['cut']:
                assert receipt['pid']>0
                if not host_processes:
                    assert receipt['pid'] not in pids;pids.add(receipt['pid'])
            else: assert receipt['pid']==0
        previous=value
    assert groups==expected and previous['cut']==0
    assert cuts>=len(expected)-(source=='crash2'), 'Missing actual cut in a retained source round'
    return dict(positions=len(positions),groups=len(groups),cuts=cuts,terminals=len(groups),processes=len(processes))
