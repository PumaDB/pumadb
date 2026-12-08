extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19AttachBoundaryTests
{
    [Test]
    public void RejectedSingleRowWritePreservesTransactionAndWriter(
        [Values("INSERT INTO t VALUES(1,9)", "INSERT INTO t VALUES(3,NULL)", "INSERT INTO t VALUES(3,-1)")] string sql,
        [Values(false,true)] bool priorWrite,
        [Values(Durability.Normal,Durability.Full)] Durability durability)
    {
        string folder=Path.Combine(Path.GetTempPath(),"pumadb-m19-abort-writer-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try
        {
            string managedPath=Path.Combine(folder,"managed.db"),nativePath=Path.Combine(folder,"native.db");
            using var db=Database.Open(managedPath,new(){Storage=new(){Durability=durability}});
            using var native=new NativeConnection("Data Source="+nativePath+";Pooling=False");native.Open();
            const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,v NOT NULL CHECK(v>=0));INSERT INTO t VALUES(1,7)";
            db.Execute(setup);Execute(native,"PRAGMA journal_mode=WAL;PRAGMA synchronous="+(durability==Durability.Full?"FULL":"NORMAL")+";"+setup);
            using var other=Database.Open(managedPath,new(){Storage=new(){Durability=durability}});
            using var nativeOther=new NativeConnection("Data Source="+nativePath+";Pooling=False");nativeOther.Open();
            string begin="BEGIN"+(priorWrite?";INSERT INTO t VALUES(2,8)":"");
            db.Execute(begin);Execute(native,begin);
            var expected=Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Execute(native,sql))!;
            var actual=Assert.Throws<EngineException>(()=>db.Execute(sql))!;
            Assert.That((int)actual.Code&255,Is.EqualTo(expected.SqliteErrorCode));
            Assert.That(db.AutoCommit,Is.False,"ABORT must not become transaction ROLLBACK before a single-row mutation");
            Assert.That(SQLitePCL.raw.sqlite3_get_autocommit(native.Handle!),Is.Zero);
            CompareState();
            const string competing="INSERT INTO t VALUES(4,10)";
            Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(nativeOther.Handle!,competing,out var ns),Is.Zero);
            using(ns)
            using(var statement=other.Prepare(competing).Statement!)
            {
                Assert.That(SQLitePCL.raw.sqlite3_step(ns)&255,Is.EqualTo(5));
                Assert.That((int)statement.Step()&255,Is.EqualTo(5));
                db.Execute("COMMIT");Execute(native,"COMMIT");
                SQLitePCL.raw.sqlite3_reset(ns);statement.Reset();
                Assert.That(SQLitePCL.raw.sqlite3_step(ns),Is.EqualTo(101));
                Assert.That(statement.Step(),Is.EqualTo(ResultCode.Done));
            }
            CompareState();

            void CompareState()
            {
                foreach(string query in new[]{"SELECT * FROM t ORDER BY id","SELECT changes(),total_changes(),last_insert_rowid()","PRAGMA integrity_check"})
                    Compare.Rows(Query(native,query),db.Query(query).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
            }
        }
        finally{Directory.Delete(folder,true);}
    }

    [Test]
    public void EmptyMutationsStillOwnTheWalWriter(
        [Values("UPDATE t SET x=0 WHERE 0", "UPDATE t SET x=x+1 WHERE x=50", "DELETE FROM t WHERE x=50", "INSERT INTO t SELECT 2 WHERE 0")] string sql,
        [Values(Durability.Normal,Durability.Full)] Durability durability)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-empty-write-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
        try
        {
            string managedPath=Path.Combine(folder,"managed.db"),nativePath=Path.Combine(folder,"native.db");
            using var owner=Database.Open(managedPath,new(){Storage=new(){Durability=durability}});
            owner.Execute("CREATE TABLE t(x);INSERT INTO t VALUES(1)");
            using var other=Database.Open(managedPath,new(){Storage=new(){Durability=durability}});
            using var nativeOwner=new NativeConnection("Data Source="+nativePath+";Pooling=False");nativeOwner.Open();
            Execute(nativeOwner,"PRAGMA journal_mode=WAL;PRAGMA synchronous="+(durability==Durability.Full?"FULL":"NORMAL")+";CREATE TABLE t(x);INSERT INTO t VALUES(1)");
            using var nativeOther=new NativeConnection("Data Source="+nativePath+";Pooling=False");nativeOther.Open();
            int nativeCalls=0,managedCalls=0;
            nativeOther.CreateFunction("observe",(long value)=>{nativeCalls++;return value;});
            using var callback=other.RegisterScalar("observe",1,(context,args)=>{managedCalls++;context.SetResult(args[0]);});
            owner.Execute("BEGIN;"+sql);Execute(nativeOwner,"BEGIN;"+sql);
            const string update="UPDATE t SET x=x+observe(1) WHERE observe(1)";
            Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(nativeOther.Handle!,update,out var ns),Is.Zero);
            using(ns)
            using(var statement=other.Prepare(update).Statement!)
            {
                Assert.That(SQLitePCL.raw.sqlite3_step(ns)&255,Is.EqualTo(5),"Native empty mutation holds its writer until rollback");
                Assert.That((int)statement.Step()&255,Is.EqualTo(5),"Managed must retain the same WAL writer ownership");
                Assert.That(nativeCalls,Is.Zero);Assert.That(managedCalls,Is.Zero,"A blocked write must not evaluate row callbacks");
                owner.Execute("ROLLBACK");Execute(nativeOwner,"ROLLBACK");
                SQLitePCL.raw.sqlite3_reset(ns);statement.Reset();
                Assert.That(SQLitePCL.raw.sqlite3_step(ns),Is.EqualTo(101));
                Assert.That(statement.Step(),Is.EqualTo(ResultCode.Done));
                Assert.That(nativeCalls,Is.EqualTo(2));Assert.That(managedCalls,Is.EqualTo(nativeCalls));
            }
            Compare.Rows(Query(nativeOther,"SELECT * FROM t"),other.Query("SELECT * FROM t").Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
            Compare.Rows(Query(nativeOwner,"SELECT changes(),total_changes(),last_insert_rowid()"),owner.Query("SELECT changes(),total_changes(),last_insert_rowid()").Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        }
        finally { Directory.Delete(folder,true); }
    }

    [TestCase("DETACH RAISE(IGNORE) IN (SELECT \"AAAAAA\".* ORDER BY REGISTER LIMIT \"AAAAAA\".\"AAAAAA\" OFFSET RAISE(IGNORE) NOT NULL)", "no such table: AAAAAA")]
    [TestCase("ATTACH no_such_function() AS aux", "no such function: no_such_function")]
    [TestCase("DETACH sum(1)", "misuse of aggregate function sum()")]
    [TestCase("ATTACH ':memory:' AS 1+missing", "no such column: missing")]
    [TestCase("DETACH (SELECT x FROM missing)", "no such table: missing")]
    [TestCase("ATTACH ':memory:' AS main.foo", "no such column: main.foo")]
    [TestCase("DETACH RAISE(IGNORE)", "RAISE() may only be used within a trigger-program")]
    public void AttachmentExpressionsResolveBeforeExecution(string sql, string golden)
    {
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        using var managed = Database.Open(":memory:");
        int code = SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var ns);
        using (ns)
        {
            Assert.That(code, Is.EqualTo(1));
            Assert.That(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string(), Is.EqualTo(golden));
            var prepared = managed.Prepare(sql); using var statement = prepared.Statement;
            Assert.That(prepared.Code, Is.EqualTo(ResultCode.Error));
            Assert.That(managed.LastError?.Message, Is.EqualTo(golden));
        }
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void MalformedAttachAndDuplicateWriterRetainNativeStepErrors(Durability durability)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-attach-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder,"managed.db"), new() {Storage=new(){Durability=durability}});
            using var native = new NativeConnection("Data Source="+Path.Combine(folder,"native.db")+";Pooling=False"); native.Open();
            Execute(native,"PRAGMA journal_mode=WAL;PRAGMA synchronous="+(durability==Durability.Full?"FULL":"NORMAL"));
            string malformed = Path.Combine(folder,"invalid.db"); File.WriteAllText(malformed,"This file is not a valid SQLite database\n");
            Failure($"ATTACH '{malformed}' AS invalid", $"ATTACH '{malformed}' AS invalid", 26, "file is not a database");
            string managedAux = Path.Combine(folder,"managed-aux.db"), nativeAux = Path.Combine(folder,"native-aux.db");
            db.Execute($"ATTACH '{managedAux}' AS aux1;CREATE TABLE aux1.t(a);INSERT INTO aux1.t VALUES(1);ATTACH '{managedAux}' AS aux2;BEGIN;INSERT INTO aux1.t VALUES(2)");
            Execute(native,$"ATTACH '{nativeAux}' AS aux1;PRAGMA aux1.journal_mode=WAL;CREATE TABLE aux1.t(a);INSERT INTO aux1.t VALUES(1);ATTACH '{nativeAux}' AS aux2;BEGIN;INSERT INTO aux1.t VALUES(2)");
            Failure("INSERT INTO aux2.t VALUES(3)","INSERT INTO aux2.t VALUES(3)",5,"database is locked");
            db.Execute("COMMIT"); Execute(native,"COMMIT");
            foreach (string sql in new[] {"SELECT * FROM aux2.t", "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check"})
                Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");

            void Failure(string nativeSql, string managedSql, int expected, string message)
            {
                Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!,nativeSql,out var ns),Is.Zero);
                using(ns)
                using(var statement=db.Prepare(managedSql).Statement!)
                {
                    Assert.That(SQLitePCL.raw.sqlite3_step(ns)&255,Is.EqualTo(expected));
                    Assert.That(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string(),Is.EqualTo(message));
                    Assert.That((int)statement.Step()&255,Is.EqualTo(expected));
                    Assert.That(db.LastError?.Message,Is.EqualTo(message));
                }
            }
        }
        finally { Directory.Delete(folder,true); }
    }

    [Test]
    public void PreparedAttachmentArgumentsRetainFunctionsSubqueriesAndBindings()
    {
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        using var managed = Database.Open(":memory:");
        const string sql = "ATTACH (SELECT ':memory:') AS lower('AUX');CREATE TABLE aux.t(x);INSERT INTO aux.t VALUES(7)";
        Execute(native,sql); managed.Execute(sql);
        Compare.Rows(Query(native,"SELECT * FROM aux.t"),managed.Query("SELECT * FROM aux.t").Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        using var attach = managed.Prepare("ATTACH ?1 AS ?2").Statement!;
        using var detach = managed.Prepare("DETACH ?1").Statement!;
        foreach (string name in new[] { "one", "two" })
        {
            attach.Reset(); attach.BindText(1,":memory:"); attach.BindText(2,name); Assert.That(attach.Step(),Is.EqualTo(ResultCode.Done));
            managed.Execute($"CREATE TABLE {name}.t(x);INSERT INTO {name}.t VALUES(9)");
            Assert.That(managed.Query($"SELECT x FROM {name}.t")[0][0].Integer,Is.EqualTo(9));
            detach.Reset(); detach.BindText(1,name); Assert.That(detach.Step(),Is.EqualTo(ResultCode.Done));
        }
    }
}
