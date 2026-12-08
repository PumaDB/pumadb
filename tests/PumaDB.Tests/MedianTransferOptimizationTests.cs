using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Tests;

[TestFixture]
public sealed class MedianTransferOptimizationTests
{
    [TestCase(1),TestCase(2),TestCase(3),TestCase(4),TestCase(5),TestCase(17)]
    [TestCase(250),TestCase(251),TestCase(1024),TestCase(2048),TestCase(4097)]
    public void PartialSelectionMatchesBothSortedRanksAcrossDuplicatesAndExtremeValues(int count)
    {
        using var native=new NativeDatabase();
        var random=new Random(7601+count);
        for(int pattern=0;pattern<6;pattern++)
        {
            var values=Enumerable.Range(0,count).Select(i=>pattern switch
            {0=>(double)i,1=>(double)-i,2=>7.0,3=>(double)random.Next(5),4=>(random.NextDouble()-.5)*1e200,_=>random.NextDouble()-.5}).ToArray();
            var sorted=values.Order().ToArray();
            foreach(double fraction in new[]{0,.001,.125,.5,.999,1})
            {
                var accumulator=new PercentileAccumulator("percentile_cont");
                foreach(double value in values)accumulator.Step(SqlValue.FromReal(value),SqlValue.FromReal(fraction));
                double rank=fraction*(count-1);int lo=(int)rank,hi=rank==lo?lo:lo+1;
                // Independent sorted-rank oracle; let the pinned native engine
                // perform its host-specific interpolation (ARM64 FMADD versus
                // baseline x64 multiply/add), retaining exact result bits.
                var reference=native.Query("SELECT percentile_cont(v,?3) FROM (SELECT ?1 AS v UNION ALL SELECT ?2)",
                    NativeValue.From(sorted[lo]),NativeValue.From(sorted[hi]),NativeValue.From(rank-lo));
                Assert.That(reference.ResultCode,Is.Zero,reference.Error);
                double expected=reference.Rows[0][0].Real;
                Assert.That(accumulator.Value().Real,Is.EqualTo(expected),$"pattern {pattern}, p={fraction}");
            }
        }
    }

    [TestCase(TextEncoding.Utf8),TestCase(TextEncoding.Utf16LittleEndian),TestCase(TextEncoding.Utf16BigEndian)]
    public void SingleColumnDecodeKeepsWidthsOwnershipAndTrailingValidation(TextEncoding encoding)
    {
        SqlValue[] inputs=[SqlValue.Null,SqlValue.FromInteger(0),SqlValue.FromInteger(1),SqlValue.FromInteger(-99),
            SqlValue.FromInteger(16000),SqlValue.FromInteger(-1000000),SqlValue.FromInteger(1000000000),
            SqlValue.FromInteger(-10000000000),SqlValue.FromInteger(long.MaxValue),SqlValue.FromReal(-1.25),
            SqlValue.FromText("é🙂"),SqlValue.FromBlob([0,1,255])];
        var record=RecordCodec.Encode(inputs,encoding);var expected=RecordCodec.Decode(record,encoding);
        for(int i=0;i<inputs.Length;i++)
        {
            var actual=RecordCodec.DecodeColumn(record,i,encoding,out int count);
            Assert.That(count,Is.EqualTo(inputs.Length));Assert.That(actual.Type,Is.EqualTo(expected[i].Type));
            Assert.That(SqlValue.Compare(actual,expected[i],BuiltinCollation.Binary,encoding),Is.Zero);
        }
        foreach(byte[] malformed in new[]{record[..^1],record.Concat(new byte[]{0}).ToArray(),new byte[]{3,8,10},new byte[]{3,8,11}})
            Assert.That(Assert.Throws<EngineException>(()=>RecordCodec.DecodeColumn(malformed,0,encoding,out _))!.Code,Is.EqualTo(ResultCode.Corrupt));
        byte[] wide=RecordCodec.Encode(Enumerable.Range(0,143).Select(i=>SqlValue.FromInteger(i)).ToArray());
        Assert.That(RecordCodec.DecodeColumn(wide,142,TextEncoding.Utf8,out int columns).Integer,Is.EqualTo(142));
        Assert.That(columns,Is.EqualTo(143));
    }

    [Test]
    public void GroupedColumnPercentilesResumeAfterAnotherStatementChangesThePagerImage()
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:",new(){Storage=new(){CachePages=2,PageSize=512}});
        const string setup="CREATE TABLE t(k,v);CREATE INDEX ci ON t(k,v);CREATE TABLE u(x);INSERT INTO u VALUES(0);"+
            "WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<300) INSERT INTO t SELECT i%30,i FROM c";
        n.Execute(setup);m.Execute(setup);
        const string sql="SELECT k,median(v),percentile_cont(v,.25) FROM t INDEXED BY ci GROUP BY k ORDER BY k";
        var expected=n.Query(sql);List<SqlValue[]> actual=[];
        using(var statement=m.Prepare(sql).Statement!)
        {
            ResultCode code;
            while((code=statement.Step())==ResultCode.Row)
            {
                actual.Add(Enumerable.Range(0,3).Select(statement.CopyValue).ToArray());
                m.Execute("UPDATE u SET x=x+1");
            }
            Assert.That(code,Is.EqualTo(ResultCode.Done));
        }
        BuiltinFunctionTests.AssertRows(expected.Rows,actual);
        Assert.That(m.Query("SELECT x FROM u")[0][0].Integer,Is.EqualTo(30));
    }

    private sealed class ReentrantSum : AggregateFunction
    {
        private long _sum;
        public override void Step(FunctionContext context,ReadOnlySpan<SqlValue> arguments)
        {context.Database.Execute("UPDATE u SET x=x+1");_sum+=arguments[0].ToInteger();}
        public override void Finish(FunctionContext context)=>context.SetResult(_sum);
    }

    [Test]
    public void GeneralCoveringAggregatesRestoreAfterManagedCallbacks()
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){PageSize=512,CachePages=2}});
        db.Execute("CREATE TABLE t(k,v);CREATE INDEX ci ON t(k,v);CREATE TABLE u(x);INSERT INTO u VALUES(0);"+
            "WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<100) INSERT INTO t SELECT i%7,i FROM c");
        using var registration=db.RegisterAggregate("app_sum",1,()=>new ReentrantSum());
        var row=db.Query("SELECT app_sum(v),median(v) FROM t INDEXED BY ci")[0];
        Assert.That(row[0].Integer,Is.EqualTo(5050));Assert.That(row[1].Real,Is.EqualTo(50.5));
        Assert.That(db.Query("SELECT x FROM u")[0][0].Integer,Is.EqualTo(100));
    }

    [TestCase(100),TestCase(400)]
    public void InterruptedTransferRollsBackRowsAndStreamedIndexEntries(int stop)
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){PageSize=512,CachePages=1,UndoMemoryBytes=512}});
        db.Execute("CREATE TABLE a(id INTEGER PRIMARY KEY,v,g AS(length(v)) STORED);CREATE INDEX ai ON a(g);"+
            "CREATE TABLE b(id INTEGER PRIMARY KEY,v,g AS(length(v)) STORED);CREATE INDEX bi ON b(g);"+
            "WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<300) INSERT INTO a(id,v) SELECT i,zeroblob(100) FROM c;"+
            "INSERT INTO b(id,v) VALUES(-1,'old');BEGIN");
        int calls=0;db.SetProgressHandler(1,()=>++calls==stop);
        Assert.That(db.TryExecute("INSERT INTO b SELECT * FROM a"),Is.EqualTo(ResultCode.Interrupt));
        db.SetProgressHandler(0,null);
        Assert.That(db.Query("SELECT count(*) FROM b")[0][0].Integer,Is.EqualTo(1));
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
        db.Execute("INSERT INTO b SELECT * FROM a");
        Assert.That(db.Query("SELECT count(*) FROM b INDEXED BY bi")[0][0].Integer,Is.EqualTo(301));
    }

    [TestCase("k,v"),TestCase("k DESC,v DESC"),TestCase("v,k"),TestCase("k COLLATE NOCASE,v")]
    public void CoveringAggregatesKeepBareRowsAffinityFiltersDistinctAndGrouping(string terms)
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,k TEXT COLLATE NOCASE,v REAL,p REAL);"+
            "INSERT INTO t VALUES(1,'b',2,.5),(2,'A',7,.5),(3,'a',NULL,.5),(4,'c',-9,.5),(5,'B',2,.5),(6,NULL,1e30,.5);"+
            $"CREATE INDEX ci ON t({terms},id,p)";
        n.Execute(setup);m.Execute(setup);
        foreach(string projection in new[]{"id,k,v,median(v),percentile(v,50),percentile_disc(v,'0.5')",
            "median(DISTINCT v),median(v) FILTER(WHERE id%2=1),percentile_cont(v,p)",
            "median(v ORDER BY id DESC),min(v),max(v),id",
            "count(v),sum(v),avg(v),id,k","median(v/7),percentile_cont(-v,.25)"})
        foreach(string suffix in new[]{""," WHERE id>100"," WHERE v>0"})
        {
            string sql=$"SELECT {projection} FROM t INDEXED BY ci{suffix}";
            var expected=n.Query(sql);Assert.That(expected.ResultCode,Is.Zero,sql);
            try{BuiltinFunctionTests.AssertRows(expected.Rows,m.Query(sql));}
            catch(AssertionException error){Assert.Fail(sql+": "+error.Message);}
        }
        // GROUP BY does not promise scan direction or which spelling of a
        // NOCASE key supplies a bare column. Compare ordered aggregate results
        // with canonical keys, and test bare rows above on the same full scan.
        foreach(string projection in new[]{"median(v),percentile_cont(v,.5)",
            "median(DISTINCT v),median(v) FILTER(WHERE id%2=1)","min(v),max(v),count(v),sum(v),avg(v)"})
        {
            string sql=$"SELECT lower(k),{projection} FROM t INDEXED BY ci GROUP BY k ORDER BY k";
            BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,m.Query(sql));
        }
        n.Execute("DELETE FROM t");m.Execute("DELETE FROM t");
        const string empty="SELECT id,k,median(v),percentile_cont(v,'invalid') FROM t INDEXED BY ci";
        BuiltinFunctionTests.AssertRows(n.Query(empty).Rows,m.Query(empty));
    }

    [TestCase("'2'"),TestCase("x'32'"),TestCase("1e999"),TestCase("-1e999")]
    public void ColumnMedianStillRejectsNonNumericOrInfiniteInput(string value)
    {
        using var n=new NativeDatabase();using var m=Database.Open(":memory:");
        string setup=$"CREATE TABLE t(k,v);CREATE INDEX ci ON t(k,v);INSERT INTO t VALUES(1,1),(2,{value})";
        n.Execute(setup);m.Execute(setup);
        const string sql="SELECT median(v) FROM t INDEXED BY ci";
        var expected=n.Query(sql);var error=Assert.Throws<EngineException>(()=>m.Query(sql))!;
        Assert.That((int)error.Code,Is.EqualTo(expected.ExtendedCode));Assert.That(error.Message,Is.EqualTo(expected.Error));
    }

    [Test]
    public void ConstantFractionsAreValidatedOnFirstInputAndReboundAfterReset()
    {
        using var db=Database.Open(":memory:");
        db.Execute("CREATE TABLE t(k,v);CREATE INDEX ci ON t(k,v);INSERT INTO t VALUES(1,0),(2,10),(3,20)");
        using var s=db.Prepare("SELECT percentile_cont(v,?1) FROM t INDEXED BY ci").Statement!;
        foreach(double fraction in new[]{0.0,.25,.75,1.0})
        {s.Bind(1,fraction);Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));Assert.That(s.GetDouble(0),Is.EqualTo(20*fraction));s.Reset();}
        s.BindText(1,"invalid");Assert.That(s.Step(),Is.EqualTo(ResultCode.Error));s.Reset();
        db.Execute("DELETE FROM t");Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));Assert.That(s.CopyValue(0).Type,Is.EqualTo(StorageClass.Null));s.Reset();
        db.Execute("INSERT INTO t VALUES(1,NULL)");Assert.That(s.Step(),Is.EqualTo(ResultCode.Error));
    }

    [Test]
    public void FusedMedianHonorsCancellationAndResumesOnReset()
    {
        using var db=Database.Open(":memory:");
        db.Execute("CREATE TABLE t(k,v);CREATE INDEX ci ON t(k,v);WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<1000) INSERT INTO t SELECT i%11,i FROM c");
        using var s=db.Prepare("SELECT median(v) FROM t INDEXED BY ci").Statement!;
        int progress=0;db.SetProgressHandler(10,()=>++progress==20);
        Assert.That(s.Step(),Is.EqualTo(ResultCode.Interrupt));s.Reset();db.SetProgressHandler(0,null);
        Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));Assert.That(s.GetDouble(0),Is.EqualTo(500.5));
    }

    [TestCase(0,32),TestCase(512,32),TestCase(1536,800),TestCase(4096,32)]
    [TestCase(0,2400),TestCase(512,2400)]
    public void StreamingGeneratedTransferKeepsOverflowIndexesAndRollbackWithTinyCaches(int undoBudget,int payload)
    {
        using var n=new NativeDatabase();
        using var m=Database.Open(":memory:",new(){Storage=new(){PageSize=512,CachePages=1,UndoMemoryBytes=undoBudget}});
        string setup="PRAGMA page_size=512;"+
            "CREATE TABLE a(id INTEGER PRIMARY KEY,v TEXT,g AS(length(v)) STORED,h AS(substr(v,1,5)) VIRTUAL);"+
            "CREATE TABLE b(k INTEGER PRIMARY KEY,w TEXT,n AS(length(w)) STORED,s AS(substr(w,1,5)) VIRTUAL);"+
            "CREATE INDEX ai ON a(g DESC,id);CREATE INDEX bi ON b(n DESC,k);"+
            "CREATE INDEX at ON a(v COLLATE NOCASE);CREATE INDEX bt ON b(w COLLATE NOCASE);"+
            $"WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<90) INSERT INTO a(id,v) SELECT i*2,printf('%05d',i)||hex(zeroblob({payload}/2+i%7)) FROM c;"+
            "INSERT INTO b(k,w) VALUES(-3,'old'),(1,'existing');BEGIN;SAVEPOINT before";
        n.Execute(setup);m.Execute(setup);
        List<long> updates=[];m.SetUpdateHook(e=>updates.Add(e.RowId));
        for(int pass=0;pass<2;pass++)
        {
            n.Execute("INSERT INTO b SELECT * FROM a");m.Execute("INSERT INTO b SELECT * FROM a");
            foreach(string sql in new[]{"SELECT * FROM b ORDER BY k","SELECT k,n FROM b INDEXED BY bi ORDER BY n DESC,k",
                "SELECT k,w FROM b INDEXED BY bt ORDER BY w COLLATE NOCASE","PRAGMA integrity_check"})
                BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,m.Query(sql));
            if(pass==0){n.Execute("ROLLBACK TO before");m.Execute("ROLLBACK TO before");}
        }
        Assert.That(updates,Is.EqualTo(Enumerable.Range(1,90).Select(i=>(long)i*2).Concat(Enumerable.Range(1,90).Select(i=>(long)i*2))));
        n.Execute("RELEASE before;COMMIT");m.Execute("RELEASE before;COMMIT");
        BuiltinFunctionTests.AssertRows(n.Query("SELECT changes(),last_insert_rowid()").Rows,m.Query("SELECT changes(),last_insert_rowid()"));
        string directory=StorageTests.NewDirectory();
        try
        {
            string path=Path.Combine(directory,"copied.db");File.WriteAllBytes(path,m.Serialize());
            using var reopened=new NativeDatabase(path);
            Assert.That(reopened.Query("PRAGMA integrity_check").Rows[0][0].Text,Is.EqualTo("ok"));
        }
        finally{Directory.Delete(directory,true);}
    }
}
