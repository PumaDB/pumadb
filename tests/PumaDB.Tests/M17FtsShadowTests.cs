using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Extensions;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class M17FtsShadowTests
{
    [TestCase(false)] [TestCase(true)]
    public void BorrowedModuleInputsCanProduceOwnedCallbackAndQueryResults(bool text)
    {
        using var db=Database.Open(":memory:");using var sql=new ShadowStore(db);
        byte[] bytes="original module input"u8.ToArray();
        SqlValue retained=SqlValue.Null;
        using var callback=db.RegisterScalar("retain_input",1,(context,values)=>
        {
            retained=values[0].OwnedCopy();
            Assert.That(db.Query("SELECT 42")[0][0].Integer,Is.EqualTo(42));
            context.SetResult(values[0]);
        });
        lock(db.Gate)
        {
            var input=text?SqlValue.BorrowText(bytes):SqlValue.BorrowBlob(bytes);
            var row=sql.One("SELECT retain_input(?1)",input)!;
            Array.Fill(bytes,(byte)'x');
            Assert.That(retained.Bytes.ToArray(),Is.EqualTo("original module input"u8.ToArray()));
            Assert.That(row[0].Bytes.ToArray(),Is.EqualTo("original module input"u8.ToArray()));
            Assert.That(sql.One("SELECT retain_input(?1)")![0].Type,Is.EqualTo(StorageClass.Null));
        }
    }

    [Test]
    public void PartialBindingFailuresClearAllInputsBeforeReuse()
    {
        using var db=Database.Open(":memory:");using var sql=new ShadowStore(db);
        lock(db.Gate)
        {
            const string query="SELECT ?1,?2";
            _=sql.One(query,SqlValue.FromInteger(1),SqlValue.FromInteger(2));
            db.Limits.Set(LimitCategory.Length,32);
            var tooBig=Assert.Throws<EngineException>(()=>sql.One(query,SqlValue.FromInteger(3),SqlValue.FromBlob(new byte[33])));
            Assert.That(tooBig!.Code,Is.EqualTo(ResultCode.TooBig));
            var row=sql.One(query,SqlValue.FromInteger(4))!;
            Assert.That(row[0].Integer,Is.EqualTo(4));Assert.That(row[1].Type,Is.EqualTo(StorageClass.Null));
            var range=Assert.Throws<EngineException>(()=>sql.One(query,SqlValue.FromInteger(5),SqlValue.FromInteger(6),SqlValue.FromInteger(7)));
            Assert.That(range!.Code,Is.EqualTo(ResultCode.Range));
            Assert.That(sql.One(query)!.All(value=>value.Type==StorageClass.Null),Is.True);
        }
    }

    [TestCase("fts4","c0a")] [TestCase("fts5","c0")]
    public void FailedShadowTriggerDoesNotPoisonReusedInsertOrLookup(string module,string column)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup=$"CREATE VIRTUAL TABLE f USING {module}(a);"+
            $"CREATE TRIGGER fail_content BEFORE INSERT ON f_content WHEN new.{column}='bad' BEGIN SELECT raise(ABORT,'rejected');END";
        db.Execute(setup);native.Execute(setup);
        const string insert="INSERT INTO f(rowid,a) VALUES(?1,?2)";
        using var statement=db.Prepare(insert).Statement!;
        for(int i=0;i<6;i++)
        {
            string text=i%2==0?"bad":"alpha "+i;
            var expected=native.Query(insert,NativeValue.From(i),NativeValue.From(text));
            Assert.That(statement.Bind(1,i),Is.EqualTo(ResultCode.Ok));
            Assert.That(statement.BindText(2,text),Is.EqualTo(ResultCode.Ok));
            var actual=statement.Step();
            Assert.That(actual==ResultCode.Done?0:(int)actual&255,Is.EqualTo(expected.ResultCode));
            statement.Reset();
            const string select="SELECT rowid,a FROM f WHERE rowid=?1";
            BuiltinFunctionTests.AssertRows(native.Query(select,NativeValue.From(i)).Rows,db.Query(select,SqlValue.FromInteger(i)));
        }
        const string matches="SELECT rowid,a FROM f WHERE f MATCH 'alpha' ORDER BY rowid";
        BuiltinFunctionTests.AssertRows(native.Query(matches).Rows,db.Query(matches));
        db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
        native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
    }
}
