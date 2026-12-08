"""Complete original malloc.test with independent owned-resource positions."""
import re
from tcl_runtime import library as tcl_library

PATH='test/malloc.test'
EXCLUDED={
    13:'Allocation during replay of two hot rollback journals; WAL has no hot-journal or super-journal recovery protocol.',
    14:'Allocation during hot rollback-journal playback of a copied live transaction; the native hot-journal format is outside the WAL-only engine.',
    27:'Process-global sqlite3_shutdown/sqlite3_initialize allocator lifecycle has no managed library API.',
    31:'Allocation during persistent rollback-journal post-commit truncation; no persistent rollback journal exists in the supported WAL engine.',
}
PRELUDE=r'''
proc m19_malloc_pager_error {} {
  # Spill real uncommitted WAL data, then fail the actual rollback resource.
  # This setup fault has its own evidence and is outside the counted NOMEM
  # positions of the original fault body.
  sqlite3_db_cacheflush db
  m19_request {{"op":"fts-fault-control","db":"","method":"start","family":"io","persistent":true,"position":1}}
  set failed [catch {db eval ROLLBACK} message]
  set status [m19_request {{"op":"fts-fault-control","db":"","method":"stop"}}]
  set hits [m19_field $status {$.hits}]
  if {!$hits || !$failed || $message ne "disk I/O error"} {error "Pager error setup failed: $failed / $message / $hits"}
  m19_emit storage-malloc-pager-error {} [list $failed $message $hits]
}
proc m19_malloc_after_position {block position} {
  set reopen [expr {[info commands db] ne ""}]
  catch {db close};catch {db2 close}
  if {[m19_storage_open_file_count]!=0} {error {Original malloc position leaked file owners}}
  set files {}
  foreach file {test.db test2.db} {
    if {![file exists $file] || [file size $file]==0} continue
    foreach suffix {{} -wal -shm} {file delete -force m19-malloc-copy.db$suffix}
    foreach suffix {{} -wal} {if {[file exists $file$suffix]} {file copy $file$suffix m19-malloc-copy.db$suffix}}
    m19_native_sqlite3 __m19_malloc_reference m19-malloc-copy.db
    set check [__m19_malloc_reference eval {PRAGMA integrity_check}]
    __m19_malloc_reference close
    if {$check ne "ok"} {error "Native malloc recovery integrity: $file / $check"}
    sqlite3 db $file
    if {[db eval {PRAGMA integrity_check}] ne "ok"} {error {Managed cold malloc recovery failed}}
    db eval {BEGIN IMMEDIATE;ROLLBACK}
    db close
    lappend files $file
  }
  if {[m19_storage_open_file_count]!=0} {error {Cold malloc recovery leaked file owners}}
  set filesJson [__m19_json one {SELECT json_array()}]
  foreach file $files {set filesJson [__m19_json one {SELECT json_insert($filesJson,'$[#]',$file)}]}
  m19_emit storage-malloc-cleanup $block [__m19_json one {
    SELECT json_object('position',CAST($position AS INTEGER),'files',json($filesJson),'openFiles',0)}]
  if {$reopen} {sqlite3 db test.db}
}
'''


def modern_source(source):
    marker='source $testdir/tester.tcl\n'
    assert source.count(marker)==1
    source=source.replace(marker,marker+PRELUDE)
    # Remove whole, explicitly reviewed Tcl commands, retaining enclosing
    # capability guards and all independent ordinary assertions.
    import ctypes, ctypes.util
    tcl=tcl_library()
    tcl.Tcl_CommandComplete.argtypes=[ctypes.c_char_p];tcl.Tcl_CommandComplete.restype=ctypes.c_int
    for number,reason in EXCLUDED.items():
        match=re.search(r'^ *do_malloc_test '+str(number)+r' ',source,re.M);assert match
        end=source.index('\n',match.start())+1
        while not tcl.Tcl_CommandComplete(source[match.start():end].encode()):end=source.index('\n',end)+1
        source=source[:match.start()]+'# Excluded original block '+str(number)+': '+reason+'\n'+source[end:]
    source=source.replace('sqlite3_memdebug_dump $testdir', '# Native allocator dump-to-directory diagnostic has no managed API.')
    source=source.replace('sqlite3_memdebug_dump memdump.txt', '# Native heap dump remains in the unchanged original control.')
    source=source.replace('autoinstall_test_functions', '# Actual per-connection test callbacks are installed by the owned open bridge.')
    source=source.replace('set sqlite_open_file_count', 'm19_storage_open_file_count')
    source=source.replace('$sqlite_open_file_count','[m19_storage_open_file_count]')
    source=source.replace('if {$tcl_platform(platform) ne "windows" && [atomic_batch_write test.db]==0} {',
        'if {0} { # The sole body, hot-journal block 14, is explicitly excluded above.')
    old='''    set ::sqlite_io_error_pending 10
    catch {db eval {ROLLBACK}} msg'''
    assert source.count(old)==1
    source=source.replace(old,'    m19_malloc_pager_error')
    # A WAL exclusive upgrade cannot coexist with another connection owning
    # the shared WAL index. Retain the warm peer-cache check in shared mode.
    start=source.index('do_malloc_test 32 -tclprep {')
    end=source.index('do_malloc_test 33 ',start)
    body=source[start:end]
    assert body.count('PRAGMA locking_mode = exclusive;')==1
    source=source[:start]+body.replace('PRAGMA locking_mode = exclusive;',
        'PRAGMA locking_mode = normal; -- WAL peer-cache schedule requires shared locking.')+source[end:]
    # This native registry selects comparator encodings; the managed public
    # comparator already receives owned UTF-8 text. Keep actual registration,
    # comparisons and both complete-statement parser calls.
    return source, ('Review all 954 original lines. Retain the original 64-KiB reserved-page location, all independent SQL/API blocks, both repeated '
        'block-25 invocations, every cleanup, all original zero-file checks, per-position zero owners, cold native/managed integrity and writer reacquisition; the 1024-row '
        'VACUUM fixture, 500-row/1000-byte count fixtures, 5120-character opposite-endian static input, '
        'UTF-16 access/binding/preparation/open/errors, callbacks, aux-data, collations and indexed '
        'peer-cache checks remain. Enumerate actual managed NOMEM resource positions from one through '
        'terminal success under both policies, independently of original native allocator counts. '
        'Block 23 spills the actual indexed 32-row update and injects a real rollback I/O failure '
        'before its resource-fault read and integrity cleanup. Block 32 retains both warm caches and '
        'indexed transactions in NORMAL locking mode: both engines reject a WAL exclusive upgrade '
        'while the peer owns the shared WAL index. Exclusive-mode faults remain in block 23 and '
        'the dedicated locking schedules. Native allocator dump, hot rollback '
        'recovery blocks 13/14, global initialization block 27 and persistent-journal truncation block '
        '31 remain explicit native-only contracts. No active supported payload, iteration or cleanup '
        'assertion is sampled; no-resource managed paths receive no allocation-hit credit.')


def excluded_blocks(blocks):
    return {block:EXCLUDED[int(match[1])] for block in blocks
        if (match:=re.fullmatch(r'malloc-malloc-(13|14|27|31)\.(?:transient|persistent)',block))}


def native_cleanup(names):
    selected=set()
    for i,name in enumerate(names):
        match=re.fullmatch(r'malloc-malloc-(32|37)\.(transient|persistent)\.(\d+)',name)
        if match:
            block,repeat,position=match.groups()
            expected=f'malloc-32.{repeat}.{position}.integrity' if block=='32' else f'malloc-36.persistent.{position}.unlocked'
            assert i+1<len(names) and names[i+1]==expected,(name,names[i+1:i+2])
            selected.add(i+1)
    assert selected
    return selected


def cleanup_positions(rows):
    import json
    active=None;position=0;proof=False;setup=False;expected=None;count=0;seen=set()
    for row in rows:
        kind=row['kind'];identity=row.get('id','')
        if kind=='fts-fault-block-start':
            assert active is None
            active=identity;position=0;proof=True;setup=False;expected=None
        elif kind=='storage-malloc-pager-error':
            assert active in ('malloc-malloc-23.transient','malloc-malloc-23.persistent') and not setup
            assert re.fullmatch(r'1 \{disk I/O error\} [1-9][0-9]*',row['detail'])
            setup=True;seen.add(active)
        elif kind=='fts-fault-start':
            assert proof and expected is None
            if active.startswith('malloc-malloc-23.'):
                assert setup;setup=False
            position+=1;proof=False
        elif kind=='fts-fault-stop' and not active.startswith('malloc-malloc-'):
            proof=True
        elif kind=='assertion-end' and active:
            assert row['status']=='passed'
            if expected:
                assert identity==expected;expected=None
            elif identity==active+'.'+str(position):
                if active.startswith('malloc-malloc-32.'):
                    expected=f'malloc-32.{active.split(".")[-1]}.{position}.integrity'
                elif active.startswith('malloc-malloc-37.'):
                    expected=f'malloc-36.persistent.{position}.unlocked'
        elif kind=='storage-malloc-cleanup':
            assert active==identity and not proof and expected is None
            detail=json.loads(row['detail'])
            assert detail['position']==position and detail['openFiles']==0
            assert len(detail['files'])==len(set(detail['files'])) and not set(detail['files'])-{'test.db','test2.db'}
            proof=True;count+=1
        elif kind=='fts-fault-block-end':
            assert active==identity and proof and expected is None and not setup
            active=None
    assert active is None and count and seen=={'malloc-malloc-23.transient','malloc-malloc-23.persistent'}
    return count
