using System.Data.Common;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Native = Microsoft.Data.Sqlite;
using static PumaDB.Data.Sqlite.Tests.ConnectionTests;

namespace PumaDB.Data.Sqlite.Tests;

[TestFixture, NonParallelizable]
public class CallbackLifetimeTests
{
    [TestCase(false), TestCase(true)]
    public void GroupedAccumulatorsAndFailedCallbacksDoNotLeakTransactionState(bool native)
    {
        using DbConnection c = native ? new Native.SqliteConnection("Data Source=:memory:") : new SqliteConnection("Data Source=:memory:"); c.Open();
        if (c is Native.SqliteConnection n)
        {
            n.CreateAggregate<long, long>("seeded_sum", 100L, (sum, value) => sum + value);
            n.CreateFunction<long>("fail", () => throw new InvalidOperationException("callback failure"));
        }
        else
        {
            var p = (SqliteConnection)c;
            p.CreateAggregate<long, long>("seeded_sum", 100L, (sum, value) => sum + value);
            p.CreateFunction<long>("fail", () => throw new InvalidOperationException("callback failure"));
        }
        Execute(c, "CREATE TABLE t(g,x);INSERT INTO t VALUES('a',1),('b',4),('a',2)");
        using var transaction = c.BeginTransaction();
        for (int run = 0; run < 2; run++)
        {
            using var command = c.CreateCommand(); command.CommandText = "SELECT seeded_sum(x) FROM t GROUP BY g ORDER BY g";
            using var reader = command.ExecuteReader(); var values = new List<long>();
            while (reader.Read()) values.Add(reader.GetInt64(0));
            Assert.That(values, Is.EqualTo(new long[] { 103, 104 }));
        }
        Assert.That(Scalar(c, "SELECT seeded_sum(x) FROM t WHERE 0"), Is.EqualTo(100L));
        Assert.Catch<DbException>(() => Execute(c, "INSERT INTO t VALUES('c',fail())"));
        Assert.That(transaction.Connection, Is.SameAs(c));
        Execute(c, "INSERT INTO t VALUES('c',8)"); transaction.Commit();
        Assert.That(Scalar(c, "SELECT sum(x) FROM t"), Is.EqualTo(15L));
        Assert.That(Scalar(c, "PRAGMA integrity_check"), Is.EqualTo("ok"));
    }

    [TestCase(false), TestCase(true)]
    public void StateRootsSurviveReopenAndAreReleasedOnRemoval(bool native)
    {
        using DbConnection c = native ? new Native.SqliteConnection("Data Source=:memory:") : new SqliteConnection("Data Source=:memory:");
        WeakReference state = RegisterState(c);
        for (int i = 0; i < 2; i++)
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            Assert.That(state.IsAlive, Is.True); c.Open();
            Assert.That(Scalar(c, "SELECT rooted()"), Is.EqualTo(42L)); c.Close();
        }
        c.Open();
        if (c is Native.SqliteConnection n) n.CreateFunction<RootState, long>("rooted", null!, (Func<RootState, long>?)null);
        else ((SqliteConnection)c).CreateFunction<RootState, long>("rooted", null!, (Func<RootState, long>?)null);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Assert.That(state.IsAlive, Is.False);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference RegisterState(DbConnection connection)
    {
        var state = new RootState();
        if (connection is Native.SqliteConnection n) n.CreateFunction<RootState, long>("rooted", state, s => s.Value);
        else ((SqliteConnection)connection).CreateFunction<RootState, long>("rooted", state, s => s.Value);
        return new WeakReference(state);
    }
    private sealed class RootState { internal long Value = 42; }

    [Test]
    public void GeneratedFunctionEntryPointsPreserveSubclassDispatch()
    {
        using var managed = new DerivedManaged(); using var native = new DerivedNative();
        ((SqliteConnection)managed).CreateFunction("derived", () => 42L);
        ((Native.SqliteConnection)native).CreateFunction("derived", () => 42L);
        managed.Open(); native.Open();
        Assert.That(Scalar(managed, "SELECT derived()"), Is.EqualTo(Scalar(native, "SELECT derived()")));
        Assert.That(managed.Calls, Is.EqualTo(native.Calls).And.EqualTo(1));
    }
    private sealed class DerivedManaged : SqliteConnection
    {
        internal int Calls;
        internal DerivedManaged() : base("Data Source=:memory:") { }
        public override void CreateFunction<TResult>(string name, Func<TResult>? function, bool isDeterministic = false)
        { Calls++; base.CreateFunction(name, function, isDeterministic); }
    }
    private sealed class DerivedNative : Native.SqliteConnection
    {
        internal int Calls;
        internal DerivedNative() : base("Data Source=:memory:") { }
        public override void CreateFunction<TResult>(string name, Func<TResult>? function, bool isDeterministic = false)
        { Calls++; base.CreateFunction(name, function, isDeterministic); }
    }
}
