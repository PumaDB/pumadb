using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture,NonParallelizable]
public sealed class VirtualTableTests
{
    private sealed class SeriesModule:VirtualTableModule
    {
        internal readonly List<VirtualIndexInfo> Plans=[];
        public override bool EponymousOnly=>true;
        public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)=>new Series(Plans);
    }
    private sealed class Series(List<VirtualIndexInfo> plans):VirtualTable
    {
        public override string Declaration=>"CREATE TABLE x(value INTEGER,start INTEGER HIDDEN,stop INTEGER HIDDEN)";
        public override void BestIndex(VirtualIndexInfo info)
        {
            plans.Add(info);int arg=0;
            foreach(int column in new[]{1,2})
            {
                var constraint=info.Constraints.FirstOrDefault(c=>c.Column==column && c.Usable && c.Operator==VirtualConstraintOperator.Equal);
                if(constraint is null) continue;
                constraint.ArgumentIndex=++arg;constraint.Omit=true;constraint.HandleIn=constraint.IsIn;
                info.IndexNumber|=1<<column;
            }
            info.EstimatedCost=10;info.EstimatedRows=10;
        }
        public override VirtualTableCursor Open()=>new SeriesCursor();
    }
    private sealed class SeriesCursor:VirtualTableCursor
    {
        private long start,stop,current;private IEnumerator<SqlValue>? starts;
        public override void Filter(int number,string? text,IReadOnlyList<VirtualTableArgument> args)
        {
            int i=0;start=0;stop=10;starts=null;
            if((number&2)!=0){var a=args[i++];if(a.InValues is { } list){starts=list.GetEnumerator();if(starts.MoveNext())start=starts.Current.ToInteger();else start=11;}else start=a.Value.ToInteger();}
            if((number&4)!=0)stop=args[i].Value.ToInteger();current=start;
        }
        public override bool Eof=>current>stop;
        public override long RowId=>current;
        public override SqlValue Column(int column)=>SqlValue.FromInteger(column==0?current:column==1?start:stop);
        public override void Next(){current++;if(current>stop && starts?.MoveNext()==true){start=starts.Current.ToInteger();current=start;}}
        public override void Dispose()=>starts?.Dispose();
    }
    [Test]
    public void RowidExtremumDoesNotStopWhenModuleDeclinesRequestedOrder()
    {
        using var db = Database.Open(":memory:");
        var module = new SeriesModule();
        db.RegisterModule("series", module);
        Assert.That(db.Query("SELECT max(rowid) FROM series(3,7)")[0][0].Integer, Is.EqualTo(7));
        Assert.That(module.Plans[^1].OrderBy.Select(o => (o.Column, o.Descending)),
            Is.EqualTo(new[] { (-1, true) }));
        Assert.That(module.Plans[^1].OrderByConsumed, Is.False);
        Assert.That(db.Query("SELECT min(rowid),max(rowid) FROM series(3,7)")[0].Select(v => v.Integer),
            Is.EqualTo(new long[] { 3, 7 }));
    }

    [Test]
    public void EponymousHiddenArgumentsPlanningAndCorrelatedExecution()
    {
        using var db=Database.Open(":memory:");var module=new SeriesModule();db.RegisterModule("series",module);
        Assert.That(db.Query("SELECT * FROM series(3,7)").Select(r=>r[0].Integer),Is.EqualTo(new long[]{3,4,5,6,7}));
        Assert.That(module.Plans.Any(p=>p.Constraints.Any(c=>c.RightHandSide?.Integer==3)),Is.True);
        db.Execute("CREATE TABLE t(x);INSERT INTO t VALUES(2),(4)");
        var rows=db.Query("SELECT t.x,s.value FROM t JOIN series(t.x,t.x+1) s ORDER BY t.x,s.value");
        Assert.That(rows.Select(r=>(r[0].Integer,r[1].Integer)),Is.EqualTo(new[]{(2L,2L),(2L,3L),(4L,4L),(4L,5L)}));
        Assert.That(db.Query("SELECT value FROM series WHERE start IN (2,4) AND stop=4 ORDER BY value").Select(r=>r[0].Integer),Is.EqualTo(new long[]{2,3,4,4}));
        using var prepared=db.Prepare("SELECT DISTINCT value FROM series(1,3) ORDER BY value").Statement!;
        Assert.That(prepared.GetQueryPlan()[0].Detail,Does.Contain("VIRTUAL TABLE INDEX"));
        Assert.That(module.Plans[^1].DistinctMode,Is.EqualTo(3));
    }
    private sealed class MemoryModule:VirtualTableModule
    {
        internal readonly MemoryTable Table=new();
        public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)=>Table;
    }
    private sealed class MemoryTable:VirtualTable
    {
        internal SortedDictionary<long,SqlValue> Rows=[];internal List<string> Events=[];
        internal bool FailSync,BusySync,Disposed;
        private SortedDictionary<long,SqlValue>? original;private readonly Dictionary<int,SortedDictionary<long,SqlValue>> snapshots=[];
        public override string Declaration=>"CREATE TABLE x(value TEXT)";
        public override bool ReadOnly=>false;
        public override void BestIndex(VirtualIndexInfo info){info.EstimatedRows=Rows.Count;}
        public override VirtualTableCursor Open()=>new MemoryCursor(Rows.ToArray());
        public override long Update(VirtualTableUpdate update)
        {
            long rowid=update.NewRowId??(Rows.Count==0?1:Rows.Keys.Max()+1);
            if(!update.Delete && Rows.ContainsKey(rowid) && update.OldRowId!=rowid && update.Conflict!=ConflictAction.Replace)throw new EngineException(ResultCode.Constraint,"duplicate rowid");
            if(update.OldRowId is long old)Rows.Remove(old);
            if(!update.Delete)Rows[rowid]=update.Values![0];return rowid;
        }
        public override void Begin(){Events.Add("begin");original=new(Rows);}
        public override void Sync(){Events.Add("sync");if(BusySync)throw new EngineException(ResultCode.Busy,"database is locked");if(FailSync)throw new EngineException(ResultCode.Error,"sync failure");}
        public override void Commit(){Events.Add("commit");original=null;snapshots.Clear();}
        public override void Rollback(){Events.Add("rollback");if(original is not null)Rows=original;original=null;snapshots.Clear();}
        public override void Savepoint(int id){Events.Add("save:"+id);snapshots[id]=new(Rows);}
        public override void RollbackTo(int id){Events.Add("back:"+id);Rows=new(snapshots[id]);foreach(int k in snapshots.Keys.Where(k=>k>id).ToArray())snapshots.Remove(k);}
        public override void Release(int id){Events.Add("release:"+id);foreach(int k in snapshots.Keys.Where(k=>k>=id).ToArray())snapshots.Remove(k);}
        public override void Destroy()=>Events.Add("destroy");
        public override void Rename(string name)=>Events.Add("rename:"+name);
        public override void Dispose(){Disposed=true;Events.Add("dispose");}
    }
    private sealed class MemoryCursor(KeyValuePair<long,SqlValue>[] rows):VirtualTableCursor
    {
        private int at;
        public override void Filter(int indexNumber,string? indexString,IReadOnlyList<VirtualTableArgument> arguments)=>at=0;
        public override bool Eof=>at==rows.Length;
        public override long RowId=>rows[at].Key;
        public override SqlValue Column(int ordinal)=>rows[at].Value;
        public override void Next()=>at++;
    }
    [Test]
    public void BusyVirtualSyncPreservesExplicitTransactionForRetryOrRollback()
    {
        using var db=Database.Open(":memory:");var module=new MemoryModule();db.RegisterModule("memory",module);
        db.Execute("CREATE VIRTUAL TABLE v USING memory;BEGIN;INSERT INTO v VALUES('pending')");
        module.Table.BusySync=true;
        for(int i=0;i<2;i++)
        {
            Assert.That(db.TryExecute("COMMIT"),Is.EqualTo(ResultCode.Busy));
            Assert.That(db.AutoCommit,Is.False);
            Assert.That(db.Query("SELECT value FROM v")[0][0].GetText(),Is.EqualTo("pending"));
        }
        module.Table.BusySync=false;db.Execute("COMMIT");
        Assert.That(db.AutoCommit,Is.True);
        db.Execute("BEGIN;INSERT INTO v VALUES('rollback')");module.Table.BusySync=true;
        Assert.That(db.TryExecute("COMMIT"),Is.EqualTo(ResultCode.Busy));db.Execute("ROLLBACK");
        Assert.That(db.Query("SELECT value FROM v").Select(r=>r[0].GetText()),Is.EqualTo(new[]{"pending"}));
    }

    [Test]
    public void UpdatesConflictsStatementUndoSavepointsAndTransactionCallbacks()
    {
        using var db=Database.Open(":memory:");var module=new MemoryModule();db.RegisterModule("memory",module);
        db.Execute("CREATE VIRTUAL TABLE v USING memory");
        db.Execute("INSERT INTO v(rowid,value) VALUES(1,'one'),(2,'two')");
        Assert.That(module.Table.Events,Does.Contain("sync").And.Contain("commit"));
        db.Execute("BEGIN;SAVEPOINT a;UPDATE v SET value='changed' WHERE rowid=1;SAVEPOINT b;DELETE FROM v WHERE rowid=2;ROLLBACK TO b;RELEASE b;ROLLBACK TO a;RELEASE a;COMMIT");
        Assert.That(db.Query("SELECT rowid,value FROM v ORDER BY rowid").Select(r=>r[1].GetText()),Is.EqualTo(new[]{"one","two"}));
        db.Execute("BEGIN");
        Assert.Throws<EngineException>(()=>db.Execute("INSERT INTO v(rowid,value) VALUES(3,'three'),(1,'duplicate')"));
        Assert.That(db.Query("SELECT count(*) FROM v")[0][0].Integer,Is.EqualTo(2));db.Execute("ROLLBACK");
        db.Execute("INSERT OR IGNORE INTO v(rowid,value) VALUES(1,'ignored')");Assert.That(db.Changes,Is.Zero);
        db.Execute("INSERT OR REPLACE INTO v(rowid,value) VALUES(1,'replacement')");
        Assert.That(db.Query("SELECT value FROM v WHERE rowid=1")[0][0].GetText(),Is.EqualTo("replacement"));
        db.Execute("DROP TABLE v");Assert.That(module.Table.Events,Does.Contain("destroy"));
    }
    [Test]
    public void SchemaRollbackRenameAndSyncFailurePreserveVirtualLifecycle()
    {
        using var db=Database.Open(":memory:");var module=new MemoryModule();db.RegisterModule("memory",module);
        db.Execute("CREATE /*comment*/ VIRTUAL TABLE v USING memory;INSERT INTO v VALUES('one')");
        db.Execute("BEGIN;SAVEPOINT a;DROP TABLE v;ROLLBACK TO a;RELEASE a");
        Assert.That(module.Table.Disposed,Is.False);Assert.That(db.Query("SELECT value FROM v")[0][0].GetText(),Is.EqualTo("one"));
        db.Execute("ALTER TABLE v RENAME TO renamed");Assert.That(db.Query("SELECT value FROM renamed").Count,Is.EqualTo(1));
        db.Execute("ROLLBACK");Assert.That(db.Query("SELECT value FROM v").Count,Is.EqualTo(1));
        module.Table.FailSync=true;Assert.Throws<EngineException>(()=>db.Execute("INSERT INTO v VALUES('two')"));module.Table.FailSync=false;
        Assert.That(db.Query("SELECT count(*) FROM v")[0][0].Integer,Is.EqualTo(1));
        db.Execute("DROP TABLE v");Assert.That(module.Table.Disposed,Is.True);
        Assert.That(module.Table.Events.LastIndexOf("dispose"),Is.GreaterThan(module.Table.Events.LastIndexOf("commit")));
        var created=new MemoryModule();db.RegisterModule("created",created);db.Execute("BEGIN;CREATE VIRTUAL TABLE later USING created;ROLLBACK");Assert.That(created.Table.Disposed,Is.True);
    }
    private sealed class BoundedModule:VirtualTableModule
    {
        internal int NextCalls,Closed;internal readonly List<VirtualIndexInfo> Plans=[];
        public override bool EponymousOnly=>true;
        public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)=>new BoundedTable(this);
    }
    private sealed class BoundedTable(BoundedModule module):VirtualTable
    {
        public override string Declaration=>"CREATE TABLE x(value INTEGER)";
        public override void BestIndex(VirtualIndexInfo info)
        {
            module.Plans.Add(info);int argument=0;
            foreach(var c in info.Constraints)
                if(c.Operator is VirtualConstraintOperator.Limit or VirtualConstraintOperator.Offset){c.ArgumentIndex=++argument;c.Omit=true;info.IndexNumber|=c.Operator==VirtualConstraintOperator.Limit?1:2;}
            info.OrderByConsumed=info.OrderBy.Count==0 || info.OrderBy.All(o=>o.Column==0 && !o.Descending);
        }
        public override VirtualTableCursor Open()=>new BoundedCursor(module);
    }
    private sealed class BoundedCursor(BoundedModule module):VirtualTableCursor
    {
        private long at,end;
        public override void Filter(int number,string? text,IReadOnlyList<VirtualTableArgument> args)
        {int index=0;at=(number&2)!=0?args[index++].Value.Integer:0;long limit=(number&1)!=0?args[index].Value.Integer:-1;end=limit<0?10000:Math.Min(10000,at+limit);}
        public override bool Eof=>at>=end;
        public override long RowId=>at;
        public override SqlValue Column(int column)=>SqlValue.FromInteger(at);
        public override void Next(){module.NextCalls++;at++;}
        public override void Dispose()=>module.Closed++;
    }
    [Test]
    public void LimitOffsetOrderingAndResidualPredicateRetry()
    {
        using var db=Database.Open(":memory:");var module=new BoundedModule();db.RegisterModule("bounded",module);
        Assert.That(db.Query("SELECT value FROM bounded ORDER BY value LIMIT 3 OFFSET 4").Select(r=>r[0].Integer),Is.EqualTo(new long[]{4,5,6}));
        Assert.That(module.NextCalls,Is.LessThanOrEqualTo(3));Assert.That(module.Closed,Is.EqualTo(1));
        Assert.That(db.Query("SELECT value FROM bounded WHERE value>5 ORDER BY value LIMIT 2").Select(r=>r[0].Integer),Is.EqualTo(new long[]{6,7}));
        Assert.That(module.Plans[^1].Constraints.Any(c=>c.Operator==VirtualConstraintOperator.Limit),Is.False);
        using var stmt=db.Prepare("SELECT value FROM bounded").Statement!;Assert.That(stmt.Step(),Is.EqualTo(ResultCode.Row));
        Assert.Throws<EngineException>(()=>db.RegisterModule("bounded",null));stmt.Reset();Assert.That(module.Closed,Is.EqualTo(3));
        db.RegisterModule("bounded",null);
    }
    private sealed class ShadowModule:VirtualTableModule
    {
        public override bool IsShadowName(string suffix)=>suffix=="data";
        public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)=>new MemoryTable();
        public override VirtualTable Create(VirtualTableContext context,IReadOnlyList<string> arguments)
        {context.Database.Execute("CREATE TABLE "+context.Name+"_data(v);INSERT INTO "+context.Name+"_data VALUES(1)");return Connect(context,arguments);}
    }
    [Test]
    public void DefensiveShadowWritesAreRestrictedToModuleCallbacks()
    {
        using var db=Database.Open(":memory:",new(){Defensive=true});db.RegisterModule("shadow",new ShadowModule());db.Execute("CREATE VIRTUAL TABLE v USING shadow");
        Assert.That(db.Query("SELECT * FROM v_data")[0][0].Integer,Is.EqualTo(1));
        Assert.Throws<EngineException>(()=>db.Execute("UPDATE v_data SET v=2"));
        Assert.Throws<EngineException>(()=>db.Execute("DROP TABLE v_data"));
        Assert.Throws<EngineException>(()=>db.Execute("ALTER TABLE v_data RENAME TO changed"));
    }

}
