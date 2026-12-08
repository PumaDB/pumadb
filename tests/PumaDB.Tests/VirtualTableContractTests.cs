using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture,NonParallelizable]
public sealed class VirtualTableContractTests
{
    private sealed class Module(Table table):VirtualTableModule
    {
        public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments){table.Database=context.Database;return table;}
    }
    private sealed class Table:VirtualTable
    {
        internal Database Database=null!;
        internal SortedDictionary<string,string> Rows=new(StringComparer.Ordinal);
        internal readonly List<VirtualTableUpdate> Updates=[];
        internal readonly List<bool> IntegrityCalls=[];
        internal bool Restricted,Safe,FailFinalizer,FailRollbackTo,SideEffect,Malformed,Reenter;
        internal string? IntegrityError;
        private SortedDictionary<string,string>? original;
        private readonly Dictionary<int,SortedDictionary<string,string>> savepoints=[];
        public override string Declaration=>"CREATE TABLE x(k TEXT PRIMARY KEY,v TEXT) WITHOUT ROWID";
        public override bool ReadOnly=>false;
        public override bool DirectOnly=>Restricted;
        public override bool Innocuous=>Safe;
        public override void BestIndex(VirtualIndexInfo info)
        {
            var equality=info.Constraints.FirstOrDefault(c=>c.Column==0 && c.Usable && c.Operator==VirtualConstraintOperator.Equal);
            if(equality is not null){equality.ArgumentIndex=Malformed?2:1;equality.Omit=true;info.IndexNumber=1;}
            info.EstimatedRows=Rows.Count;info.EstimatedCost=10;
        }
        public override VirtualTableCursor Open()=>new Cursor(this);
        public override VirtualTableFunction? FindFunction(string name,int argumentCount)=>argumentCount==1 && name=="decorate"?args=>SqlValue.FromText("["+args[0].GetText()+"]"):
            argumentCount==2 && name=="match"?args=>SqlValue.FromInteger(args[1].GetText().Contains(args[0].GetText(),StringComparison.Ordinal)?1:0):null;
        public override IEnumerable<string> IntegrityCheck(bool quick){IntegrityCalls.Add(quick);return IntegrityError is null?[]:[IntegrityError];}
        public override long Update(VirtualTableUpdate update)
        {
            Updates.Add(update);
            if(SideEffect)Database.Execute("INSERT INTO side VALUES(1)");
            if(Reenter)Database.Query("SELECT k FROM v");
            var key=update.NewKey?.GetText();var old=update.OldKey?.GetText();
            if(!update.Delete && key!=old && Rows.ContainsKey(key!) && update.Conflict!=ConflictAction.Replace)throw new EngineException(ResultCode.Constraint,"duplicate");
            if(old is not null)Rows.Remove(old);
            if(!update.Delete)Rows[key!]=update.Values![1].GetText();return 0;
        }
        public override void Begin()=>original=new(Rows);
        public override void Savepoint(int id)=>savepoints[id]=new(Rows);
        public override void RollbackTo(int id){Rows=new(savepoints[id]);if(FailRollbackTo)throw new EngineException(ResultCode.Error,"rollback callback failure");}
        public override void Release(int id){foreach(int key in savepoints.Keys.Where(k=>k>=id).ToArray())savepoints.Remove(key);}
        public override void Commit(){original=null;savepoints.Clear();if(FailFinalizer)throw new EngineException(ResultCode.Error,"ignored commit result");}
        public override void Rollback(){if(original is not null)Rows=original;original=null;savepoints.Clear();if(FailFinalizer)throw new EngineException(ResultCode.Error,"ignored rollback result");}
    }
    private sealed class Cursor(Table table):VirtualTableCursor
    {
        private KeyValuePair<string,string>[] rows=[];private int at;
        public override void Filter(int number,string? text,IReadOnlyList<VirtualTableArgument> arguments)
        {rows=table.Rows.Where(p=>number==0 || p.Key==arguments[0].Value.GetText()).ToArray();at=0;}
        public override bool Eof=>at>=rows.Length;
        // RowId intentionally unimplemented: WITHOUT ROWID must never call it.
        public override SqlValue Column(int column)=>SqlValue.FromText(column==0?rows[at].Key:rows[at].Value);
        public override void Next()=>at++;
    }
    [Test]
    public void WithoutRowidKeysInBatchesUpdatesAndScalarOverloads()
    {
        using var db=Database.Open(":memory:");var table=new Table();db.RegisterModule("memory",new Module(table));
        db.Execute("CREATE VIRTUAL TABLE v USING memory;INSERT INTO v VALUES('a','apple'),('b','banana'),('c','citrus')");
        Assert.That(db.Query("SELECT k FROM v WHERE k IN ('a','b','a') ORDER BY k").Select(r=>r[0].GetText()),Is.EqualTo(new[]{"a","b"}));
        Assert.That(db.Query("SELECT decorate(k) FROM v WHERE v MATCH 'ana'")[0][0].GetText(),Is.EqualTo("[b]"));
        db.Execute("UPDATE v SET k='z' WHERE k='b';DELETE FROM v WHERE k='a'");
        Assert.That(table.Rows.Keys,Is.EqualTo(new[]{"c","z"}));
        Assert.That(table.Updates[^2].OldKey!.Value.GetText(),Is.EqualTo("b"));
        Assert.That(table.Updates[^2].NewKey!.Value.GetText(),Is.EqualTo("z"));
        Assert.That(table.Updates.All(u=>u.OldRowId is null && u.NewRowId is null),Is.True);
        Assert.That(table.Updates[^2].Unchanged,Is.EqualTo(new[]{false,true}));
        Assert.That(db.LastInsertRowId,Is.Zero);
        table.Malformed=true;Assert.That(db.Prepare("SELECT * FROM v WHERE k='c'").Code,Is.EqualTo(ResultCode.Error));
    }
    [TestCase(true,true,false)]
    [TestCase(false,false,false)]
    [TestCase(false,false,true)]
    public void ViewRestrictionsAreCheckedBeforeFlattening(bool directOnly,bool trusted,bool innocuous)
    {
        using var db=Database.Open(":memory:",new(){TrustedSchema=trusted});var table=new Table{Restricted=directOnly,Safe=innocuous};
        table.Rows["a"]="A";db.RegisterModule("memory",new Module(table));db.Execute("CREATE VIRTUAL TABLE v USING memory;CREATE VIEW vv AS SELECT * FROM v");
        Assert.That(db.Query("SELECT * FROM v").Count,Is.EqualTo(1));
        if(directOnly || !trusted && !innocuous)Assert.Throws<EngineException>(()=>db.Query("SELECT * FROM vv"));
        else Assert.That(db.Query("SELECT * FROM vv").Count,Is.EqualTo(1));
    }
    [Test]
    public void IntegrityFinalizersReentrancyAndFailedStatementRollback()
    {
        using var db=Database.Open(":memory:");var table=new Table{FailFinalizer=true,Reenter=true};db.RegisterModule("memory",new Module(table));
        db.Execute("CREATE TABLE side(v);CREATE VIRTUAL TABLE v USING memory;INSERT INTO v VALUES('a','A')");
        db.Execute("BEGIN;INSERT INTO v VALUES('b','B');ROLLBACK");Assert.That(table.Rows.Count,Is.EqualTo(1));
        table.SideEffect=true;table.FailRollbackTo=true;db.Execute("BEGIN");
        Assert.Throws<EngineException>(()=>db.Execute("INSERT INTO v VALUES('b','B'),('a','duplicate')"));
        Assert.That(table.Rows.Count,Is.EqualTo(1));Assert.That(db.Query("SELECT count(*) FROM side")[0][0].Integer,Is.Zero);
        table.FailRollbackTo=false;db.Execute("ROLLBACK");
        Assert.That(db.Query("PRAGMA quick_check")[0][0].GetText(),Is.EqualTo("ok"));
        table.IntegrityError="v: invalid key";Assert.That(db.Query("PRAGMA integrity_check(v)")[0][0].GetText(),Is.EqualTo("v: invalid key"));
        Assert.That(table.IntegrityCalls,Is.EqualTo(new[]{true,false}));
    }
    private sealed class RecursiveModule:VirtualTableModule
    {
        public override bool EponymousOnly=>true;
        public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)
        {context.Database.Query("SELECT * FROM recursive_module");return new Table();}
    }
    [Test]
    public void RecursiveConstructionFailsWithoutLeavingConnectionLocked()
    {
        using var db=Database.Open(":memory:");db.RegisterModule("recursive_module",new RecursiveModule());
        var error=Assert.Throws<EngineException>(()=>db.Query("SELECT * FROM recursive_module"));Assert.That(error!.PrimaryCode,Is.EqualTo(ResultCode.Locked));
        db.RegisterModule("recursive_module",null);Assert.That(db.Query("SELECT 1")[0][0].Integer,Is.EqualTo(1));
    }
    private sealed class LazyModule:VirtualTableModule
    {
        public override bool EponymousOnly=>true;
        public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)=>new LazyTable();
    }
    private sealed class LazyTable:VirtualTable
    {
        public override string Declaration=>"CREATE TABLE x(a,b)";
        public override void BestIndex(VirtualIndexInfo info){}
        public override VirtualTableCursor Open()=>new LazyCursor();
    }
    private sealed class LazyCursor:VirtualTableCursor
    {
        private bool done;
        public override void Filter(int number,string? text,IReadOnlyList<VirtualTableArgument> arguments)=>done=false;
        public override bool Eof=>done;
        public override SqlValue Column(int column)=>column==0?SqlValue.FromInteger(7):throw new EngineException(ResultCode.Error,"unrequested column");
        public override void Next()=>done=true;
    }
    [Test]
    public void UnusedVirtualColumnsAndRowidsAreNotRequested()
    {
        using var db=Database.Open(":memory:");db.RegisterModule("lazy",new LazyModule());
        Assert.That(db.Query("SELECT a FROM lazy")[0][0].Integer,Is.EqualTo(7));
        Assert.That(db.Query("SELECT count(*) FROM lazy")[0][0].Integer,Is.EqualTo(1));
        Assert.Throws<EngineException>(()=>db.Query("SELECT b FROM lazy"));
        Assert.Throws<EngineException>(()=>db.Query("SELECT rowid FROM lazy"));
    }

}
