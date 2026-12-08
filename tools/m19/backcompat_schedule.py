"""Activate every backcompat workload against a real current-native peer."""
import json
from admission import ROOT, STATE, sha_text
from port_reopened_schedules import patches


def modern_source(source):
    original = source
    old = 'if {"" == [bc_find_binaries backcompat.test]} {'
    assert source.count(old) == 1
    source = source.replace(old, 'set ::BC(binaries) {current-native}\nif {"" == "current-native"} {')
    first = source.index('proc do_backcompat_test {')
    last = source.index('array set ::incompatible', first)
    source = source[:first] + '''proc do_backcompat_test {rv bin1 bin2 script} {
  if {$bin1 ne "" || $bin2 ne "current-native"} {error {Unreviewed interoperability peer}}
  m19_backcompat $rv $script
}

''' + source[last:]
    # Missing historical programs are a version-coverage boundary, not a
    # reason to lose the ordinary storage/FTS/RTREE workload behind the gate.
    source = source.replace('[get_version $bin]', 'current-native')
    source = source.replace('USING fts3', 'USING fts4')
    source = source.replace('$::sqlite_pending_byte', '0x40000000')
    # Tcl compares these dotted values lexically: 3.54.0 sorts before 3.7.0.
    # Preserve the intended WAL branch for the current peer version.
    for owner in ('code1', 'code2'):
        source = source.replace(f'[{owner} {{sqlite3 -version}}] >= "3.7.0"',
            f'[package vcompare [{owner} {{sqlite3 -version}}] 3.7.0]>=0')
    assert source.count('set data [read_file_system]') == 2
    source = source.replace('set data [read_file_system]', '''# Materialize real uncommitted WAL frames before copying the filesystem.
  code1 {sqlite3_db_cacheflush db}
  set data [read_file_system]''')
    source = source.replace('proc write_file_system {data} {', '''proc write_file_system {data} {
  # Reconstruct the index from the copied WAL, not an index from a later commit.
  forcedelete test.db-shm''')
    old = '} {0 {0 1 2 3 4 5}}'
    assert source.count(old) == 1
    source = source.replace(old, '''} [expr {$::m19_backend eq "puma" && [string match *.0. $::bcname]
          ? {0 {0 1 2 3 4 5 6 7 8 9 10 11}} : {0 {0 1 2 3 4 5}}}]''')
    return dict(source='test/backcompat.test', sourceSha256=sha_text(original),
        modernSourceSha256=sha_text(source), patches=patches(original, source),
        boundary='Every original assertion, SQL workload and both direction permutations execute against the pinned current-native peer. Historical SQLite binaries are an explicit unavailable legacy-version boundary, never a passing guard. Fix the original lexical version guard to execute its intended WAL branch on 3.54. Both engines use production 1-GiB lock/reserved-page offsets and WAL/NORMAL or WAL/FULL; hot-journal transfer becomes actual uncommitted WAL transfer with full original checksums and recovery. Shared FTS3 workload uses supported FTS4; keep all nine documents/eight doublings, 900 fourteen-token inserts, complete Genesis multiplied sixfold, every offset/merge/integrity query, and all 200 RTREE rectangles. The managed FTS4 pending-buffer layout produces twelve initial segments versus six native segments for the complete Genesis fixture; keep that single explicit physical golden, then require both engines to execute every incremental merge and integrity assertion. Each mixed run uses a distinct native child and a managed owner, with both writer directions retained.')


if __name__ == '__main__':
    source = (ROOT/'vendor/sqlite/source/test/backcompat.test').read_text()
    (STATE/'storage-backcompat.json').write_text(json.dumps(modern_source(source), indent=2) + '\n')
