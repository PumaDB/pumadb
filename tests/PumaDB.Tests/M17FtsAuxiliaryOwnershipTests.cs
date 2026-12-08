using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class M17FtsAuxiliaryOwnershipTests
{
    private sealed record State(int Id);

    [Test]
    public void EmptyAccessReplacementOwnershipTransferAndResetPreserveDestructors()
    {
        using var db=Database.Open(":memory:");
        db.Execute("CREATE VIRTUAL TABLE f USING fts5(a);INSERT INTO f VALUES('alpha'),('alpha')");
        List<int> destroyed=[];int run=0;bool reentered=true;
        void Destroy(State state)
        {
            destroyed.Add(state.Id);
            try{reentered&=db.Query("SELECT 42")[0][0].Integer==42;}
            catch{reentered=false;}
        }
        using var registration=db.RegisterFtsFunction("owned_state",(context,_)=>
        {
            if(context.RowId==1)
            {
                run++;
                Assert.That(context.GetAuxData<State>(clear:true),Is.Null);
                context.SetAuxData<State>(null,Destroy);
                context.SetAuxData(new State(run*10+1),Destroy);
                context.SetAuxData(new State(run*10+2),Destroy);
                Assert.That(destroyed.Last(),Is.EqualTo(run*10+1));
                var transferred=context.GetAuxData<State>(clear:true);
                Assert.That(transferred!.Id,Is.EqualTo(run*10+2));
                Assert.That(context.GetAuxData<State>(),Is.Null);
                // Clearing transfers responsibility to the caller; neither
                // replacement nor reset may invoke this destructor later.
                context.SetAuxData(new State(run*10+3),Destroy);
            }
            Assert.That(context.GetAuxData<State>()!.Id,Is.EqualTo(run*10+3));
            return SqlValue.FromInteger(context.RowId);
        });
        using var statement=db.Prepare("SELECT owned_state(f) FROM f WHERE f MATCH 'alpha' ORDER BY rowid").Statement!;
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
        statement.Reset();Assert.That(destroyed,Is.EqualTo(new[]{11,13}));
        ResultCode code;while((code=statement.Step())==ResultCode.Row){}
        Assert.That(code,Is.EqualTo(ResultCode.Done),db.LastError?.Message);
        statement.Reset();Assert.That(destroyed,Is.EqualTo(new[]{11,13,21,23}));
        Assert.That(run,Is.EqualTo(2));
        Assert.That(reentered,Is.True);
    }
}
