using System.Data;
using System.Data.Common;
using NUnit.Framework;
using Native = Microsoft.Data.Sqlite;
using static PumaDB.Data.Sqlite.Tests.ConnectionTests;

namespace PumaDB.Data.Sqlite.Tests;

[TestFixture, NonParallelizable]
public class CommandLifecycleTests
{
    [TestCase("")]
    [TestCase("; -- empty\n ; /* comment */")]
    [TestCase("SELECT 'café 😀;--' AS [x;y]; -- 😀 ;\n SELECT 2;")]
    [TestCase("SELECT 1; SELECT * FROM missing")]
    [TestCase("SELECT 1; SELECT +")]
    [TestCase("SELECT 1; SELECT abs(-9223372036854775808)")]
    [TestCase("INSERT INTO t VALUES(2,'two') RETURNING id; SELECT count(*) FROM t; UPDATE t SET v='new' WHERE id=1 RETURNING v")]
    public void BatchResultsAndDeferredErrorsMatch(string sql)
    {
        static object[] Observe(DbConnection connection, string text)
        {
            using (connection)
            {
                connection.Open(); Execute(connection, "CREATE TABLE t(id INTEGER PRIMARY KEY,v); INSERT INTO t VALUES(1,'one')");
                using var command = connection.CreateCommand(); command.CommandText = text;
                var observations = new List<object>();
                try
                {
                    using var reader = command.ExecuteReader();
                    do
                    {
                        observations.Add($"result:{reader.FieldCount}:{reader.HasRows}:{reader.RecordsAffected}");
                        while (reader.Read())
                        {
                            object[] values = new object[reader.FieldCount]; reader.GetValues(values); observations.Add(values);
                        }
                    } while (reader.NextResult());
                    observations.Add(reader.RecordsAffected);
                }
                catch (DbException error)
                {
                    observations.Add("error:" + (error is SqliteException managed ? managed.SqliteErrorCode : ((Native.SqliteException)error).SqliteErrorCode));
                }
                observations.Add(Scalar(connection, "SELECT count(*) FROM t")!);
                return observations.ToArray();
            }
        }
        Assert.That(Observe(new SqliteConnection("Data Source=:memory:"), sql), Is.EqualTo(Observe(new Native.SqliteConnection("Data Source=:memory:"), sql)));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ClosingReaderExecutesRemainingBatchAndKeepsFirstScalar(bool scalar)
    {
        foreach (DbConnection connection in new DbConnection[] { new Native.SqliteConnection("Data Source=:memory:"), new SqliteConnection("Data Source=:memory:") })
        using (connection)
        {
            connection.Open(); Execute(connection, "CREATE TABLE t(x)");
            using var command = connection.CreateCommand(); command.CommandText = "SELECT 42; INSERT INTO t VALUES(1); SELECT 13; INSERT INTO t VALUES(2);";
            if (scalar) Assert.That(command.ExecuteScalar(), Is.EqualTo(42L));
            else { using var reader = command.ExecuteReader(); Assert.That(reader.Read(), Is.True); Assert.That(reader.GetInt64(0), Is.EqualTo(42)); }
            Assert.That(Scalar(connection, "SELECT sum(x) FROM t"), Is.EqualTo(3L));
        }
    }

    [Test]
    public void PrepareHasNoExecutionSideEffectsAndStatementsAreReused()
    {
        using var connection = new SqliteConnection("Data Source=:memory:"); connection.Open();
        Execute(connection, "CREATE TABLE t(id INTEGER PRIMARY KEY,v)");
        using var command = new SqliteCommand("INSERT INTO t VALUES($id,$v);SELECT v FROM t WHERE id=$id", connection);
        command.Parameters.AddWithValue("$id", 1L); command.Parameters.AddWithValue("$v", "one"); command.Prepare();
        var statements = connection.Handle!.GetStatements().ToArray();
        Assert.That(statements.Length, Is.EqualTo(2));
        Assert.That(Scalar(connection, "SELECT count(*) FROM t"), Is.EqualTo(0L));
        Assert.That(command.ExecuteScalar(), Is.EqualTo("one"));
        command.Parameters["$id"].Value = 2L; command.Parameters["$v"].Value = "two";
        Assert.That(command.ExecuteScalar(), Is.EqualTo("two"));
        Assert.That(connection.Handle.GetStatements(), Is.EquivalentTo(statements));
        command.CommandText = "SELECT count(*) FROM t";
        Assert.That(connection.Handle.GetStatements(), Is.Empty);
        Assert.That(command.ExecuteScalar(), Is.EqualTo(2L));
    }

    [Test]
    public void ReaderRestrictionsAndInterleavedCommandsMatch()
    {
        foreach (DbConnection connection in new DbConnection[] { new Native.SqliteConnection("Data Source=:memory:"), new SqliteConnection("Data Source=:memory:") })
        using (connection)
        {
            connection.Open(); using var command = connection.CreateCommand(); command.CommandText = "SELECT 1 UNION ALL SELECT 2";
            using var reader = command.ExecuteReader();
            Assert.Throws<InvalidOperationException>(() => command.CommandText = "SELECT 3");
            Assert.Throws<InvalidOperationException>(() => command.Connection = connection);
            Assert.Throws<InvalidOperationException>(() => command.ExecuteReader());
            Assert.That(Scalar(connection, "SELECT 9"), Is.EqualTo(9L));
            command.CommandTimeout = 7;
            Assert.That(reader.Read(), Is.True); Assert.That(reader.GetInt64(0), Is.EqualTo(1));
            connection.Close(); Assert.That(reader.IsClosed, Is.True);
        }
    }

    [Test]
    public void PrepareWithActiveUnpreparedReaderIsRejectedWithoutInvalidatingReader()
    {
        using var connection = new SqliteConnection("Data Source=:memory:"); connection.Open();
        using var command = new SqliteCommand("SELECT 42", connection);
        using var reader = command.ExecuteReader();
        Assert.Throws<InvalidOperationException>(command.Prepare);
        Assert.That(reader.Read(), Is.True); Assert.That(reader.GetInt64(0), Is.EqualTo(42));
        // Pin the upstream failure separately from the managed safety behavior.
        using var native = new Native.SqliteConnection("Data Source=:memory:"); native.Open();
        using var nativeCommand = new Native.SqliteCommand("SELECT 42", native);
        var nativeReader = nativeCommand.ExecuteReader(); nativeCommand.Prepare();
        Assert.That(nativeReader.Read(), Is.True);
        Assert.Throws<ObjectDisposedException>(() => nativeReader.Read());
        Assert.Throws<ObjectDisposedException>(() => nativeReader.Dispose());
    }

    [Test]
    public void SchemaAndFunctionChangesReprepareEngineStatement()
    {
        string directory = NewDirectory();
        try
        {
            string cs = $"Data Source={directory}/schema.db;Pooling=False";
            using var connection = new SqliteConnection(cs); connection.Open(); Execute(connection, "CREATE TABLE t(x); INSERT INTO t VALUES(1)");
            using var command = new SqliteCommand("SELECT * FROM t", connection); command.Prepare();
            var statement = connection.Handle!.NextStatement();
            using (var other = new Native.SqliteConnection(cs)) { other.Open(); Execute(other, "ALTER TABLE t ADD COLUMN y DEFAULT 42"); }
            using (var reader = command.ExecuteReader())
            { Assert.That(reader.FieldCount, Is.EqualTo(2)); Assert.That(reader.Read(), Is.True); Assert.That(reader.GetInt64(1), Is.EqualTo(42)); }
            Assert.That(connection.Handle.NextStatement(), Is.SameAs(statement));
            connection.CreateFunction("current_value", () => 1L); command.CommandText = "SELECT current_value()";
            Assert.That(command.ExecuteScalar(), Is.EqualTo(1L));
            connection.CreateFunction("current_value", () => 2L); Assert.That(command.ExecuteScalar(), Is.EqualTo(2L));
        }
        finally { Cleanup(directory); }
    }

    [Test]
    public void FailureCanBeRetriedAfterSchemaRepair()
    {
        using var connection = new SqliteConnection("Data Source=:memory:"); connection.Open();
        using var command = new SqliteCommand("SELECT x FROM missing", connection);
        Assert.Throws<SqliteException>(command.Prepare);
        Execute(connection, "CREATE TABLE missing(x); INSERT INTO missing VALUES(42)");
        Assert.That(command.ExecuteScalar(), Is.EqualTo(42L));
        command.CommandText = "INSERT INTO missing(rowid,x) VALUES(1,43)";
        Assert.That(Assert.Throws<SqliteException>(() => command.ExecuteNonQuery())!.SqliteErrorCode, Is.EqualTo(19));
        Execute(connection, "DELETE FROM missing"); Assert.That(command.ExecuteNonQuery(), Is.EqualTo(1));
    }

    [Test]
    public void OversizedParameterFailsAtTheEffectiveEngineLimitAndCanRetry()
    {
        using var connection = new SqliteConnection("Data Source=:memory:"); connection.Open();
        using var command = new SqliteCommand("SELECT $v", connection);
        var parameter = command.Parameters.AddWithValue("$v", new string('x', 100)); command.Prepare();
        connection.Handle!.Limits.Set(Core.LimitCategory.Length, 30);
        Assert.That(Assert.Throws<SqliteException>(() => command.ExecuteScalar())!.SqliteErrorCode, Is.EqualTo(18));
        parameter.Value = "short"; Assert.That(command.ExecuteScalar(), Is.EqualTo("short"));
    }

    [Test]
    public void ParameterOrdinalCacheFollowsRenamesAndTextChanges()
    {
        using var connection = new SqliteConnection("Data Source=:memory:"); connection.Open();
        using var command = new SqliteCommand("SELECT $a, @b", connection);
        var a = command.Parameters.AddWithValue("$a", 1L); var b = command.Parameters.AddWithValue("@b", 2L);
        Assert.That(command.ExecuteScalar(), Is.EqualTo(1L));
        a.ParameterName = "@b"; b.ParameterName = "$a";
        Assert.That(command.ExecuteScalar(), Is.EqualTo(2L));
        command.CommandText = "SELECT @b, $a"; Assert.That(command.ExecuteScalar(), Is.EqualTo(1L));
        a.ParameterName = "b"; Assert.That(command.ExecuteScalar(), Is.EqualTo(1L));
        command.CommandText = "SELECT @b,$b"; Assert.Throws<InvalidOperationException>(() => command.ExecuteScalar());
    }

    private sealed class DerivedCommand(string sql, SqliteConnection connection) : SqliteCommand(sql, connection)
    {
        public int Executions;
        public override SqliteDataReader ExecuteReader(CommandBehavior behavior) { Executions++; return base.ExecuteReader(behavior); }
        public override SqliteParameter CreateParameter() => new("$value", 42L);
    }
    [Test]
    public async Task TypedAndBaseCallsHonorDerivedDispatch()
    {
        using var connection = new SqliteConnection("Data Source=:memory:"); connection.Open();
        using DbCommand command = new DerivedCommand("SELECT $value", connection);
        command.Parameters.Add(command.CreateParameter());
        Assert.That(command.ExecuteScalar(), Is.EqualTo(42L));
        using (var reader = await command.ExecuteReaderAsync()) Assert.That(await reader.ReadAsync(), Is.True);
        Assert.That(((DerivedCommand)command).Executions, Is.EqualTo(2));
    }
}
