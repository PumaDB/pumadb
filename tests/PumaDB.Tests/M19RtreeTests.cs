using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class M19RtreeTests
{
    [TestCase("Qcircle", "qcircle")]
    [TestCase("QÜRY", "qÜry")]
    public void QueryCallbackFunctionNamesFoldOnlyAscii(string name, string expected)
    {
        using var db = Database.Open(":memory:");
        using var registration = db.RegisterRtreeQuery(name, (context, _) => context.Within = RtreeWithin.Fully);
        Assert.That(db.Query("PRAGMA function_list").Where(row => row[1].Integer == 0)
            .Select(row => row[0].GetText()), Does.Contain(expected));
        db.Execute("CREATE VIRTUAL TABLE r USING rtree(id,x0,x1); INSERT INTO r VALUES(1,2,3)");
        Assert.That(db.Query("SELECT id FROM r WHERE id MATCH " + name + "()")[0][0].Integer, Is.EqualTo(1));
    }

    [TestCase("1234 1", 1234)]
    [TestCase("3", 100)]
    [TestCase("invalid", 100)]
    [TestCase("-20", 100)]
    [TestCase("9223372036854775807 1", long.MaxValue)]
    public void RtreeStatisticsUseRawFirstValueAndKeepTheAuthorizedSqlFallback(string stat, long expected)
    {
        string path = Path.Combine(Path.GetTempPath(), "m19-rtree-stat-" + Guid.NewGuid() + ".db");
        try
        {
            using (var native = new NativeDatabase(path))
            {
                native.Execute("PRAGMA journal_mode=WAL; CREATE VIRTUAL TABLE r USING rtree(id,x0,x1); INSERT INTO r VALUES(1,2,3); ANALYZE");
                Assert.That(native.Query("UPDATE sqlite_stat1 SET stat=?1 WHERE tbl='r_rowid'", NativeValue.From(stat)).ResultCode, Is.Zero);
            }
            foreach (bool authorize in new[] { false, true })
            {
                bool sawStatistics = false;
                using var db = Database.Open(path, new()
                {
                    Authorizer = authorize ? request =>
                    {
                        sawStatistics |= request.Object == "sqlite_stat1";
                        return AuthorizationResult.Allow;
                    } : null
                });
                lock (db.Gate)
                {
                    var table = db.ResolveTable(new("main", "r")).Virtual!.Table;
                    var info = new VirtualIndexInfo([], [], 0, 0);
                    table.BestIndex(info);
                    Assert.That(info.EstimatedRows, Is.EqualTo(expected));
                    Assert.That(info.EstimatedCost, Is.EqualTo(expected * 6.0));
                    Assert.That(sawStatistics, Is.EqualTo(authorize));
                    Assert.That(db.Query("SELECT id FROM r")[0][0].Integer, Is.EqualTo(1));
                }
            }
            using var denied = Database.Open(path, new()
            {
                Authorizer = request => request.Object == "sqlite_stat1" ? AuthorizationResult.Deny : AuthorizationResult.Allow
            });
            Assert.That(denied.Prepare("SELECT * FROM r").Code, Is.EqualTo(ResultCode.Authorization));
        }
        finally
        {
            foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix);
        }
    }

    [TestCase("a", ResultCode.Ok)]
    [TestCase("a,b", ResultCode.Ok)]
    [TestCase("a,b,c", ResultCode.Error)]
    [TestCase("a,b,c,d,e", ResultCode.Error)]
    public void CheckingAnOrdinaryTablePreservesNativeErrorAndDdlAtomicity(string columns, ResultCode expected)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase(":memory:");
        string setup = $"CREATE TABLE t({columns})";
        db.Execute(setup);
        native.Execute(setup);
        const string sql = "CREATE TABLE result AS SELECT rtreecheck('t') AS diagnostic";
        Assert.That(db.TryExecute(sql), Is.EqualTo(expected));
        if (expected == ResultCode.Ok)
        {
            native.Execute(sql);
            BuiltinFunctionTests.AssertRows(native.Query("SELECT * FROM result").Rows, db.Query("SELECT * FROM result"));
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => native.Execute(sql));
            Assert.That(db.Query("SELECT name FROM sqlite_schema WHERE name='result'"), Is.Empty);
        }
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void SuppressedShadowPublicationRollsBackTheEntireSplit(Durability durability)
    {
        using var db = Database.Open(":memory:", new() { Storage = new() { Durability = durability } });
        db.Execute("""
            CREATE VIRTUAL TABLE r USING rtree(id,x0,x1,y0,y1);
            WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<51)
            INSERT INTO r SELECT i,i,i+1,i,i+1 FROM n;
            CREATE TRIGGER suppressed BEFORE INSERT ON r_node BEGIN SELECT raise(IGNORE); END;
            """);
        Assert.That(db.TryExecute("INSERT INTO r VALUES(1000,0,1,0,1)"), Is.EqualTo(ResultCode.CorruptVtab));
        Assert.That(db.Query("SELECT count(*) FROM r")[0][0].Integer, Is.EqualTo(51));
        Assert.That(db.Query("SELECT rtreecheck('r')")[0][0].GetText(), Is.EqualTo("ok"));
        db.Execute("DROP TRIGGER suppressed; INSERT INTO r VALUES(1000,0,1,0,1)");
        Assert.That(db.Query("SELECT count(*) FROM r")[0][0].Integer, Is.EqualTo(52));
    }

    [TestCase("rowid,x0,x1", ResultCode.Abort, 2)]
    [TestCase("x0", ResultCode.Abort, 2)]
    [TestCase("'constant'", ResultCode.Done, 3)]
    public void ActiveCursorChecksColumnsAgainstRestoredShadowImages(string projection, ResultCode terminal, int rows)
    {
        using var db = Database.Open(":memory:");
        db.Execute("""
            CREATE VIRTUAL TABLE r USING rtree(id,x0,x1);
            INSERT INTO r VALUES(1,1,1),(2,2,2);
            CREATE TABLE saved AS SELECT * FROM r_node;
            INSERT INTO r VALUES(3,3,3);
            """);
        using var query = db.Prepare("SELECT " + projection + " FROM r").Statement!;
        Assert.That(query.Step(), Is.EqualTo(ResultCode.Row));
        // Direct shadow repair is deliberately allowed here. A constant-only
        // query does not access stale columns and retains SQLite's continuation.
        db.Execute("DELETE FROM r_node; INSERT INTO r_node SELECT * FROM saved; DELETE FROM r_rowid WHERE rowid=3");
        int seen = 1;
        ResultCode code;
        while ((code = query.Step()) == ResultCode.Row) seen++;
        Assert.That(code, Is.EqualTo(terminal));
        Assert.That(seen, Is.EqualTo(rows));
        Assert.That(db.Query("SELECT rtreecheck('r')")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [Test]
    public void BroadLimitOneVisitsOneChildPerLevelAndReleasesQueryState()
    {
        using var db = Database.Open(":memory:");
        db.Execute("""
            CREATE VIRTUAL TABLE r USING rtree(id,x0,x1);
            WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<1500)
            INSERT INTO r SELECT i,i,i+1 FROM n;
            """);
        int visited = 0, released = 0, maximum = 0;
        using var registration = db.RegisterRtreeQuery("all_rows", (context, coordinates) =>
        {
            if (context.QueryData is null)
            {
                context.QueryData = new object();
                context.DestroyQueryData = _ => released++;
            }
            visited++;
            maximum = context.MaximumLevel;
            Assert.That(context.QueuedByLevel[context.Level + 1], Is.Positive);
            context.Score = 0;
            context.Within = RtreeWithin.Fully;
        });
        Assert.That(db.Query("SELECT id FROM r WHERE id MATCH all_rows() LIMIT 1"), Has.Count.EqualTo(1));
        Assert.That(visited, Is.EqualTo(maximum));
        Assert.That(released, Is.EqualTo(1));
        visited = 0;
        Assert.That(db.Query("SELECT id FROM r WHERE id MATCH all_rows() LIMIT 1"), Has.Count.EqualTo(1));
        Assert.That(visited, Is.EqualTo(maximum));
        Assert.That(released, Is.EqualTo(2));
    }

    [TestCase("rtree")]
    [TestCase("rtree_i32")]
    public void SpatialBetweenCommutesBoundsWithoutOmittingTheOtherPredicate(string module)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase(":memory:");
        string setup = $"""
            CREATE TABLE points(x,y);
            INSERT INTO points VALUES(5,10),(NULL,10),(5,NULL),(7,14);
            CREATE VIRTUAL TABLE r USING {module}(id,x0,x1,y0,y1);
            INSERT INTO r VALUES(1,2,7,12,14),(2,2,7,8,12),(3,7,11,8,12),(4,5,5,10,10);
            """;
        db.Execute(setup);
        native.Execute(setup);
        foreach (string predicate in new[]
        {
            "x BETWEEN x0 AND x1 AND y BETWEEN y0 AND y1",
            "x BETWEEN x0 AND 6 AND y BETWEEN 9 AND y1",
            "x BETWEEN x0 AND NULL",
            "x0 BETWEEN x AND 8 AND y0 BETWEEN 7 AND y"
        })
        {
            string sql = "SELECT x,y,id FROM points CROSS JOIN r WHERE " + predicate + " ORDER BY x,y,id";
            BuiltinFunctionTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
        }
        string plan = string.Join(' ', db.Query("EXPLAIN QUERY PLAN SELECT id FROM points CROSS JOIN r WHERE x BETWEEN x0 AND x1 AND y BETWEEN y0 AND y1")
            .Select(row => row[3].GetText()));
        Assert.That(plan, Does.Contain("1:4").And.Contain("2:2").And.Contain("3:4").And.Contain("4:2"));
    }
}
