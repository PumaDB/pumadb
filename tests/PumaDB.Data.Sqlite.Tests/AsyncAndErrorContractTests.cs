using System.Data;
using System.Data.Common;
using NUnit.Framework;
using Native = Microsoft.Data.Sqlite;
using static PumaDB.Data.Sqlite.Tests.ConnectionTests;

namespace PumaDB.Data.Sqlite.Tests;

[TestFixture, NonParallelizable]
public class AsyncAndErrorContractTests
{
    private static readonly string[] Operations =
    [
        "open", "scalar", "nonquery", "reader-base", "reader-typed", "read", "next", "field", "isnull",
        "begin", "commit", "rollback", "save", "rollback-save", "release", "dispose-reader", "dispose-command",
        "dispose-transaction", "dispose-connection"
    ];

    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (string operation in Operations)
        foreach (bool canceled in new[] { false, true })
        foreach (bool invalidState in new[] { false, true })
            yield return new TestCaseData(operation, canceled, invalidState);
    }

    [TestCaseSource(nameof(Cases))]
    public void CompletionCancellationAndErrorTimingMatch(string operation, bool canceled, bool invalidState)
        => Assert.That(Observe(false, operation, canceled, invalidState), Is.EqualTo(Observe(true, operation, canceled, invalidState)));

    private static string Observe(bool native, string operation, bool canceled, bool invalidState)
    {
        using DbConnection connection = native ? new Native.SqliteConnection("Data Source=:memory:") : new SqliteConnection("Data Source=:memory:");
        using var token = new CancellationTokenSource();
        if (canceled) token.Cancel();
        if (operation != "open") connection.Open();
        if (operation == "open" && invalidState) connection.ConnectionString = "Data Source=file:x?mode=bad";
        using var command = connection.CreateCommand();
        command.CommandText = invalidState ? "SELECT missing" : "SELECT 42;SELECT NULL";
        DbDataReader? reader = null;
        DbTransaction? transaction = null;
        if (operation is "read" or "next" or "field" or "isnull" or "dispose-reader")
        {
            command.CommandText = "SELECT 42;SELECT NULL";
            reader = command.ExecuteReader();
            if (operation is "field" or "isnull") reader.Read();
            if (invalidState) reader.Close();
        }
        if (operation is "commit" or "rollback" or "save" or "rollback-save" or "release" or "dispose-transaction")
        {
            transaction = connection.BeginTransaction();
            transaction.Save("s");
            if (invalidState) transaction.Rollback();
        }
        if (operation == "begin" && invalidState) connection.Close();
        Task? task = null;
        string Describe(Exception error)
            => error.GetType().Name + ":" + (error is DbException ? Codes(error) : error.Message);
        try
        {
            // Preserve the distinction between a synchronous throw and a faulted
            // or canceled task; typed ExecuteReaderAsync deliberately differs.
            try
            {
                task = operation switch
                {
                    "open" => connection.OpenAsync(token.Token),
                    "scalar" => command.ExecuteScalarAsync(token.Token),
                    "nonquery" => command.ExecuteNonQueryAsync(token.Token),
                    "reader-base" => command.ExecuteReaderAsync(CommandBehavior.Default, token.Token),
                    "reader-typed" => native
                        ? ((Native.SqliteCommand)command).ExecuteReaderAsync(CommandBehavior.Default, token.Token)
                        : ((SqliteCommand)command).ExecuteReaderAsync(CommandBehavior.Default, token.Token),
                    "read" => reader!.ReadAsync(token.Token),
                    "next" => reader!.NextResultAsync(token.Token),
                    "field" => reader!.GetFieldValueAsync<long>(0, token.Token),
                    "isnull" => reader!.IsDBNullAsync(0, token.Token),
                    "begin" => connection.BeginTransactionAsync(token.Token).AsTask(),
                    "commit" => transaction!.CommitAsync(token.Token),
                    "rollback" => transaction!.RollbackAsync(token.Token),
                    "save" => transaction!.SaveAsync("s2", token.Token),
                    "rollback-save" => transaction!.RollbackAsync("s", token.Token),
                    "release" => transaction!.ReleaseAsync("s", token.Token),
                    "dispose-reader" => reader!.DisposeAsync().AsTask(),
                    "dispose-command" => command.DisposeAsync().AsTask(),
                    "dispose-transaction" => transaction!.DisposeAsync().AsTask(),
                    "dispose-connection" => connection.DisposeAsync().AsTask(),
                    _ => throw new ArgumentOutOfRangeException(nameof(operation))
                };
            }
            catch (Exception error) { return "throw:" + Describe(error); }
            string status = task.Status.ToString();
            try
            {
                task.GetAwaiter().GetResult();
                object? value = task switch
                {
                    Task<object?> scalar => scalar.Result,
                    Task<int> integer => integer.Result,
                    Task<long> integer => integer.Result,
                    Task<bool> boolean => boolean.Result,
                    Task<DbTransaction> begun => DisposeResult(begun.Result),
                    Task<DbDataReader> data => DisposeResult(data.Result),
                    Task<SqliteDataReader> data => DisposeResult(data.Result),
                    Task<Native.SqliteDataReader> data => DisposeResult(data.Result),
                    _ => null
                };
                return status + ":" + value + ":" + connection.State;
            }
            catch (Exception error) { return status + ":" + Describe(error); }
        }
        finally { reader?.Dispose(); transaction?.Dispose(); }
    }

    private static string DisposeResult(IDisposable value) { value.Dispose(); return "disposed"; }

    [TestCase(false), TestCase(true)]
    public void CancelAndLateTokenDuringBusyWaitMatchReference(bool native)
    {
        string directory = NewDirectory();
        try
        {
            string cs = $"Data Source={directory}/busy.db;Pooling=False;Default Timeout=2";
            using DbConnection owner = native ? new Native.SqliteConnection(cs) : new SqliteConnection(cs);
            using DbConnection contender = native ? new Native.SqliteConnection(cs) : new SqliteConnection(cs);
            owner.Open(); Execute(owner, "PRAGMA journal_mode=WAL;CREATE TABLE t(x)"); contender.Open();
            using var transaction = owner.BeginTransaction(); Execute(owner, "INSERT INTO t VALUES(1)");
            using var command = contender.CreateCommand(); command.CommandText = "INSERT INTO t VALUES(2)";
            using var token = new CancellationTokenSource();
            var release = Task.Run(() =>
            {
                Thread.Sleep(200);
                command.Cancel(); token.Cancel(); transaction.Commit();
            });
            Assert.That(command.ExecuteNonQueryAsync(token.Token).GetAwaiter().GetResult(), Is.EqualTo(1));
            release.GetAwaiter().GetResult();
            command.Dispose(); command.Cancel();
            Assert.That(Scalar(contender, "SELECT sum(x) FROM t"), Is.EqualTo(3L));
        }
        finally { Cleanup(directory); }
    }
    internal static string Codes(Exception error) => error switch
    {
        SqliteException value => $"{value.SqliteErrorCode}/{value.SqliteExtendedErrorCode}/{value.InnerException?.GetType().Name}",
        Native.SqliteException value => $"{value.SqliteErrorCode}/{value.SqliteExtendedErrorCode}/{value.InnerException?.GetType().Name}",
        _ => error.GetType().Name
    };

    [TestCase(false), TestCase(true)]
    public void CancellationDuringCallbackDoesNotInterruptOrPoisonTheNextCommand(bool native)
    {
        using DbConnection connection = native ? new Native.SqliteConnection("Data Source=:memory:") : new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var command = connection.CreateCommand();
        using var token = new CancellationTokenSource();
        using var entered = new ManualResetEventSlim();
        using var canceled = new ManualResetEventSlim();
        Func<int> callback = () => { entered.Set(); Assert.That(canceled.Wait(TimeSpan.FromSeconds(10)), Is.True); return 42; };
        if (native) ((Native.SqliteConnection)connection).CreateFunction("wait_for_cancel", callback);
        else ((SqliteConnection)connection).CreateFunction("wait_for_cancel", callback);
        var canceler = Task.Run(() =>
        {
            Assert.That(entered.Wait(TimeSpan.FromSeconds(10)), Is.True);
            command.Cancel(); token.Cancel(); canceled.Set();
        });
        command.CommandText = "SELECT wait_for_cancel()";
        Assert.That(command.ExecuteScalarAsync(token.Token).GetAwaiter().GetResult(), Is.EqualTo(42L));
        canceler.GetAwaiter().GetResult();
        command.Cancel();
        command.CommandText = "SELECT 43";
        Assert.That(command.ExecuteScalar(), Is.EqualTo(43L));
        command.DisposeAsync().GetAwaiter().GetResult();
        // Late cancellation after disposal must not affect another command.
        command.Cancel();
        Assert.That(Scalar(connection, "SELECT 44"), Is.EqualTo(44L));
    }

    [TestCase("SELECT * FROM absent", 1, 1)]
    [TestCase("SELECT abs(-9223372036854775808)", 1, 1)]
    [TestCase("INSERT INTO t VALUES(1,'other')", 19, 1555)]
    [TestCase("INSERT INTO t VALUES(2,'value')", 19, 2067)]
    [TestCase("INSERT INTO t VALUES(2,NULL)", 19, 1299)]
    [TestCase("INSERT INTO child VALUES(9)", 19, 787)]
    [TestCase("INSERT INTO t VALUES(-1,'new')", 19, 275)]
    public void DiagnosticsAndRecoveryMatch(string sql, int primary, int extended)
    {
        string ObserveError(DbConnection connection)
        {
            using (connection)
            {
                connection.Open();
                Execute(connection, "CREATE TABLE t(id INTEGER PRIMARY KEY CHECK(id>0),v TEXT NOT NULL UNIQUE);INSERT INTO t VALUES(1,'value');CREATE TABLE child(id REFERENCES t(id))");
                using var transaction = connection.BeginTransaction();
                using var command = connection.CreateCommand(); command.CommandText = sql;
                var error = Assert.Catch<DbException>(() => command.ExecuteNonQuery())!;
                Assert.That(Codes(error), Is.EqualTo($"{primary}/{extended}/"));
                command.CommandText = "SELECT 42";
                Assert.That(command.ExecuteScalar(), Is.EqualTo(42L));
                transaction.Rollback();
                Assert.That(Scalar(connection, "PRAGMA integrity_check"), Is.EqualTo("ok"));
                return error.Message;
            }
        }
        Assert.That(ObserveError(new SqliteConnection("Data Source=:memory:")), Is.EqualTo(ObserveError(new Native.SqliteConnection("Data Source=:memory:"))));
    }
}
