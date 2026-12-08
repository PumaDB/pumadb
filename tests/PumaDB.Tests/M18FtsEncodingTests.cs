using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class M18FtsEncodingTests
{
    [TestCase("fts4(a,b,prefix='2,3',order=ASC)")]
    [TestCase("fts4(a,b,prefix='2,3',order=DESC)")]
    [TestCase("fts5(a,b,prefix='2 3')")]
    [TestCase("fts5(a,b,prefix='2 3',detail=column)")]
    [TestCase("fts5(a,b,prefix='2 3',detail=none)")]
    public void ReusedEncodingScratchPreservesTermsAfterLargeDoclistsAndRollback(string definition)
    {
        using var db = Database.Open(":memory:");
        using var oracle = new NativeDatabase();
        bool fts5 = definition.StartsWith("fts5", StringComparison.Ordinal);
        void Both(string sql)
        {
            db.Execute(sql);
            oracle.Execute(sql);
        }

        Both("CREATE VIRTUAL TABLE f USING " + definition);
        Both(fts5 ? "INSERT INTO f(f,rank) VALUES('automerge',0)" : "INSERT INTO f(f) VALUES('automerge=0')");
        if (fts5) Both("INSERT INTO f(f,rank) VALUES('pgsz',128)");
        const string insertSql = "INSERT INTO f(rowid,a,b) VALUES(?1,?2,?3)";
        using (var insert = db.Prepare(insertSql).Statement!)
        {
            // A large first term followed by many tiny suffix-compressed terms
            // exercises shrinking scratch, leaf splits, and multi-byte deltas.
            string vocabulary = string.Join(' ', Enumerable.Range(0, 240).Select(i => "term" + i.ToString("D4")));
            long[] ids = [long.MinValue, -129, 0, 127, 128, 16384, long.MaxValue];
            for (int i = 0; i < ids.Length; i++)
            {
                string a = string.Join(' ', Enumerable.Repeat("alpha", i == 0 ? 7000 : 1)) + " " + vocabulary;
                string b = i % 2 == 0 ? "alpha zulu" : "zulu";
                insert.Bind(1, ids[i]);
                insert.BindValue(2, SqlValue.FromText(a));
                insert.BindValue(3, SqlValue.FromText(b));
                Assert.That(insert.Step(), Is.EqualTo(ResultCode.Done));
                insert.Reset();
                Assert.That(oracle.Query(insertSql, NativeValue.From(ids[i]), NativeValue.From(a), NativeValue.From(b)).ResultCode, Is.Zero);
            }
        }
        Both("SAVEPOINT s; DELETE FROM f WHERE rowid=127; INSERT INTO f(rowid,a,b) VALUES(9,'temporary','alpha');" +
            "INSERT INTO f(f) VALUES('optimize'); ROLLBACK TO s; RELEASE s");
        Both("DELETE FROM f WHERE rowid=128; UPDATE f SET a='replacement alpha',b='zulu' WHERE rowid=16384;" +
            "INSERT INTO f(f) VALUES('optimize')");
        string directory = StorageTests.NewDirectory();
        try
        {
            string path = Path.Combine(directory, "encoded.db");
            File.WriteAllBytes(path, db.Serialize());
            using var imported = new NativeDatabase(path);
            imported.Execute("INSERT INTO f(f) VALUES('integrity-check')");
            foreach (string term in new[] { "alpha", "zulu", "term0000", "term0239", "ter*", "replacement", "temporary" })
            {
                string sql = "SELECT rowid FROM f WHERE f MATCH '" + term + "' ORDER BY rowid";
                var expected = oracle.Query(sql).Rows;
                SqlEngineTests.AssertRows(expected, db.Query(sql));
                Assert.That(imported.Query(sql).Rows.Select(r => r[0].Integer), Is.EqualTo(expected.Select(r => r[0].Integer)));
            }
        }
        finally { Directory.Delete(directory, true); }
    }
}
