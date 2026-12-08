using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19TclAdapterTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ForeignKeyAuthorizationTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void CounterResetWithoutAnAuthorizerPreservesRepairsAndLaterTransactions(Durability mode)
    {
        Check(mode, """
            db eval {PRAGMA foreign_keys=ON;CREATE TABLE p(a PRIMARY KEY);
              CREATE TABLE c(id PRIMARY KEY,v REFERENCES p DEFERRABLE INITIALLY DEFERRED)}
            do_execsql_test ignored {BEGIN;INSERT INTO c VALUES(1,1),(2,1),(3,2);
              PRAGMA defer_foreign_keys=OFF;COMMIT} {}
            do_execsql_test parent_repair {BEGIN;INSERT INTO p VALUES(1);COMMIT} {}
            do_execsql_test move_parent {BEGIN;UPDATE p SET a=2} {}
            do_catchsql_test pending {COMMIT} {1 {FOREIGN KEY constraint failed}}
            do_execsql_test rollback {ROLLBACK;SELECT * FROM p;SELECT * FROM c ORDER BY id} {1 1 1 2 1 3 2}
            do_execsql_test repair_old {BEGIN;UPDATE c SET v=NULL WHERE id=3;COMMIT} {}
            do_execsql_test fresh {BEGIN;INSERT INTO c VALUES(4,4)} {}
            do_catchsql_test fresh_error {COMMIT} {1 {FOREIGN KEY constraint failed}}
            do_execsql_test repair_new {INSERT INTO p VALUES(4);COMMIT;PRAGMA foreign_key_check;PRAGMA integrity_check} {ok}
            finish_test
            """);
    }

    [TestCase(Durability.Normal, false), TestCase(Durability.Full, false)]
    [TestCase(Durability.Normal, true), TestCase(Durability.Full, true)]
    public void DisablingDeferralClearsMaskedAndPhysicalDebtWithoutHidingNewViolations(Durability mode, bool pragma)
    {
        string script = """
            db eval {PRAGMA foreign_keys=ON;CREATE TABLE p(a PRIMARY KEY);
                     CREATE TABLE c(id PRIMARY KEY,v REFERENCES p __DECLARED__);INSERT INTO p VALUES(1)}
            proc auth {action table column args} {
              if {$action eq "SQLITE_READ" && $table eq "p"} {return SQLITE_IGNORE}
              return SQLITE_OK
            }
            proc prepare_debt {} {
              db eval {BEGIN;__DEFER__}
              db auth auth
              db eval {INSERT INTO c VALUES(1,1)}
              db auth {}
              db eval {INSERT INTO c VALUES(2,2);PRAGMA defer_foreign_keys=OFF}
            }
            prepare_debt
            do_execsql_test cleared {COMMIT;SELECT * FROM c ORDER BY id} {1 1 2 2}
            do_execsql_test later_unrelated {BEGIN;__DEFER__;INSERT INTO c VALUES(3,1);COMMIT;DELETE FROM c} {}
            foreach {name repair} {
              delete {DELETE FROM c WHERE id=2}
              parent {INSERT INTO p VALUES(2)}
              null {UPDATE c SET v=NULL WHERE id=2}
            } {
              prepare_debt
              db eval {PRAGMA defer_foreign_keys=ON}
              db eval $repair
              do_execsql_test $name-repaired {SAVEPOINT before_new;INSERT INTO c VALUES(3,3)} {}
              do_catchsql_test $name-new-debt {COMMIT} {1 {FOREIGN KEY constraint failed}}
              do_execsql_test $name-rollback {ROLLBACK TO before_new;RELEASE before_new;COMMIT;DELETE FROM c;DELETE FROM p WHERE a=2} {}
            }
            do_execsql_test integrity {PRAGMA integrity_check} ok
            finish_test
            """;
        script = script.Replace("__DECLARED__", pragma ? "" : "DEFERRABLE INITIALLY DEFERRED", StringComparison.Ordinal)
            .Replace("__DEFER__", pragma ? "PRAGMA defer_foreign_keys=ON" : "", StringComparison.Ordinal);
        Check(mode, script);
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void IgnoredParentReadsRetainNullExceptionsAndPreparedStatementInvalidation(Durability mode)
    {
        Check(mode, """
            db eval {PRAGMA foreign_keys=ON;CREATE TABLE p(a PRIMARY KEY);CREATE TABLE c(id PRIMARY KEY,v REFERENCES p);INSERT INTO p VALUES(1)}
            proc auth {action table column args} {
              if {$action eq "SQLITE_READ" && $table eq "p"} {return SQLITE_IGNORE}
              return SQLITE_OK
            }
            db auth auth
            do_catchsql_test masked_insert {INSERT INTO c VALUES(1,1)} {1 {FOREIGN KEY constraint failed}}
            do_execsql_test nullable {INSERT INTO c VALUES(1,NULL);SELECT * FROM c} {1 {}}
            do_catchsql_test masked_update {UPDATE c SET v=1 WHERE id=1} {1 {FOREIGN KEY constraint failed}}
            do_execsql_test unchanged {SELECT * FROM c} {1 {}}
            do_test prepared {
              set s [sqlite3_prepare_v2 db {INSERT INTO c VALUES(2,1)} -1 dummy]
              sqlite3_step $s
            } SQLITE_CONSTRAINT
            db auth {}
            do_test reset {sqlite3_reset $s} SQLITE_CONSTRAINT
            do_test reauthorized {sqlite3_step $s} SQLITE_DONE
            do_test finalized {sqlite3_finalize $s} SQLITE_OK
            do_execsql_test stored {SELECT * FROM c ORDER BY id;PRAGMA integrity_check} {1 {} 2 1 ok}
            finish_test
            """);
    }

    [TestCase(Durability.Normal, false), TestCase(Durability.Full, false)]
    [TestCase(Durability.Normal, true), TestCase(Durability.Full, true)]
    public void MaskedDeferredLookupsRetainCounterCommitAndRollbackBoundaries(Durability mode, bool pragma)
    {
        string script = """
            db eval {PRAGMA foreign_keys=ON;CREATE TABLE p(a PRIMARY KEY);
                     CREATE TABLE c(id PRIMARY KEY,v REFERENCES p __DECLARED__);INSERT INTO p VALUES(1)}
            proc auth {action table column args} {
              if {$action eq "SQLITE_READ" && $table eq "p"} {return SQLITE_IGNORE}
              return SQLITE_OK
            }
            proc begin_case {} {db eval {BEGIN;__DEFER__}}
            begin_case
            db auth auth
            do_execsql_test insert {INSERT INTO c VALUES(1,1)} {}
            db auth {}
            do_catchsql_test commit_masked {COMMIT} {1 {FOREIGN KEY constraint failed}}
            do_execsql_test still_pending {SELECT * FROM c} {1 1}
            do_execsql_test delete_visible_parent {DELETE FROM c} {}
            # The native deferred counter survives a differently authorized
            # delete whose real parent lookup succeeds. It is not a row count.
            do_catchsql_test commit_after_delete {COMMIT} {1 {FOREIGN KEY constraint failed}}
            do_execsql_test rollback {ROLLBACK} {}

            begin_case
            db eval {SAVEPOINT before_mask}
            db auth auth
            do_execsql_test savepoint_insert {INSERT INTO c VALUES(2,1)} {}
            do_execsql_test rollback_to {ROLLBACK TO before_mask;RELEASE before_mask;COMMIT} {}
            do_execsql_test empty {SELECT * FROM c} {}

            begin_case
            do_execsql_test balanced {INSERT INTO c VALUES(3,1);DELETE FROM c;COMMIT} {}
            begin_case
            do_catchsql_test failed_statement {INSERT INTO c VALUES(4,1),(4,1)} {1 {UNIQUE constraint failed: c.id}}
            do_execsql_test restored_counter {COMMIT;SELECT * FROM c} {}

            begin_case
            db auth {}
            do_execsql_test missing {INSERT INTO c VALUES(5,2)} {}
            db auth auth
            do_execsql_test masked_second {INSERT INTO c VALUES(6,1);DELETE FROM c WHERE id=6} {}
            do_catchsql_test missing_still_fails {COMMIT} {1 {FOREIGN KEY constraint failed}}
            db auth {}
            do_execsql_test repair {INSERT INTO p VALUES(2);COMMIT;SELECT * FROM c} {5 2}
            db eval {DELETE FROM c}

            begin_case
            db auth auth
            do_execsql_test before_disable {INSERT INTO c VALUES(7,1);PRAGMA defer_foreign_keys=OFF} {}
            do_catchsql_test disabled {COMMIT} {0 {}}
            db auth {}
            do_execsql_test integrity {PRAGMA integrity_check} ok
            finish_test
            """;
        script = script.Replace("__DECLARED__", pragma ? "" : "DEFERRABLE INITIALLY DEFERRED", StringComparison.Ordinal)
            .Replace("__DEFER__", pragma ? "PRAGMA defer_foreign_keys=ON" : "", StringComparison.Ordinal);
        Check(mode, script);
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void CascadesAuthorizeTheChildWriteBeforeTheParentChanges(Durability mode)
    {
        Check(mode, """
            db eval {PRAGMA foreign_keys=ON;CREATE TABLE p(a PRIMARY KEY);
              CREATE TABLE c(x REFERENCES p ON UPDATE CASCADE ON DELETE CASCADE);
              INSERT INTO p VALUES(1);INSERT INTO c VALUES(1)}
            proc auth {action table args} {
              if {$table eq "c" && $action in {SQLITE_UPDATE SQLITE_DELETE}} {return SQLITE_DENY}
              return SQLITE_OK
            }
            db auth auth
            do_catchsql_test denied_update {UPDATE p SET a=2} {1 {not authorized}}
            do_catchsql_test denied_delete {DELETE FROM p} {1 {not authorized}}
            do_execsql_test unchanged {SELECT * FROM p;SELECT * FROM c} {1 1}
            rename auth deny_auth
            proc auth {action table args} {
              if {$table eq "c" && $action eq "SQLITE_UPDATE"} {return SQLITE_IGNORE}
              return SQLITE_OK
            }
            db auth auth
            do_catchsql_test ignored_child_update {UPDATE p SET a=2} {1 {FOREIGN KEY constraint failed}}
            do_execsql_test still_unchanged {SELECT * FROM p;SELECT * FROM c} {1 1}
            db auth {}
            do_execsql_test allowed {UPDATE p SET a=2;SELECT * FROM p;SELECT * FROM c;DELETE FROM p;SELECT * FROM c} {2 2}
            finish_test
            """);
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void CascadeAndOldImageBindingFindMalformedIncomingKeysOnEmptyTables(Durability mode)
    {
        Check(mode, """
            db eval {PRAGMA foreign_keys=1;CREATE TABLE t1(x PRIMARY KEY);
              CREATE TABLE t(y REFERENCES t0(x) ON DELETE SET DEFAULT);
              CREATE TABLE t0(y REFERENCES t1 ON DELETE SET NULL)}
            do_catchsql_test original {REPLACE INTO t1 SELECT(0);CREATE TABLE t2(x);CREATE TABLE t3;} {1 {foreign key mismatch - "t" referencing "t0"}}
            do_execsql_test untouched {SELECT * FROM t1;SELECT name FROM sqlite_schema WHERE name='t2'} {}
            do_catchsql_test direct_update {UPDATE t0 SET y=NULL} {1 {foreign key mismatch - "t" referencing "t0"}}
            do_execsql_test no_fk_change {CREATE TABLE extra(x)} {}
            finish_test
            """);
    }

    private static void Check(Durability mode, string body)
    {
        string script = "db eval {PRAGMA synchronous=" + mode.ToString().ToUpperInvariant() + "}\n" + body;
        var native = Run(script, "native");
        var managed = Run(script, "puma");
        Assert.That(managed.Select(Observation), Is.EqualTo(native.Select(Observation)));
    }
}
