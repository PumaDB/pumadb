"""Physical WAL expectations for conservative sub-sector database pages.

SQLite's normal unix VFS advertises powersafe overwrite. Puma's VFS does not;
after a WAL restart it must retain unchanged co-resident pages for recovery.
Only reviewed frame/extent observations change here. Row, error, busy-handler,
checksum and integrity expectations remain in the original source bodies.
"""


NORMAL = {
    'nockpt': [('nockpt-1.8', '2128', '3176'), ('nockpt-1.11', '2128', '3176')],
    'wal': [
        ('wal-10.*.29', '0 {0 3 0}', '0 {0 4 0}'),
        ('wal-10.*.30', '0 3 0', '0 4 0'),
        ('wal-10.*.36', '0 {0 8 8}', '0 {0 9 9}'),
        ('wal-10.*.37', '0 9 9', '0 10 10'),
        ('wal-11.14', '38 5272', '38 12608'),
        ('wal-12.2', '3 1', '3 3'), ('wal-12.3', '3 2', '3 4'),
        ('wal-18.0', '3072 6320', '3072 7368'),
        ('wal-24.5', '1080', '3176'),
    ],
    'wal5': [
        ('wal5-*-1.*.9', '7 5 0', '7 10 0'),
        ('wal5-*-1.*.11', '10 5 8', '10 10 8'),
        ('wal5-*-4.*.5', '2128', '3176'),
        ('wal5-*-5.*.15', '1 4 4', '1 5 5'),
        ('wal5-*-5.*.16', '4224', '5272'),
        ('wal5-*-5.*.17', '1 4 4', '1 5 5'),
        ('wal5-*-5.*.18', '0 4 4', '0 5 5'),
        ('wal5-*-5.*.19', '4224', '5272'),
    ],
    'walro': [('walro-1.4.2', '0 {0 3 3}', '0 {0 4 4}')],
    'walro2': [('walro2-*-1024.3.3.*', '4224 32768', '5272 32768')],
}


def sector_goldens(name, source):
    rules = NORMAL.get(name)
    if not rules:
        return source, None
    entries = '\n'.join('    ' + ' '.join('{' + item + '}' for item in rule) for rule in rules)
    prelude = '''
# Retain exact physical observations for the conservative managed device.
rename do_test m19_sector_do_test
proc do_test {name body expected} {
  if {$::m19_backend eq "puma" && $::env(M19_SCHEDULE_DURABILITY) eq "Normal"} {
    set identity $name
    fix_testname identity
    foreach {pattern original protected} {
''' + entries + '''
    } {
      if {[string match $pattern $identity] && $expected eq $original} {
        set expected $protected
        break
      }
    }
  }
  uplevel 1 [list m19_sector_do_test $name $body $expected]
}
'''
    marker = 'source $testdir/tester.tcl\n'
    assert source.count(marker) == 1
    return source.replace(marker, marker + prelude), (
        'NORMAL frame/extent observations include unchanged co-resident pages after WAL reset. '
        'These pages protect against torn checkpoint sectors; earlier valid WAL images are reused '
        'until restart. Exact policy-specific physical goldens leave every SQL/data/error assertion intact.')
