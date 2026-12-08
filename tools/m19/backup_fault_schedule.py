"""Translate backup_ioerr's twelve complete loops to owned VFS failures."""
import re


BRANCHES = ((1,2,3,4,5), (6,7,8,9,11), (6,10,11), (6,12,13,14,15,16), (6,17,18,19))


def native_backup_blocks(names):
    positions = {}
    for name in names:
        match = re.fullmatch(r'(backup_ioerr-(?:[2-9]|1[0-3]))\.(\d+)\.(\d+)', name)
        if match:
            positions.setdefault((match[1], int(match[2])), []).append(int(match[3]))
    blocks = [f'backup_ioerr-{i}' for i in range(2,14)]
    assert list(dict.fromkeys(block for block, _ in positions)) == blocks
    for block in blocks:
        selected = [(n, stages) for (b,n), stages in positions.items() if b == block]
        assert [n for n,_ in selected] == list(range(1,len(selected)+1))
        assert all(tuple(stages) in BRANCHES for _,stages in selected), 'Missing native backup branch assertion'
        assert tuple(selected[-1][1]) == BRANCHES[-1], 'Native backup did not reach successful finish'
    return blocks


def backup_positions(rows):
    """Require every original branch assertion plus atomic image verification."""
    block = None; blocks = []; position = 0; stages = []; proof = None; hits = -1; count = 0; reached = 0
    for row in rows:
        kind, identity = row['kind'], row.get('id', '')
        if kind == 'fts-fault-block-start':
            assert block is None
            block = identity; blocks.append(block); position = 0; reached = 0
            n = len(blocks)-1
            assert row['detail'].split() == ['backup-ioerr', str(n//6), str((512,1024,4096)[n%6//2]), str(n%2)]
        elif kind == 'fts-fault-start':
            assert not stages and proof is None
            position += 1
        elif kind == 'fts-fault-stop':
            hits = int(row['detail'].split()[0]); reached += int(hits > 0)
        elif kind == 'storage-backup-position':
            assert proof is None and identity == f'{block}.{position}'
            code, observed, actual, before, after = row['detail'].split()
            assert int(observed) == hits
            assert code == 'SQLITE_OK' or code.startswith('SQLITE_IOERR')
            assert all(v == 'empty' or re.fullmatch('[a-f0-9]{32}', v) for v in (actual,before,after))
            assert after != 'empty' and (actual == after or code != 'SQLITE_OK' and actual == before)
            proof = code
        elif kind == 'assertion-end' and block:
            assert row['status'] == 'passed'
            prefix = f'{block}.{position}'
            if identity == prefix:
                assert proof is not None and tuple(stages) in BRANCHES, 'Missing managed backup branch assertion or image proof'
                assert proof == 'SQLITE_OK' if tuple(stages) in (BRANCHES[1], BRANCHES[4]) else proof.startswith('SQLITE_IOERR')
                if hits == 0: assert tuple(stages) == BRANCHES[-1]
                count += 1; stages = []; proof = None
            else:
                assert identity.startswith(prefix+'.')
                stages.append(int(identity[len(prefix)+1:]))
        elif kind == 'fts-fault-block-end':
            assert identity == block and not stages and proof is None and hits == 0 and reached > 0
            block = None
    assert block is None and blocks == [f'backup_ioerr-{i}' for i in range(2,14)]
    return count


def backup_ioerr(original):
    source = original

    def replace(before, after):
        nonlocal source
        assert source.count(before) == 1, before
        source = source.replace(before, after)

    replace('source $testdir/tester.tcl\n', '''source $testdir/tester.tcl
db close
m19_request {{"op":"storage-pending-byte","db":"","value":65536}}
sqlite3 db test.db
set ::m19_backup_armed 0
set ::m19_backup_hits 0
proc m19_backup_finish {} {
  set ::m19_backup_result [B finish]
}
proc m19_backup_checksum {} {
  if {![ddb one {SELECT count(*) FROM sqlite_schema WHERE name='t1'}]} {return empty}
  return [data_checksum ddb main]
}
proc m19_backup_hardhit {result} {
  set state [m19_request {{"op":"fts-fault-control","db":"","method":"status"}}]
  if {$result ni {SQLITE_OK SQLITE_DONE} && ![string match SQLITE_IOERR* $result]} {
    error "Unexpected backup result: $result"
  }
  if {[string match SQLITE_IOERR* $result] && [m19_field $state {$.hits}]==0} {
    error {Backup returned IOERR without an injected failure}
  }
  return [string match SQLITE_IOERR* $result]
}
proc m19_backup_complete {block position} {
  clear_ioerr_simulation
  # A failure after publication can leave the complete new image. Require
  # atomic old/new content; successful finish must always leave the new image.
  sqlite3 ddb bak.db
  set before $::m19_backup_before
  set after [data_checksum sdb main]
  set actual [m19_backup_checksum]
  if {($actual ne $after && ($::m19_backup_result eq "SQLITE_OK" || $actual ne $before)) ||
      [ddb eval {PRAGMA integrity_check}] ne {ok}} {
    error {Backup failed atomic old/new checksum or persisted integrity}
  }
  m19_emit storage-backup-position $block.$position [list $::m19_backup_result $::m19_backup_hits $actual $before $after]
  do_test $block.$position {set {} 1} 1
}
''')
    replace('  set nPage [expr {[file size test.db] / 1024}]',
            '  db eval {PRAGMA wal_checkpoint(TRUNCATE)}\n  set nPage [expr {[file size test.db] / 1024}]')
    replace('''  set ::sqlite_io_error_hit 0
  set ::sqlite_io_error_hardhit 0
  set ::sqlite_io_error_pending 0
  set ::sqlite_io_error_persist 0''', '''  if {$::m19_backup_armed} {
    set ::m19_backup_hits [m19_fts_fault_stop]
    set ::m19_backup_armed 0
  }''')
    replace('  set bStop 0\nfor', '''  set bStop 0
  m19_emit fts-fault-block-start backup_ioerr-$iTest [list backup-ioerr $bPersist $iDestPagesize [expr {$zSetupBak ne ""}]]
for''')
    replace('  sqlite3 sdb test.db\n  sqlite3 ddb bak.db\n\n  # Step 1:', '''  set ::m19_open_page_size 1024
  sqlite3 sdb test.db
  set ::m19_open_page_size $iDestPagesize
  sqlite3 ddb bak.db
  if {[ddb one {PRAGMA page_size}]!=$iDestPagesize} {error {Destination geometry changed}}

  # Step 1:''')
    replace('  sqlite3_backup B ddb main sdb main', '''  set ::m19_backup_before [m19_backup_checksum]
  set ::m19_backup_result unset
  sqlite3_backup B ddb main sdb main''')
    replace('''  set ::sqlite_io_error_pending $iError
  set ::sqlite_io_error_persist $bPersist''', '''  m19_fts_fault_start io $bPersist $iError
  set ::m19_backup_armed 1''')
    replace('if {$::sqlite_io_error_hardhit}', 'if {[m19_backup_hardhit $rc]}')
    replace('$::sqlite_io_error_persist==0', '$bPersist==0')
    # All three early exits retain their original assertion and reopen paths.
    assert source.count('    continue\n') == 3
    source = source.replace('    continue\n', '    m19_backup_complete backup_ioerr-$iTest $iError\n    continue\n')
    # Do not change the wrapper's one actual finish call.
    first = source.index('set iTest 1')
    source = source[:first] + source[first:].replace('B finish', 'm19_backup_finish')
    replace('  set bStop [expr $::sqlite_io_error_pending<=0]\n}}}}', '''  m19_backup_complete backup_ioerr-$iTest $iError
  set bStop [expr {$::m19_backup_hits==0}]
}
m19_emit fts-fault-block-end backup_ioerr-$iTest 0
}}}''')
    return source, ('Retain all twelve transient/persistent, 512/1024/4096-byte destination and empty/128-row '
        'permutations, complete 64-row indexed source, step(100), 49-row source mutation and step(5000). '
        'Use the original 64 KiB reserved-page boundary in the actual pager. Set each requested destination '
        'geometry before eager WAL Open. Keep every original conditional error/finish/cleanup assertion. '
        'Enumerate actual owned I/O positions through no-fault terminal success; benign optional failures '
        'are distinguished by the actual backup result, not a fabricated native hardhit counter. Add complete '
        'old/new logical checksums and persisted integrity at every position. Original native allocator/syscall '
        'positions remain independent.')
