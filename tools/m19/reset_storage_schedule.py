"""Full review of resetdb's independent SQL and explicit reset-API boundary."""


def reset_storage(source):
    # Reuse the exact four already reviewed full-size fixtures, then restore
    # every independent later fixture omitted by that earlier prefix owner.
    from port_builtins_api_schedules import modern_source
    retained, _ = modern_source('resetdb', source)
    retained = retained.removesuffix('finish_test\n')
    first = source.index('reset_db\nsqlite3 db2 test.db', source.index('do_test 500'))
    retained += source[first:source.index('do_test 620', first)] + '\ndb2 close\n'
    first = source.index('reset_db\n\ndo_execsql_test 700')
    retained += source[first:source.index('if {[nonzero_reserved_bytes]}', first)]
    first = source.index('ifcapable utf16 {')
    retained += source[first:source.index('  do_test 820', first)] + '\n  db2 close\n}\nfinish_test\n'
    excluded = {}
    for identity in (200, 201, 320, 330, 710, 720):
        excluded['resetdb-' + str(identity)] = ('Native live sqlite_dbpage corruption remains in the unchanged original; '
            'M19ResetStorageTests retains complete owned malformed/versioned image counterparts with exact source payloads. '
            'The public API has no direct mutation of a live pager page.')
    for identity in (210, 400, 500, 620, 630, 730, 740, 820, 830, 840, 850, 860):
        excluded['resetdb-' + str(identity)] = ('Native RESET_DATABASE reinitializes a live connection in place. '
            'M19ResetStorageTests exercises the explicit fresh-owner API contract, old reader and TEMP ownership, '
            'new empty geometries and changed encoding. It does not claim an in-place RESET_DATABASE configuration switch.')
    return retained, ('Review all 300 lines. Retain all nine independent original SQL assertions, including both '
        '20-row BLOB/index populations at 4096/8192 bytes, the four-row peer fixture, all ten rows with two '
        '100-byte BLOBs and both indexes at 512 bytes, and UTF-8/TEMP hello-world ownership. The complete native '
        'original independently exercises every corruption/reset and active-peer assertion. Explicit typed '
        'owned-image companions cover their separable image/reader/encoding behavior; unsupported in-place '
        'RESET_DATABASE and live sqlite_dbpage mutation remain distinct, never simulated on the existing owner.'), excluded
