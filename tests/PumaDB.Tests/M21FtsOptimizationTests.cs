using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Extensions;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M21FtsOptimizationTests
{
    [TestCase(false), TestCase(true)]
    public void CachedPackedTermsFeedIndependentPhraseBooleanAndNearCursors(bool descending)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string seed = "CREATE VIRTUAL TABLE f USING fts5(a,b);WITH RECURSIVE r(x) AS(VALUES(-700) UNION ALL SELECT x+1 FROM r WHERE x<700) " +
            "INSERT INTO f(rowid,a,b) SELECT x,'alpha beta alpha','beta alpha' FROM r";
        native.Execute(seed); db.Execute(seed);
        foreach (string term in new[] { "alpha", "beta" }) db.Query("SELECT rowid FROM f WHERE f MATCH '" + term + "'");
        foreach (string expression in new[] { "\"alpha beta\"", "NEAR(alpha beta,2)", "alpha AND beta", "alpha NOT missing", "a:alpha AND b:beta" })
        {
            string sql = "SELECT rowid,snippet(f,0,'[',']','...',8) FROM f WHERE f MATCH '" + expression +
                "' AND rowid>=-512 AND rowid<512 ORDER BY rowid" + (descending ? " DESC" : "") + " LIMIT 20 OFFSET 30";
            SqlEngineTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
        }
        using var first = db.Prepare("SELECT rowid FROM f WHERE f MATCH '\"alpha beta\"' ORDER BY rowid").Statement!;
        using var second = db.Prepare("SELECT rowid FROM f WHERE f MATCH 'NEAR(alpha beta,2)' ORDER BY rowid DESC").Statement!;
        for (int i = 0; i < 40; i++)
        {
            Assert.That(first.Step(), Is.EqualTo(PumaDB.Core.ResultCode.Row));
            Assert.That(second.Step(), Is.EqualTo(PumaDB.Core.ResultCode.Row));
            Assert.That(first.GetInt64(0), Is.EqualTo(-700 + i));
            Assert.That(second.GetInt64(0), Is.EqualTo(700 - i));
        }
        first.Reset(); second.Reset();
        db.Execute("BEGIN;UPDATE f SET a='changed',b='changed' WHERE rowid=0;ROLLBACK");
        Assert.That(db.Query("SELECT count(*) FROM f WHERE f MATCH '\"alpha beta\"'")[0][0].ToInteger(), Is.EqualTo(1401));
    }

    [Test]
    public void RepeatedPrefixesAndPackedAuxiliaryConsumersRemainIndependent()
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string seed = "CREATE VIRTUAL TABLE f USING fts5(a);WITH RECURSIVE r(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM r WHERE x<1300) " +
            "INSERT INTO f(rowid,a) SELECT x,'alpha'||(x%3)||' beta alpha'||(x%3) FROM r;" +
            "INSERT INTO f(rowid,a) VALUES(-9223372036854775808,'alpha0 beta'),(9223372036854775807,'alpha0 beta')";
        db.Execute(seed); native.Execute(seed);
        foreach (string expression in new[] { "alph* OR (alph* AND beta)", "NEAR(alph* alph*, 2)", "alph* NOT beta", "\"beta alpha0\"" })
        {
            string sql = "SELECT rowid FROM f WHERE f MATCH '" + expression + "' ORDER BY rowid DESC LIMIT 17";
            SqlEngineTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
        }
        // Complete a large term before opening two consumers of its cached rows.
        db.Query("SELECT rowid FROM f WHERE f MATCH 'beta'");
        using var ascending = db.Prepare("SELECT rowid,highlight(f,0,'[',']') FROM f WHERE f MATCH 'beta' AND rowid>10 ORDER BY rowid LIMIT 4").Statement!;
        using var descending = db.Prepare("SELECT rowid,highlight(f,0,'[',']') FROM f WHERE f MATCH 'beta' AND rowid<1290 ORDER BY rowid DESC LIMIT 4").Statement!;
        var expectedA = native.Query(ascending.Sql).Rows;
        var expectedD = native.Query(descending.Sql).Rows;
        for (int i = 0; i < 4; i++)
        {
            Assert.That(ascending.Step(), Is.EqualTo(PumaDB.Core.ResultCode.Row));
            Assert.That(descending.Step(), Is.EqualTo(PumaDB.Core.ResultCode.Row));
            Assert.That(ascending.GetInt64(0), Is.EqualTo(expectedA[i][0].Integer));
            Assert.That(descending.GetInt64(0), Is.EqualTo(expectedD[i][0].Integer));
            Assert.That(ascending.GetText(1), Is.EqualTo(expectedA[i][1].Text));
            Assert.That(descending.GetText(1), Is.EqualTo(expectedD[i][1].Text));
        }
    }

    [TestCase(0), TestCase(1), TestCase(2), TestCase(255), TestCase(256), TestCase(257), TestCase(32768)]
    public void TermLookupPreservesOwnedByteKeysLanguageAndPrefix(int length)
    {
        byte[] token = Enumerable.Range(0, length).Select(i => (byte)(i * 113)).ToArray();
        byte[] original = (byte[])token.Clone();
        var index = new FtsIndex();
        foreach (int language in new[] { 0, 17 })
        foreach (int prefix in new[] { 0, 3 })
        {
            index.Add(new FtsKey(language, prefix, FtsIndex.Key(token)), long.MinValue, new(0, 0), true);
            index.Add(new FtsKey(language, prefix, FtsIndex.Key(token)), long.MaxValue, new(1, 19), true);
            index.Add(new FtsKey(language, prefix, FtsIndex.Key(token)), long.MaxValue, new(1, 19), true);
        }
        token.AsSpan().Fill(0x41);
        Assert.That(index.Terms.Count, Is.EqualTo(4));
        foreach (var (key, rows) in index.Terms)
        {
            Assert.That(FtsIndex.Bytes(key.Term), Is.EqualTo(original));
            Assert.That(rows.Keys, Is.EqualTo(new[] { long.MinValue, long.MaxValue }));
            Assert.That(rows[long.MaxValue], Is.EqualTo(new[] { new FtsPosition(1, 19), new FtsPosition(1, 19) }));
            Assert.That(index.Documents[long.MaxValue], Does.Contain(key));
        }
    }

    [TestCase("fts4"), TestCase("fts5")]
    public void RepeatedTermsPrefixesReplacementAndNestedFlushRemainNativeCompatible(string module)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        string definition = module == "fts4" ? "fts4(a,b,prefix='2,3')" : "fts5(a,b,prefix='2 3')";
        Both("CREATE VIRTUAL TABLE f USING " + definition + ";BEGIN");
        Both("WITH RECURSIVE r(x) AS(VALUES(-120) UNION ALL SELECT x+1 FROM r WHERE x<120) " +
            "INSERT INTO f(rowid,a,b) SELECT x,'alpha alpha beta café','beta alpha' FROM r");
        Same("SELECT rowid FROM f WHERE f MATCH '\"alpha beta\"' ORDER BY rowid");
        Both("SAVEPOINT outer;UPDATE f SET a='other café alpha' WHERE rowid%7=0;SAVEPOINT inner;DELETE FROM f WHERE rowid%11=0;" +
            "INSERT INTO f(f) VALUES('optimize')");
        Same("SELECT rowid FROM f WHERE f MATCH 'al*' ORDER BY rowid DESC");
        Both("ROLLBACK TO inner;RELEASE inner;ROLLBACK TO outer;RELEASE outer;COMMIT");
        Same("SELECT rowid," + (module == "fts4" ? "snippet(f,'[',']','...',0,5)" : "snippet(f,0,'[',']','...',5)") +
            " FROM f WHERE f MATCH 'alpha' ORDER BY rowid LIMIT 4");
        Both("INSERT INTO f(f) VALUES('integrity-check')");
        void Both(string sql) { native.Execute(sql); db.Execute(sql); }
        void Same(string sql)
        {
            var expected = native.Query(sql); Assert.That(expected.ResultCode, Is.Zero, expected.Error);
            SqlEngineTests.AssertRows(expected.Rows, db.Query(sql));
        }
    }

    [TestCase("full"), TestCase("column"), TestCase("none")]
    public void MergePublishesTermOnlyAfterFirstSurvivingPosting(string detail)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-m21-merge-" + Guid.NewGuid() + ".db");
        try
        {
            using var native = new NativeDatabase(path);
            native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,detail=" + detail + ");" +
                "INSERT INTO f(f,rank) VALUES('automerge',0);INSERT INTO f(f,rank) VALUES('crisismerge',1000);" +
                "INSERT INTO f(f,rank) VALUES('pgsz',64)");
            for (int batch = 0; batch < 5; batch++)
                native.Execute($"WITH RECURSIVE r(x) AS(VALUES({batch * 100 + 1}) UNION ALL SELECT x+1 FROM r WHERE x<{(batch + 1) * 100}) " +
                    "INSERT INTO f(rowid,a) SELECT x,'aaa common longsharedprefix'||(x%13) FROM r");
            native.Execute("UPDATE f SET a='common zzz' WHERE rowid%2=0;DELETE FROM f WHERE rowid%3=0;" +
                "INSERT INTO f(f,rank) VALUES('merge',-1)");
            using (var db = Database.Open(path, new() { Storage = new() { CheckpointOnClose = false } }))
            {
                var before = native.Query("SELECT rowid FROM f WHERE f MATCH 'common' ORDER BY rowid DESC").Rows;
                db.Execute("SAVEPOINT s;INSERT INTO f(f) VALUES('optimize');ROLLBACK TO s;RELEASE s;" +
                    "INSERT INTO f(f,rank) VALUES('merge',1);INSERT INTO f(f) VALUES('optimize')");
                SqlEngineTests.AssertRows(before, db.Query("SELECT rowid FROM f WHERE f MATCH 'common' ORDER BY rowid DESC"));
            }
            native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
            using var reopened = Database.Open(path);
            foreach (string term in new[] { "aaa", "common", "longsharedprefix0", "zzz" })
            {
                string sql = "SELECT rowid FROM f WHERE f MATCH '" + term + "' ORDER BY rowid";
                SqlEngineTests.AssertRows(native.Query(sql).Rows, reopened.Query(sql));
            }
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }
}
