"""Prove that sub-sector WAL protection does not rewrite the whole freelist."""

PRELUDE = r'''
source $::m19_root/vendor/sqlite/source/test/wal_common.tcl
# tester.tcl is loaded before the managed command adapter. Reapply its
# original reserved-page location to newly opened managed fixture images.
sqlite3_test_control_pending_byte 0x10000
proc m19_incr2_start {} {
  set ::m19_incr2_pages [db one {PRAGMA page_count}]
  set ::m19_incr2_free [db one {PRAGMA freelist_count}]
  set ::m19_incr2_round 0
  if {[db one {PRAGMA page_size}] != 512 || $::m19_incr2_pages <= 4096 ||
      $::m19_incr2_free <= 4096 || [db one {SELECT count(*) FROM t1}] != 0 ||
      [file size test.db] != 512*$::m19_incr2_pages} {
    error {Incomplete original 4096-row incremental vacuum image}
  }
  m19_emit storage-incrvacuum2-start incrvacuum2-4.2 [list $::m19_incr2_pages $::m19_incr2_free]
}
proc m19_incr2_step {identity} {
  set pages [db one {PRAGMA page_count}]
  set free [db one {PRAGMA freelist_count}]
  set checkpoint [db eval {PRAGMA wal_checkpoint(NOOP)}]
  if {[llength $checkpoint] != 3 || [lindex $checkpoint 0] != 0} {
    error "Cannot inspect live incremental vacuum WAL: $checkpoint"
  }
  foreach {busy total backfilled} $checkpoint break
  if {$total < 0 || $backfilled < 0 || $backfilled > $total} {error {Invalid WAL frame bounds}}
  set prior $::m19_incr2_pages
  if {[file size test.db] != 512*$prior} {error {The prior vacuum image was not checkpointed}}
  set expected $prior
  if {$::m19_incr2_free > 0} {
    incr expected -1
    # btree.c:incrVacuumStep skips pointer-map pages and tester.tcl's
    # actual 64 KiB pending-byte page while removing one free page.
    while {$expected == 129 || ($expected-2)%103 == 0} {incr expected -1}
    if {$pages != $expected || $free != $::m19_incr2_free-1} {error {Vacuum skipped an original free page}}
  } elseif {$pages != 3 || $free != 0} {error {Vacuum did not reach its original three-page image}}

  set latest [dict create]
  set f [open test.db-wal rb]
  set code [catch {
    set header [read $f 32]
    binary scan $header I8 words
    if {[llength $words] != 8 || [lindex $words 0] ni {931071618 931071619} ||
        [lindex $words 2] != 512} {error {Invalid incremental vacuum WAL header}}
    set endian [expr {[lindex $words 0]&1 ? "big" : "little"}]
    set c1 0; set c2 0
    wal_cksum $endian c1 c2 [string range $header 0 23]
    if {$c1 != ([lindex $words 6]&0xFFFFFFFF) || $c2 != ([lindex $words 7]&0xFFFFFFFF)} {
      error {Invalid incremental vacuum WAL header checksum}
    }
    for {set frame 1} {$frame <= $total} {incr frame} {
      set block [read $f 536]
      if {[string length $block] != 536} {error {Truncated incremental vacuum WAL frame}}
      binary scan [string range $block 0 23] I6 fields
      if {[lrange $fields 2 3] ne [lrange $words 4 5]} {error {WAL salt mismatch}}
      wal_cksum $endian c1 c2 [string range $block 0 7]
      wal_cksum $endian c1 c2 [string range $block 24 end]
      if {$c1 != ([lindex $fields 4]&0xFFFFFFFF) || $c2 != ([lindex $fields 5]&0xFFFFFFFF)} {
        error {Invalid incremental vacuum WAL frame checksum}
      }
      if {$frame > $backfilled} {
        set page [lindex $fields 0]
        if {$page < 1 || $page > $pages} {error {Vacuum WAL page outside the committed image}}
        dict set latest $page [string range $block 24 end]
      }
      if {$frame == $total && [lindex $fields 1] != $pages} {error {Vacuum commit size mismatch}}
    }
  } message options]
  close $f
  if {$code} {return -options $options $message}

  set changed {}; set unchanged {}
  set f [open test.db rb]
  set code [catch {
    dict for {page bytes} $latest {
      seek $f [expr {($page-1)*512}]
      set before [read $f 512]
      if {[string length $before] != 512} {error {Incomplete prior vacuum page}}
      if {$before eq $bytes} {lappend unchanged $page} else {lappend changed $page}
    }
  } message options]
  close $f
  if {$code} {return -options $options $message}
  set newframes [expr {$total-$backfilled}]
  set sectors {}
  foreach page $changed {lappend sectors [expr {($page-1)/8}]}
  foreach page $unchanged {
    if {[expr {($page-1)/8}] ni $sectors} {error {Unchanged vacuum frame is not a protected sector neighbor}}
  }
  if {$::m19_incr2_free > 0} {
    if {[llength $changed] < 1 || [llength $changed] > 3 || 1 ni $changed} {
      error {Incremental vacuum changed more than the original local freelist pages}
    }
  } elseif {$newframes != 0 || [dict size $latest] != 0} {error {No-op vacuum wrote WAL frames}}
  m19_emit storage-incrvacuum2-step $identity [list $::m19_incr2_round $prior $pages \
    $::m19_incr2_free $free $total $backfilled [llength $changed] [llength $unchanged] \
    [expr {$newframes-[dict size $latest]}]]
  incr ::m19_incr2_round
  set ::m19_incr2_pages $pages
  set ::m19_incr2_free $free
}
'''


def instrument(source):
    marker = 'source $testdir/tester.tcl\n'
    assert source.count(marker) == 1
    source = source.replace(marker, marker + PRELUDE)
    for before, after in (
        ('  do_test 4.2 {', '  m19_incr2_start\n  do_test 4.2 {'),
        ('  do_test 4.2.1 {', '  m19_incr2_step incrvacuum2-4.2\n  do_test 4.2.1 {'),
        ('      execsql { PRAGMA incremental_vacuum(1) }',
         '      execsql { PRAGMA incremental_vacuum(1) }\n      m19_incr2_step incrvacuum2-4.3'),
        ('[expr {32+2*(512+24)}]',
         '[expr {$::m19_backend eq "puma" ? ($::env(M19_SCHEDULE_DURABILITY) eq "Full" ? 12360 : 8608) : 1104}]'),
        ('[expr {32+3*(512+24)}]',
         '[expr {$::m19_backend eq "puma" ? ($::env(M19_SCHEDULE_DURABILITY) eq "Full" ? 16648 : 12896) : 1640}]'),
    ):
        assert source.count(before) == 1, before
        source = source.replace(before, after)
    return source


def evidence(events, managed, mode):
    rows = [e for e in events if e['kind'].startswith('storage-incrvacuum2-')]
    assert rows and rows[0]['kind'] == 'storage-incrvacuum2-start'
    assert rows[0]['id'] == 'incrvacuum2-4.2'
    initial_pages, initial_free = map(int, rows[0]['detail'].split())
    assert initial_pages > initial_free > 4096
    assert len(rows) == initial_free + 2, 'Missing or repeated original one-page vacuum position'
    prior, remaining = initial_pages, initial_free
    maximum = 0
    for round, row in enumerate(rows[1:]):
        assert row['kind'] == 'storage-incrvacuum2-step'
        assert row['id'] == ('incrvacuum2-4.2' if round == 0 else 'incrvacuum2-4.3')
        index, before, pages, free_before, free, total, backfilled, changed, unchanged, duplicates = map(int, row['detail'].split())
        assert (index, before, free_before) == (round, prior, remaining)
        assert 0 <= backfilled <= total
        assert min(changed, unchanged, duplicates) >= 0
        frames = total - backfilled
        assert frames == changed + unchanged + duplicates
        if remaining:
            expected = prior - 1
            while expected == 129 or (expected - 2) % 103 == 0:
                expected -= 1
            assert pages == expected and free == remaining - 1
            assert 1 <= changed <= 3
            if not managed:
                assert unchanged == duplicates == 0
        else:
            assert (pages, free, frames) == (3, 0, 0)
        maximum = max(maximum, frames)
        if round == 0:
            first = (23 if mode == 'Full' else 16) if managed else 2
            assert frames == first
        prior, remaining = pages, free
    assert (prior, remaining) == (3, 0)
    assert maximum == ((31 if mode == 'Full' else 24) if managed else 3)
    return len(rows) - 1
