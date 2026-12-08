using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class M17VirtualColumnTests
{
    private sealed class Module(int columns,bool callbacks):VirtualTableModule
    {
        internal readonly List<int> Reads=[];
        public override bool EponymousOnly=>true;
        public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)=>new Table(this,context.Database,columns,callbacks);
    }
    private sealed class Table(Module module,Database db,int columns,bool callbacks):VirtualTable
    {
        public override string Declaration=>"CREATE TABLE x("+string.Join(',',Enumerable.Range(0,columns).Select(i=>"c"+i+" INTEGER"))+")";
        internal override bool UsesManagedCallbacks=>callbacks;
        public override void BestIndex(VirtualIndexInfo info){info.EstimatedRows=2;info.EstimatedCost=2;}
        public override VirtualTableCursor Open()=>new Cursor(module,db);
    }
    private sealed class Cursor(Module module,Database db):VirtualTableCursor
    {
        private int _row;
        public override void Filter(int indexNumber,string? indexString,IReadOnlyList<VirtualTableArgument> arguments)=>_row=1;
        public override bool Eof=>_row>2;
        public override long RowId=>_row;
        public override SqlValue Column(int ordinal)
        {
            module.Reads.Add(ordinal);
            Assert.That(db.Query("SELECT 1")[0][0].Integer,Is.EqualTo(1));
            return SqlValue.FromInteger(_row*1000+ordinal);
        }
        public override void Next()=>_row++;
    }

    [TestCase(3,false)] [TestCase(3,true)]
    [TestCase(63,false)] [TestCase(63,true)]
    [TestCase(64,false)] [TestCase(64,true)]
    [TestCase(70,false)] [TestCase(70,true)]
    public void SparseColumnsPreserveOrderUpperMaskAndRepeatedFrames(int columns,bool callbacks)
    {
        using var db=Database.Open(":memory:");var module=new Module(columns,callbacks);db.RegisterModule("wide_probe",module);
        int requested=Math.Min(columns-1,65);
        int[] expected=requested<63?[0,requested]:[0,..Enumerable.Range(63,columns-63)];
        using var statement=db.Prepare($"SELECT c{requested},c0,rowid FROM wide_probe").Statement!;
        for(int run=0;run<3;run++)
        {
            module.Reads.Clear();
            int count=run==1?1:2;
            for(int row=1;row<=count;row++)
            {
                Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
                Assert.That(statement.GetInt64(0),Is.EqualTo(row*1000+requested));
                Assert.That(statement.GetInt64(1),Is.EqualTo(row*1000));
                Assert.That(statement.GetInt64(2),Is.EqualTo(row));
            }
            if(count==2)Assert.That(statement.Step(),Is.EqualTo(ResultCode.Done));
            statement.Reset();
            Assert.That(module.Reads,Is.EqualTo(Enumerable.Range(0,count).SelectMany(_=>expected)));
        }
    }

    [TestCase(false)] [TestCase(true)]
    public void RowidOnlyReadsDoNotRequestAnyColumn(bool callbacks)
    {
        using var db=Database.Open(":memory:");var module=new Module(70,callbacks);db.RegisterModule("wide_probe",module);
        Assert.That(db.Query("SELECT rowid FROM wide_probe").Select(row=>row[0].Integer),Is.EqualTo(new long[]{1,2}));
        Assert.That(module.Reads,Is.Empty);
    }
}
