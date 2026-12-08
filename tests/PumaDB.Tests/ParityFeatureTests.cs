using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class ParityFeatureTests
{
    [TestCase("ceil")][TestCase("ceiling")][TestCase("floor")][TestCase("trunc")]
    [TestCase("ln")][TestCase("log")][TestCase("log2")][TestCase("log10")]
    [TestCase("sqrt")][TestCase("exp")][TestCase("acos")][TestCase("asin")][TestCase("atan")]
    [TestCase("sin")][TestCase("cos")][TestCase("tan")][TestCase("sinh")][TestCase("cosh")]
    [TestCase("tanh")][TestCase("asinh")][TestCase("acosh")][TestCase("atanh")]
    [TestCase("radians")][TestCase("degrees")]
    public void MathBindingsPreserveStorageClassesDomainsAndNumericText(string function)
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        foreach(string value in new[]{"NULL","0","-1","2","9223372036854775807","-0.0","0.125","-0.75","2.5","1e999","-1e999","' 2.5 '","'2.0'","'2e1'","'2.5tail'","x'32'"})
        {
            string sql=$"SELECT {function}(x),typeof({function}(x)) FROM (SELECT {value} AS x)";
            var expected=n.Query(sql);Assert.That(expected.ResultCode,Is.Zero,sql);
            BuiltinFunctionTests.AssertRows(expected.Rows,m.Query(sql));
        }
    }

    [TestCase("log")][TestCase("mod")][TestCase("pow")][TestCase("power")][TestCase("atan2")]
    public void BinaryMathUsesTheSameCoercionAndDomainRules(string function)
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        foreach(string a in new[]{"NULL","0","0.5","-2.5","2","'10'","'2x'","x'32'"})
        foreach(string b in new[]{"NULL","0","-1","2.5","'10x'","x'32'"})
        {
            string sql=$"SELECT {function}({a},{b})";
            BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,m.Query(sql));
        }
    }

    [TestCase(1)][TestCase(2)][TestCase(3)][TestCase(4)][TestCase(251)][TestCase(1024)]
    public void PercentilePartialSelectionMatchesSortedNativeResults(int count)
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        string setup=$"CREATE TABLE t(x);WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<{count}) INSERT INTO t SELECT (i*7919%257)-128 FROM c";
        n.Execute(setup);m.Execute(setup);
        foreach(string p in new[]{"0","0.001","0.125","0.5","0.999","1"})
        foreach(string order in new[]{"", " ORDER BY x DESC", " ORDER BY rowid%7,x"})
        {
            string sql=$"SELECT median(x),percentile(x,{p}*100),percentile_cont(x,{p}),percentile_disc(x,{p}) FROM (SELECT * FROM t{order})";
            BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,m.Query(sql));
        }
    }

    [TestCase("ROWS BETWEEN 3 PRECEDING AND 1 PRECEDING")]
    [TestCase("ROWS BETWEEN CURRENT ROW AND 7 FOLLOWING")]
    [TestCase("RANGE BETWEEN 4 PRECEDING AND CURRENT ROW")]
    [TestCase("GROUPS BETWEEN 1 PRECEDING AND 1 FOLLOWING")]
    [TestCase("ROWS BETWEEN 4 PRECEDING AND CURRENT ROW EXCLUDE CURRENT ROW")]
    [TestCase("GROUPS BETWEEN 1 PRECEDING AND 1 FOLLOWING EXCLUDE TIES")]
    public void PercentileWindowsRemoveDuplicatesAndRetainFilterAndEmptyFrameSemantics(string frame)
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,x,p);WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<128) INSERT INTO t SELECT i,CASE WHEN i%7=0 THEN NULL ELSE i*37%19 END,0.5 FROM c";
        n.Execute(setup);m.Execute(setup);
        string sql=$"SELECT id,median(x) FILTER(WHERE id%3!=0) OVER w,percentile_cont(x,p) OVER w,percentile_disc(x,p) OVER w FROM t WINDOW w AS(ORDER BY x {frame}) ORDER BY id";
        BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,m.Query(sql));
    }

    [TestCase("SELECT percentile(x,p) FROM (SELECT 1 AS x,50 AS p UNION ALL SELECT NULL,70)")]
    [TestCase("SELECT median(x) FROM (SELECT 1 AS x UNION ALL SELECT '2')")]
    [TestCase("SELECT percentile_cont(x,p) OVER(ROWS 1 PRECEDING) FROM (SELECT 1 AS x,0.5 AS p UNION ALL SELECT 2,0.6)")]
    [TestCase("SELECT median(1e999)")]
    [TestCase("SELECT percentile(NULL,NULL)")]
    public void PercentileErrorsMatchNative(string sql)
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        var expected=n.Query(sql);Assert.That(expected.ResultCode,Is.EqualTo(1));
        var error=Assert.Throws<EngineException>(()=>m.Query(sql))!;
        Assert.That((int)error.Code,Is.EqualTo(expected.ExtendedCode));Assert.That(error.Message,Is.EqualTo(expected.Error));
    }

    [TestCase("VIRTUAL",false)][TestCase("STORED",false)]
    [TestCase("VIRTUAL",true)][TestCase("STORED",true)]
    public void CompatibleGeneratedTransferCopiesStoredRecordsAndUpdatesCounters(string storage,bool indexed)
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        string setup=$"CREATE TABLE a(id INTEGER PRIMARY KEY,v,g AS(typeof(v)||v) {storage});CREATE TABLE b(k INTEGER PRIMARY KEY,w,h AS(typeof(w)||w) {storage});"+
            (indexed?"CREATE INDEX ai ON a(g);CREATE INDEX bi ON b(h);":"")+
            "INSERT INTO a(id,v) VALUES(1,'x'),(3,9);INSERT INTO b(k,w) VALUES(2,'old');INSERT INTO b SELECT * FROM a;";
        n.Execute(setup);m.Execute(setup);
        foreach(string sql in new[]{"SELECT * FROM b ORDER BY k","SELECT changes(),total_changes(),last_insert_rowid()","PRAGMA integrity_check"})
            BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,m.Query(sql));
    }

    [TestCase("CREATE TABLE b(g AS(typeof(w)||'different'),w)","")]
    [TestCase("CREATE TABLE b(g AS(typeof(w)),w)","CREATE INDEX bi ON b(w)")]
    [TestCase("CREATE TABLE b(g AS(typeof(w)),w)","CREATE TRIGGER bi BEFORE INSERT ON b BEGIN SELECT 1;END")]
    [TestCase("CREATE TABLE b(g AS(typeof(w)) STORED,w)","")]
    public void IncompatibleGeneratedTransfersKeepOrdinaryInsertErrors(string destination,string extra)
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        string setup="CREATE TABLE a(g AS(typeof(v)),v);INSERT INTO a(v) VALUES(1);"+destination+";"+extra;
        n.Execute(setup);m.Execute(setup);
        var expected=n.Query("INSERT INTO b SELECT * FROM a");Assert.That(expected.ResultCode,Is.EqualTo(1));
        Assert.Throws<EngineException>(()=>m.Execute("INSERT INTO b SELECT * FROM a"));
        Assert.That(m.Query("SELECT * FROM b"),Is.Empty);
    }

    [TestCase("ABORT")][TestCase("ROLLBACK")]
    public void GeneratedTransferPreservesPrimaryKeyConflictAndTransactionBehavior(string conflict)
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        const string setup="CREATE TABLE a(id INTEGER PRIMARY KEY,v,g AS(v+1) STORED);CREATE TABLE b(id INTEGER PRIMARY KEY,v,g AS(v+1) STORED);CREATE INDEX ai ON a(g);CREATE INDEX bi ON b(g);INSERT INTO a(id,v) VALUES(1,10),(3,30),(5,50);INSERT INTO b(id,v) VALUES(3,99);BEGIN;INSERT INTO b(id,v) VALUES(7,70)";
        n.Execute(setup);m.Execute(setup);
        string sql=$"INSERT OR {conflict} INTO b SELECT * FROM a";
        var expected=n.Query(sql);var actual=Assert.Throws<EngineException>(()=>m.Execute(sql))!;
        Assert.That((int)actual.Code,Is.EqualTo(expected.ExtendedCode));
        Assert.That(m.AutoCommit,Is.EqualTo(expected.AutoCommit));
        foreach(string check in new[]{"SELECT * FROM b ORDER BY id","SELECT changes(),total_changes(),last_insert_rowid()","PRAGMA integrity_check"})
            BuiltinFunctionTests.AssertRows(n.Query(check).Rows,m.Query(check));
    }

    [TestCase(-5)][TestCase(20)]
    public void GeneratedTransferAllocatesNewImplicitRowidsFromTheDestination(long last)
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        string setup=$"CREATE TABLE a(v,g AS(v+1));CREATE TABLE b(v,g AS(v+1));INSERT INTO a(rowid,v) VALUES(1,10),(30,30);INSERT INTO b(rowid,v) VALUES({last},99);INSERT INTO b SELECT * FROM a";
        n.Execute(setup);m.Execute(setup);
        BuiltinFunctionTests.AssertRows(n.Query("SELECT rowid,* FROM b ORDER BY rowid").Rows,m.Query("SELECT rowid,* FROM b ORDER BY rowid"));
    }

    [Test]
    public void GeneratedTransferKeepsTheRandomRowidFallbackAfterTheMaximumInteger()
    {
        using var m=Database.Open(":memory:");
        m.Execute("CREATE TABLE a(v,g AS(v+1));CREATE TABLE b(v,g AS(v+1));INSERT INTO a(v) VALUES(10),(30);INSERT INTO b(rowid,v) VALUES(9223372036854775807,99);INSERT INTO b SELECT * FROM a");
        Assert.That(m.Query("SELECT count(*) FROM b WHERE rowid>0 AND rowid<9223372036854775807")[0][0].Integer,Is.EqualTo(2));
        Assert.That(m.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
    }

    [TestCase("ROLLBACK TO keep")][TestCase("ROLLBACK")]
    public void ReadOnlyBlobSurvivesDataRollbackAndRestoresItsPayload(string rollback)
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){PageSize=512,CachePages=2}});
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB);INSERT INTO t VALUES(1,zeroblob(8000));BEGIN;SAVEPOINT keep");
        using var blob=db.OpenBlob("t","b",1);
        db.Execute("WITH RECURSIVE c(i) AS(VALUES(2) UNION ALL SELECT i+1 FROM c WHERE i<200) INSERT INTO t SELECT i,zeroblob(1000) FROM c");
        db.Execute(rollback);Assert.That(blob.ReadAll(),Is.EqualTo(new byte[8000]));
        db.Execute("UPDATE t SET b=zeroblob(8000) WHERE id=1");
        Assert.That(Assert.Throws<EngineException>(()=>blob.ReadAll())!.Code,Is.EqualTo(ResultCode.Abort));
    }

    [TestCase(512,4096,0)][TestCase(4096,512,1)][TestCase(1024,8192,2)]
    public void CrossPageSizeBackupIsIncrementalAtomicAndPreservesEncodingIndexesAndMetadata(int sourceSize,int destinationSize,int autoVacuum)
    {
        var vfs=new MemoryVfs();
        using var source=Database.Open("/source.db",new(){Vfs=vfs,Storage=new(){PageSize=sourceSize,CachePages=2,UndoMemoryBytes=1024}});
        using var destination=Database.Open("/destination.db",new(){Vfs=vfs,Storage=new(){PageSize=destinationSize,CachePages=2,UndoMemoryBytes=1024}});
        source.Execute($"PRAGMA encoding='UTF-16be';PRAGMA auto_vacuum={autoVacuum};PRAGMA application_id=54321;PRAGMA user_version=42;CREATE TABLE t(id INTEGER PRIMARY KEY,b,g AS(length(b)) STORED);CREATE INDEX ix ON t(g DESC);CREATE TABLE w(k TEXT PRIMARY KEY,v) WITHOUT ROWID;INSERT INTO w VALUES('é🙂',x'000102');WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<70) INSERT INTO t(id,b) SELECT i,zeroblob(1300+i) FROM c");
        destination.Execute("CREATE TABLE old(x);INSERT INTO old VALUES(99)");
        using(var cancelled=source.BeginBackup(destination)){Assert.That(cancelled.Step(1),Is.EqualTo(ResultCode.Ok));Assert.That(cancelled.RemainingPages,Is.GreaterThan(0));}
        Assert.That(destination.Query("SELECT x FROM old")[0][0].Integer,Is.EqualTo(99));
        using(var backup=source.BeginBackup(destination))
        {
            Assert.That(backup.Step(1),Is.EqualTo(ResultCode.Ok));
            using var reader=Database.Open("/destination.db",new(){Vfs=vfs});
            Assert.That(reader.Query("SELECT x FROM old")[0][0].Integer,Is.EqualTo(99));
            source.Execute("INSERT INTO w VALUES('restart',7)");
            Assert.That(backup.Step(),Is.EqualTo(ResultCode.Done));Assert.That(backup.RemainingPages,Is.Zero);
            Assert.That(reader.Query("SELECT count(*) FROM t")[0][0].Integer,Is.EqualTo(70));
        }
        foreach(string sql in new[]{"SELECT * FROM w ORDER BY k","SELECT id,g,length(b) FROM t ORDER BY g DESC","PRAGMA application_id","PRAGMA user_version","PRAGMA encoding","PRAGMA auto_vacuum"})
            Assert.That(destination.Query(sql).SelectMany(r=>r).Select(v=>v.GetText()),Is.EqualTo(source.Query(sql).SelectMany(r=>r).Select(v=>v.GetText())),sql);
        Assert.That(destination.Query("PRAGMA page_size")[0][0].Integer,Is.EqualTo(destinationSize));
        Assert.That(destination.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
    }

    [Test]
    public void BackupUsesTheExistingFilesPageSizeInsteadOfOpenOptions()
    {
        var vfs=new MemoryVfs();
        using(var created=Database.Open("/source.db",new(){Vfs=vfs,Storage=new(){PageSize=512}}))
            created.Execute("CREATE TABLE t(x);INSERT INTO t VALUES(zeroblob(8000))");
        using var source=Database.Open("/source.db",new(){Vfs=vfs});
        using var destination=Database.Open(":memory:");source.BackupTo(destination);
        Assert.That(destination.Query("SELECT length(x) FROM t")[0][0].Integer,Is.EqualTo(8000));
        Assert.That(destination.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
    }

    [Test]
    public void PercentileWindowInterpolationMatchesThePinnedNativeBits()
    {
        using var native=new NativeDatabase();using var db=Database.Open(":memory:");
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,v);WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<2048) INSERT INTO t SELECT i,i*7919%10007 FROM n";
        native.Execute(setup);db.Execute(setup);
        const string sql="SELECT percentile_cont(v,0.9) OVER(ORDER BY id ROWS 127 PRECEDING) FROM t";
        var expected=native.Query(sql).Rows;var actual=db.Query(sql);
        Assert.That(actual.Count,Is.EqualTo(expected.Length));
        for(int i=0;i<expected.Length;i++)Assert.That(BitConverter.DoubleToInt64Bits(actual[i][0].Real),Is.EqualTo(BitConverter.DoubleToInt64Bits(expected[i][0].Real)),"row "+i);
    }

    [Test]
    public void MissingJsonbObjectValueIsPermissiveOnlyForTraversal()
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        const string blob="x'CC141761133117621332176313331764133437656565'";
        foreach(string module in new[]{"json_each","json_tree","jsonb_each","jsonb_tree"})
        {
            string sql=$"SELECT key,value,type,atom,id,parent,fullkey,path FROM {module}({blob}) WHERE key='eee'";
            BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,m.Query(sql));
        }
        Assert.That(m.Query($"SELECT json_valid({blob},8)")[0][0].Integer,Is.Zero);
    }
}
