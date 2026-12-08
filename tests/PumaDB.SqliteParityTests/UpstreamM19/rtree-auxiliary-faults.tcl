# Supplement the inert do_malloc_test rtree3-3.prep invocation. Its SQL is
# passed as an option name upstream, so it never creates auxiliary columns.
# Keep the original unchanged and exercise actual auxiliary ownership here.
source $testdir/tester.tcl
source $testdir/malloc_common.tcl

proc m19_aux_configure {} {
  set mode $::env(M19_SCHEDULE_DURABILITY)
  if {$mode ni {Normal Full}} {error {unqualified auxiliary durability}}
  db eval "PRAGMA journal_mode=WAL; PRAGMA synchronous=$mode"
  set expected [expr {$mode eq "Normal" ? 1 : 2}]
  if {[db one {PRAGMA journal_mode}] ne "wal" || [db one {PRAGMA synchronous}]!=$expected} {
    error {auxiliary schedule did not retain its WAL policy}
  }
}

do_test rtree3-aux.prep {
  faultsim_delete_and_reopen
  m19_aux_configure
  execsql {
    CREATE VIRTUAL TABLE rt USING rtree(ii,x1,x2,y1,y2,+a1,+a2);
    INSERT INTO rt VALUES(1,3,5,7,9,'original',x'0102');
  }
  faultsim_save_and_close
} {}

do_faultsim_test rtree3-aux -faults oom-* -prep {
  faultsim_restore_and_reopen
  m19_aux_configure
} -body {
  db eval BEGIN
  for {set i 2} {$i<=101} {incr i} {
    db eval {INSERT INTO rt VALUES($i,$i,$i+1,$i,$i+1,'owned',zeroblob(16))}
  }
  db eval {UPDATE rt SET a1='updated',a2=x'00010203' WHERE ii>1}
  db eval COMMIT
  db eval {SELECT count(*),sum(a1='updated'),sum(length(a2)) FROM rt}
} -test {
  faultsim_test_result {0 {101 100 402}}
}

do_test rtree3-aux.reopen {
  db close
  sqlite3 db test.db
  m19_aux_configure
  execsql {
    SELECT count(*),sum(a1='updated'),sum(length(a2)) FROM rt;
    SELECT rtreecheck('rt');
  }
} {101 100 402 ok}

# Save a populated seven-column table. The original 3b predicate cannot
# remove any rows; these bounds remove exactly 60 and preserve both tails.
do_test rtree3-aux-delete.prep {
  faultsim_save_and_close
} {}

proc m19_aux_delete_state {} {
  execsql {
    SELECT count(*),sum(a1='updated'),sum(length(a2)),sum(ii) FROM rt;
    SELECT ii,a1,hex(a2) FROM rt WHERE ii=1;
    SELECT count(*) FROM rt WHERE ii BETWEEN 21 AND 80;
    SELECT rtreecheck('rt');
    PRAGMA integrity_check;
  }
}

do_faultsim_test rtree3-aux-delete-rollback -faults oom-* -prep {
  faultsim_restore_and_reopen
  m19_aux_configure
} -body {
  db eval BEGIN
  db eval {DELETE FROM rt WHERE x1>=21 AND x1<=80}
  set removed [db changes]
  if {$removed!=60} {error "expected 60 auxiliary deletions, got $removed"}
  set removed
} -test {
  faultsim_test_result {0 60}
  # Even a successful statement must undo the node, rowid and owned values.
  if {!$testrc && [m19_aux_delete_state] ne {41 40 162 2121 1 original 0102 0 ok ok}} {
    error {successful DELETE did not remove the exact auxiliary population}
  }
  catch {db eval ROLLBACK}
  db close
  sqlite3 db test.db
  m19_aux_configure
  if {[m19_aux_delete_state] ne {101 100 402 5151 1 original 0102 60 ok ok}} {
    error {auxiliary DELETE rollback/reopen lost rows or values}
  }
}

do_faultsim_test rtree3-aux-delete-commit -faults oom-* -prep {
  faultsim_restore_and_reopen
  m19_aux_configure
} -body {
  db eval BEGIN
  db eval {DELETE FROM rt WHERE x1>=21 AND x1<=80}
  set removed [db changes]
  if {$removed!=60} {error "expected 60 auxiliary deletions, got $removed"}
  db eval COMMIT
  set removed
} -test {
  faultsim_test_result {0 60}
  catch {db eval ROLLBACK}
  db close
  sqlite3 db test.db
  m19_aux_configure
  set expected {41 40 162 2121 1 original 0102 0 ok ok}
  if {$testrc} {set expected {101 100 402 5151 1 original 0102 60 ok ok}}
  if {[m19_aux_delete_state] ne $expected} {
    error {auxiliary DELETE failed atomicity or committed reopen/integrity}
  }
}

do_test rtree3-aux-delete.reopen {
  db close
  sqlite3 db test.db
  m19_aux_configure
  m19_aux_delete_state
} {41 40 162 2121 1 original 0102 0 ok ok}
finish_test
