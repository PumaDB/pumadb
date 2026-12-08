extern alias Native;
using System.Data.Common;
using System.Runtime.CompilerServices;
using SqliteConnection = PumaDB.SqliteParity.ManagedConnection;
using SqliteException = PumaDB.SqliteParity.ManagedException;
using SqliteBlob = PumaDB.SqliteParity.ManagedBlob;
using PumaDB.SqliteParity;
using ReferenceConnection=Native::Microsoft.Data.Sqlite.SqliteConnection;
namespace PumaDB.SqliteParityTests;

[TestFixture,NonParallelizable,Category("ParityHarness"),Category("SqliteFast"),Category("SqliteFastShard00")]
internal sealed class HarnessContractTests
{
    private static Cell I(long n)=>Cell.From(n);
    [Test]
    public void SourceSqlReferencePreservesTypesShapesAndIndependentExpectations()
    {
        var scenario=new Scenario("source-reference",[new("SELECT 1 AS a"),new("SELECT 1 AS a")]);
        var observation=new Observation([new(["a"],[[I(1)]])],-1,null,[],null,"Open");
        var result=new RunResult([observation,observation],0,true);
        var port=new PortCase(scenario,[new(1,[],ReferenceStep:0)]);
        SourcePortTests.Check(port,result);
        foreach(var cell in new[]{I(2),Cell.From("1"),Cell.From(null)})
            Assert.Throws<ParityMismatch>(()=>SourcePortTests.Check(port,result with { Observations=[observation,observation with { Results=[new(["a"],[[cell]])] }] }));
        Assert.Throws<AssertionException>(()=>SourcePortTests.Check(port,result with { Observations=[observation with { Error=new("execute",1,1,"bad reference") },observation] }));
        Assert.Throws<AssertionException>(()=>SourcePortTests.Check(port with { Expected=[new(1,[],ReferenceStep:1)] },result));
        Assert.Throws<AssertionException>(()=>SourcePortTests.Check(port with { Expected=[new(1,["2"],ReferenceStep:0)] },result));
    }
    [Test]
    public void LogicalSynchronizationNeverOverridesStorageContracts()
    {
        var logical = new Scenario("logical", [new("CREATE TABLE t(x);INSERT INTO t VALUES(1)", "nonquery"), new("SELECT * FROM t")]);
        Assert.That(logical.LogicalSynchronization, Is.False, "Unreviewed harness scenarios keep their defaults");
        Assert.That(SynchronousPolicy.Logical(logical).LogicalSynchronization, Is.True);
        Executor.Validate(SynchronousPolicy.Logical(logical));
        var excluded = new[] { logical with { File = true }, logical with { Temporary = true }, logical with { Backend = "macos" },
            logical with { Steps = [new("", "api", Api: new("open"))] }, logical with { Steps = [new("", "reopen")] },
            logical with { Steps = [new("SELECT 1", Connection: "other")] } };
        foreach (var scenario in excluded.Concat(new[] { "PRAGMA synchronous", "PRAGMA synchronous=FULL", "SELECT * FROM pragma_synchronous", "ATTACH ':memory:' AS aux", "DETACH aux", "VACUUM" }
            .Select(sql => logical with { Steps = [new(sql)] })))
        {
            Assert.That(SynchronousPolicy.Logical(scenario).LogicalSynchronization, Is.False);
            Assert.Throws<InvalidDataException>(() => Executor.Validate(scenario with { LogicalSynchronization = true }));
        }
    }
    [Test]
    public void Stat1ProfileRetainsLogicalRowsCountersAndErrors()
    {
        var scenario=new Scenario("stat1-contract",[new("ANALYZE;SELECT last_insert_rowid()")],ComparisonProfile:"stat1-logical");
        var observation=new Observation([new(["last_insert_rowid()"],[[I(7)]])],0,null,[I(2),I(8),I(7)],null,"Open");
        var expected=new RunResult([observation],0,true);
        Compare.Runs(scenario,expected,expected with { Observations=[observation with { Counters=[I(2),I(8),I(19)] }] });
        foreach(var bad in new[]{observation with { Counters=[I(3),I(8),I(19)] },observation with { Counters=[I(2),I(9),I(19)] },
            observation with { Affected=1 },observation with { Results=[new(["last_insert_rowid()"],[[I(19)]])] },observation with { Error=new("execute",1,1,"error") }})
            Assert.Throws<ParityMismatch>(()=>Compare.Runs(scenario,expected,expected with { Observations=[bad] }));
        Assert.Throws<InvalidDataException>(()=>Executor.Validate(scenario with { Steps=[new("SELECT 1")] }));
    }
    [Test]
    public void MetadataAndOwnedHeaderReadsPreserveBytesAndCleanup()
    {
        var scenario=new Scenario("storage-observations",[
            new("","register",Callback:"fixture-randomblob"),
            new("PRAGMA page_size=512;CREATE TABLE t1(b);INSERT INTO t1 VALUES(randomblob(8))","nonquery"),
            new("SELECT b FROM t1"),new("PRAGMA page_size","columns"),
            new("","api",Api:new("close")),new("","api",Api:new("file-read",FileName:"main.db",Count:16))],File:true);
        var result=Run(scenario);
        SourcePortTests.Check(new(scenario,[new(3,["1"]),new(5,["53514C69746520666F726D6174203300"],BlobHex:true)]),result.Puma!);
        Assert.That(result.Puma!.Observations[2].Results[0].Rows[0][0].Type,Is.EqualTo("blob"));
        Assert.That(result.Puma.FilesCleaned,Is.True);
        using var worker=new WorkerClient();
        Assert.That(worker.Run(new("columns-budget",[new("PRAGMA page_size","columns")],MaxRows:0)).Failure,Does.Contain("Result budget"));
        Assert.That(worker.Run(new("after-columns-budget",[new("SELECT 1")])).Failure,Is.Null);
    }
    [Test]
    public void OwnedFileAndLifecycleOperationsRejectInvalidScopes()
    {
        foreach(var step in new[]{new Step("","api",Api:new("file-read",FileName:"../outside.db",Count:16)),
            new Step("","api",Api:new("file-read",FileName:"main.db",Offset:-1,Count:16)),
            new Step("","api",Api:new("file-read",FileName:":memory:",Count:16)),new Step("","reopen",Connection:"other")})
            Assert.Throws<InvalidDataException>(()=>Executor.Validate(new("invalid-file",[step],File:true)));
        using var worker=new WorkerClient();
        Assert.That(worker.Run(new("live-exchange",[new("","api",Connection:"other",Api:new("open",FileName:"other.db")),new("","exchange")],File:true)).Failure,Does.Contain("secondary connections closed"));
        Assert.That(worker.Run(new("after-live-exchange",[new("SELECT 1")])).Failure,Is.Null);
    }
    [Test]
    public void OwnedConnectionsBackupStreamsAndApiErrorsAreObservable()
    {
        var scenario=new Scenario("owned-api",[
            new("CREATE TABLE t1(b);INSERT INTO t1 VALUES(x'01020304')","nonquery"),
            new("","api",Connection:"other",Api:new("open",FileName:"copy.db")),
            new("","api",Api:new("backup")),
            new("SELECT hex(b) FROM t1;PRAGMA integrity_check",Connection:"other"),
            new("","api",Api:new("blob-open",ReadOnly:true)),
            new("","api",Api:new("blob-read",Count:4)),
            new("","api",Api:new("blob-write",Data:"FF")),
            new("","api",Api:new("close")),
            new("SELECT hex(b) FROM t1",Connection:"other")],File:true);
        using var worker=new WorkerClient();var response=worker.Run(scenario);
        Assert.That(response.Failure,Is.Null);Compare.Runs(scenario,response.Native!,response.Puma!);
        Assert.That(response.Puma!.Observations[6].ApiError,Is.EqualTo("NotSupportedException"));
        Assert.That(response.Puma.Observations[7].ConnectionState,Is.EqualTo("Closed"));
        Assert.That(response.Puma.Observations[8].Results[0].Rows[0][0],Is.EqualTo(Cell.From("01020304")));
        Assert.That(response.Puma.FilesCleaned && response.Native!.FilesCleaned,Is.True);
        // Budget failure with a live BLOB still closes every owned resource.
        response=worker.Run(scenario with { Id="api-budget",MaxRows=2 });Assert.That(response.Failure,Does.Contain("budget"));
        response=worker.Run(new("after-api-budget",[new("SELECT 1")]));Assert.That(response.Failure,Is.Null);
    }
    [Test]
    public void OwnedApiRejectsEscapesUnknownHandlesAndUnboundedRequests()
    {
        foreach(var step in new[]{new Step("ATTACH '{{file:../escape.db}}' AS aux"),
            new Step("","api",Api:new("open",FileName:"/tmp/escape.db")),
            new Step("","api",Api:new("blob-read",Count:1024*1024+1)),
            new Step("","api",Api:new("blob-open"),ProbeTransaction:true),
            new Step("SELECT 1",IgnoreAnalyzeRowId:true)})
            Assert.Throws<InvalidDataException>(()=>Executor.Validate(new("invalid-api",[step])));
        using var worker=new WorkerClient();
        var response=worker.Run(new("missing-handle",[new("","api",Api:new("blob-read",Handle:"absent",Count:1))]));
        Assert.That(response.Failure,Is.Not.Null);
    }

    [TestCase(false), TestCase(true)]
    public void RawBlobReopenRetainsOriginalRangeAfterExpiry(bool readOnly)
    {
        var scenario = new Scenario("raw-blob-expiry", [
            new("CREATE TABLE t1(b);INSERT INTO t1 VALUES(x'0102030405060708'),(42)", "nonquery"),
            new("", "api", Api: new("blob-open", ReadOnly: readOnly, ReopenOracle: true)),
            new("", "api", Api: new("blob-reopen", RowId: 2)),
            new("", "api", Api: new("blob-read", Count: 4)),
            new("", "api", Api: new("blob-write", Data: "01020304")),
            new("", "api", Api: new("blob-read", Count: 9)),
            new("", "api", Api: new("blob-write", Data: "010203040506070809")),
            new("", "api", Api: new("blob-length")),
            new("", "api", Api: new("blob-close"))]);
        using var worker = new WorkerClient();
        var response = worker.Run(scenario);
        Assert.That(response.Failure, Is.Null);
        Compare.Runs(scenario, response.Native!, response.Puma!);
        Assert.That(response.Puma!.Observations.Skip(2).Take(5).Select(o => o.Error?.Primary),
            Is.EqualTo(new int?[] { 1, 4, 4, 1, 1 }), "Retained original bounds distinguish ERROR from ABORT");
        Assert.That(response.Puma.Observations[7].Results[0].Rows[0][0], Is.EqualTo(Cell.From(0L)));
    }
    [Test]
    public void ApiErrorsAndMaintenanceCounterExceptionsRemainNarrow()
    {
        var step=new Step("ANALYZE",IgnoreAnalyzeRowId:true);
        var scenario=new Scenario("maintenance-counter",[step]);
        var observation=new Observation([],0,null,[I(2),I(15),I(11)],null,"Open");
        var expected=new RunResult([observation],0,true);
        Compare.Runs(scenario,expected,expected with { Observations=[observation with { Counters=[I(2),I(15),I(2)] }] });
        foreach(var bad in new[]{observation with { Counters=[I(3),I(15),I(2)] },observation with { Counters=[I(2),I(16),I(2)] },
            observation with { ApiError="IOException" },observation with { Affected=1 }})
            Assert.Throws<ParityMismatch>(()=>Compare.Runs(scenario,expected,expected with { Observations=[bad] }));
        Assert.Throws<ParityMismatch>(()=>Compare.Runs(scenario with { Steps=[new("SELECT 1")] },expected,expected with { Observations=[observation with { Counters=[I(2),I(15),I(2)] }] }));
    }

    [TestCase(false)] [TestCase(true)]
    public void RtreePreparedReaderDisposalReuseAndRollback(bool native)
    {
        using DbConnection connection=native?new ReferenceConnection("Data Source=:memory:;Pooling=False"):new SqliteConnection("Data Source=:memory:;Pooling=False");
        connection.Open();
        using var setup=connection.CreateCommand();
        setup.CommandText="CREATE VIRTUAL TABLE rt USING rtree(id,x1,x2);INSERT INTO rt VALUES(1,0,1),(2,2,3),(3,4,5)";
        setup.ExecuteNonQuery();
        using var query=connection.CreateCommand();
        query.CommandText="SELECT id FROM rt WHERE x2 >= $minimum ORDER BY id";
        var parameter=query.CreateParameter();parameter.ParameterName="$minimum";parameter.Value=0L;query.Parameters.Add(parameter);query.Prepare();
        using(var reader=query.ExecuteReader()) { Assert.That(reader.Read(),Is.True);Assert.That(reader.GetInt64(0),Is.EqualTo(1)); }
        using(var transaction=connection.BeginTransaction())
        {
            using var mutation=connection.CreateCommand();mutation.Transaction=transaction;
            mutation.CommandText="DELETE FROM rt WHERE id=2;UPDATE rt SET x1=20,x2=30 WHERE id=3";mutation.ExecuteNonQuery();
            query.Transaction=transaction;parameter.Value=10L;
            using(var reader=query.ExecuteReader()) { Assert.That(reader.Read(),Is.True);Assert.That(reader.GetInt64(0),Is.EqualTo(3));Assert.That(reader.Read(),Is.False); }
            transaction.Rollback();query.Transaction=null;
        }
        parameter.Value=2L;
        using(var reader=query.ExecuteReader())
        { Assert.That(reader.Read(),Is.True);Assert.That(reader.GetInt64(0),Is.EqualTo(2));Assert.That(reader.Read(),Is.True);Assert.That(reader.GetInt64(0),Is.EqualTo(3));Assert.That(reader.Read(),Is.False); }
        setup.CommandText="SELECT rtreecheck('rt')";Assert.That(setup.ExecuteScalar(),Is.EqualTo("ok"));
    }
    [Test]
    public void ModuleProfileRetainsExplicitCountersErrorsRowsAndState()
    {
        var scenario=new Scenario("module-profile",[new("SELECT changes()")],ComparisonProfile:"module-logical");
        var observation=new Observation([new(["changes()"],[[I(1)]])],1,null,[I(1),I(10),I(1)],false,"Open");
        var expected=new RunResult([observation],0,true);
        var actual=expected with { Observations=[observation with { Affected=2,Counters=[I(1),I(99),I(1)] }] };
        Compare.Runs(scenario,expected,actual);
        Assert.Throws<ParityMismatch>(()=>Compare.Runs(scenario with { ComparisonProfile="exact" },expected,actual));
        foreach(var bad in new[]{observation with { Results=[new(["changes()"],[[I(2)]])] },
            observation with { Error=new("execute",1,1,"error") },observation with { InTransaction=true },
            observation with { ConnectionState="Closed" }})
            Assert.Throws<ParityMismatch>(()=>Compare.Runs(scenario,expected,expected with { Observations=[bad] }));
    }
    [Test]
    public void ReopenAndBothExchangeDirectionsPersistModulesAndRollbackPendingWrites()
    {
        var scenario=new Scenario("module-exchange",[
            new("CREATE VIRTUAL TABLE t USING fts5(a);INSERT INTO t VALUES('one two');","nonquery"),
            new("","exchange"),new("SELECT rowid,a FROM t('one');PRAGMA integrity_check"),
            new("INSERT INTO t VALUES('three four');BEGIN;INSERT INTO t VALUES('pending');","nonquery"),
            new("","reopen"),new("SELECT a FROM t ORDER BY rowid"),
            new("","exchange"),new("SELECT rowid,a FROM t('three');INSERT INTO t(t) VALUES('integrity-check');PRAGMA integrity_check")
        ],File:true,ComparisonProfile:"module-logical");
        var result=Run(scenario);
        Compare.Rows([[Cell.From("one two")],[Cell.From("three four")]],result.Puma!.Observations[5].Results[0].Rows,"ordered");
        Compare.Rows([[I(2),Cell.From("three four")]],result.Puma.Observations[7].Results[0].Rows,"ordered");
        Assert.Throws<InvalidDataException>(()=>Executor.Validate(scenario with { File=false }));
    }
    [TestCase(false)] [TestCase(true)]
    public void ExplicitCultureIsRestoredAfterSuccessAndBudgetFailure(bool native)
    {
        var culture=System.Globalization.CultureInfo.CurrentCulture;
        var uiCulture=System.Globalization.CultureInfo.CurrentUICulture;
        string folder=Path.Combine(Path.GetTempPath(),"parity-culture-"+Guid.NewGuid().ToString("N"));
        var scenario=new Scenario("culture",[new("SELECT format('%.2f',1.25),date('2000-02-29')")],Culture:"tr-TR");
        try
        {
            var result=Executor.Run(scenario,native,folder);
            Compare.Rows([[Cell.From("1.25"),Cell.From("2000-02-29")]],result.Observations[0].Results[0].Rows,"ordered");
            Assert.That(System.Globalization.CultureInfo.CurrentCulture,Is.SameAs(culture));
            Assert.That(System.Globalization.CultureInfo.CurrentUICulture,Is.SameAs(uiCulture));
            Assert.That(Directory.Exists(folder),Is.False);
            Assert.Throws<InvalidDataException>(()=>Executor.Run(scenario with { MaxRows=0 },native,folder));
            Assert.That(System.Globalization.CultureInfo.CurrentCulture,Is.SameAs(culture));
            Assert.That(System.Globalization.CultureInfo.CurrentUICulture,Is.SameAs(uiCulture));
            Assert.That(Directory.Exists(folder),Is.False);
        }
        finally { if(Directory.Exists(folder))Directory.Delete(folder,true); }
    }
    [Test]
    public void TclNumericTextPaddingDoesNotWeakenDifferentialComparison()
    {
        var scenario=new Scenario("numeric-text",[new("SELECT format('%f',30)")]);
        var port=new PortCase(scenario,[new(0,["30.0"],TextFractionalZeroPadding:true)]);
        RunResult Result(string value)=>new([new([new(["value"],[[Cell.From(value)]])],-1,null,[],null,"Open")],0,true);
        SourcePortTests.Check(port,Result("30.000000"));
        foreach(string value in new[]{"030.000000","30.000001","30","30.0x"})
            Assert.Throws<AssertionException>(()=>SourcePortTests.Check(port,Result(value)));
        Assert.Throws<AssertionException>(()=>SourcePortTests.Check(port with { Expected=[new(0,["30.0"])] },Result("30.000000")));
        Assert.Throws<ParityMismatch>(()=>Compare.Runs(scenario,Result("30.0"),Result("30.000000")));
    }
    [Test]
    public void RowComparisonsShortCircuitScalarOperands()
    {
        var response=Run(new("row-short-circuit",[
            new("","register",Callback:"throw"),
            new("SELECT (1,parity_throw(2)) < (2,0), (1,parity_throw(2)) = (2,0), (1,parity_throw(2)) IS (2,0)"),
            new("SELECT (1,parity_throw(2)) BETWEEN (2,0) AND (3,0)")
        ]));
        Compare.Rows([[I(1),I(0),I(0)]],response.Puma!.Observations[1].Results[0].Rows,"ordered");
        Assert.That(response.Puma.Observations[2].Error?.Primary,Is.EqualTo(1));
    }
    [Test]
    public void OrderingTiesPreserveGroupsAndOriginalDuplicateCounts()
    {
        Cell[][] rows = [[I(1),I(2)],[I(1),I(3)],[I(2),I(4)]];
        Cell[][] tied = [rows[1],rows[0],rows[2]];
        Compare.Rows(rows,tied,"ordered",tieColumns:[0]);
        Assert.Throws<ParityMismatch>(()=>Compare.Rows(rows,[rows[2],rows[0],rows[1]],"ordered",tieColumns:[0]));
        Assert.Throws<ParityMismatch>(()=>Compare.Rows(rows,[rows[0],rows[0],rows[2]],"ordered",tieColumns:[0]));
        var port=new PortCase(new("ties",[new("SELECT a,b FROM t ORDER BY a",TieColumns:[0])]),[new(0,["1","2","1","3","2","4"])]);
        RunResult Result(Cell[][] values)=>new([new([new(["a","b"],values)],-1,null,[],null,"Open")],0,true);
        SourcePortTests.Check(port,Result(tied));
        Assert.Throws<AssertionException>(()=>SourcePortTests.Check(port,Result([rows[0],rows[0],rows[2]])));
        Assert.Throws<AssertionException>(()=>SourcePortTests.Check(port,Result([rows[2],rows[0],rows[1]])));
    }
    [Test]
    public void TypedComparerRejectsWrongTypesNullsRowShapesAndDuplicateCounts()
    {
        Cell[][] expected=[[I(1),new("null")],[I(1),new("text","")]];
        Compare.Rows(expected,expected.Reverse().ToArray(),"multiset");
        Assert.Throws<ParityMismatch>(()=>Compare.Rows(expected,expected.Reverse().ToArray(),"ordered"));
        Assert.Throws<ParityMismatch>(()=>Compare.Rows(expected,[[I(1),new("null")],[I(1),new("null")]],"multiset"));
        Assert.Throws<ParityMismatch>(()=>Compare.Rows([[I(1)]],[[Cell.From(1.0d)]],"ordered"));
        Assert.Throws<ParityMismatch>(()=>Compare.Rows([[Cell.From(-0.0d)]],[[Cell.From(0.0d)]],"ordered"));
        Assert.Throws<ParityMismatch>(()=>Compare.Rows([[I(1),I(2)]],[[I(1)],[I(2)]],"ordered"));
        Assert.Throws<InvalidDataException>(()=>Compare.Rows([],[],"valuesort"));
    }
    [Test]
    public void PreparedBindingsMultipleResultsAndCountersPreserveAllStorageClasses()
    {
        var scenario=new Scenario("harness-bindings",[
            new("CREATE TABLE t(a,b,c,d,e)","nonquery"),
            new("INSERT INTO t VALUES($i,$r,$t,$b,$n)","nonquery",[
                new("$i",I(long.MinValue)),new("$r",Cell.From(1.25)),new("$t",Cell.From("a\0é")),new("$b",Cell.From(new byte[]{0,255})),new("$n",new("null"))],Prepare:true),
            new("SELECT * FROM t; SELECT changes(),total_changes();",Prepare:true)
        ]);
        var result=Run(scenario);
        Assert.That(result.Puma!.Observations[2].Results,Has.Length.EqualTo(2));
        Compare.Rows([[I(long.MinValue),Cell.From(1.25),Cell.From("a\0é"),Cell.From(new byte[]{0,255}),new("null")]],result.Puma.Observations[2].Results[0].Rows,"ordered");
        var bad=result.Puma with { Observations=result.Puma.Observations[..2] };
        Assert.Throws<ParityMismatch>(()=>Compare.Runs(scenario,result.Native!,bad));
    }
    [Test]
    public void ConstraintErrorsPreserveTransactionAndSubsequentSideEffects()
    {
        var scenario=new Scenario("harness-transaction",[
            new("CREATE TABLE t(a PRIMARY KEY);BEGIN;INSERT INTO t VALUES(1)","nonquery",ProbeTransaction:true),
            new("INSERT INTO t VALUES(1)","nonquery",ProbeTransaction:true),
            new("SELECT a FROM t ORDER BY a"),
            new("ROLLBACK","nonquery",ProbeTransaction:true),new("SELECT count(*) FROM t")
        ],File:true);
        var result=Run(scenario);var error=result.Puma!.Observations[1].Error!;
        Assert.That(error.Primary,Is.EqualTo(19));Assert.That(error.Phase,Is.EqualTo("execute"));
        Assert.That(result.Puma.Observations[1].InTransaction,Is.True);
        Assert.That(result.Puma.Observations[3].InTransaction,Is.False);
        var observations=result.Puma.Observations.ToArray();observations[1]=observations[1] with { Error=error with { Phase="read" } };
        Assert.Throws<ParityMismatch>(()=>Compare.Runs(scenario,result.Native!,result.Puma with { Observations=observations }));
    }
    [Test]
    public void CallbacksCollationsAggregatesUnregistrationAndErrorsAreObservable()
    {
        Run(new("harness-callbacks",[
            new("","register",Callback:"identity"),new("","register",Callback:"reverse"),new("","register",Callback:"sum"),
            new("SELECT parity_identity('é')"),
            new("SELECT column1 FROM (VALUES('a'),('b')) ORDER BY column1 COLLATE parity_reverse"),
            new("SELECT parity_sum(column1) FROM (VALUES(1),(2),(3))"),
            new("","unregister",Callback:"identity"),new("SELECT parity_identity(1)"),
            new("","register",Callback:"throw"),new("SELECT parity_throw(1)")
        ]));
    }
    [TestCase(false)] [TestCase(true)]
    public void DisposingConnectionReleasesCallbackOwner(bool native)
    {
        var weak=Owner(native);
        for(int i=0;i<4&&weak.IsAlive;i++){GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();}
        Assert.That(weak.IsAlive,Is.False);
    }
    private sealed class CallbackOwner { public long Apply(long value)=>value+1; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference Owner(bool native)
    {
        using DbConnection connection=native?new ReferenceConnection("Data Source=:memory:;Pooling=False"):new SqliteConnection("Data Source=:memory:;Pooling=False");
        connection.Open();var owner=new CallbackOwner();
        if(connection is SqliteConnection p)p.CreateFunction<long,long>("owned",owner.Apply);
        else ((ReferenceConnection)connection).CreateFunction<long,long>("owned",owner.Apply);
        using var command=connection.CreateCommand();command.CommandText="SELECT owned(2)";Assert.That(command.ExecuteScalar(),Is.EqualTo(3L));
        return new(owner);
    }
    [Test]
    public void UnknownOperationsAndInvalidBudgetsFailAdmission()
    {
        Assert.Throws<System.Text.Json.JsonException>(()=>System.Text.Json.JsonSerializer.Deserialize<Scenario>("{\"Id\":\"bad\",\"Steps\":[],\"UnknownRecord\":true}"));
        Assert.Throws<InvalidDataException>(()=>Executor.Validate(new("bad",[new("","eval-tcl")])));
        Assert.Throws<InvalidDataException>(()=>Executor.Validate(new("bad",[new("SELECT 1",Order:"unknown")])));
        Assert.Throws<InvalidDataException>(()=>Executor.Validate(new("bad",[new("","register",Callback:"exec")])));
        Assert.Throws<InvalidDataException>(()=>Executor.Validate(new("bad",[new("SELECT 1")],MaxRows:-1)));
        Assert.Throws<InvalidDataException>(()=>Executor.Validate(new("bad",[new("SELECT 1")],Culture:"host-default")));
    }
    [Test]
    public void ResultAndFileBudgetsRejectCasesWithoutPoisoningTheWorker()
    {
        using var worker=new WorkerClient();
        Assert.That(worker.Run(new("rows",[new("SELECT 1 UNION ALL SELECT 2")],MaxRows:1)).Failure,Does.Contain("Result budget"));
        Assert.That(worker.Run(new("bytes",[new("SELECT zeroblob(100)")],MaxResultBytes:50)).Failure,Does.Contain("Result budget"));
        // The cooperative check and parent's 10ms resource watchdog race on
        // disk I/O. Both must enforce the same budget; a watchdog cut owns and
        // disposes its process, while a cooperative error permits reuse.
        try
        {
            Assert.That(worker.Run(new("files",[new("CREATE TABLE t(x);INSERT INTO t VALUES(zeroblob(20000))","nonquery")],File:true,MaxFileBytes:4096)).Failure,Does.Contain("file budget"));
            Assert.That(worker.Run(new("retry",[new("SELECT 1")])).Failure,Is.Null);
        }
        catch (InvalidDataException error) when (error.Message == "Parity worker owned-file budget exceeded")
        {
            Assert.That(worker.IsDisposed, Is.True);
            using var replacement = new WorkerClient();
            Assert.That(replacement.Run(new("retry-after-file-watchdog", [new("SELECT 1")])).Failure, Is.Null);
        }
    }
    [Test]
    public void NoncooperativeNativeWorkIsKilledByParentDeadline()
    {
        using var worker=new WorkerClient();
        Assert.Throws<TimeoutException>(()=>worker.Run(new("timeout",[new("WITH RECURSIVE t(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM t) SELECT sum(x) FROM t")],TimeoutMilliseconds:100)));
        Assert.That(worker.IsDisposed,Is.True);
        using var next=new WorkerClient();
        Assert.That(next.Run(new("after-deadline",[new("SELECT 1")])).Failure,Is.Null);
    }
    [Test]
    public void ResidentMemoryLimitKillsTheWorker()
    {
        using var worker=new WorkerClient(maximumWorkingSetBytes:1);
        Assert.That(Assert.Throws<InvalidDataException>(()=>worker.Run(new("memory",[new("WITH RECURSIVE t(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM t) SELECT sum(x) FROM t")],TimeoutMilliseconds:2000)))!.Message,Does.Contain("memory budget"));
    }
    private static Response Run(Scenario scenario)
    {
        using var worker=new WorkerClient();var result=worker.Run(scenario);
        Assert.That(result.Failure,Is.Null);Compare.Runs(scenario,result.Native!,result.Puma!);return result;
    }
}
