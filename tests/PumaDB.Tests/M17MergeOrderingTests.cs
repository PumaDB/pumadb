using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class M17MergeOrderingTests
{
    [TestCase("full", false)] [TestCase("full", true)]
    [TestCase("column", false)] [TestCase("column", true)]
    [TestCase("none", false)] [TestCase("none", true)]
    public void WinningRunsPreserveTermBoundariesDuplicatesAndReopenedMerges(string detail, bool partial)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-m17-merge-order-" + Guid.NewGuid() + ".db");
        string prefix = new('a', 96);
        try
        {
            using var native = new NativeDatabase(path);
            native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,b,detail=" + detail + ");" +
                "INSERT INTO f(f,rank) VALUES('automerge',0),('crisismerge',1000),('pgsz',64)");
            for (int batch = 0; batch < 12; batch++)
            {
                native.Execute("BEGIN");
                for (int i = 0; i < 48; i++)
                {
                    // Disjoint runs plus IDs replaced in every newer segment.
                    // Long common prefixes and rowless leaves exercise term
                    // identity independently of the current leaf position.
                    long id = i < 40 ? batch * 40 + i - 200 : i - 40 - 200;
                    string token = prefix + (batch % 2 == 0 ? "left" : "right");
                    native.Execute($"INSERT OR REPLACE INTO f(rowid,a,b) VALUES({id},'common {token} group{(id % 7 + 7) % 7}','tail common')");
                }
                native.Execute("COMMIT");
            }
            native.Execute($"INSERT INTO f(rowid,a,b) VALUES({long.MinValue},'common edge','tail'),({long.MaxValue},'common edge','tail');" +
                "DELETE FROM f WHERE rowid%13=0;UPDATE f SET a='replacement common' WHERE rowid%17=0");
            string[] queries = (from term in new[] { "common", "edge", "group3", prefix + "left", prefix + "right", "replacement OR tail" }
                                from order in new[] { "ASC", "DESC" }
                                select $"SELECT rowid FROM f WHERE f MATCH '{term}' ORDER BY rowid {order}").ToArray();
            var expected = queries.Select(q => native.Query(q).Rows).ToArray();
            using (var db = Database.Open(path))
            {
                db.Execute(partial ? "INSERT INTO f(f,rank) VALUES('merge',-1)" : "INSERT INTO f(f) VALUES('optimize')");
                Check(db);
            }
            using (var db = Database.Open(path))
            {
                db.Execute("INSERT INTO f(f) VALUES('optimize')");
                Check(db);
            }
            void Check(Database db)
            {
                native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
                db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
                for (int i = 0; i < queries.Length; i++)
                {
                    BuiltinFunctionTests.AssertRows(expected[i], db.Query(queries[i]));
                    BuiltinFunctionTests.AssertRows(native.Query(queries[i]).Rows, db.Query(queries[i]));
                }
            }
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }
}
