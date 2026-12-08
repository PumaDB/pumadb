using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class VirtualBetweenTests
{
    private sealed class RangeModule(int mode):VirtualTableModule
    {
        internal int NextCalls;
        internal VirtualIndexInfo? Plan;
        public override bool EponymousOnly=>true;
        public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)=>new Table(this,mode);
    }
    private sealed class Table(RangeModule module,int mode):VirtualTable
    {
        public override string Declaration=>"CREATE TABLE x(value INTEGER)";
        public override void BestIndex(VirtualIndexInfo info)
        {
            module.Plan=info;int argument=0;
            foreach(var c in info.Constraints)
            {
                int bit=c.Operator==VirtualConstraintOperator.GreaterOrEqual?1:c.Operator==VirtualConstraintOperator.LessOrEqual?2:0;
                if(c.Usable && (bit&mode)!=0){c.ArgumentIndex=++argument;c.Omit=true;info.IndexNumber|=bit;}
            }
        }
        public override VirtualTableCursor Open()=>new Cursor(module);
    }
    private sealed class Cursor(RangeModule module):VirtualTableCursor
    {
        private long current,last;
        public override void Filter(int number,string? text,IReadOnlyList<VirtualTableArgument> args)
        {
            int at=0;current=0;last=19;
            if((number&1)!=0){var v=args[at++].Value;if(v.Type==StorageClass.Null)last=-1;else current=Math.Max(0,v.ToInteger());}
            if((number&2)!=0){var v=args[at].Value;if(v.Type==StorageClass.Null)last=-1;else last=Math.Min(last,v.ToInteger());}
        }
        public override bool Eof=>current>last;
        public override long RowId=>current;
        public override SqlValue Column(int column)=>SqlValue.FromInteger(current);
        public override void Next(){module.NextCalls++;current++;}
    }
    [TestCase(1)][TestCase(2)][TestCase(3)]
    public void BetweenIsOmittedOnlyWhenBothRangeChildrenAreEnforced(int mode)
    {
        using var db=Database.Open(":memory:");var module=new RangeModule(mode);db.RegisterModule("ranges",module);
        Assert.That(db.Query("SELECT value FROM ranges WHERE value BETWEEN 3 AND 7 ORDER BY value").Select(r=>r[0].Integer),Is.EqualTo(new long[]{3,4,5,6,7}));
        Assert.That(module.Plan!.Constraints.Count(c=>c.Operator is VirtualConstraintOperator.GreaterOrEqual or VirtualConstraintOperator.LessOrEqual),Is.EqualTo(2));
        if(mode==3)Assert.That(module.NextCalls,Is.EqualTo(5));
        foreach(string predicate in new[]{"value BETWEEN NULL AND 7","value BETWEEN 3 AND NULL","value BETWEEN 7 AND 3"})Assert.That(db.Query("SELECT value FROM ranges WHERE "+predicate),Is.Empty);
        Assert.That(db.Query("SELECT value FROM ranges WHERE value NOT BETWEEN 3 AND 7").Count,Is.EqualTo(15));
        Assert.That(module.Plan!.Constraints.Any(c=>c.Operator is VirtualConstraintOperator.GreaterOrEqual or VirtualConstraintOperator.LessOrEqual),Is.False);
        Assert.That(db.Query("SELECT value FROM ranges WHERE value BETWEEN ?1 AND ?2 LIMIT 2",SqlValue.FromInteger(5),SqlValue.FromInteger(8)).Select(r=>r[0].Integer),Is.EqualTo(new long[]{5,6}));
    }
    [TestCase("fts4")][TestCase("fts5")][TestCase("rtree")]
    public void BuiltinRangesPreserveAffinityNullsAndMutationResults(string module)
    {
        using var managed=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup=module=="rtree"?"CREATE VIRTUAL TABLE f USING rtree(id,a,b);WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<500) INSERT INTO f SELECT x,x,x+0.5 FROM s":"CREATE VIRTUAL TABLE f USING "+module+"(a,b);WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<500) INSERT INTO f(rowid,a,b) SELECT x,'alpha beta','row'||x FROM s";
        managed.Execute(setup);native.Execute(setup);
        foreach(string bounds in new[]{"3 AND 8","3.5 AND 8.5","'3' AND '8'","NULL AND 8","3 AND NULL","8 AND 3","-9223372036854775808 AND 9223372036854775807"})
        foreach(string order in new[]{"ASC","DESC"})
        {
            string sql="SELECT rowid,a,b FROM f WHERE rowid BETWEEN "+bounds+" ORDER BY rowid "+order+" LIMIT 7 OFFSET 1";
            BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,managed.Query(sql));
        }
        string update=module=="rtree"?"UPDATE f SET a=a+1,b=b+1 WHERE rowid BETWEEN 31 AND 79":"UPDATE f SET a='changed',b='value' WHERE rowid BETWEEN 31 AND 79";
        managed.Execute(update);native.Execute(update);managed.Execute("DELETE FROM f WHERE rowid BETWEEN 100 AND 131");native.Execute("DELETE FROM f WHERE rowid BETWEEN 100 AND 131");
        BuiltinFunctionTests.AssertRows(native.Query("SELECT rowid,a,b FROM f ORDER BY rowid").Rows,managed.Query("SELECT rowid,a,b FROM f ORDER BY rowid"));
    }
}
