using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class Fts4DeferredTests
{
    [TestCase("ASC", "", "NORMAL"), TestCase("DESC", "", "NORMAL")]
    [TestCase("ASC", ",prefix=2", "NORMAL"), TestCase("DESC", ",prefix=2", "NORMAL")]
    [TestCase("ASC", "", "FULL"), TestCase("DESC", "", "FULL")]
    [TestCase("ASC", ",prefix=2", "FULL"), TestCase("DESC", ",prefix=2", "FULL")]
    public void NearPrefixAndOrClustersDeferDamagedPostingsOnColdAndWarmReads(string order, string prefix, string durability)
    {
        string directory = Path.Combine(Path.GetTempPath(), "puma-fts-deferred-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            using var db = Database.Open(Path.Combine(directory, "puma.db"));
            using var native = new NativeDatabase(Path.Combine(directory, "native.db"));
            string setup = "PRAGMA page_size=1024;PRAGMA journal_mode=WAL;PRAGMA synchronous=" + durability +
                ";CREATE VIRTUAL TABLE f USING fts4(x,y,order=" + order + prefix + ");" +
                "INSERT INTO f VALUES('one two five four five',''),('','one two five four five'),('one two','five four five');" +
                "BEGIN;WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i+1 FROM n WHERE i<37) " +
                "INSERT INTO f(x) SELECT replace(hex(zeroblob(100)),'00','five ') FROM n;" +
                "INSERT INTO f(x) VALUES('aaaaaaa fiveaaaaa');COMMIT;INSERT INTO f(f) VALUES('optimize');" +
                "UPDATE f_segments SET block=zeroblob(length(block)) WHERE length(block)>3072;";
            db.Execute(setup);
            native.Execute(setup);
            Assert.That(db.Changes, Is.Positive, "The deferred leaf must actually be damaged");
            foreach (string expression in new[] { "one NEAR five", "one NEAR/1 five", "on* NEAR fi*",
                "one fi* f*", "\"two five\" OR \"one five\"", "one NEAR five OR two NEAR five" })
            {
                string query = "SELECT rowid,hex(matchinfo(f,'x')),offsets(f) FROM f WHERE f MATCH '" + expression + "' ORDER BY rowid";
                var expected = native.Query(query);
                Assert.That(expected.ResultCode, Is.EqualTo(0), expression);
                for (int repeat = 0; repeat < 3; repeat++)
                    BuiltinFunctionTests.AssertRows(expected.Rows, db.Query(query));
            }
            Assert.That(native.Query("SELECT rowid FROM f WHERE f MATCH 'five'").ResultCode, Is.Not.EqualTo(0));
            using var damaged = db.Prepare("SELECT rowid FROM f WHERE f MATCH 'five'").Statement!;
            Assert.That(damaged.Step(), Is.EqualTo(ResultCode.CorruptVtab));
        }
        finally { Directory.Delete(directory, true); }
    }
}
