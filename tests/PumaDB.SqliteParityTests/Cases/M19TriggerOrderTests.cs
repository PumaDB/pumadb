extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.SqliteParity;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19TriggerOrderTests
{
    [Test]
    public void LocalTriggersRetainNativeOrderAcrossRebinding(
        [Values("main", "temp", "aux")] string schema,
        [Values("INSERT", "UPDATE", "DELETE")] string action,
        [Values("BEFORE", "AFTER")] string timing)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        var actual = new List<long>();
        var expected = new List<long>();
        using var registration = db.RegisterScalar("observe", 1, (context, args) =>
        {
            actual.Add(args[0].Integer);
            context.SetResult(SqlValue.Null);
        });
        native.CreateFunction("observe", (long value) => { expected.Add(value); return (long?)null; });
        Both($"ATTACH ':memory:' AS aux;CREATE TABLE {schema}.t(x);INSERT INTO {schema}.t VALUES(0)");
        for (int i = 1; i <= 3; i++) Both(Trigger(i));
        Check([3, 2, 1]);
        Both($"DROP TRIGGER {schema}.tr2");
        Check([3, 1]);
        Both(Trigger(2));
        Check([2, 3, 1]);

        string Trigger(int i) => $"CREATE TRIGGER {schema}.tr{i} {timing} {action} ON t BEGIN SELECT observe({i});END";
        void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        void Check(long[] order)
        {
            // Refill DELETE's input without invoking DELETE triggers. INSERT
            // grows the table, so clear it before the next one-row operation.
            if (action == "INSERT") Both($"DELETE FROM {schema}.t");
            else if (action == "DELETE" && Query(native, $"SELECT * FROM {schema}.t").Length == 0)
                Both($"INSERT INTO {schema}.t VALUES(0)");
            actual.Clear(); expected.Clear();
            Both(action switch
            {
                "INSERT" => $"INSERT INTO {schema}.t VALUES(1)",
                "UPDATE" => $"UPDATE {schema}.t SET x=x+1",
                _ => $"DELETE FROM {schema}.t"
            });
            Assert.That(expected, Is.EqualTo(order));
            Assert.That(actual, Is.EqualTo(expected));
        }
    }

    [Test]
    public void ExternalTempTriggersPrecedeLocalTriggersWithoutReversingTheirOrder(
        [Values("main", "aux")] string schema,
        [Values("INSERT", "UPDATE", "DELETE")] string action,
        [Values("BEFORE", "AFTER")] string timing)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        var actual = new List<long>();
        var expected = new List<long>();
        using var registration = db.RegisterScalar("observe", 1, (context, args) =>
        {
            actual.Add(args[0].Integer);
            context.SetResult(SqlValue.Null);
        });
        native.CreateFunction("observe", (long value) => { expected.Add(value); return (long?)null; });
        Both($"ATTACH ':memory:' AS aux;CREATE TABLE {schema}.t(x);INSERT INTO {schema}.t VALUES(0)");
        for (int i = 1; i <= 3; i++)
        {
            Both($"CREATE TRIGGER {schema}.local{i} {timing} {action} ON t BEGIN SELECT observe({i});END");
            Both($"CREATE TEMP TRIGGER external{i} {timing} {action} ON {schema}.t BEGIN SELECT observe({10 + i});END");
        }
        Both(action switch
        {
            "INSERT" => $"INSERT INTO {schema}.t VALUES(1)",
            "UPDATE" => $"UPDATE {schema}.t SET x=x+1",
            _ => $"DELETE FROM {schema}.t"
        });
        Assert.That(expected, Is.EqualTo(new long[] { 11, 12, 13, 3, 2, 1 }));
        Assert.That(actual, Is.EqualTo(expected));
        void Both(string sql) { Execute(native, sql); db.Execute(sql); }
    }

    [TestCase("NORMAL")]
    [TestCase("FULL")]
    public void ReopenedLocalTriggersKeepSchemaInsertionOrder(string synchronous)
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-trigger-order-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string managedPath = Path.Combine(directory, "managed.db"), nativePath = Path.Combine(directory, "native.db");
        try
        {
            using (var db = Database.Open(managedPath))
            using (var native = new NativeConnection("Data Source=" + nativePath + ";Pooling=False"))
            {
                native.Open();
                string setup = $"PRAGMA journal_mode=WAL;PRAGMA synchronous={synchronous};CREATE TABLE t(x);CREATE TABLE log(x);";
                for (int i = 1; i <= 3; i++) setup += $"CREATE TRIGGER tr{i} AFTER INSERT ON t BEGIN INSERT INTO log VALUES({i});END;";
                Execute(native, setup); db.Execute(setup);
            }
            using (var db = Database.Open(managedPath))
            using (var native = new NativeConnection("Data Source=" + nativePath + ";Pooling=False"))
            {
                native.Open();
                Execute(native, "INSERT INTO t VALUES(1)"); db.Execute("INSERT INTO t VALUES(1)");
                var expected = Query(native, "SELECT x FROM log ORDER BY rowid");
                Compare.Rows([[Cell.From(3L)], [Cell.From(2L)], [Cell.From(1L)]], expected, "ordered");
                using var rows = db.Prepare("SELECT x FROM log ORDER BY rowid").Statement!;
                Compare.Rows(expected, M19CteMaterializationPlanTests.Read(rows), "ordered");
            }
        }
        finally { Directory.Delete(directory, recursive: true); }
    }
}
