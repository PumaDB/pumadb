using System.Data;
using System.Data.Common;
using System.Diagnostics;
using NUnit.Framework;
using Native = Microsoft.Data.Sqlite;
using static PumaDB.Data.Sqlite.Tests.ConnectionTests;
using static PumaDB.Data.Sqlite.Tests.ParameterAndReaderContractTests;

namespace PumaDB.Data.Sqlite.Tests;

[TestFixture, NonParallelizable]
public class TransactionAndCallbackContractTests
{
    private static DbConnection Open(bool native, string path)
    {
        DbConnection c = native ? new Native.SqliteConnection($"Data Source={path};Pooling=False;Default Timeout=1")
            : new SqliteConnection($"Data Source={path};Pooling=False;Default Timeout=1");
        c.Open(); return c;
    }

    [Test]
    public void QuotedSavepointsFailedReleaseAndRollbackRetainAssociation()
    {
        foreach (bool native in new[] { true, false })
        using (var c = Open(native, ":memory:"))
        {
            Execute(c, "CREATE TABLE t(x)");
            using var tx = c.BeginTransaction(IsolationLevel.ReadCommitted);
            Assert.That(tx.IsolationLevel, Is.EqualTo(IsolationLevel.Serializable));
            Assert.That(tx.SupportsSavepoints, Is.True);
            Execute(c, "INSERT INTO t VALUES(1)");
            tx.Save("a\"' ; b"); Execute(c, "INSERT INTO t VALUES(2)");
            Assert.That(Outcome(() => { tx.Release("missing"); return 0; }), Does.StartWith("SqliteException:1:"));
            Assert.That(tx.Connection, Is.SameAs(c));
            tx.Rollback("a\"' ; b"); tx.Release("a\"' ; b"); tx.Commit();
            Assert.That(Scalar(c, "SELECT sum(x) FROM t"), Is.EqualTo(1L));
            Assert.That(tx.Connection, Is.Null);
            Assert.Throws<InvalidOperationException>(tx.Commit);
            Assert.Throws<InvalidOperationException>(() => tx.Save("finished"));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void BusyTimeoutAndZeroTimeoutRetryPreserveTheConnection(bool waitForRelease)
    {
        string directory = NewDirectory();
        try
        {
            foreach (bool native in new[] { true, false })
            {
                string path = directory + $"/busy-{native}.db";
                using var holder = Open(native, path); Execute(holder, "PRAGMA journal_mode=WAL;CREATE TABLE t(x)");
                using var contender = Open(native, path);
                using var transaction = holder.BeginTransaction();
                using var command = contender.CreateCommand(); command.CommandText = "INSERT INTO t VALUES(42)";
                command.CommandTimeout = waitForRelease ? 0 : 1;
                Task? release = waitForRelease ? Task.Run(async () => { await Task.Delay(200); transaction.Commit(); }) : null;
                var clock = Stopwatch.StartNew();
                try
                {
                    if (waitForRelease) Assert.That(command.ExecuteNonQuery(), Is.EqualTo(1));
                    else Assert.That(Outcome(() => command.ExecuteNonQuery()), Does.StartWith("SqliteException:5:"));
                }
                finally { release?.GetAwaiter().GetResult(); }
                TestContext.Out.WriteLine($"{(native ? "reference" : "provider")}: timeout={command.CommandTimeout}; elapsedMs={clock.Elapsed.TotalMilliseconds:F3}");
                Assert.That(clock.Elapsed, Is.LessThan(TimeSpan.FromSeconds(5)));
                if (!waitForRelease) { Assert.That(clock.Elapsed, Is.GreaterThanOrEqualTo(TimeSpan.FromMilliseconds(900))); transaction.Rollback(); }
                Assert.That(Scalar(contender, "PRAGMA integrity_check"), Is.EqualTo("ok"));
                Assert.That(command.ExecuteNonQuery(), Is.EqualTo(1));
            }
        }
        finally { Cleanup(directory); }
    }

    [Test]
    public void DeferredWalSnapshotPromotionMatchesNativeBusySnapshot()
    {
        string directory = NewDirectory();
        try
        {
            var outcomes = new List<string>();
            foreach (bool native in new[] { true, false })
            {
                using var a = Open(native, directory + $"/{native}.db");
                Execute(a, "PRAGMA journal_mode=WAL;CREATE TABLE t(x);INSERT INTO t VALUES(1)");
                using var b = Open(native, directory + $"/{native}.db");
                using DbTransaction tx = native ? ((Native.SqliteConnection)a).BeginTransaction(deferred: true) : ((SqliteConnection)a).BeginTransaction(deferred: true);
                Assert.That(Scalar(a, "SELECT x FROM t"), Is.EqualTo(1L));
                Execute(b, "UPDATE t SET x=2");
                outcomes.Add(Outcome(() => Execute(a, "UPDATE t SET x=3")));
                tx.Rollback(); Assert.That(Scalar(a, "SELECT x FROM t"), Is.EqualTo(2L));
            }
            Assert.That(outcomes[1], Is.EqualTo(outcomes[0]));
            Assert.That(outcomes[0], Does.StartWith("SqliteException:517:"));
        }
        finally { Cleanup(directory); }
    }

    [Test]
    public void ActiveReaderLockedErrorCanBeRetriedAfterReaderCloses()
    {
        foreach (bool native in new[] { true, false })
        using (var c = Open(native, ":memory:"))
        {
            Execute(c, "CREATE TABLE t(x);INSERT INTO t VALUES(1),(2)");
            using var command = c.CreateCommand(); command.CommandText = "SELECT x FROM t";
            using var reader = command.ExecuteReader(); reader.Read();
            Assert.That(Outcome(() => Execute(c, "DROP TABLE t")), Does.StartWith("SqliteException:6:"));
            reader.Close(); Execute(c, "DROP TABLE t");
        }
    }

    [TestCase("scalar")]
    [TestCase("aggregate")]
    [TestCase("collation")]
    public void FailedRemovalDuringActiveReadDoesNotLoseRegistrationOwnership(string kind)
    {
        var outcomes = new List<string>();
        foreach (bool native in new[] { true, false })
        using (var c = Open(native, ":memory:"))
        {
            void Register(bool remove)
            {
                if (c is Native.SqliteConnection n)
                {
                    if (kind == "scalar") n.CreateFunction<long, long>("owned", remove ? null : x => x);
                    else if (kind == "aggregate") n.CreateAggregate<long, long>("owned", 0, remove ? null : (a, x) => a + x);
                    else n.CreateCollation("owned", remove ? null : StringComparer.Ordinal.Compare);
                }
                else
                {
                    var p = (SqliteConnection)c;
                    if (kind == "scalar") p.CreateFunction<long, long>("owned", remove ? null : x => x);
                    else if (kind == "aggregate") p.CreateAggregate<long, long>("owned", 0, remove ? null : (a, x) => a + x);
                    else p.CreateCollation("owned", remove ? null : StringComparer.Ordinal.Compare);
                }
            }
            Register(false);
            Execute(c, "CREATE TABLE t(x);INSERT INTO t VALUES(1),(2)");
            using var command = c.CreateCommand(); command.CommandText = kind == "collation"
                ? "SELECT CAST(x AS TEXT) FROM t ORDER BY CAST(x AS TEXT) COLLATE owned" : "SELECT owned(x) FROM t";
            using var reader = command.ExecuteReader(); reader.Read();
            Assert.That(Outcome(() => { Register(true); return 0; }), Does.StartWith("SqliteException:"));
            reader.Close(); Register(true);
            outcomes.Add(Outcome(() => command.ExecuteScalar()));
            Assert.That(outcomes[^1], Does.StartWith("SqliteException:"));
        }
        Assert.That(outcomes[1], Is.EqualTo(outcomes[0]));
    }

    [Test]
    public void CallbackNulBoundariesAndCollationLengthsMatch()
    {
        string[] Observe(bool native)
        {
            using var c = Open(native, ":memory:");
            var observed = new List<string>();
            Func<string, string> identity = x => x;
            Comparison<string> comparison = (a, b) => { observed.Add(a + "|" + b); return StringComparer.Ordinal.Compare(a, b); };
            if (c is Native.SqliteConnection n) { n.CreateFunction("identity", identity); n.CreateFunction("nul_result", () => "a\0b"); n.CreateCollation("probe", comparison); }
            else { var p = (SqliteConnection)c; p.CreateFunction("identity", identity); p.CreateFunction("nul_result", () => "a\0b"); p.CreateCollation("probe", comparison); }
            observed.Add((string)Scalar(c, "SELECT hex(identity('a'||char(0)||'b'))")!);
            observed.Add((string)Scalar(c, "SELECT hex(nul_result())")!);
            Scalar(c, "SELECT ('a'||char(0)||'b') COLLATE probe < ('a'||char(0)||'c')");
            return observed.ToArray();
        }
        Assert.That(Observe(false), Is.EqualTo(Observe(true)));
    }

    [TestCase("scalar"), TestCase("aggregate"), TestCase("collation"), TestCase("error")]
    public void CallbackNameAndErrorStringTerminatorsMatch(string kind)
    {
        string Observe(bool native)
        {
            using var c = Open(native, ":memory:");
            if (c is Native.SqliteConnection n)
            {
                if (kind == "aggregate") n.CreateAggregate<long, long>("nul_name\0ignored", 0L, (sum, value) => sum + value);
                else if (kind == "collation") n.CreateCollation("nul_name\0ignored", StringComparer.Ordinal.Compare);
                else if (kind == "error") n.CreateFunction<long>("nul_name", () => throw new Exception("before\0after"));
                else n.CreateFunction("nul_name\0ignored", () => 42L);
            }
            else
            {
                var p = (SqliteConnection)c;
                if (kind == "aggregate") p.CreateAggregate<long, long>("nul_name\0ignored", 0L, (sum, value) => sum + value);
                else if (kind == "collation") p.CreateCollation("nul_name\0ignored", StringComparer.Ordinal.Compare);
                else if (kind == "error") p.CreateFunction<long>("nul_name", () => throw new Exception("before\0after"));
                else p.CreateFunction("nul_name\0ignored", () => 42L);
            }
            try { return Scalar(c, kind == "collation" ? "SELECT 'a' COLLATE nul_name < 'b'" : kind == "aggregate" ? "SELECT nul_name(42)" : "SELECT nul_name()")!.ToString()!; }
            catch (DbException error) { return error.Message; }
        }
        Assert.That(Observe(false), Is.EqualTo(Observe(true)));
    }
}
