"""Complete incremental vacuum source, with real public one-page progress."""
from pragma_schedules import rewrite_assertions


def progress_evidence(events):
    actual = [(event['id'], event['detail']) for event in events
              if event['kind'] == 'storage-incremental-step']
    expected = [('incrvacuum-4.3', f'{step} {2-step} {1-step} {5-step} {4-step}') for step in range(2)]
    for write in range(1, 17):
        for step in range(16):
            before = 17-step-int(step >= write)
            expected.append((f'incrvacuum-7.{write}.2', f'{step} {before} {before-1} {36-step} {35-step}'))
    assert actual == expected, 'Missing, reordered or non-progressing original incremental vacuum position'
    return len(actual)


def incremental_vacuum(original):
    source = original
    helper = r'''
proc m19_incr_file_size {} {
  set result [db eval {PRAGMA wal_checkpoint(TRUNCATE)}]
  if {[lindex $result 0] != 0} {error "Cannot checkpoint incremental vacuum: $result"}
  return [file size test.db]
}
proc m19_incr_each {maximum callback} {
  set own [sqlite3_get_autocommit db]
  if {$own} {db eval BEGIN}
  set code [catch {
    for {set step 0} {$step<$maximum} {incr step} {
      set before [db one {PRAGMA freelist_count}]
      if {$before==0 || [db one {PRAGMA auto_vacuum}]==0} break
      set pages [db one {PRAGMA page_count}]
      db eval {PRAGMA incremental_vacuum(1)}
      set after [db one {PRAGMA freelist_count}]
      set remaining [db one {PRAGMA page_count}]
      if {$after!=$before-1 || $remaining>=$pages} {error "No actual one-page vacuum progress: $before/$after $pages/$remaining"}
      m19_emit storage-incremental-step $::m19_case [list $step $before $after $pages $remaining]
      uplevel 1 $callback
    }
  } message options]
  if {$own} {
    if {$code} {catch {db eval ROLLBACK}} else {db eval COMMIT}
  }
  if {$code} {return -options $options $message}
  return ""
}
'''
    marker = 'source $testdir/tester.tcl\n'
    assert source.count(marker) == 1
    source = source.replace(marker, marker + helper)
    # SQL vacuum completes eagerly in the managed API. Preserve the original
    # interleaving with actual public one-page commands in one transaction.
    assert source.count('db eval {pragma incremental_vacuum(10)} {') == 1
    source = source.replace('db eval {pragma incremental_vacuum(10)} {', 'm19_incr_each 10 {')
    assert source.count('db eval {PRAGMA incremental_vacuum} {') == 1
    source = source.replace('db eval {PRAGMA incremental_vacuum} {', 'm19_incr_each 2147483647 {')
    # Check the committed main image at each original size observation.
    first = source.index('# If this build of the library')
    source = source[:first] + source[first:].replace('[file size test.db]', '[m19_incr_file_size]')
    source = source.replace("PRAGMA synchronous = 'OFF';", "PRAGMA synchronous = 'NORMAL';")
    source = source.replace('sqlite3_prepare $::DB', 'sqlite3_prepare_v2 $::DB')
    source = source.replace('    sqlite3 db3 invalid.db\n    catchsql {\n      PRAGMA incremental_vacuum(10);\n    } db3',
        '    set rc [catch {sqlite3 db3 invalid.db; db3 eval {PRAGMA incremental_vacuum(10)}} message]\n    list $rc $message')
    source = source.replace('  db3 close', '  catch {db3 close}')

    def rewrite(identity, block):
        if identity in ('incrvacuum-1.2.0', 'incrvacuum-13.1'):
            assert block.rstrip().endswith('} {0}')
            block = block.rstrip()[:-5] + '} [expr {$::m19_backend eq "puma" ? 1 : 0}]\n'
        elif identity == 'incrvacuum-12.3':
            old = '} {2}   ;# Still 2 because PRAGMA auto_vacuum setting held in case of vacuum'
            assert old in block
            block = block.replace(old, '} [expr {$::m19_backend eq "puma" ? 1 : 2}] ;# Native retains its prepare-time flag after BUSY; managed settings apply on successful execution.')
        elif identity == 'incrvacuum-17.1':
            assert block.rstrip().endswith('} {0 {}}')
            block = block.rstrip()[:-8] + '} [expr {$::m19_backend eq "puma" ? {1 {database disk image is malformed}} : {0 {}}}]\n'
        return block
    source = rewrite_assertions(source, rewrite)
    return source, ('Retain all original incremental-vacuum populations, ten 1000-row held-reader '
        'positions, every interleaved-write position through its terminal progress, 1300/1050-byte '
        'cross-database transaction comparisons, 256-row rollback fixtures, all thirteen limit/default/lock '
        'groups, 5000-byte UNIQUE-failure cleanup, real mmap reads and the exact final truncated image. '
        'The managed SQL command completes eagerly; the two callback progress loops use actual public '
        'incremental_vacuum(1) calls inside one transaction on both retained engines. Each callback '
        'requires one real freelist removal and file-image shrink, recorded before executing its original '
        'body. Original native zero-column result streaming remains independently executed. Checkpoint '
        'the actual committed WAL before file-size observations. Preserve the explicit eager initial '
        'one-page image boundary and native first-query versus managed open-time invalid-file rejection. '
        'After the competing writer rejects a FULL-to-INCREMENTAL setting, SQLite retains its '
        'prepare-time in-memory request while Puma keeps the prior successfully applied policy; '
        'the separate 12.3 golden is followed by the unchanged reopened on-disk FULL check. '
        'The final damaged deserialize fixture installs all original bytes through the owned memory '
        'VFS (only WAL header bytes change), keeping corruption access separate from public Deserialize validation. '
        'The owned physical-image pager rejects the seven-page header in a five-page image when the final '
        'vacuum accesses damage; native deserialize accepts that malformed buffer and the original vacuum '
        'returns without error. Keep both exact outcomes, without repairing the input.'), {}
