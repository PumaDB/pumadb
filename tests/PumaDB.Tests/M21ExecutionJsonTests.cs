using System.Text;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M21ExecutionJsonTests
{
    private const string Fixture = "CREATE TABLE t(id INTEGER PRIMARY KEY,k,v COLLATE NOCASE);" +
        "INSERT INTO t VALUES(1,1,NULL),(2,1,2),(3,2,2.5),(4,2,'A'),(5,3,'a'),(6,3,x'61');";

    [TestCase(1024, 0), TestCase(1024, 2), TestCase(2097152, 0)]
    public void OwnedFramesSurviveCorrelatedJoinsWindowsAndSpill(long budget, int workers)
    {
        using var db = Database.Open(":memory:", new() { QueryMemoryBytes = budget });
        using var native = new NativeDatabase();
        db.Execute(Fixture); native.Execute(Fixture);
        db.Limits.Set(LimitCategory.WorkerThreads, workers);
        string[] queries = [
            "SELECT a.id,b.v,(SELECT max(c.id) FROM t c WHERE c.k=a.k AND c.id<=b.id) FROM t a LEFT JOIN t b ON b.k=a.k ORDER BY a.id,b.id",
            "SELECT a.id,b.id,b.v FROM t a FULL JOIN t b ON b.id=a.id+4 ORDER BY a.id,b.id",
            "SELECT a.id,b.id,c.v FROM t a JOIN t b ON b.k=a.k JOIN t c ON c.id=b.id ORDER BY c.v COLLATE NOCASE,a.id,b.id LIMIT 3 OFFSET 1",
            "SELECT id,v,row_number() OVER(PARTITION BY k ORDER BY v,id),sum(id) OVER(ORDER BY id ROWS 2 PRECEDING) FROM t ORDER BY v COLLATE NOCASE,id",
            "SELECT k,median(id),group_concat(v ORDER BY id DESC) FROM t GROUP BY k ORDER BY k",
            "SELECT DISTINCT v FROM t WHERE k IN(1,3) OR id=3 ORDER BY v",
            "SELECT id FROM t WHERE id<5 INTERSECT SELECT id FROM t WHERE id>2 ORDER BY id"
        ];
        foreach (string sql in queries)
        {
            var expected = native.Query(sql);
            Assert.That(expected.ResultCode, Is.Zero, sql);
            var retained = db.Query(sql);
            SqlEngineTests.AssertRows(expected.Rows, retained);
            // Reset and another consumer must not overwrite previously published cells.
            SqlEngineTests.AssertRows(expected.Rows, db.Query(sql));
            db.Query("SELECT json_array(hex(v)),id+1 FROM t ORDER BY id DESC");
            SqlEngineTests.AssertRows(expected.Rows, retained);
        }
    }

    [Test]
    public void FirstRowAndLateErrorKeepIndependentActiveFrames()
    {
        using var db = Database.Open(":memory:");
        db.Execute(Fixture);
        const string sql = "SELECT a.id,b.v,CASE WHEN a.id=6 THEN abs(-9223372036854775808) ELSE (SELECT max(id) FROM t WHERE k=a.k) END FROM t a LEFT JOIN t b ON b.id=a.id";
        using var first = db.Prepare(sql).Statement!;
        using var nested = db.Prepare("SELECT a.id,b.v FROM t a JOIN t b ON b.id=a.id ORDER BY a.id").Statement!;
        List<SqlValue[]> retained = [];
        for (int i = 1; i <= 5; i++)
        {
            Assert.That(first.Step(), Is.EqualTo(ResultCode.Row));
            retained.Add([first.CopyValue(0), first.CopyValue(1), first.CopyValue(2)]);
            Assert.That(nested.Step(), Is.EqualTo(ResultCode.Row));
            Assert.That(first.GetInt64(0), Is.EqualTo(i));
        }
        Assert.That(first.Step(), Is.EqualTo(ResultCode.Error));
        first.Reset(); nested.Reset();
        db.Execute("UPDATE t SET v='changed'");
        Assert.That(retained.Select(row => row[0].Integer), Is.EqualTo(new long[] { 1, 2, 3, 4, 5 }));
        Assert.That(retained[3][1].GetText(), Is.EqualTo("A"));
        Assert.That(first.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(first.GetText(1), Is.EqualTo("changed"));
    }

    [TestCase(1024), TestCase(2097152)]
    public void FourActiveSortsRetainOutputsAcrossOtherReadersReset(long budget)
    {
        using var db = Database.Open(":memory:", new() { QueryMemoryBytes = budget });
        using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,v);" +
            "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<160) " +
            "INSERT INTO t SELECT x,printf('%08d',x)||hex(zeroblob(256)) FROM n";
        db.Execute(setup); native.Execute(setup);
        db.Limits.Set(LimitCategory.WorkerThreads, 2);
        const string sql = "SELECT id,v FROM t ORDER BY v DESC,id";
        var expected = native.Query(sql).Rows;
        List<Statement> active = [];
        List<SqlValue[]> retained = [];
        try
        {
            for (int i = 0; i < 4; i++)
            {
                var statement = db.Prepare(sql).Statement!; active.Add(statement);
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
                retained.Add([statement.CopyValue(0), statement.CopyValue(1)]);
            }
            for (int i = 0; i < active.Count; i++)
            {
                List<SqlValue[]> rows = [retained[i]];
                while (active[i].Step() == ResultCode.Row) rows.Add([active[i].CopyValue(0), active[i].CopyValue(1)]);
                SqlEngineTests.AssertRows(expected, rows);
                if (budget == 1024) Assert.That(active[i].GetStatus(StatementStatus.SpillBytes), Is.GreaterThan(0));
                active[i].Reset();
            }
            db.Execute("UPDATE t SET v='changed'");
            foreach (var row in retained) SqlEngineTests.AssertRows(expected.Take(1).ToArray(), new[] { row });
        }
        finally { foreach (var statement in active) statement.Dispose(); }
    }

    [TestCase(TextEncoding.Utf8), TestCase(TextEncoding.Utf16LittleEndian), TestCase(TextEncoding.Utf16BigEndian)]
    public void VirtualRootsConvertOnceAndRetainUnicodeAndEscapedPathSemantics(TextEncoding encoding)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string document = "{\"é😀\":{\"a.b\":[1,{\"x\":2}],\"a\":3},\"é😀\":4}";
        foreach (string path in new[] { "$", "$.é😀", "$.é😀.\"a.b\"", "$.é😀.\"a.b\"[1]", "$.\"\\u00e9😀\"", "$.absent[bad]", "$.é😀[bad]" })
        foreach (string module in new[] { "json_each", "json_tree", "jsonb_each", "jsonb_tree" })
        {
            string sql = $"SELECT key,value,type,atom,fullkey,path,root FROM {module}(?1,?2)";
            var expected = native.Query(sql, NativeValue.From(document), NativeValue.From(path));
            var root = SqlValue.FromText(path).Reencode(encoding);
            if (expected.ResultCode == 0) SqlEngineTests.AssertRows(expected.Rows, db.Query(sql, SqlValue.FromText(document), root));
            else Assert.That((int)Assert.Throws<EngineException>(() => db.Query(sql, SqlValue.FromText(document), root))!.Code, Is.EqualTo(expected.ResultCode));
        }
    }

    [TestCase(1), TestCase(32), TestCase(256)]
    public void RenderingAndLookupKeepDuplicateLabelsValidationAndOwnedResults(int depth)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        string document = string.Concat(Enumerable.Repeat("{\"a\":", depth)) + "{\"\\u0078\":1,\"x\":2,\"q\":'é😀',\"n\":0x12}" + new string('}', depth);
        string path = "$" + string.Concat(Enumerable.Repeat(".a", depth)) + ".x";
        const string sql = "SELECT json(?1),json_extract(?1,?2),json_set(?1,?2,json('[3,4]')),json(jsonb(?1)),subtype(json(?1)),json_array(json(?1))";
        var expected = native.Query(sql, NativeValue.From(document), NativeValue.From(path));
        Assert.That(expected.ResultCode, Is.Zero);
        byte[] buffer = Encoding.UTF8.GetBytes(document);
        var retained = db.Query(sql, SqlValue.BorrowText(buffer), SqlValue.FromText(path));
        buffer.AsSpan().Fill((byte)' ');
        for (int i = 0; i < 32; i++) db.Query("SELECT json(?1)", SqlValue.FromText("{\"next\":" + i + "}"));
        SqlEngineTests.AssertRows(expected.Rows, retained);
        foreach (string malformed in new[] { document + " trailing", document[..^1] })
        {
            var error = native.Query("SELECT json_extract(?1,'$.missing')", NativeValue.From(malformed));
            Assert.That(error.ResultCode, Is.Not.Zero);
            Assert.That((int)Assert.Throws<EngineException>(() => db.Query("SELECT json_extract(?1,'$.missing')", SqlValue.FromText(malformed)))!.Code, Is.EqualTo(error.ResultCode));
        }
    }
}
