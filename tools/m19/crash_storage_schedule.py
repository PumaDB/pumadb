"""Original crash.test populations and real WAL synchronization boundaries."""
import json
from native_crash_child import admit_instance
import re
from multi_crash_schedule import HELPERS


def prelude():
    text=HELPERS
    def replace(old,new):
        nonlocal text
        assert text.count(old)==1,(old,text.count(old))
        text=text.replace(old,new)
    a=text.index('    set columns {}');b=text.index('    lappend contents',a)
    text=text[:a]+'''    set rows [$name eval "SELECT count(*),md5sum(rowid,typeof(a),a,typeof(b),b,typeof(c),c) FROM $schema.\\"$table\\""]
'''+text[b:]
    replace('  foreach statement [split $sql {;}] {', '''  regsub -all -- {--[^\\n]*} $sql {} sql
  foreach statement [split $sql {;}] {''')
    replace('PRAGMA|ATTACH|SELECT|BEGIN|UPDATE|INSERT|ROLLBACK|COMMIT','PRAGMA|ATTACH|SELECT|BEGIN|UPDATE|INSERT|DELETE|CREATE|DROP|ROLLBACK|COMMIT')
    replace('      UPDATE - INSERT {','      UPDATE - INSERT - DELETE - CREATE - DROP {')
    replace('array set options {-delay 1 -file test.db}', 'array set options {-delay 1 -file test.db -seed 0}')
    replace('ne {-delay -file}', 'ne {-delay -file -seed}')
    a=text.index('  if {$case ni {crash8');b=text.index('  set old {}',a)
    text=text[:a]+r'''  if {![regexp {^crash-([1-7])\.} $case -> phase]} {error {Unreviewed original crash group}}
  set files {test.db};set schemas {main}
  if {$phase in {4 7}} {lappend files test2.db;lappend schemas aux}
  if {[info commands db] eq ""} {m19_multi_open $files}
  if {[llength $files]==2 && [llength [db eval {PRAGMA database_list}]]==3} {
    db eval {ATTACH 'test2.db' AS aux}
  }
  set population [db eval {SELECT count(*) FROM abc}]
  set expected [expr {$phase==1 ? ($case eq "crash-1.10" ? 1 : 2) : $phase==2 ? 1000 : $phase in {3 4} ? 32000 : 8}]
  if {$population!=$expected} {error "Original crash population changed: $case / $population / $expected"}
  set dynamic [regexp {^crash-4\.[12]\.} $case]
''' +text[b:]
    replace('  for {set position 1} {$position<=256} {incr position} {', '''  set first [expr {$dynamic ? $options(-delay) : 1}]
  set last [expr {$dynamic ? $first : 256}]
  for {set position $first} {$position<=$last} {incr position} {''')
    replace('    set ::m19_sector_seed [expr {[incr ::m19_multi_serial]*1009}]',
        '    db close\n    set ::m19_sector_seed [expr {[incr ::m19_multi_serial]*1009}]')
    copy = """      set copy m19-multi-native-$file
      foreach suffix {{} -wal -shm} {file delete -force $copy$suffix}
      foreach suffix {{} -wal} {if {[file exists $file$suffix]} {file copy $file$suffix $copy$suffix}}"""
    replace(copy, '      set copy m19-multi-native-$file')
    replace('    set images {[]}', '    foreach file $files {\n'+copy+'\n    }\n    m19_multi_open $files\n    set images {[]}')
    replace("'fresh',1,'images'", "'fresh',1,'liveParent',0,'images'")
    replace('set ::m19_sector_seed [expr {[incr ::m19_multi_serial]*1009}]',
        'incr ::m19_multi_serial\n    set ::m19_sector_seed $options(-seed)')
    replace('-file $options(-file) -seed $::m19_sector_seed', '-file $options(-file) -seed $::m19_sector_seed') # Pin exact invocation.
    replace("'originalDelay',CAST($delay AS INTEGER),'file'", "'originalDelay',CAST($delay AS INTEGER),'dynamic',CAST($dynamic AS INTEGER),'file'")
    replace('    if {!$cut} {return 1}',r'''    if {$dynamic || !$cut} {
      # Validate every recovered byte before restoring the baseline. The
      # next original random round must still have all 32000 rows, even when
      # a WAL/checkpoint cut retains the entire new transaction.
      if {$case ni {crash-1.8 crash-1.10}} {
        db close
        foreach file $files {
          foreach suffix {{} -wal -shm} {file delete -force $file$suffix}
          file copy -force m19-multi-base-$file $file
        }
        m19_multi_open $files
        foreach schema $schemas digest $old {
          if {[m19_multi_image db $schema] ne $digest} {error {Complete crash baseline restore failed}}
        }
        m19_emit storage-crash-restored $case $population
      }
      if {$dynamic} {return [expr {$cut ? [list 1 {child process exited abnormally}] : [list 0 {}]}]}
      if {$case in {crash-1.8 crash-1.10}} {return {0 {}}}
      return {1 {child process exited abnormally}}
    }''')
    return text


def modern_source(source):
    def replace(old,new):
        nonlocal source
        assert source.count(old)==1,(old,source.count(old))
        source=source.replace(old,new)
    replace('source $testdir/tester.tcl\n','source $testdir/tester.tcl\n'+prelude())
    source=source.replace('test.db-journal','test.db-wal').replace('test2.db-journal','test2.db-wal')
    source=source.replace('-file test.db-mj*','-file test2.db-wal')
    replace('  # Change the checksum value for the master journal name.\n  set f [open test.db-wal a]\n  fconfigure $f -translation binary\n  seek $f [expr [file size test.db-wal] - 12]\n  puts -nonewline $f "\\00\\00\\00\\00"\n  close $f',
        '  # Rollback master-journal checksum bytes are inapplicable to WAL.\n  # The entire preceding two-file INSERT transaction and recovery remain.\n  set ignored {}')
    # Keep original file-extent checks against actual main-file bytes.
    source=source.replace('  expr ([file size test.db] / 1024)', '  execsql {PRAGMA wal_checkpoint(TRUNCATE)}\n  expr ([file size test.db] / 1024)')
    source=source.replace('    expr ([file size test2.db] / 1024)', '    execsql {PRAGMA aux.wal_checkpoint(TRUNCATE)}\n    expr ([file size test2.db] / 1024)')
    replace('  expr [file size test.db] / 1024', '  execsql {PRAGMA wal_checkpoint(TRUNCATE)}\n  expr [file size test.db] / 1024')
    replace('      PRAGMA aux.default_cache_size = 10;', '      PRAGMA aux.default_cache_size = 10;\n      PRAGMA aux.journal_mode=WAL;')
    return source, ('Review all 411 original lines. Retain ten initial random seeds, all infrastructure success/cut cases, '
        '1000 rows, 800-row deletes, all 99 random-mutation rounds on 32000 rows, both complete attached 32000-row '
        'tables, all four master-journal-phase SQL workloads as explicit per-file WAL cuts, eight overflow rows, '
        'root relocation, CREATE and DROP recovery and the final two-file INSERT transaction. Only native master '
        'journal filename/checksum targeting becomes an explicit WAL boundary; no SQL assertion is omitted. '
        'Fixed-seed rounds enumerate every actual matching sync to success. Phases 4.1 and 4.2 retain their '
        'original increasing delay loops and real terminal condition, with separately recorded dynamic counts '
        'rather than equating native journal sync counts with WAL. Check whole schema and all rowid/type/value '
        'MD5 populations with every parent closed before power loss, against independent native cold recovery and fresh parent owners. Restore the entire '
        'baseline only after that verification so each random round still starts with all original rows; preserve '
        'the two successful initial DELETEs. No cross-file atomicity is claimed. NORMAL includes a final actual '
        'checkpoint, never an artificial per-commit checkpoint.'), {}


def population(rows, original=False):
    """Every static assertion and every real increasing-delay loop position."""
    names=[r['id']for r in rows if r['kind']=='assertion-end']
    assert names and len(names)==len(set(names))
    first=['crash-1.1']+[f'crash-1.{stage}.{i}'for i in range(10)for stage in (2,3)]+[
        f'crash-1.{i}'for i in range(4,12)]+[f'crash-2.{i}'for i in range(1,7)]+['crash-3.0']+[
        f'crash-3.{i}.{stage}'for i in range(1,100)for stage in (1,2)]+['crash-4.0']
    dynamic=[];counts=[]
    for phase in (1,2):
        part=[n for n in names if n.startswith(f'crash-4.{phase}.')]
        assert part
        n=int(part[-1].split('.')[2]);terminal=part[-1].endswith('.1')
        assert 1<=n<=(99 if phase==1 else 1000)
        assert terminal or phase==1 and n==99
        expected=[f'crash-4.{phase}.{i}.{stage}'for i in range(1,n+1)
                  for stage in ((1,)if terminal and i==n else(1,2,3))]
        assert part==expected
        dynamic+=part;counts.append((n,terminal))
    last=[f'crash-4.3.{i}.{stage}'for i in range(1,5)for stage in (1,2,3)]+[
        f'crash-5.{i}'for i in range(1,6)]+['crash-6.1','crash-6.2','crash-7.1','crash-7.2']
    assert names==first+dynamic+last,'Missing, reordered or extra original assertion'
    return counts


def evidence(rows,managed):
    counts=population(rows)
    expected=[f'crash-1.2.{i}'for i in range(10)]+['crash-1.4','crash-1.6','crash-1.8','crash-1.10',
        'crash-2.3','crash-2.5']+[f'crash-3.{i}.1'for i in range(1,100)]+[
        f'crash-4.{phase}.{i}.1'for phase,(n,_)in enumerate(counts,1)for i in range(1,n+1)]+[
        f'crash-4.3.{i}.1'for i in range(1,5)]+['crash-5.3','crash-6.1','crash-7.1']
    positions=[r for r in rows if r['kind']=='storage-multi-crash-position']
    processes=[r for r in rows if r['kind']==('storage-crash-process'if managed else'storage-sector-native-process')]
    host_processes=[r for r in rows if r['kind']=='storage-native-host-process']
    if host_processes:assert not managed and len(host_processes)==len(positions)
    assert len(positions)==len(processes)and positions
    groups=[];previous=None;pids=set();cuts=0
    for index,(row,process)in enumerate(zip(positions,processes)):
        value=json.loads(row['detail']);case=value['case'];cut=value['cut'];phase=int(case[6])
        dynamic=bool(re.match(r'^crash-4\.[12]\.',case))
        if previous is None or previous['case']!=case:
            assert previous is None or previous['dynamic']or not previous['cut']
            groups.append(case);position=int(case.split('.')[2])if dynamic else 1
        else:
            assert previous['cut']and not dynamic;position=previous['position']+1
        assert row['id']==process['id']==case and value['position']==position
        assert (positions[index-1]['sequence']if index else 0)<process['sequence']<row['sequence']
        assert value['dynamic']==int(dynamic)and value['sector']==4096 and value['fresh']==1 and value['liveParent']==0 and value['commitCount']==1
        target=('test2.db-wal'if case.startswith(('crash-4.2.','crash-4.3.'))else
                'test.db'if case in ('crash-1.4','crash-1.10','crash-2.5','crash-6.1','crash-7.1')else'test.db-wal')
        delay=(int(case.split('.')[2])if dynamic else int(case.split('.')[1])%5+1 if phase==3 else
               2 if case in ('crash-1.6','crash-1.10','crash-2.3')else 3 if case=='crash-1.8'else 1)
        assert value['file']==target and value['originalDelay']==delay
        assert 0<=value['seed']<=10000
        assert value['rows']==(1 if case=='crash-1.10'else 2 if phase==1 else 1000 if phase==2 else 32000 if phase in(3,4)else 8)
        images=value['images'];attached=phase in(4,7)
        assert [(r['file'],r['schema'])for r in images]==([('test.db','main'),('test2.db','aux')]if attached else[('test.db','main')])
        for image in images:
            assert image['integrity']=='ok'and image['native']==image['warm']
            assert len(image['prefixes'])<=1
            for digest in[image['old'],image['native'],*image['prefixes']]:assert re.fullmatch('[a-f0-9]{32}',digest)
            assert image['warm']in[image['old'],*image['prefixes']]
            if not cut:assert len(image['prefixes'])==1 and image['warm']==image['prefixes'][0]
        receipt=json.loads(process['detail'])
        if managed:
            admit_instance(pids,receipt['ProcessId'],receipt['ProcessStartTimeUtcTicks'])
            assert receipt['Seed']==value['seed']and receipt['SectorSize']==4096 and receipt['Characteristics']==0
            assert bool(receipt.get('Completed'))==(not cut)
            if cut:
                assert receipt['MatchingSyncs']==position
                actions=[a['Action']for a in receipt['Actions']]
                assert len(actions)==receipt['PendingEntries']and not set(actions)-{'write','omit','tear'}
                assert [actions.count(a)for a in('write','omit','tear')]==[receipt[k]for k in('Written','Omitted','Torn')]
            else:assert receipt['MatchingSyncs']<position and receipt['PendingEntries']==0
        else:
            assert receipt['cut']==cut and receipt['exitCode']==(255 if cut else 0)
            if host_processes:
                host=host_processes[index];actual=json.loads(host['detail'])
                assert host['id']==case and host['sequence']<process['sequence']
                assert actual['host']=='win32'
                admit_instance(pids,actual['pid'],actual['creationTime100ns'])
                assert actual['exitCode']==(0xffffffff if cut else 0) and actual['normalizedExitCode']==receipt['exitCode']
                if cut:assert actual['pid']==receipt['pid']
            if cut:
                assert receipt['pid']>0
                if not host_processes:
                    assert receipt['pid']not in pids;pids.add(receipt['pid'])
            else:assert receipt['pid']==0
        cuts+=bool(cut);previous=value
    assert groups==expected and not previous['cut']
    for case in expected:
        if re.match(r'^crash-4\.[12]\.',case):continue
        assert any(json.loads(r['detail'])['cut']for r in positions if r['id']==case)
    for phase,(n,terminal)in enumerate(counts,1):
        part=[json.loads(r['detail'])for r in positions if r['id'].startswith(f'crash-4.{phase}.')]
        assert n>=2
        assert [v['cut']for v in part]==[1]*(n-int(terminal))+([0]if terminal else[])
    restored=[(r['id'],int(r['detail']))for r in rows if r['kind']=='storage-crash-restored']
    finals=[(v['case'],v['rows'])for v in map(lambda r:json.loads(r['detail']),positions)
            if (v['dynamic']or not v['cut'])and v['case']not in('crash-1.8','crash-1.10')]
    assert restored==finals
    return dict(groups=len(groups),positions=len(positions),cuts=cuts,dynamicLoops=counts)
