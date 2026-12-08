using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Extensions;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M18FtsPositionsTests
{
    [TestCase("full"), TestCase("column"), TestCase("none")]
    public void EncodedCacheOwnsOnlyItsSlicesAndPreservesIndependentConsumers(string detail)
    {
        byte[] encoded = detail == "full" ? [2, 4, 1, 1, 5] : detail == "column" ? [2, 3] : [];
        int[] offsets = [0, encoded.Length];
        var packed = new Fts5PackedPosting(new(0, 0, "alpha"), [7], offsets, encoded, detail, 2);
        Fts5Positions.Validate(encoded, detail, 2);
        var first = packed.RowPositions(0).GetEnumerator();
        Assert.That(first.MoveNext(), Is.True);
        FtsPosition[] other = [.. packed.RowPositions(0)];
        Assert.That(first.Current, Is.EqualTo(other[0]));
        Assert.That(packed.Expand().Terms[new(0, 0, "alpha")][7], Is.EqualTo(other));
        Assert.That(packed.EstimatedBytes, Is.EqualTo(256 + 10 + 8 + 8 + encoded.Length));
    }

    [Test]
    public void BulkValidationKeepsLongMixedAndOverflowChecks()
    {
        Fts5Positions.Validate(Enumerable.Repeat((byte)127,4096).ToArray(),"full",2);
        Fts5Positions.Validate(new byte[]{2,1,1,129,0},"full",2);
        Assert.That(Assert.Throws<EngineException>(()=>Fts5Positions.Validate(new byte[]{2,1,2,129,0},"full",2))!.Code,Is.EqualTo(ResultCode.CorruptVtab));
        // Two valid int-sized deltas must still reject their overflowing sum.
        Assert.That(Assert.Throws<EngineException>(()=>Fts5Positions.Validate(new byte[]{135,255,255,255,127,127},"full",2))!.Code,Is.EqualTo(ResultCode.CorruptVtab));
    }

    [TestCase("00", "full"), TestCase("01", "full"), TestCase("0100", "full")]
    [TestCase("010202", "full"), TestCase("80", "full"), TestCase("00", "column"), TestCase("04", "column")]
    public void AdmissionValidatesMalformedPositions(string hex, string detail)
        => Assert.That(Assert.Throws<EngineException>(() => Fts5Positions.Validate(Convert.FromHexString(hex), detail, 2))!.Code,
            Is.EqualTo(ResultCode.CorruptVtab));

    [TestCase(false), TestCase(true)]
    public void CompleteRowidAdmissionThenFirstPhraseRankAndAuxiliaryMatchNative(bool descending)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-m18-fts-" + Guid.NewGuid() + ".db");
        try
        {
            using var native = new NativeDatabase(path);
            native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,b,prefix='2');" +
                "WITH RECURSIVE r(i) AS(VALUES(-600) UNION ALL SELECT i+1 FROM r WHERE i<600) " +
                "INSERT INTO f(rowid,a,b) SELECT i,'alpha gap alpha beta',CASE WHEN i%3=0 THEN 'alpha beta' ELSE 'beta alpha' END FROM r;" +
                "DELETE FROM f WHERE rowid%19=0");
            using var db = Database.Open(path, new() { Storage = new() { CheckpointOnClose = false } });
            string order = descending ? "DESC" : "ASC";
            Same("SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid " + order);
            foreach (string match in new[] { "\"alpha beta\"", "NEAR(alpha beta,1)", "alpha NOT gap", "b:^alpha", "al*" })
            {
                Same($"SELECT rowid,bm25(f),highlight(f,0,'[',']'),snippet(f,1,'[',']','...',6) FROM f WHERE f MATCH '{match}' ORDER BY rowid {order} LIMIT 13 OFFSET 3");
                Same($"SELECT rowid FROM f WHERE f MATCH '{match}' ORDER BY rank,rowid LIMIT 17");
            }
            // Independent active cursors retain immutable admitted positions.
            using var cursor = db.Prepare("SELECT rowid,highlight(f,0,'[',']') FROM f WHERE f MATCH 'alpha' ORDER BY rowid").Statement!;
            Assert.That(cursor.Step(), Is.EqualTo(ResultCode.Row)); var owned = cursor.CopyValue(1);
            Same("SELECT rowid FROM f WHERE f MATCH 'beta' ORDER BY rowid DESC");
            db.Execute("SAVEPOINT s;DELETE FROM f WHERE rowid=4;INSERT INTO f(rowid,a,b) VALUES(4,'other','value');ROLLBACK TO s;RELEASE s");
            cursor.Reset(); Same("SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid");
            Assert.That(owned.GetText(), Is.EqualTo("[alpha] gap [alpha] beta"));
            void Same(string sql) => SqlEngineTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }
}
