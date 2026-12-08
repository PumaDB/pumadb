using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M19VacuumInterruptTests
{
    private const string Setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,a TEXT UNIQUE,b BLOB);" +
        "CREATE INDEX ib ON t(b DESC);CREATE TABLE w(k INTEGER,v TEXT,PRIMARY KEY(v DESC,k)) WITHOUT ROWID;" +
        "WITH c(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<16) " +
        "INSERT INTO t SELECT x,printf('key-%03d',x),CAST(printf('%01800d',x) AS BLOB) FROM c;" +
        "INSERT INTO w SELECT id,a FROM t;DELETE FROM t WHERE id%3=0;PRAGMA user_version=87";
    private static readonly string[] Queries = ["SELECT * FROM t ORDER BY id", "SELECT * FROM w ORDER BY k",
        "SELECT type,name,tbl_name,sql FROM sqlite_schema ORDER BY name", "PRAGMA user_version", "PRAGMA integrity_check"];

    [TestCase(Durability.Normal, false, false), TestCase(Durability.Full, false, false)]
    [TestCase(Durability.Normal, true, false), TestCase(Durability.Full, true, false)]
    [TestCase(Durability.Normal, false, true), TestCase(Durability.Full, false, true)]
    [TestCase(Durability.Normal, true, true), TestCase(Durability.Full, true, true)]
    public void EveryVacuumProgressPositionRetainsTablesIndexesAndSchema(Durability durability, bool into, bool explicitInterrupt)
    {
        using var native = new NativeDatabase();
        native.Execute(Setup);
        var expected = Queries.Select(q => native.Query(q).Rows).ToArray();
        string sql = into ? "VACUUM INTO '/output'" : "VACUUM";
        if (explicitInterrupt)
        {
            // vdbe_return can call progress after the last interrupt check.
            // An Interrupt call there may arrive too late; a nonzero progress
            // return still aborts. Check that actual native boundary separately.
            string nativeSql = into ? "VACUUM INTO ':memory:'" : "VACUUM";
            int nativeTotal = 0;
            using (var measured = new NativeDatabase())
            {
                measured.Execute(Setup);
                Assert.That(measured.QueryWithProgress(nativeSql, 1, () => { nativeTotal++; return 0; }).ResultCode, Is.Zero);
            }
            using var tail = new NativeDatabase();
            tail.Execute(Setup);
            int nativeVisited = 0;
            var finished = tail.QueryWithProgress(nativeSql, 1, () =>
            {
                if (++nativeVisited == nativeTotal) tail.Interrupt();
                return 0;
            });
            Assert.That(nativeVisited, Is.EqualTo(nativeTotal));
            Assert.That(finished.ResultCode, Is.Zero);
        }
        Database Fixture()
        {
            var fs = new MemoryVfs();
            var db = Database.Open("/source", new() { Vfs = fs, Storage = new()
            { PageSize = 512, Durability = durability, AutoCheckpointPages = 0, CheckpointOnClose = false } });
            db.Execute(Setup);
            return db;
        }
        int total = 0;
        using (var trace = Fixture())
        {
            trace.SetProgressHandler(1, () => { total++; return false; });
            trace.Execute(sql);
            trace.SetProgressHandler(0, null);
        }
        Assert.That(total, Is.GreaterThan(50), "Progress must visit the retained table/index records during VACUUM");
        for (int point = 1; point <= total; point++)
        {
            using var db = Fixture();
            int visited = 0;
            db.SetProgressHandler(1, () =>
            {
                if (++visited != point) return false;
                if (explicitInterrupt) { db.Interrupt(); return false; }
                return true;
            });
            var result = db.TryExecute(sql);
            db.SetProgressHandler(0, null);
            Assert.That(visited, Is.GreaterThanOrEqualTo(point));
            bool completed = explicitInterrupt && point == total;
            Assert.That(result, Is.EqualTo(completed ? ResultCode.Ok : ResultCode.Interrupt), $"Cancellation position {point}/{total}");
            if (!completed) Assert.That(db.LastError?.Message, Is.EqualTo("interrupted"));
            Assert.That(db.AutoCommit, Is.True);
            for (int i = 0; i < Queries.Length; i++) SqlEngineTests.AssertRows(expected[i], db.Query(Queries[i]));
            // A failed rebuild must leave a usable writer and index catalog.
            db.Execute("INSERT INTO t VALUES(99,'after-cancel',X'00');DELETE FROM t WHERE id=99");
            Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        }
        TestContext.WriteLine($"{durability}, INTO={into}, Interrupt={explicitInterrupt}: all {total} progress positions");
    }
}
