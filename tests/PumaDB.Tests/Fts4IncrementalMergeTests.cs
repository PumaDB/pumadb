using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class Fts4IncrementalMergeTests
{
    [TestCase(false),TestCase(true)]
    public void CrisisMergeUsesHighestSlotEvenWhenTheDirectoryHasGaps(bool damaged)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE VIRTUAL TABLE f USING fts4(a,b);INSERT INTO f VALUES('old','kept');"+
            "UPDATE f_segdir SET idx=241";
        if(damaged)setup+=";UPDATE f_segdir SET root=x'0001000030310000f1'";
        db.Execute(setup);native.Execute(setup);
        const string insert="INSERT INTO f VALUES('new','value')";
        var expected=native.Query(insert);
        Assert.That((int)db.TryExecute(insert),Is.EqualTo(expected.ExtendedCode));
        if(!damaged)
        {
            const string layout="SELECT level,idx FROM f_segdir ORDER BY level,idx";
            BuiltinFunctionTests.AssertRows(native.Query(layout).Rows,db.Query(layout));
            db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
            Assert.That(db.Query("SELECT rowid FROM f WHERE f MATCH 'old OR new'"),Has.Count.EqualTo(2));
        }
        else Assert.That(expected.ExtendedCode & 255,Is.EqualTo((int)ResultCode.Corrupt));
    }

    [TestCase(0),TestCase(1),TestCase(2),TestCase(4),TestCase(8),TestCase(16)]
    public void AutomaticMergeDoesNotLowerTheSixteenSegmentCrisisThresholdForSmallCommits(int minimum)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string create=$"CREATE VIRTUAL TABLE f USING fts4(x);INSERT INTO f(f) VALUES('automerge={minimum}')";
        db.Execute(create);native.Execute(create);
        for(int i=1;i<=20;i++)
        {
            string sql=$"INSERT INTO f VALUES('common term{i:D3}')";db.Execute(sql);native.Execute(sql);
            BuiltinFunctionTests.AssertRows(native.Query("SELECT level,count(*) FROM f_segdir GROUP BY level ORDER BY level").Rows,
                db.Query("SELECT level,count(*) FROM f_segdir GROUP BY level ORDER BY level"));
        }
        db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
        Assert.That(db.Query("SELECT count(*) FROM f WHERE f MATCH 'common'")[0][0].Integer,Is.EqualTo(20));
    }

    [Test]
    public void LargeAutomaticMergeWaitsUntilSyncAndProducesANativeReadableIndex()
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-fts4-auto-"+Guid.NewGuid()+".db");
        try
        {
            using(var db=Database.Open(path))
            {
                db.TestFtsConfiguration=true;
                db.Execute("CREATE VIRTUAL TABLE f USING fts4(x);INSERT INTO f VALUES('old');"+
                    "UPDATE f_segdir SET level=1,end_block=CAST(end_block AS INTEGER);"+
                    "INSERT INTO f(f) VALUES('nodesize=64');INSERT INTO f(f) VALUES('automerge=2');BEGIN");
                for(int i=0;i<2;i++)db.Execute("WITH n(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<1000) "+
                    "INSERT INTO f SELECT printf('term%05d common',i) FROM n;INSERT INTO f(f) VALUES('flush')");
                Assert.That(db.Query("SELECT count(*) FROM f_segdir")[0][0].Integer,Is.EqualTo(3),"Explicit flush does not run incremental auto-merge.");
                db.Execute("COMMIT;INSERT INTO f(f) VALUES('integrity-check')");
                Assert.That(db.Query("SELECT count(*) FROM f_segdir")[0][0].Integer,Is.LessThan(3));
            }
            using var oracle=new NativeDatabase(path);
            oracle.Execute("INSERT INTO f(f) VALUES('integrity-check')");
            Assert.That(oracle.Query("SELECT count(*) FROM f WHERE f MATCH 'common'").Rows[0][0].Integer,Is.EqualTo(2000));
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [Test]
    public void OldestCrisisMergeDropsObsoleteDeletionMarkers()
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE VIRTUAL TABLE f USING fts4(x);CREATE VIRTUAL TABLE clean USING fts4(x)");
        for(int row=1;row<=11;row++)db.Execute($"INSERT INTO f(docid,x) VALUES({row},'term{row} common')");
        for(int row=11;row>=7;row--)db.Execute($"DELETE FROM f WHERE docid={row}");
        Assert.That(db.Query("SELECT count(*) FROM f_segdir")[0][0].Integer,Is.EqualTo(16));
        db.Execute("INSERT INTO f(docid,x) VALUES(12,'newest');BEGIN");
        for(int row=1;row<=6;row++)db.Execute($"INSERT INTO clean(docid,x) VALUES({row},'term{row} common')");
        db.Execute("COMMIT;INSERT INTO f(f) VALUES('integrity-check')");
        Assert.That(db.Query("SELECT hex(root) FROM f_segdir WHERE level=1")[0][0].GetText(),
            Is.EqualTo(db.Query("SELECT hex(root) FROM clean_segdir")[0][0].GetText()));
        Assert.That(db.Query("SELECT count(*) FROM f WHERE f MATCH 'common'")[0][0].Integer,Is.EqualTo(6));
    }

    [TestCase(false),TestCase(true)]
    public void CoalescedPendingDeletesOnlyDisappearWithoutAnOlderPosting(bool older)
    {
        using var db=Database.Open(":memory:");
        db.Execute("CREATE VIRTUAL TABLE f USING fts4(x)");
        if(older)db.Execute("INSERT INTO f(docid,x) VALUES(1,'removed');INSERT INTO f(docid,x) VALUES(2,'kept')");
        db.Execute("BEGIN;INSERT OR REPLACE INTO f(docid,x) VALUES(1,'removed');"+
            "INSERT OR REPLACE INTO f(docid,x) VALUES(2,'kept');DELETE FROM f WHERE docid=1;COMMIT;"+
            "INSERT INTO f(f) VALUES('integrity-check')");
        Assert.That(db.Query("SELECT rowid FROM f WHERE f MATCH 'removed'"),Is.Empty);
        Assert.That(db.Query("SELECT rowid FROM f WHERE f MATCH 'kept'")[0][0].Integer,Is.EqualTo(2));
        if(!older)Assert.That(db.Query("SELECT hex(root) FROM f_segdir")[0][0].GetText(),
            Is.EqualTo("00046B65707403020200"));
    }

    [Test]
    public void AnOldIncompleteMergeKeepsItsUnknownSizeAfterResume()
    {
        using var db=Database.Open(":memory:");
        db.TestFtsConfiguration=true;
        db.Execute("CREATE VIRTUAL TABLE f USING fts4(x);INSERT INTO f(f) VALUES('nodesize=64')");
        for(int batch=0;batch<4;batch++)db.Execute("WITH n(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<200) "+
            "INSERT INTO f SELECT printf('term%05d tail%05d',i,i) FROM n");
        db.Execute("INSERT INTO f(f) VALUES('merge=1,2')");
        Assert.That(db.Query("SELECT count(*) FROM f_segdir WHERE end_block LIKE '% -%'")[0][0].Integer,Is.EqualTo(1));
        db.Execute("UPDATE f_segdir SET end_block=CAST(end_block AS INTEGER) WHERE level=1;"+
            "INSERT INTO f(f) VALUES('merge=1,2')");
        Assert.That(db.Query("SELECT typeof(end_block) FROM f_segdir WHERE level=1")[0][0].GetText(),Is.EqualTo("integer"));
        db.Execute("INSERT INTO f(f) VALUES('merge=10000,2');INSERT INTO f(f) VALUES('integrity-check')");
        Assert.That(db.Query("SELECT count(*) FROM f_segdir")[0][0].Integer,Is.EqualTo(1));
        Assert.That(db.Query("SELECT typeof(end_block) FROM f_segdir")[0][0].GetText(),Is.EqualTo("integer"));
    }

    [TestCase(false, false), TestCase(true, false)]
    [TestCase(false, true), TestCase(true, true)]
    public void BoundedInteriorNodesRemainNativeReadableAndDetectMissingChildren(bool optimize, bool replaceWithNull)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-fts4-interior-"+Guid.NewGuid()+".db");
        try
        {
            using(var db=Database.Open(path))
            {
                db.TestFtsConfiguration=true;
                db.Execute("CREATE VIRTUAL TABLE f USING fts4(x);INSERT INTO f(f) VALUES('nodesize=24');INSERT INTO f(f) VALUES('automerge=0')");
                for(int batch=0;batch<2;batch++)
                    db.Execute($"WITH n(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<250) INSERT INTO f SELECT printf('term%05d tail%05d',i+{batch*250},i+{batch*250}) FROM n");
                if(optimize)db.Execute("INSERT INTO f(f) VALUES('optimize')");
                db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
                foreach(var row in db.Query("SELECT root FROM f_segdir"))
                    Assert.That(row[0].Bytes[0],Is.GreaterThan(1),"The complete fixture must exercise interior children.");
            }
            using(var oracle=new NativeDatabase(path))
            {
                oracle.Execute("INSERT INTO f(f) VALUES('integrity-check')");
                Assert.That(oracle.Query("SELECT count(*) FROM f WHERE f MATCH 'term*'").Rows[0][0].Integer,Is.EqualTo(500));
            }
            using(var db=Database.Open(path))
            {
                var root=db.Query("SELECT root FROM f_segdir ORDER BY level DESC,idx LIMIT 1")[0][0];
                int at=1;
                long child=(long)PumaDB.Extensions.FtsVarint.Read(root.Bytes,ref at);
                db.Execute(replaceWithNull?$"UPDATE f_segments SET block=NULL WHERE blockid={child}":$"DELETE FROM f_segments WHERE blockid={child}");
            }
            using(var db=Database.Open(path))
            using(var oracle=new NativeDatabase(path))
            {
                const string sql="SELECT rowid FROM f WHERE f MATCH 'tail00001'";
                Assert.That(oracle.Query(sql).ExtendedCode,Is.EqualTo((int)ResultCode.CorruptVtab));
                Assert.That(db.TryExecute(sql),Is.EqualTo(ResultCode.CorruptVtab));
            }
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [TestCase(false, Durability.Normal), TestCase(true, Durability.Normal)]
    [TestCase(false, Durability.Full), TestCase(true, Durability.Full)]
    public void BothEnginesResumeTheSameIncompleteSegmentAfterReopen(bool nativeStarts, Durability durability)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-fts4-continuation-" + Guid.NewGuid() + ".db");
        DatabaseOptions options = new() { Storage = new() { Durability = durability } };
        NativeDatabase OpenNative()
        {
            var native = new NativeDatabase(path);
            native.Execute("PRAGMA synchronous=" + durability.ToString().ToUpperInvariant());
            return native;
        }
        try
        {
            using (var db = Database.Open(path, options))
            {
                db.Execute("CREATE VIRTUAL TABLE f USING fts4(a);INSERT INTO f(f) VALUES('automerge=0')");
                for (int batch = 0; batch < 4; batch++)
                    db.Execute($"WITH n(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<1000) " +
                        $"INSERT INTO f(rowid,a) SELECT x+{batch * 1000},printf('common term%05d tail%05d',x,x) FROM n");
            }
            const string merge = "INSERT INTO f(f) VALUES('merge=1,2')";
            if (nativeStarts) { using var native = OpenNative(); native.Execute(merge); }
            else { using var db = Database.Open(path, options); db.Execute(merge); }
            using (var db = Database.Open(path, options))
            {
                Assert.That(db.Query("SELECT length(value) FROM f_stat WHERE id=1")[0][0].Integer, Is.GreaterThan(0));
                Assert.That(db.Query("SELECT count(*) FROM f_segdir WHERE end_block LIKE '% -%'")[0][0].Integer, Is.GreaterThan(0));
                Assert.That(db.Query("SELECT count(*) FROM f_segments WHERE block IS NULL")[0][0].Integer, Is.GreaterThan(0));
            }

            bool finished = false;
            for (int step = 0; step < 200; step++)
            {
                if ((step % 2 == 0) == nativeStarts)
                {
                    using var db = Database.Open(path, options);
                    db.Execute(merge);
                    db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
                    finished = db.Query("SELECT count(*) FROM f_segdir")[0][0].Integer == 1 &&
                        db.Query("SELECT coalesce(length(value),0) FROM f_stat WHERE id=1")[0][0].Integer == 0;
                }
                else
                {
                    using var native = OpenNative();
                    native.Execute(merge);
                    native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
                    finished = native.Query("SELECT count(*) FROM f_segdir").Rows[0][0].Integer == 1 &&
                        native.Query("SELECT coalesce(length(value),0) FROM f_stat WHERE id=1").Rows[0][0].Integer == 0;
                }
                if (finished) break;
            }
            Assert.That(finished, Is.True, "Each bounded merge must make durable progress to completion.");
            using var managed = Database.Open(path, options);
            using var oracle = OpenNative();
            foreach (string query in new[] { "common", "term00001", "term00999", "tail00*", "\"term00500 tail00500\"" })
            {
                string sql = "SELECT rowid,a FROM f WHERE f MATCH '" + query + "' ORDER BY rowid";
                BuiltinFunctionTests.AssertRows(oracle.Query(sql).Rows, managed.Query(sql));
            }
            Assert.That(managed.Query("SELECT count(*) FROM f WHERE f MATCH 'common'")[0][0].Integer, Is.EqualTo(4000));
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }

    [Test]
    public void PrivatePendingBudgetActuallyFlushesAndRemainsUnavailableOnNormalConnections()
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE VIRTUAL TABLE f USING fts4(a);BEGIN");
        Assert.That(db.TryExecute("INSERT INTO f(f) VALUES('maxpending=64')"), Is.EqualTo(ResultCode.Error));
        db.TestFtsConfiguration = true;
        db.Execute("INSERT INTO f(f) VALUES('maxpending=64');INSERT INTO f VALUES('first common word')");
        Assert.That(db.Query("SELECT count(*) FROM f_segdir")[0][0].Integer, Is.GreaterThan(0));
        db.Execute("INSERT INTO f(f) VALUES('integrity-check');ROLLBACK");
    }

    [TestCase(false),TestCase(true)]
    public void OwnedLargePendingBudgetKeepsNativeSizedBatchesWithoutChangingTheDefault(bool extended)
    {
        using var db=Database.Open(":memory:");
        db.Execute("CREATE VIRTUAL TABLE f USING fts4(a)");
        Assert.That(db.TryExecute("INSERT INTO f(f) VALUES('maxpending=8388608')"),Is.EqualTo(ResultCode.Error));
        db.TestFtsConfiguration=true;
        if(extended)db.Execute("INSERT INTO f(f) VALUES('maxpending=8388608')");
        db.Execute("BEGIN");
        string document=string.Join(' ',Enumerable.Range(0,100).Select(i=>"word"+i));
        using(var insert=db.Prepare("INSERT INTO f VALUES(?1)").Statement!)
        {
            insert.BindText(1,document);
            for(int i=0;i<1500;i++){Assert.That(insert.Step(),Is.EqualTo(ResultCode.Done));insert.Reset();}
        }
        long segments=db.Query("SELECT count(*) FROM f_segdir")[0][0].Integer;
        Assert.That(segments,extended?Is.Zero:Is.GreaterThan(0));
        db.Execute("COMMIT;INSERT INTO f(f) VALUES('integrity-check')");
        Assert.That(db.Query("SELECT count(*) FROM f WHERE f MATCH 'word99'")[0][0].Integer,Is.EqualTo(1500));
    }
}
