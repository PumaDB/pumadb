"""Source-bound device geometry and publication counterparts."""


def append_vfs_counterpart(source):
    def replace(before, after):
        nonlocal source
        assert source.count(before) == 1, before
        source = source.replace(before, after)

    replace('set CLI [test_find_cli]', '# CLI/append-container checks remain in the original native run.')
    replace('load_static_extension db appendvfs', '# Use ordinary WAL files for all retained SQL workloads.')
    replace('set ::vf "&vfs=apndvfs"', '''set ::vf ""
proc m19_avfs_open {name uri args} {
  sqlite3 $name $uri {*}$args
  set size [expr {[string match "file:$::fza?*" $uri] ? 1024 : 512}]
  $name eval "PRAGMA page_size=$size; PRAGMA journal_mode=WAL; PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY);"
}''')
    # Only the retained SQL sections use the mapped open. Optional CLI and
    # appended-container corruption branches below are separately excluded.
    end = source.index('set ::cliDoesAr [shellDoesAr]')
    source = source[:end] + '''forcedelete $::fa $::fza
unset -nocomplain ::fa ::fza ::tlo ::result ::randints ::nrint
finish_test
'''
    source = source.replace('  sqlite3 adb ', '  m19_avfs_open adb ')
    replace('  lappend results [fosAvfs $fza]\n', '')
    replace('} {cat,dog | 0}', '} {cat,dog}')
    replace('  puts $out [join $::tlo "\\n"]\n', '')
    replace('  lappend results "Bytes before/after $adbSz/$adaSz"',
            '  if {$adbSz!=0 || $adaSz<=0 || $adaSz%512!=0} {error {Ordinary database did not grow in 512-byte pages}}')
    replace('} {cat,dog,pig | Bytes before/after 50/5145}', '} {cat,dog,pig}')
    first = source.index('do_test 1.4 {')
    last = source.index('# Set of repeatable random integers', first)
    source = source[:first] + '# Appended offset and prefix preservation require the optional append VFS.\n' + source[last:]
    replace('  set adbSz [file size $::fa]\n  set qr {}', '''  if {[adb eval {PRAGMA wal_checkpoint(TRUNCATE)}] ne {0 0 0}} {error {Growth image was not checkpointed}}
  set adbSz [file size $::fa]
  set qr {}''')
    return source, ('Retain all nine ordinary SQL assertions from avfs 1.0-1.3 and 3.1-3.5 using ordinary '
        'WAL files with the original 1024/512-byte geometries and 10/0-page cache settings. Preserve all '
        '50000 seed-zero integers, all 10000 five-value inserts, the modulo-50 delete, full VACUUM shrink '
        '>10x, every close/reopen and integrity check, 300 1500-byte random BLOBs with the original '
        '1.0..1.3 physical growth bound, and modulo-8 delete/VACUUM shrink >5x. Explicitly checkpoint '
        'the initial large WAL before measuring main-file size. Exclude only optional appended-container '
        'offset/prefix/too-tiny format and CLI archive checks; the unchanged native original executes '
        'them independently. No appendvfs implementation or CLI API is claimed.'), {
        **{f'avfs-{n}': 'Optional appended-container offset, prefix or malformed appended-format contract.'
           for n in ('1.4', '2.1', '5.1', '5.2')},
        **{f'avfs-{n}': 'CLI archive/append operations require the optional appendvfs shell feature.'
           for n in ('4.1', '4.2', '4.3')},
    }


def zero_damage(source):
    def replace(before, after):
        nonlocal source
        assert source.count(before) == 1, before
        source = source.replace(before, after)

    first = source.index('# POWERSAFE_OVERWRITE defaults to true')
    last = source.index('# Run a transaction with zero-damage on', first)
    source = source[:first] + source[last:]
    replace('  load_static_extension db wholenumber\n', '')
    replace('    PRAGMA journal_mode=DELETE;', '    PRAGMA journal_mode=WAL;')
    replace('    CREATE VIRTUAL TABLE nums USING wholenumber;\n', '')
    replace('''    INSERT INTO t1 SELECT value, randomblob(100) FROM nums
                    WHERE value BETWEEN 1 AND 400;''', '''    WITH RECURSIVE nums(value) AS (VALUES(1) UNION ALL SELECT value+1 FROM nums WHERE value<400)
    INSERT INTO t1 SELECT value, randomblob(100) FROM nums;''')
    replace('  tv filter xDelete\n  tv script xDeleteCallback',
            '  # The managed VFS has conservative overwrite guarantees.\n  # Journal deletion/size controls remain in the native original.')
    replace('''  concat [file_control_powersafe_overwrite db -1] [set ::max_journal_size]
} [list 0 1 [expr ([atomic_batch_write test.db]==0)*2576]]''', '''  db eval {SELECT count(*),sum(length(y)=100),sum(length(y)=50) FROM t1; PRAGMA integrity_check}
} {400 399 1 ok}''')
    replace('''  concat [file_control_powersafe_overwrite db -1] [set ::max_journal_size]
} [list 0 0 [expr ([atomic_batch_write test.db]==0)*24704]]''', '''  db eval {SELECT count(*),sum(length(y)=100),sum(length(y)=50) FROM t1; PRAGMA integrity_check}
} {400 398 2 ok}''')
    # Retain both real URI settings in the native counterpart. They are not
    # claimed as configurable device guarantees in the managed API.
    source = source.replace('  } {1080}', '''  } [expr {$::m19_backend eq "puma" ? ($::env(M19_SCHEDULE_DURABILITY) eq "Full" ? 16800 : 8416) : 1080}]''')
    replace('       PRAGMA synchronous=FULL;', '       PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY);')
    replace('    db eval {\n       PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY);',
            '    db eval "PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"\n    db eval {')
    replace('  } {16800}', '''  } [expr {$::env(M19_SCHEDULE_DURABILITY) eq "Normal" ? 8416 : 16800}]''')
    assert source.count('    file size test.db-wal') == 2
    source = source.replace('    file size test.db-wal', '''    if {[db eval {SELECT count(*),sum(length(y)=100),sum(length(y)=50) FROM t1; PRAGMA integrity_check}] ne {400 398 2 ok}} {
      error {The full sector-size workload did not survive its WAL update}
    }
    file size test.db-wal''')
    return source, ('Retain the entire 400-row 100-byte random-BLOB population, 1024-byte pages, '
        'five-page cache, 8192-byte physical sector override, both 50-byte updates, every close/reopen '
        'and both real WAL-size observations. Replace only the optional wholenumber generator with '
        'an exact 1..400 recursive CTE. Native-original retains all PSOW controls and rollback journal '
        'sizes; the retained rollback bodies check the same mutations and integrity under WAL. '
        'The managed API always uses conservative overwrite guarantees, so PSOW URI selectors do '
        'not change its contract. Both policies have explicit physical WAL-size goldens.'), {
        'zerodamage-1.0': 'Native file-control PSOW getter; the managed VFS uses conservative guarantees.',
        'zerodamage-1.1': 'Native file-control PSOW setter/getter; no managed device-guarantee selector.',
        'zerodamage-1.2': 'Native file-control PSOW setter/getter; no managed device-guarantee selector.',
    }
