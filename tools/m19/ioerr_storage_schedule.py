"""Full ioerr.test storage bodies with independent managed I/O positions."""
import re

PATH = 'test/ioerr.test'
BLOCKS = tuple('ioerr-' + str(i) for i in range(1, 17)) + ('memmanage-ioerr1',)
EXCLUDED = {
    'ioerr-6': 'I/O failure while replaying two hot rollback journals and a master-journal multi-file commit; no WAL equivalent of global attached-file atomicity.',
    'ioerr-9': 'Reading a master-journal name and checksum appended to a rollback-journal tail; this format and recovery protocol are outside the WAL-only API.',
}


def modern_source(source):
    # Those two bodies are entirely tests of unsupported journal formats.
    first=source.index('# Test IO errors when replaying two hot journals')
    last=source.index('# Test handling of IO errors',first)
    source=source[:first]+'# Two-file hot rollback-journal recovery remains native-only.\n\n'+source[last:]
    first=source.index('# For test coverage: Cause an IO error whilst reading the master-journal')
    last=source.index('# For test coverage: Cause an IO error during statement playback',first)
    source=source[:first]+'# Master-journal tail parsing remains native-only.\n\n'+source[last:]
    # tester.tcl itself forcibly disables -erc after parsing options. Private
    # native pager counts are replaced by real owned cleanup below.
    source=re.sub(r' -erc (?:1|0)\b','',source)
    source=re.sub(r' -ckrefcount (?:1|true)\b','',source)
    source=source.replace('PRAGMA synchronous = 0;', '-- Keep the selected NORMAL/FULL policy.')
    source=source.replace('forcecopy test2.db-journal test.db-journal','forcecopy test2.db-wal test.db-wal')
    before='''    forcecopy test2.db test.db
    forcecopy test2.db-wal test.db-wal'''
    assert source.count(before)==1
    source=source.replace(before,'''    sqlite3_db_cacheflush db2
    forcecopy test2.db test.db
    forcecopy test2.db-wal test.db-wal''')
    # Preserve actual 2 KiB sector geometry while avoiding a native VFS ABI.
    source=source.replace('sqlite3_simulate_device -char {} -sectorsize 2048','sqlite3_simulate_device -sectorsize 2048')
    source=source.replace('sqlite3_simulate_device -char {} -sectorsize 0','sqlite3_simulate_device -sectorsize 4096')
    source=source.replace('unregister_devsim','# The owned device wrapper is released with its file owners.')
    source=source.replace('    sqlite3_release_memory \n','    sqlite3_db_cacheflush db\n')
    return source, (
        'Review all 466 lines and the complete legacy tester.tcl helper. Keep every supported I/O body: '
        'all three 129-row VACUUM tables and 600-byte overflow columns; 150 short rows and the original '
        'long record; all 1299 columns in the overflowing record header; attached-file creation; cold '
        'uncommitted WAL recovery; 500 indexed rows and conflicting statement rollback; 512-byte incremental '
        'vacuum with both 110-page BLOBs; actual 2048-byte device sectors; both 256-row 1500-byte '
        'pointer-map fixtures; 99 original 221-byte indexed rows; and all 256 900-byte rows in the final '
        'vacuum/commit. Native randstr retains its original 999-byte clamp. Independent managed I/O positions '
        'start at one and run through terminal success without copying native syscall exclusions. '
        'The original helper itself disables extended-error mode; actual primary IOERR and error text '
        'remain checked. Every position additionally closes all real VFS owners, checks zero handles, '
        'cold-opens for integrity and acquires/releases a new writer, replacing private C pager ref/state '
        'counters with observable ownership cleanup. Requested full before/after checksums remain. '
        'Only the two explicitly master/hot-rollback-journal protocol blocks are excluded; the original '
        'native control executes them independently.')
