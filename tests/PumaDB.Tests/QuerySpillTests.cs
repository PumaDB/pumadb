using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture,NonParallelizable]
public sealed class QuerySpillTests
{
    [TestCase(1024)] [TestCase(65536)]
    public void SpilledRowsRetainOwnedPayloadsAcrossAppendsAndReplacements(int budget)
    {
        var vfs = new MemoryVfs();
        var expected = Enumerable.Range(0, 160).Select(i => new SqlValue[]
        {
            SqlValue.FromInteger(i),
            SqlValue.FromText(i + new string((char)('a' + i % 26), i % 13 == 0 ? 70000 : 73)),
            SqlValue.FromBlob(Enumerable.Repeat((byte)i, i % 17 == 0 ? 6000 : 11).ToArray()),
            i % 3 == 0 ? SqlValue.Null : SqlValue.FromReal(i + 0.25)
        }).ToArray();
        SqlValue[][] retained;
        using (var rows = new EphemeralRowStore(budget, vfs))
        {
            foreach (var row in expected) rows.Add(row);
            Assert.That(rows.Spilled, Is.True);
            retained = rows.ToArray();
            for (int i = expected.Length - 1; i >= 0; i--)
            {
                CheckRow(rows[i], expected[i]);
                // Replacing long overflow records by short records and vice
                // versa must not change previously returned owned values.
                var replacement = expected[(i + 1) % expected.Length];
                rows.Set(i, replacement);
                CheckRow(rows[i], replacement);
            }
            Assert.That(rows.Select(r => r[0].Integer), Is.EqualTo(expected.Skip(1).Concat(expected.Take(1)).Select(r => r[0].Integer)));
            Assert.That(rows.SpillBytes, Is.GreaterThan(0));
        }
        for (int i = 0; i < expected.Length; i++) CheckRow(retained[i], expected[i]);
        foreach (string path in vfs.Operations.Where(o => o.Kind == VfsOperationKind.Open).Select(o => o.Path).Distinct())
            Assert.That(vfs.Exists(path), Is.False, path);
        static void CheckRow(SqlValue[] actual, SqlValue[] expected)
        {
            Assert.That(actual.Select(v => v.Type), Is.EqualTo(expected.Select(v => v.Type)));
            Assert.That(actual[0].Integer, Is.EqualTo(expected[0].Integer));
            Assert.That(actual[1].GetText(), Is.EqualTo(expected[1].GetText()));
            Assert.That(actual[2].Bytes.ToArray(), Is.EqualTo(expected[2].Bytes.ToArray()));
            if (expected[3].Type != StorageClass.Null)
                Assert.That(BitConverter.DoubleToInt64Bits(actual[3].Real), Is.EqualTo(BitConverter.DoubleToInt64Bits(expected[3].Real)));
        }
    }

    [TestCase(1024)] [TestCase(2048)] [TestCase(4096)] [TestCase(8192)]
    public void AutomaticLookupKeepsDuplicateOrderAndOverflowPayloadsAtTinyBudgets(int budget)
    {
        var vfs=new MemoryVfs();
        using(var lookup=new EphemeralLookup([BuiltinCollation.NoCase],budget,vfs))
        {
            // Repeated keys cross leaf/interior boundaries; occasional long
            // payloads also exercise overflow on small temporary pages.
            for(int i=0;i<600;i++)
                lookup.Add([SqlValue.FromText((i%2==0?"A":"a")+(i%17))],
                    [SqlValue.FromInteger(i),SqlValue.FromBlob(Enumerable.Repeat((byte)i,i%19==0?1400:3).ToArray())]);
            for(int key=0;key<17;key++)
            {
                var rows=lookup.Find([SqlValue.FromText("a"+key)]).ToArray();
                Assert.That(rows.Select(r=>r[0].Integer),Is.EqualTo(Enumerable.Range(0,600).Where(i=>i%17==key).Select(i=>(long)i)));
                foreach(var row in rows)
                {
                    int value=(int)row[0].Integer;
                    Assert.That(row[1].Bytes.ToArray(),Is.EqualTo(Enumerable.Repeat((byte)value,value%19==0?1400:3).ToArray()));
                }
            }
            Assert.That(lookup.Find([SqlValue.Null]),Is.Empty);
            Assert.That(lookup.Find([SqlValue.FromText("absent")]),Is.Empty);
            Assert.That(lookup.SpillBytes,Is.GreaterThan(0));
        }
        foreach(string path in vfs.Operations.Where(o=>o.Kind==VfsOperationKind.Open).Select(o=>o.Path).Distinct())
            Assert.That(vfs.Exists(path),Is.False,path);
    }

    [TestCase(1024)] [TestCase(2*1024*1024)]
    public void LimitedWindowOutputKeepsFullPartitionsPeersAndAnnotations(int budget)
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=budget});using var native=new NativeDatabase();
        string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,k TEXT COLLATE NOCASE,v INTEGER);INSERT INTO t VALUES"+
            string.Join(',',Enumerable.Range(1,100).Select(i=>$"({i},'{(i%2==0?"A":"a")}{i%3}',{(i%11==0?"NULL":(i%17).ToString())})"));
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{
            "SELECT id,row_number() OVER(PARTITION BY k ORDER BY v,id) FROM t ORDER BY id DESC LIMIT 9 OFFSET 13",
            "SELECT id,row_number() OVER(ORDER BY v,id),rank() OVER(ORDER BY v),sum(v) OVER(PARTITION BY k) FROM t ORDER BY id LIMIT 13 OFFSET 7",
            "SELECT DISTINCT row_number() OVER(PARTITION BY k ORDER BY id) AS rn FROM t ORDER BY rn DESC LIMIT 8 OFFSET 3",
            "SELECT id,row_number() OVER(ORDER BY id ROWS BETWEEN 2 FOLLOWING AND 3 FOLLOWING EXCLUDE GROUP) FROM t ORDER BY id LIMIT 7 OFFSET 4",
            "SELECT id,sum(v) OVER(ORDER BY id ROWS BETWEEN 2 PRECEDING AND 4 FOLLOWING) FROM t ORDER BY v DESC NULLS FIRST,id LIMIT 8 OFFSET 5",
            "SELECT id,row_number() OVER(ORDER BY id) FROM t ORDER BY id LIMIT 9223372036854775807 OFFSET 95"})
        {
            var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,sql);
            SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));
        }
    }
    [TestCase(0,4096)] [TestCase(2,4096)] [TestCase(0,1024)] [TestCase(2,1024)]
    public void LimitedSortKeepsStableWinnersAndSpillsGrowingPayloads(int workers,int budget)
    {
        var vfs=new MemoryVfs();
        using(var sorter=new RecordSorter(vfs,budget,workers,Comparer<RecordSorter.Entry>.Create((a,b)=>
        {int c=SqlValue.Compare(a.Keys[0],b.Keys[0]);return c!=0?c:a.Sequence.CompareTo(b.Sequence);}),maximumRows:4))
        {
            var expected=new List<(int Key,int Row)>();
            for(int i=0;i<100;i++)
            {
                int key=i<80?i%11+10:i%3;expected.Add((key,i));
                sorter.Add([SqlValue.FromInteger(key)],[SqlValue.FromInteger(i),SqlValue.FromText(new string('x',i<80?4:600))]);
            }
            Assert.That(sorter.Read().Take(4).Select(e=>e.Values[0].Integer),Is.EqualTo(expected.OrderBy(e=>e.Key).ThenBy(e=>e.Row).Take(4).Select(e=>(long)e.Row)));
            Assert.That(sorter.PeakResidentBytes,Is.LessThanOrEqualTo(budget));
            if(budget==1024 || workers==2)Assert.That(sorter.SpillBytes,Is.GreaterThan(0));
        }
        foreach(var path in vfs.Operations.Where(o=>o.Kind==VfsOperationKind.Open).Select(o=>o.Path).Distinct())Assert.That(vfs.Exists(path),Is.False);
    }
    [TestCase(1024)] [TestCase(65536)]
    public void LimitedSortHonorsOffsetCollationNullsAndOwnedProjection(int budget)
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=budget});using var native=new NativeDatabase();
        string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,k TEXT COLLATE NOCASE);INSERT INTO t VALUES"+
            string.Join(',',Enumerable.Range(1,80).Select(i=>$"({i},{(i%7==0?"NULL":"'"+(i%2==0?"A":"a")+(i%9)+"'")})"));
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{"SELECT id,k FROM t ORDER BY k DESC NULLS FIRST,id LIMIT 9 OFFSET 13","SELECT DISTINCT k FROM t ORDER BY k LIMIT 4 OFFSET 2","SELECT id,k FROM t ORDER BY k,id LIMIT 9223372036854775807 OFFSET 1"})
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
    }
    [Test]
    public void EqualReplacementChargesItsNewPayloadBeforeSpilling()
    {
        using var set=new EphemeralKeySet([BuiltinCollation.RTrim],1024,new MemoryVfs());
        set.Add([SqlValue.FromText("key")]);Assert.That(set.Spilled,Is.False);
        string replacement="key"+new string(' ',5000);
        Assert.That(set.Add([SqlValue.FromText(replacement)],replace:true),Is.False);
        Assert.That(set.Spilled,Is.True);Assert.That(set.Read().Single()[0].GetText(),Is.EqualTo(replacement));
    }
    [TestCase(0)] [TestCase(2)]
    public void WindowPartitionsFramesAndAnnotationsSurviveSpill(int workers)
    {
        var vfs=new MemoryVfs();using var db=Database.Open(":memory:",new(){Vfs=vfs,QueryMemoryBytes=1024});using var native=new NativeDatabase();
        db.Limits.Set(LimitCategory.WorkerThreads,workers);
        string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,k TEXT COLLATE NOCASE,v INT);INSERT INTO t VALUES"+
            string.Join(',',Enumerable.Range(1,70).Select(i=>$"({i},'{(i%2==0?"A":"a")}{i%3}',{(i%11==0?"NULL":(i%13).ToString())})"));
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{
            "SELECT id,row_number() OVER (PARTITION BY k ORDER BY v,id),sum(v) OVER (ORDER BY id ROWS BETWEEN 4 PRECEDING AND 2 FOLLOWING) FROM t ORDER BY id",
            "SELECT id,rank() OVER w,dense_rank() OVER w,cume_dist() OVER w,percent_rank() OVER w FROM t WINDOW w AS (PARTITION BY k ORDER BY v) ORDER BY id",
            "SELECT id,group_concat(k) OVER (ORDER BY id ROWS BETWEEN 2 PRECEDING AND 3 FOLLOWING EXCLUDE TIES),min(v) OVER (ORDER BY id ROWS 3 PRECEDING) FROM t ORDER BY id",
            "SELECT id,first_value(v) OVER w,last_value(v) OVER w,nth_value(v,2) OVER w FROM t WINDOW w AS (ORDER BY v GROUPS BETWEEN 1 PRECEDING AND 1 FOLLOWING EXCLUDE GROUP) ORDER BY id",
            "SELECT id,sum(v) OVER (ORDER BY v RANGE BETWEEN 1 PRECEDING AND 2 FOLLOWING),lag(k) OVER (ORDER BY id),lead(k) OVER (ORDER BY id) FROM t ORDER BY id",
            "SELECT k,count(*),sum(count(*)) OVER (ORDER BY k),row_number() OVER (ORDER BY count(*),k) FROM t GROUP BY k ORDER BY k"})
        {var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));}
        using(var statement=db.Prepare("SELECT id,row_number() OVER (PARTITION BY k ORDER BY v) FROM t").Statement!)
        {Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));statement.Reset();Assert.That(statement.GetStatus(StatementStatus.SpillBytes),Is.GreaterThan(0));}
        foreach(string path in vfs.Operations.Where(o=>o.Kind==VfsOperationKind.Open).Select(o=>o.Path).Distinct())Assert.That(vfs.Exists(path),Is.False,path);
    }
    [Test]
    public void JoinedGroupingAndAutomaticIndexesSpillWithoutLosingRows()
    {
        var vfs=new MemoryVfs();using var db=Database.Open(":memory:",new(){Vfs=vfs,QueryMemoryBytes=1024});using var native=new NativeDatabase();
        string setup="CREATE TABLE a(id INTEGER PRIMARY KEY,k INT,s TEXT COLLATE NOCASE);CREATE TABLE b(id INTEGER PRIMARY KEY,k INT);"+
            "INSERT INTO a VALUES"+string.Join(',',Enumerable.Range(1,90).Select(i=>$"({i},{i%13},'{new string('x',100)}{i%5}')"))+";"+
            "INSERT INTO b VALUES"+string.Join(',',Enumerable.Range(1,80).Select(i=>$"({i},{i%17})"))+";";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{
            "SELECT a.k,count(*),sum(b.id),group_concat(DISTINCT a.s) FROM a JOIN b ON a.k=b.k GROUP BY a.k ORDER BY a.k",
            "SELECT a.id,b.id FROM a FULL JOIN b ON a.k=b.k ORDER BY a.id,b.id",
            "WITH x AS MATERIALIZED (SELECT k,s FROM a) SELECT l.s,r.s FROM x l JOIN x r ON l.k=r.k ORDER BY l.s,r.s LIMIT 70"})
        {
            var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));
        }
        using(var statement=db.Prepare("WITH x AS MATERIALIZED (SELECT k,s FROM a) SELECT l.s FROM x l JOIN x r ON l.k=r.k").Statement!)
        {Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));statement.Reset();Assert.That(statement.GetStatus(StatementStatus.SpillBytes),Is.GreaterThan(0));}
        foreach(string path in vfs.Operations.Where(o=>o.Kind==VfsOperationKind.Open).Select(o=>o.Path).Distinct())Assert.That(vfs.Exists(path),Is.False,path);
    }
    [TestCase(0)] [TestCase(2)]
    public void ExternalSortDistinctAndCompoundsMatchNativeWithSmallBudget(int workers)
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=2048});using var native=new NativeDatabase();
        string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,k INT,label TEXT COLLATE NOCASE);INSERT INTO t VALUES"+
            string.Join(',',Enumerable.Range(1,350).Select(i=>$"({i},{i%17},'{(i%3==0?"A":"a")}{i%29:D3}{new string('x',180)}')"));
        db.Execute(setup);native.Execute(setup);db.Limits.Set(LimitCategory.WorkerThreads,workers);
        string[] queries=["SELECT id,label FROM t ORDER BY label DESC,id LIMIT 200 OFFSET 13","SELECT DISTINCT label FROM t ORDER BY label","SELECT label FROM t WHERE k<4 UNION SELECT label FROM t WHERE k>12 ORDER BY 1","SELECT label FROM t WHERE k<4 INTERSECT SELECT label FROM t WHERE k>12 ORDER BY 1","SELECT label FROM t WHERE k<4 EXCEPT SELECT label FROM t WHERE k>12 ORDER BY 1"];
        foreach(string sql in queries)
        {var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));}
        using var statement=db.Prepare(queries[0]).Statement!;
        while(statement.Step()==ResultCode.Row){}
        Assert.That(statement.GetStatus(StatementStatus.SpillBytes),Is.GreaterThan(0));
        Assert.That(statement.GetStatus(StatementStatus.Sorts),Is.EqualTo(1));
        statement.Reset();Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));statement.Reset();
    }
    [Test]
    public void SorterBoundsRunsKeepsStableTiesAndDeletesTemporaryFiles()
    {
        var vfs=new MemoryVfs();
        using(var sorter=new RecordSorter(vfs,4096,2,Comparer<RecordSorter.Entry>.Create((a,b)=>
        {int c=SqlValue.Compare(a.Keys[0],b.Keys[0]);return c!=0?c:a.Sequence.CompareTo(b.Sequence);})))
        {
            for(int i=0;i<1000;i++)sorter.Add([SqlValue.FromInteger(i%7)],[SqlValue.FromInteger(i)]);
            var actual=sorter.Read().Select(r=>r.Values[0].Integer).ToArray();
            Assert.That(actual,Is.EqualTo(Enumerable.Range(0,1000).OrderBy(i=>i%7).Select(i=>(long)i)));
            Assert.That(sorter.SpillBytes,Is.GreaterThan(0));
            Assert.That(sorter.PeakResidentBytes,Is.LessThanOrEqualTo(4096));
        }
    }
    [TestCase(0)] [TestCase(2)]
    public void SorterFailureDrainsWorkersAndDeletesEveryRun(int workers)
    {
        var vfs=new MemoryVfs();var sorter=new RecordSorter(vfs,2048,workers,Comparer<RecordSorter.Entry>.Create((a,b)=>a.Sequence.CompareTo(b.Sequence)));
        vfs.EnqueueFault(new(VfsOperationKind.Write,Skip:2));bool failed=false;
        try {for(int i=0;i<200;i++)sorter.Add([],[SqlValue.FromText(new string('x',200))]);_=sorter.Read().ToArray();}
        catch(VfsException){failed=true;}
        finally {try{sorter.Dispose();}catch(VfsException){failed=true;}}
        Assert.That(failed,Is.True);
        foreach(string path in vfs.Operations.Where(o=>o.Kind==VfsOperationKind.Open).Select(o=>o.Path).Distinct())Assert.That(vfs.Exists(path),Is.False,path);
    }
    [TestCase(0),TestCase(2)]
    public void MultipleMergePassesKeepRunBoundariesSubtypesAndOwnedResults(int workers)
    {
        var vfs=new MemoryVfs();var comparer=Comparer<RecordSorter.Entry>.Create((a,b)=>
        {int order=SqlValue.Compare(a.Keys[0],b.Keys[0]);return order!=0?order:a.Sequence.CompareTo(b.Sequence);});
        const int count=1700;int budget=workers==0?1024:3072;
        using(var sorter=new RecordSorter(vfs,budget,workers,comparer))
        {
            for(int i=0;i<count;i++)sorter.Add([SqlValue.FromInteger(i%13)],
                [SqlValue.FromInteger(i),SqlValue.FromText("row-"+i).WithMetadata(74)]);
            var results=sorter.Read().ToArray();
            Assert.That(results.Select(r=>r.Values[0].Integer),Is.EqualTo(Enumerable.Range(0,count).OrderBy(i=>i%13).Select(i=>(long)i)));
            foreach(var result in results)
            {Assert.That(result.Values[1].GetText(),Is.EqualTo("row-"+result.Values[0].Integer));Assert.That(result.Values[1].Subtype,Is.EqualTo(74));}
            Assert.That(sorter.PeakResidentBytes,Is.LessThanOrEqualTo(budget));
        }
        var paths=vfs.Operations.Where(o=>o.Kind==VfsOperationKind.Open).Select(o=>o.Path).Distinct().ToArray();
        // More than 256 initial runs require at least two merge passes. The
        // synchronous writer shares one spool, instead of hundreds of files.
        if(workers==0)Assert.That(paths.Length,Is.LessThan(50));
        foreach(string path in paths)Assert.That(vfs.Exists(path),Is.False,path);
    }
    [Test]
    public void ResetAndInterruptReleaseSpilledRuns()
    {
        var vfs=new MemoryVfs();using var db=Database.Open(":memory:",new(){Vfs=vfs,QueryMemoryBytes=1024});
        db.Execute("CREATE TABLE t(v);INSERT INTO t VALUES"+string.Join(',',Enumerable.Range(1,150).Select(i=>$"({i})")));
        using(var statement=db.Prepare("SELECT v FROM t ORDER BY v DESC").Statement!)
        {Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));statement.Reset();Assert.That(statement.GetStatus(StatementStatus.SpillBytes),Is.GreaterThan(0));}
        foreach(string path in vfs.Operations.Where(o=>o.Kind==VfsOperationKind.Open).Select(o=>o.Path).Distinct())Assert.That(vfs.Exists(path),Is.False,path);
        using(var interrupted=db.Prepare("SELECT v FROM t ORDER BY v DESC").Statement!)
        {Assert.That(interrupted.Step(),Is.EqualTo(ResultCode.Row));db.Interrupt();Assert.That(interrupted.Step(),Is.EqualTo(ResultCode.Interrupt));Assert.That(interrupted.Reset(),Is.EqualTo(ResultCode.Interrupt));}
        foreach(string path in vfs.Operations.Where(o=>o.Kind==VfsOperationKind.Open).Select(o=>o.Path).Distinct())Assert.That(vfs.Exists(path),Is.False,path);
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer,Is.EqualTo(150));
    }

    [Test]
    public void EphemeralIndexPreservesNumericCollationEqualityAndReplacement()
    {
        using var set=new EphemeralKeySet([BuiltinCollation.NoCase],1024);
        for(int i=0;i<100;i++)set.Add([SqlValue.FromText("key"+i)]);
        Assert.That(set.Spilled,Is.True);
        Assert.That(set.Add([SqlValue.FromText("KEY3")],replace:true),Is.False);
        Assert.That(set.Read().Single(r=>r[0].GetText().Equals("KEY3",StringComparison.OrdinalIgnoreCase))[0].GetText(),Is.EqualTo("KEY3"));
        Assert.That(set.Add([SqlValue.FromInteger(1)]),Is.True);
        Assert.That(set.Add([SqlValue.FromReal(1)],replace:true),Is.False);
        Assert.That(set.Contains([SqlValue.FromInteger(1)]),Is.True);
        Assert.That(set.Remove([SqlValue.FromReal(1)]),Is.True);
        Assert.That(set.Contains([SqlValue.FromInteger(1)]),Is.False);
    }
}
