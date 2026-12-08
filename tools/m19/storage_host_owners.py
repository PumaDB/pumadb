"""Pin implemented host schedules while retaining their real unexecuted status."""
import argparse
import json
import xml.etree.ElementTree as ET
from admission import ROOT, STATE, sha


WINDOWS = 'tests/PumaDB.SqliteParityTests/Cases/M19WindowsStorageTests.cs'
LINUX = 'tests/PumaDB.SqliteParityTests/Cases/M19LinuxLargeStorageTests.cs'
REVIEWS = (
    ('win32shm', WINDOWS, 'CurrentAndStaleShmRecoverWhileAnotherWindowsMappingRemains',
     'All 79 lines / five assertions: retain the three committed rows, live main/WAL/SHM copy and '
     'restore, real external mapping held during reopen, then a fourth committed row with the older '
     'three-row SHM restored. Native and Puma each run NORMAL/FULL. Actual Windows mapping/truncate '
     'behavior is required; an ordinary managed mapping primitive is not this source owner.'),
    ('symlink2', WINDOWS, 'WindowsSymlinkAndNoFollowKeepTheOriginalWindowsContract',
     'All 118 lines / thirteen assertions: original one-row table, real symbolic link creation and '
     'existence, direct and linked reads, direct/linked NOFOLLOW opens, peer close and link removal, '
     'original path and final row survive. Both native and managed Windows adapters ignore NOFOLLOW '
     'as the original explicitly expects. Checkpoint the WAL seed before opening the alias to retain '
     'the original main-file state; Windows SQLite derives a separate WAL filename from the symlink. '
     'Missing symlink privilege is a recorded prerequisite skip.'),
    ('win32longpath', WINDOWS, 'WindowsLongPathsRetainBothFullComponentsAndAllSixUriSpellings',
     'All 147 lines: retain initial 1..4 transaction, both 255-character X/Y path components, 5..8 '
     'creation, close/reopen and 9..12 transaction, and all six file:/file:///file://localhost URI '
     'spellings with escaped extended prefix and slash/backslash paths. Native explicitly selects '
     'win32-longpath and tests ordinary VFS overlength rejection. Puma selects extended paths '
     'automatically, so its unprefixed long open succeeds. Native VFS name strings are outside typed IVfs.'),
    ('win32nolock', WINDOWS, 'WindowsPrivateWalReadersRetainSnapshotsAndExcludeCompetingWriters',
     'All 126 lines: retain both rows, uncommitted writer view, independent reader view, explicit '
     'pinned reader across commit, close/reopen writer exclusion. Actual WAL/private-cache counterpart '
     'replaces optional win32-none; URI nolock is explicitly rejected by Puma. A native-only owner '
     'retains all three none/ordinary/none combinations that allow concurrent BEGIN EXCLUSIVE. '
     'Memory-management cache eviction is disabled in the default profile and is not credited.'),
    ('win32lock', WINDOWS, 'MandatoryWindowsFileLocksFailReadsAndReleaseCleanly',
     'All 184 lines: retain four 100000/50000/25000/12500-byte BLOBs, cache ten, mmap disabled, '
     'real Windows mandatory byte lock, reached IOERR read, actual unlock and complete original '
     'row recovery. Preserve both writers, original 1..3/4/5 values and BUSY before first commit. '
     'Deterministic lock hold/release replaces timing-sensitive AV retry sweeps: Puma has no '
     'WIN32_AV_RETRY file-control or native delayed-log contract. Swapping a live sqlite3_file raw '
     'HANDLE to zero is native-private ABI and is not a typed IVfs feature. No timing sweep or raw '
     'handle test is claimed as a managed port.'),
    ('bigfile', LINUX, 'OriginalSparseFourEightAndSixteenGiBStagesPreserveEveryTable',
     'All 203 lines / sixteen assertions: retain the initial seven doublings, all 128 alphabet '
     'rows and original MD5; sparse 4/8/16-GiB offsets plus fourteen bytes including the C NUL; '
     'zero the original header size field; every previous table checksum, each new copied table '
     'and every reopen. Added root-offset assertions require allocations beyond each boundary. '
     'Original Darwin and fake_big_file Windows exclusions are genuine host guards. Sparse holes '
     'are not treated as an ordinary integrity-check fixture.'),
    ('bigfile2', LINUX, 'OriginalThirtyThousandByteOverflowCrossesFourGiBAndReopens',
     'All 61 lines / three assertions: initial (1,2), exact sparse 4-GiB-plus-fourteen-byte extent, '
     'zero size header, full 30000-character k payload at row 3, close/reopen and byte-complete '
     'payload equality. The new owner does not replace the overflow with a short or in-memory row.'),
    ('bigsort', LINUX, 'OriginalThreeHundredThousandLargeRowsBuildTheFourGiBCacheIndex',
     'All 69 lines / both original operations: 1024-byte pages, all 300000 rows each containing '
     '10000 zero bytes, one transaction, 4194304-page cache and complete index on (a,b). Added '
     'index count/sum/min/max and reopened native integrity checks. Preserve original Linux free '
     'memory prerequisite; require 20 GiB scratch space and a one-hour SQL progress deadline. '
     'Resource guards remain unexecuted lanes, never reduced workloads or passes.'))


def owners(trx):
    tree = ET.parse(trx)
    results = {r.attrib['testName']: r.attrib['outcome'] for r in tree.findall('.//{*}UnitTestResult')}
    records = []
    for stem, owner, method, review in REVIEWS:
        names = [f'{method}("{engine}",{mode})' for engine in ('native', 'puma') for mode in ('Normal', 'Full')]
        if stem == 'win32nolock': names += ['NativeWindowsNoLockVfsRetainsAllThreeMixedLockingCombinations']
        assert all(results.get(name) == 'NotExecuted' for name in names), 'A macOS guard must not report a platform pass'
        source = ROOT/'vendor/sqlite/source/test'/(stem+'.test')
        helper = 'tests/PumaDB.SqliteParityTests/Infrastructure/M19HostDatabase.cs'
        records.append(dict(path='test/'+stem+'.test', sourceSha256=sha(source),
            reviewedSpan=dict(startLine=1,endLine=len(source.read_bytes().splitlines()),sha256=sha(source)),
            disposition='implemented-host-owner-awaiting-execution', host='Windows' if owner == WINDOWS else 'Linux',
            review=review, owners=[dict(path=p,sha256=sha(ROOT/p)) for p in (owner,helper)],
            names=names, implementedCases=len(names), passingCases=0, executionMilestone='M19.14',
            guardValidation=dict(path=trx.relative_to(ROOT).as_posix(),sha256=sha(trx),result='NotExecuted')))
    return dict(schemaVersion=1,milestone='M19.10',files=records,
        boundary='Actual host execution remains M19.14. Compilation and correct macOS skips do not establish host correctness.')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--trx', type=__import__('pathlib').Path)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    path = STATE/'storage-host-owners.json'
    if args.check:
        prior = json.loads(path.read_text())
        assert owners(ROOT/prior['files'][0]['guardValidation']['path']) == prior, 'Host owner drift'
        result = prior
    else:
        assert args.trx
        result = owners((ROOT/args.trx).resolve())
        path.write_text(json.dumps(result, indent=2)+'\n')
    print(json.dumps(dict(sources=len(result['files']), implementedCases=sum(r['implementedCases'] for r in result['files']), passingCases=0)))


if __name__ == '__main__': main()
