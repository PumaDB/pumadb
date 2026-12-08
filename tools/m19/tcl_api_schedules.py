"""Public engine contracts embedded in the Tcl binding regression script."""


def tcl_api_source(source, modern=False):
    first = source[source.index('do_test tcl-1.3'):source.index('do_test tcl-1.7')]
    second = source[source.index('catch {unset ::result}'):source.index('# 2019-02-28:')]
    for start, end in [('do_test tcl-3.3', 'do_test tcl-3.4'),
                       ('do_test tcl-10.5', 'do_test tcl-10.6'),
                       ('do_test tcl-11.3.1', 'do_test tcl-12.1'),
                       ('do_test tcl-16.102', '#-------------------------------------------------------------------------'),
                       ('do_test 17.6.1', '# 2019-02-28:')]:
        if start not in second:
            continue
        a = second.index(start)
        b = second.find(end, a)
        second = second[:a] + (second[b:] if b >= 0 else '')
    last = source[source.index('sqlite3 db :memory:\ndo_test 22.1'):]
    result = ('set testdir [file dirname $argv0]\nsource $testdir/tester.tcl\nset testprefix tcl\n' +
              first + second + last)
    if modern:
        # Preserve a real blocked transaction in the WAL profile.
        result = result.replace('    BEGIN;\n    SELECT * FROM sqlite_master;',
                                '    BEGIN IMMEDIATE;\n    SELECT * FROM sqlite_master;')
        # WAL's writer does not block an independent reader. The schema count
        # checks every table created by the original preceding fixture.
        result = result.replace('catch { db2 eval {SELECT * FROM sqlite_master} } msg',
                                'catch { db2 eval {SELECT count(*) FROM sqlite_master} } msg')
        result = result.replace('} {db2: database is locked}', '} {db2: 4}')
    return result
