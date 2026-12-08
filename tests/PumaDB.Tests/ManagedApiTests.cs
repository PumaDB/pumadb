using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public partial class ManagedApiTests
{
    private sealed class Sum : WindowFunction
    {
        private long _sum;
        public int Steps, Inverses, Finished, Disposed;
        public override void Step(FunctionContext context, ReadOnlySpan<SqlValue> args) { Steps++; _sum += args[0].ToInteger(); }
        public override void Inverse(FunctionContext context, ReadOnlySpan<SqlValue> args) { Inverses++; _sum -= args[0].ToInteger(); }
        public override void Value(FunctionContext context) => context.SetResult(_sum);
        public override void Finish(FunctionContext context) { Finished++; context.SetResult(_sum); }
        public override void Dispose() => Disposed++;
    }
    [Test]
    public void ScalarReplacementInvalidatesPreparedStatementsAndOwnsDestructor()
    {
        using var db = Database.Open(":memory:"); int destroyed = 0;
        using var first = db.RegisterScalar("twice", 1, (ctx, args) => ctx.SetResult(args[0].ToInteger() * 2), destroy: _ => destroyed++);
        Assert.That(db.Query("SELECT builtin,type,enc,narg FROM pragma_function_list WHERE name='twice'")[0].Select(v=>v.GetText()),Is.EqualTo(new[]{"0","s","utf8","1"}));
        using var statement = db.Prepare("SELECT twice(?1)").Statement!;
        Assert.That(statement.Bind(1, 7), Is.EqualTo(ResultCode.Ok));
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row)); Assert.That(statement.GetInt64(0), Is.EqualTo(14));
        Assert.Throws<EngineException>(() => db.RegisterScalar("twice", 1, (ctx, _) => ctx.SetNull()));
        statement.Reset();
        using var next = db.RegisterScalar("twice", 1, (ctx, args) => ctx.SetResult(args[0].ToInteger() * 3));
        first.Dispose(); Assert.That(destroyed, Is.EqualTo(1));
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row)); Assert.That(statement.GetInt64(0), Is.EqualTo(21)); statement.Reset();
    }
    [Test]
    public void ScalarAuxdataMetadataObjectsAndCallbackLifetime()
    {
        using var db = Database.Open(":memory:"); object marker = new(); int created = 0, released = 0; FunctionContext? saved = null;
        using var f = db.RegisterScalar("custom", 2, (ctx, args) => {
            saved = ctx; Assert.That(args[0].FromBind, Is.True); Assert.That(args[0].GetObject<object>(), Is.SameAs(marker));
            if (ctx.GetAuxData<object>(0) is null) { created++; ctx.SetAuxData(0, new object(), _ => released++); }
            ctx.SetResult(args[1]); ctx.SetSubtype(77);
        }, FunctionFlags.Subtype | FunctionFlags.ResultSubtype);
        using var statement = db.Prepare("SELECT custom(?1,column1) FROM (VALUES(1),(2),(3))").Statement!;
        statement.BindValue(1, SqlValue.FromObject(marker));
        while (statement.Step() == ResultCode.Row) Assert.That(statement.CopyValue(0).Subtype, Is.EqualTo(77));
        Assert.That(created, Is.EqualTo(1)); Assert.That(released, Is.EqualTo(1));
        Assert.Throws<InvalidOperationException>(() => saved!.SetNull());
    }
    [TestCase("SELECT custom_sum(x) FROM t", "SELECT sum(x) FROM t")]
    [TestCase("SELECT custom_sum(DISTINCT x) FILTER(WHERE x>1) FROM t", "SELECT sum(DISTINCT x) FILTER(WHERE x>1) FROM t")]
    [TestCase("SELECT custom_sum(x ORDER BY x DESC) FROM t", "SELECT sum(x ORDER BY x DESC) FROM t")]
    [TestCase("SELECT x,custom_sum(x) OVER(ORDER BY x ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) FROM t", "SELECT x,sum(x) OVER(ORDER BY x ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) FROM t")]
    [TestCase("SELECT x,custom_sum(x) OVER(ORDER BY x GROUPS BETWEEN 1 PRECEDING AND 1 FOLLOWING EXCLUDE TIES) FROM t", "SELECT x,coalesce(sum(x) OVER(ORDER BY x GROUPS BETWEEN 1 PRECEDING AND 1 FOLLOWING EXCLUDE TIES),0) FROM t")]
    public void AggregateAndWindowContracts(string sql, string reference)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase(); List<Sum> states = [];
        const string setup = "CREATE TABLE t(x);INSERT INTO t VALUES(1),(2),(2),(3)"; db.Execute(setup); native.Execute(setup);
        using var registration = db.RegisterWindow("custom_sum", 1, () => { var state = new Sum(); states.Add(state); return state; });
        BuiltinFunctionTests.AssertRows(native.Query(reference).Rows, db.Query(sql));
        Assert.That(states.Count, Is.GreaterThan(0));
        Assert.That(states.All(s => s.Finished == 1 && s.Disposed == 1), Is.True);
        if (sql.Contains("ROWS BETWEEN")) Assert.That(states.Sum(s => s.Inverses), Is.GreaterThan(0));
    }
    [Test]
    public void CallbackExceptionsAndReentrancyDoNotDestroyExecutingStatement()
    {
        using var db = Database.Open(":memory:"); Statement? executing = null;
        using var f = db.RegisterScalar("nested", 0, (ctx, _) => {
            Assert.That(executing!.Step(), Is.EqualTo(ResultCode.Misuse));
            Assert.That(executing.FinalizeStatement(), Is.EqualTo(ResultCode.Misuse));
            Assert.That(db.TryClose(), Is.EqualTo(ResultCode.Busy));
            ctx.SetResult(db.Query("SELECT 42")[0][0]);
        });
        using (executing = db.Prepare("SELECT nested()").Statement!) { Assert.That(executing.Step(), Is.EqualTo(ResultCode.Row)); Assert.That(executing.GetInt64(0), Is.EqualTo(42)); }
        using var bad = db.RegisterScalar("bad", 0, (_, _) => throw new InvalidOperationException("callback test"));
        using var statement = db.Prepare("SELECT bad()").Statement!;
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Error)); Assert.That(db.LastError!.Value.Message, Does.Contain("callback test")); statement.Reset();
        Assert.That(db.Query("SELECT 1")[0][0].Integer, Is.EqualTo(1));
    }
}
