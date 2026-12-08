extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19TableBoundaryTests
{
    [TestCase("max(1)", "max")]
    [TestCase("avg(1)", "avg")]
    [TestCase("count(1)", "count")]
    [TestCase("count(*)", "count")]
    [TestCase("string_agg(1,',')", "string_agg")]
    [TestCase("missing(1)", "missing")]
    [TestCase("abs(1,2)", "abs")]
    public void DefaultFunctionsAreResolvedOnlyWhenUsed(string expression, string function)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        string create = $"CREATE TABLE t(x DEFAULT({expression}),y)";
        Execute(native, create);
        db.Execute(create);
        const string insert = "INSERT INTO t(x,y) VALUES(7,2)";
        Execute(native, insert);
        db.Execute(insert);
        foreach (string sql in new[] { "INSERT INTO t(y) VALUES(3)", "INSERT INTO t DEFAULT VALUES" })
            PrepareError(db, native, sql, "unknown function: " + function + "()");

        // Neither updating a different column nor supplying x needs its default.
        foreach (string sql in new[] { "UPDATE t SET y=4", "UPDATE t SET x=9" })
        {
            Execute(native, sql);
            db.Execute(sql);
        }
        using var rows = db.Prepare("SELECT rowid,x,y FROM t").Statement!;
        Compare.Rows(Query(native, "SELECT rowid,x,y FROM t"), Read(rows), "ordered");
    }

    [Test]
    public void DefaultCallbackCanBeRegisteredAfterCreatingTheTable()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        const string create = "CREATE TABLE t(x DEFAULT(later(3)))";
        Execute(native, create);
        db.Execute(create);
        int managedCalls = 0, nativeCalls = 0;
        using var registration = db.RegisterScalar("later", 1, (context, args) =>
        {
            managedCalls++;
            context.SetResult(PumaDB.Values.SqlValue.FromInteger(args[0].Integer + 4));
        });
        native.CreateFunction("later", (long value) => { nativeCalls++; return value + 4; });
        const string insert = "INSERT INTO t DEFAULT VALUES";
        db.Execute(insert);
        Execute(native, insert);
        using var rows = db.Prepare("SELECT x FROM t").Statement!;
        Compare.Rows(Query(native, "SELECT x FROM t"), Read(rows), "ordered");
        Assert.That(managedCalls, Is.EqualTo(1));
        Assert.That(nativeCalls, Is.EqualTo(1));
    }

    [TestCase("DEFERRABLE INITIALLY DEFERRED", true)]
    [TestCase("NOT DEFERRABLE INITIALLY DEFERRED", false)]
    [TestCase("DEFERRABLE INITIALLY DEFERRED NOT DEFERRABLE", false)]
    [TestCase("DEFERRABLE INITIALLY DEFERRED DEFERRABLE", false)]
    public void StandaloneDeferralUpdatesTheLastForeignKey(string clause, bool deferred)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        string setup = "PRAGMA foreign_keys=ON;CREATE TABLE parent(k PRIMARY KEY);" +
            $"CREATE TABLE child(k REFERENCES parent(k),v NOT NULL {clause});BEGIN";
        Execute(native, setup);
        db.Execute(setup);
        const string insert = "INSERT INTO child VALUES(42,1)";
        int nativeCode = NativeStep(native, insert);
        using var statement = db.Prepare(insert).Statement!;
        Assert.That(nativeCode & 255, Is.EqualTo(deferred ? 101 : 19));
        Assert.That((int)statement.Step() & 255, Is.EqualTo(nativeCode & 255));
        statement.Reset();
        // Supply the parent before committing a deferred violation.
        Execute(native, "INSERT INTO parent VALUES(42);COMMIT");
        db.Execute("INSERT INTO parent VALUES(42);COMMIT");
        using var rows = db.Prepare("SELECT * FROM child").Statement!;
        Compare.Rows(Query(native, "SELECT * FROM child"), Read(rows), "ordered");
    }

    [TestCase("SELECT x FROM main.input", "aux")]
    [TestCase("SELECT x FROM aux.input", "main")]
    public void ActiveReaderPreventsDroppingRootsInAnotherSchema(string read, string target)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        const string setup = "ATTACH ':memory:' AS aux;CREATE TABLE main.input(x);" +
            "CREATE TABLE aux.input(x);INSERT INTO main.input VALUES(1),(2);INSERT INTO aux.input VALUES(1),(2)";
        db.Execute(setup);
        Execute(native, setup);
        using var reader = db.Prepare(read).Statement!;
        Assert.That(reader.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, read, out var nativeReader), Is.Zero);
        using (nativeReader)
        {
            Assert.That(SQLitePCL.raw.sqlite3_step(nativeReader), Is.EqualTo(100));
            string create = $"CREATE TABLE {target}.new_table(x)";
            Execute(native, create);
            db.Execute(create);
            foreach (string drop in new[] { $"DROP TABLE {target}.input", $"DROP TABLE {target}.new_table" })
            {
                Assert.That(NativeStep(native, drop) & 255, Is.EqualTo(6));
                using var statement = db.Prepare(drop).Statement!;
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.Locked));
            }
        }
        reader.Reset();
        string select = $"SELECT * FROM {target}.input";
        using (var rows = db.Prepare(select).Statement!)
            Compare.Rows(Query(native, select), Read(rows), "ordered");
        string cleanup = $"DROP TABLE {target}.input;DROP TABLE {target}.new_table";
        Execute(native, cleanup);
        db.Execute(cleanup);
    }

    [TestCase("abs(1) FILTER(WHERE 1)")]
    [TestCase("max(1) OVER()")]
    [TestCase("RAISE(IGNORE)")]
    [TestCase("\"TRUE\"")]
    [TestCase("?1")]
    [TestCase("(SELECT 1)")]
    [TestCase("abs(1 ORDER BY unknown)")]
    [TestCase("abs(unknown) IN()")]
    public void DefaultSyntaxMustBeConstantEvenWhenFunctionsAreUnresolved(string expression)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        PrepareError(db, native, $"CREATE TABLE t(x DEFAULT({expression}))", "default value of column [x] is not constant");
    }

    [TestCase("unknown IN()", 0L)]
    [TestCase("(missing(1) IN())+3", 3L)]
    [TestCase("abs(DISTINCT -7)", 7L)]
    [TestCase("abs(-7 ORDER BY 2)", 7L)]
    [TestCase("TRUE", 1L)]
    public void DefaultsRetainNativeConstantFoldingAndScalarModifiers(string expression, long expected)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        string setup = $"CREATE TABLE t(x DEFAULT({expression}));INSERT INTO t DEFAULT VALUES";
        Execute(native, setup);
        db.Execute(setup);
        var rows = Query(native, "SELECT x FROM t");
        Assert.That(rows[0][0].ToValue(), Is.EqualTo(expected));
        using var statement = db.Prepare("SELECT x FROM t").Statement!;
        Compare.Rows(rows, Read(statement), "ordered");
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ReplaceChecksCompileOnlyDefaultsOfAffectedNotNullColumns(bool replace)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        string setup = "CREATE TABLE t(x NOT NULL " + (replace ? "ON CONFLICT REPLACE " : "") +
            "DEFAULT(missing(1)),y);INSERT OR IGNORE INTO t(x,y) VALUES(7,2)";
        Execute(native, setup);
        db.Execute(setup);
        foreach (var (sql, fails) in new[]
        {
            ("INSERT INTO t(x,y) VALUES(7,2)", replace),
            ("INSERT OR IGNORE INTO t(x,y) VALUES(7,2)", false),
            ("INSERT OR REPLACE INTO t(x,y) VALUES(7,2)", true),
            ("UPDATE t SET y=4", false),
            ("UPDATE t SET x=9", replace),
            ("UPDATE OR REPLACE t SET x=9", true)
        })
        {
            if (fails) PrepareError(db, native, sql, "unknown function: missing()");
            else { Execute(native, sql); db.Execute(sql); }
        }
        using var statement = db.Prepare("SELECT * FROM t ORDER BY rowid").Statement!;
        Compare.Rows(Query(native, "SELECT * FROM t ORDER BY rowid"), Read(statement), "ordered");
    }

    [TestCase("main", "main")]
    [TestCase("temp", "temp")]
    [TestCase("aux", "aux")]
    [TestCase("aux", "main")]
    public void CtasSeesItsPendingSchemaRowOnlyInTheDestination(string destination, string source)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        const string setup = "ATTACH ':memory:' AS aux;CREATE TABLE main.seed(x);" +
            "CREATE TABLE temp.seed(x);CREATE TABLE aux.seed(x)";
        Execute(native, setup);
        db.Execute(setup);
        string create = $"CREATE TABLE {destination}.copied AS SELECT rowid AS schema_rowid,type,name,tbl_name,rootpage,sql FROM {source}.sqlite_schema";
        Execute(native, create);
        db.Execute(create);
        string select = $"SELECT * FROM {destination}.copied ORDER BY schema_rowid";
        var expected = Query(native, select);
        Assert.That(expected.Length, Is.EqualTo(destination == source ? 2 : 1));
        using var statement = db.Prepare(select).Statement!;
        Compare.Rows(expected, Read(statement), "ordered");
        Assert.That(db.Query($"SELECT count(*) FROM {destination}.sqlite_schema WHERE name IS NULL")[0][0].Integer, Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void FailingCtasRollsBackItsRootAndSchemaPlaceholder(bool transaction)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        string setup = "CREATE TABLE seed(x);INSERT INTO seed VALUES(1)" + (transaction ? ";BEGIN;INSERT INTO seed VALUES(2)" : "");
        Execute(native, setup);
        db.Execute(setup);
        const string create = "CREATE TABLE broken AS SELECT abs(-9223372036854775808) FROM sqlite_schema";
        Assert.That(NativeStep(native, create) & 255, Is.EqualTo(1));
        Assert.That(db.TryExecute(create), Is.EqualTo(ResultCode.Error));
        foreach (string sql in new[] { "SELECT name FROM sqlite_schema ORDER BY rowid", "SELECT * FROM seed", "PRAGMA integrity_check" })
        {
            using var statement = db.Prepare(sql).Statement!;
            Compare.Rows(Query(native, sql), Read(statement), "ordered");
        }
        if (transaction) { Execute(native, "COMMIT"); db.Execute("COMMIT"); }
        Execute(native, "CREATE TABLE broken AS SELECT * FROM seed");
        db.Execute("CREATE TABLE broken AS SELECT * FROM seed");
    }

    [TestCase(1, "1+2", true)]
    [TestCase(2, "1+2", false)]
    [TestCase(2, "(1+2)+3", true)]
    [TestCase(3, "(1+2)+3", false)]
    public void DefaultSyntaxHonorsTheExpressionLimit(int limit, string expression, bool fails)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        db.Limits.Set(LimitCategory.ExpressionDepth, limit);
        SQLitePCL.raw.sqlite3_limit(native.Handle!, 3, limit);
        string sql = $"CREATE TABLE t(x DEFAULT({expression}))";
        int nativeCode = SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var nativeStatement);
        using (nativeStatement)
        {
            Assert.That(nativeCode, Is.EqualTo(fails ? 1 : 0));
            var prepared = db.Prepare(sql);
            using var statement = prepared.Statement;
            Assert.That((int)prepared.Code, Is.EqualTo(nativeCode));
            if (fails) Assert.That(db.LastError?.Message, Is.EqualTo(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string()));
        }
    }

    [Test]
    public void UnknownDefaultFunctionsStillHonorTheArgumentLimit()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        db.Limits.Set(LimitCategory.FunctionArguments, 2);
        SQLitePCL.raw.sqlite3_limit(native.Handle!, 6, 2);
        PrepareError(db, native, "CREATE TABLE t(x DEFAULT(missing(1,2,3)))", "too many arguments on function missing");
    }

    private static int NativeStep(NativeConnection native, string sql)
    {
        Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var statement), Is.Zero, sql);
        using (statement) return SQLitePCL.raw.sqlite3_step(statement);
    }

    private static void PrepareError(Database db, NativeConnection native, string sql, string error)
    {
        int code = SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var nativeStatement);
        using (nativeStatement)
        {
            Assert.That(code, Is.EqualTo(1), sql);
            Assert.That(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string(), Is.EqualTo(error));
        }
        var result = db.Prepare(sql);
        using var statement = result.Statement;
        Assert.That(result.Code, Is.EqualTo(ResultCode.Error), sql);
        Assert.That(db.LastError?.Message, Is.EqualTo(error));
    }
}
