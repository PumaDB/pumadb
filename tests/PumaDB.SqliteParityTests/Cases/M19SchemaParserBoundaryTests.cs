extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19SchemaParserBoundaryTests
{
    [Test]
    public void DropColumnRevalidatesQuotedIndexNamesAndPreservesTheOriginalSchema(
        [Values("b", "\"b\"", "'b'", "\"a\"||\"b\"")] string expression,
        [Values(false, true)] bool transaction)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string setup = $"CREATE TABLE t(a,b,c);CREATE INDEX ix ON t({expression});INSERT INTO t VALUES(1,2,3)";
        db.Execute(setup); Execute(native, setup);
        if (transaction) { db.Execute("BEGIN"); Execute(native, "BEGIN"); }
        const string sql = "ALTER TABLE t DROP COLUMN b";
        Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var ns), Is.Zero);
        using (ns)
        using (var statement = db.Prepare(sql).Statement!)
        {
            Assert.That(SQLitePCL.raw.sqlite3_step(ns), Is.EqualTo(1));
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Error));
            Assert.That(db.LastError?.Message, Is.EqualTo(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string()));
        }
        Check(db, native, "SELECT name,sql FROM sqlite_schema ORDER BY name");
        Check(db, native, "SELECT * FROM t INDEXED BY ix");
        Check(db, native, "PRAGMA integrity_check");
        if (transaction) { db.Execute("COMMIT"); Execute(native, "COMMIT"); }
    }

    [Test]
    public void AttachedIndexRevalidationUsesItsOwningSchema(
        [Values("none", "main", "temp", "both")] string shadow,
        [Values("RENAME TO renamed", "RENAME COLUMN y TO renamed", "DROP COLUMN spare")] string operation)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        Both("ATTACH ':memory:' AS aux;CREATE TABLE aux.t(y,spare);CREATE INDEX aux.i ON t(y);INSERT INTO aux.t VALUES(7,8)");
        if (shadow is "main" or "both") Both("CREATE TABLE t(x)");
        if (shadow is "temp" or "both") Both("CREATE TEMP TABLE t(z)");
        string alter = "ALTER TABLE aux.t " + operation;
        if (shadow is "temp" or "both")
        {
            // build.c still recognizes a TEMP shadow during ALTER's parse.
            // Retain native's rejection rather than silently binding aux.t.
            var expected = Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(native, alter));
            var actual = Assert.Throws<EngineException>(() => db.Execute(alter));
            Assert.That(expected!.Message, Does.Contain(actual!.Message));
        }
        else Both(alter);
        const string sql = "SELECT name,tbl_name,sql FROM aux.sqlite_schema ORDER BY name";
        Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        Both("REINDEX aux.i");
        Assert.That(db.Query("PRAGMA aux.integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        void Both(string sql) { Execute(native, sql); db.Execute(sql); }
    }

    [TestCase("ALTER TABLE t RENAME TO renamed")]
    [TestCase("ALTER TABLE t RENAME COLUMN x TO renamed")]
    [TestCase("ALTER TABLE t DROP COLUMN x")]
    [TestCase("ALTER TABLE t ADD COLUMN z")]
    public void AlterPreservesTemporarySchemaVisibility(string sql)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = "CREATE TABLE t(x,y);INSERT INTO t VALUES(1,2)";
        db.Execute(setup); Execute(native, setup);
        Check();
        db.Execute(sql); Execute(native, sql);
        Check();
        void Check() => Compare.Rows(Query(native, "PRAGMA database_list"),
            db.Query("PRAGMA database_list").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
    }

    [Test]
    public void StoredCreateMustConsumeAllBytesAfterItsFinalSemicolon(
        [Values("t", "i", "v", "tr", "ft")] string name,
        [Values("", " ", ";", "; ", ";-- comment", ";SELECT 9", ";;", " -- comment")] string suffix)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        db.Defensive = false;
        const string setup = "CREATE TABLE t(é);CREATE INDEX i ON t(é);CREATE VIEW v AS SELECT é FROM t;" +
            "CREATE TRIGGER tr AFTER INSERT ON t BEGIN SELECT new.é;END;CREATE VIRTUAL TABLE ft USING fts5(x);" +
            "INSERT INTO t VALUES(7);PRAGMA writable_schema=ON";
        db.Execute(setup); Execute(native, setup);
        string change = "UPDATE sqlite_schema SET sql=sql||'" + suffix + "' WHERE name='" + name +
            "';PRAGMA schema_version=99;PRAGMA writable_schema=RESET";
        db.Execute(change); Execute(native, change);
        bool invalid = suffix.StartsWith(';') && suffix.Length > 1;
        if (invalid) PrepareError(db, native, "SELECT * FROM t", ResultCode.Corrupt, "malformed database schema (" + name + ")");
        else Check(db, native, "SELECT * FROM t");
        db.Execute("PRAGMA writable_schema=ON"); Execute(native, "PRAGMA writable_schema=ON");
        Check(db, native, "PRAGMA integrity_check");
    }

    [TestCase("UNIQUE", false)]
    [TestCase("UNIQUE", true)]
    [TestCase("PRIMARY KEY", false)]
    [TestCase("PRIMARY KEY", true)]
    [TestCase("INDEX", false)]
    public void IndexColumnLimitAppliesBeforeWithoutRowidDeduplication(string kind, bool withoutRowid)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = "CREATE TABLE anchor(x)";
        db.Execute(setup); Execute(native, setup);
        db.Limits.Set(LimitCategory.Column, 3); SQLitePCL.raw.sqlite3_limit(native.Handle!, 2, 3);
        string sql = kind == "INDEX" ? "CREATE INDEX i ON anchor(x,x,x,x)" :
            $"CREATE TABLE t(x,{kind}(x,x,x,x))" + (withoutRowid ? " WITHOUT ROWID" : "");
        PrepareError(db, native, sql, ResultCode.Error, "too many columns in index");
        db.Limits.Set(LimitCategory.Column, 2000); SQLitePCL.raw.sqlite3_limit(native.Handle!, 2, 2000);
        Check(db, native, "SELECT type,name,sql FROM sqlite_schema ORDER BY type,name");
    }

    [Test]
    public void IdentifierListsRejectCollationAndDirectionModifiers(
        [Values("COLLATE binary", "ASC", "DESC", "COLLATE nocase DESC")] string modifier,
        [Values("child", "parent", "cte")] string location)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string sql = location switch
        {
            "child" => $"CREATE TABLE t(x,y,FOREIGN KEY(x {modifier}) REFERENCES t(y))",
            "parent" => $"CREATE TABLE t(x,y,FOREIGN KEY(y) REFERENCES t(x {modifier}))",
            _ => $"WITH RECURSIVE c(x {modifier}) AS(VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<5) SELECT x FROM c"
        };
        PrepareError(db, native, sql, ResultCode.Error, "syntax error after column name \"x\"");
    }

    [Test]
    public void SchemaLimitCountsTheSchemaTableAndRollsBackFailedCreate()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        db.Limits.Set(LimitCategory.Schema, 5); SQLitePCL.raw.sqlite3_limit(native.Handle!, 13, 5);
        const string setup = "CREATE TABLE t(a,b,c UNIQUE);CREATE INDEX i ON t(a);CREATE VIEW v AS SELECT a+b AS x FROM t";
        db.Execute(setup); Execute(native, setup);
        const string create = "CREATE TRIGGER tr AFTER INSERT ON t BEGIN SELECT true; END";
        Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, create, out var ns), Is.Zero);
        using (ns)
        using (var statement = db.Prepare(create).Statement!)
        {
            Assert.That(SQLitePCL.raw.sqlite3_step(ns), Is.EqualTo(4));
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Abort));
            Assert.That(db.LastError?.Message, Is.EqualTo("too many schema objects"));
            Assert.That(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string(), Is.EqualTo(db.LastError?.Message));
        }
        db.Limits.Set(LimitCategory.Schema, 100); SQLitePCL.raw.sqlite3_limit(native.Handle!, 13, 100);
        Check(db, native, "SELECT type,name,sql FROM sqlite_schema ORDER BY type,name");
        Assert.That(db.Query("SELECT count(*) FROM sqlite_schema WHERE name='tr'")[0][0].Integer, Is.Zero);
        db.Execute(create); Execute(native, create);
        Check(db, native, "SELECT type,name,sql FROM sqlite_schema ORDER BY type,name");
    }

    [Test]
    public void SchemaLimitIncludesImplicitWithoutRowidPrimaryKeys(
        [Values("CREATE TABLE t(x)", "CREATE TABLE t(x PRIMARY KEY)", "CREATE TABLE t(x PRIMARY KEY) WITHOUT ROWID")] string create,
        [Values(2, 3, 4, 5)] int limit)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        db.Limits.Set(LimitCategory.Schema, limit); SQLitePCL.raw.sqlite3_limit(native.Handle!, 13, limit);
        bool primary = create.Contains("PRIMARY KEY", StringComparison.Ordinal);
        int objects = primary ? 3 : 2;
        foreach (string sql in new[] { create, "CREATE VIEW v AS SELECT x FROM t", "CREATE INDEX ti ON t(x)" })
        {
            bool missing = sql.StartsWith("CREATE INDEX", StringComparison.Ordinal) && primary && limit == 2;
            int prepare = SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var ns);
            using (ns)
            {
                Assert.That(prepare, Is.EqualTo(missing ? 1 : 0));
                var result = db.Prepare(sql); using var statement = result.Statement;
                Assert.That((int)result.Code, Is.EqualTo(prepare), db.LastError?.Message);
                if (missing) Assert.That(db.LastError?.Message, Is.EqualTo(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string()));
                else
                {
                    bool overflow = objects > limit;
                    int step = SQLitePCL.raw.sqlite3_step(ns);
                    Assert.That(step, Is.EqualTo(overflow ? 4 : 101));
                    Assert.That((int)statement!.Step(), Is.EqualTo(step), db.LastError?.Message);
                    if (overflow) Assert.That(db.LastError?.Message, Is.EqualTo("too many schema objects"));
                    if (sql == create && overflow) objects = 2;
                    else if (!overflow) objects++;
                }
            }
        }
        Check(db, native, "SELECT type,name,sql FROM sqlite_schema ORDER BY type,name");
    }

    private static void PrepareError(Database db, NativeConnection native, string sql, ResultCode code, string message)
    {
        Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var ns), Is.EqualTo((int)code));
        ns?.Dispose();
        Assert.That(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string(), Is.EqualTo(message));
        var result = db.Prepare(sql); using var statement = result.Statement;
        Assert.That(result.Code, Is.EqualTo(code), db.LastError?.Message);
        Assert.That(db.LastError?.Message, Is.EqualTo(message));
    }

    private static void Check(Database db, NativeConnection native, string sql)
    {
        using var statement = db.Prepare(sql).Statement!;
        Compare.Rows(Query(native, sql), Read(statement), "ordered");
    }
}
