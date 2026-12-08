using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class ManagedApiModuleTests
{
    private sealed class Module : VirtualTableModule
    {
        internal Table Table=new();
        public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)=>Table;
    }
    private sealed class Table : VirtualTable
    {
        internal VirtualTableUpdate? LastUpdate;
        public override string Declaration=>"CREATE TABLE x(a,b)";
        public override bool ReadOnly=>false;
        public override void BestIndex(VirtualIndexInfo info){info.EstimatedRows=1;}
        public override VirtualTableCursor Open()=>new Cursor();
        public override long Update(VirtualTableUpdate update){LastUpdate=update;return 1;}
        public override VirtualTableFunction? FindFunction(string name,int count)=>name=="decorate"?args=>SqlValue.FromInteger(args[0].ToInteger()+10):null;
    }
    private sealed class Cursor : VirtualTableCursor
    {
        private bool done;
        public override void Filter(int n,string? s,IReadOnlyList<VirtualTableArgument> arguments)=>done=false;
        public override bool Eof=>done;
        public override long RowId=>1;
        public override SqlValue Column(int ordinal)=>SqlValue.FromInteger(ordinal+1);
        public override void Next()=>done=true;
    }
    [Test]
    public void OwnedModuleReplacementNoChangeAndOverloads()
    {
        var db=Database.Open(":memory:");int freed=0;var module=new Module();
        using var first=db.RegisterModuleOwned("module",module,()=>freed++);
        using var second=db.RegisterModuleOwned("module",module,()=>freed++);first.Dispose();Assert.That(freed,Is.EqualTo(1));
        db.Execute("CREATE VIRTUAL TABLE vt USING module");using var overload=db.OverloadFunction("decorate",1);
        Assert.That(db.Query("SELECT decorate(a) FROM vt")[0][0].Integer,Is.EqualTo(11));
        Assert.That(db.TryExecute("SELECT decorate(3)"),Is.EqualTo(ResultCode.Error));
        db.Execute("UPDATE vt SET b=4");Assert.That(module.Table.LastUpdate!.Values![0].NoChange,Is.True);Assert.That(module.Table.LastUpdate.Values[1].NoChange,Is.False);
        db.DropModules(["module"]);Assert.That(freed,Is.EqualTo(1));db.DropModules();Assert.That(freed,Is.EqualTo(2));
        db.Dispose();second.Dispose();Assert.That(freed,Is.EqualTo(2));
    }
    private sealed class Broken : VirtualTableModule
    {public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)=>throw new InvalidOperationException("module failure");}
    [Test]
    public void ModuleExceptionsTranslateAndCloseReleasesRegistration()
    {
        var db=Database.Open(":memory:");int freed=0;var handle=db.RegisterModuleOwned("broken",new Broken(),()=>freed++);
        Assert.That(db.TryExecute("CREATE VIRTUAL TABLE t USING broken"),Is.EqualTo(ResultCode.Error));Assert.That(db.LastError!.Value.Message,Does.Contain("module failure"));
        db.Dispose();handle.Dispose();Assert.That(freed,Is.EqualTo(1));
    }
}
