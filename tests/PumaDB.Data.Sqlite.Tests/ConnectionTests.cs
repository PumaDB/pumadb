using System.Data;
using System.Data.Common;
using NUnit.Framework;
using Native = Microsoft.Data.Sqlite;

namespace PumaDB.Data.Sqlite.Tests;

[TestFixture, NonParallelizable]
public class ConnectionTests
{
    internal static object? Scalar(DbConnection connection, string sql)
    { using var command = connection.CreateCommand(); command.CommandText = sql; return command.ExecuteScalar(); }
    internal static int Execute(DbConnection connection, string sql)
    { using var command = connection.CreateCommand(); command.CommandText = sql; return command.ExecuteNonQuery(); }
    internal static string NewDirectory()
    { string path = Path.Combine(Path.GetTempPath(), "pumadb-provider-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(path); return path; }
    internal static void Cleanup(string directory)
    { SqliteConnection.ClearAllPools(); Native.SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); }

    [TestCase("")]
    [TestCase("Foreign Keys=True")]
    [TestCase("Foreign Keys=False")]
    [TestCase("Recursive Triggers=True")]
    [TestCase("Default Timeout=17")]
    public void OpenDefaultsMatchReference(string options)
    {
        using var reference = new Native.SqliteConnection("Data Source=:memory:;" + options);
        using var actual = new SqliteConnection(reference.ConnectionString);
        Assert.That(actual.Database, Is.EqualTo(reference.Database));
        Assert.That(actual.ConnectionTimeout, Is.EqualTo(reference.ConnectionTimeout));
        Assert.That(actual.DefaultTimeout, Is.EqualTo(reference.DefaultTimeout));
        reference.Open(); actual.Open();
        foreach (string pragma in new[] { "foreign_keys", "recursive_triggers", "synchronous", "busy_timeout" })
            Assert.That(Scalar(actual, "PRAGMA " + pragma), Is.EqualTo(Scalar(reference, "PRAGMA " + pragma)), pragma);
        Assert.That(actual.ServerVersion, Is.EqualTo(Api.EngineInfo.SqliteVersion));
        Assert.That(actual.DataSource, Is.EqualTo(reference.DataSource));
        reference.Close(); actual.Close();
        Assert.That(actual.State, Is.EqualTo(reference.State));
    }

    [TestCase("Data Source=:memory:")]
    [TestCase("Data Source=")]
    [TestCase("Data Source=private;Mode=Memory")]
    [TestCase("Data Source=file:private?mode=memory")]
    [TestCase("Data Source=file::memory:")]
    public void MemoryAndTemporaryLifetime(string connectionString)
    {
        foreach (DbConnection connection in new DbConnection[] { new Native.SqliteConnection(connectionString), new SqliteConnection(connectionString) })
        using (connection)
        {
            connection.Open();
            Execute(connection, "CREATE TABLE t(x); INSERT INTO t VALUES(42)");
            Assert.That(Scalar(connection, "SELECT x FROM t"), Is.EqualTo(42L));
            connection.Close(); connection.Open();
            // URI memory databases can be pooled by the reference; their exact
            // logical persistence is compared separately below.
            if (!connectionString.Contains("file:"))
                Assert.That(Scalar(connection, "SELECT count(*) FROM sqlite_schema WHERE name='t'"), Is.EqualTo(0L));
        }
    }

    [TestCase("Mode=ReadOnly")]
    [TestCase("Mode=ReadWrite")]
    public void MissingFileDoesNotGetCreated(string options)
    {
        string directory = NewDirectory();
        try
        {
            using var connection = new SqliteConnection($"Data Source={directory}/missing.db;Pooling=False;{options}");
            var error = Assert.Throws<SqliteException>(connection.Open)!;
            Assert.That(error.SqliteErrorCode, Is.EqualTo(14));
            Assert.That(connection.State, Is.EqualTo(ConnectionState.Closed));
            Assert.That(File.Exists(directory + "/missing.db"), Is.False);
            connection.ConnectionString = "Data Source=:memory:";
            connection.Open();
            Assert.That(Scalar(connection, "SELECT 1"), Is.EqualTo(1L));
        }
        finally { Cleanup(directory); }
    }

    [TestCase("ReadOnly", "ro")]
    [TestCase("ReadOnly", "rw")]
    [TestCase("ReadOnly", "rwc")]
    [TestCase("ReadWrite", "ro")]
    [TestCase("ReadWrite", "rwc")]
    [TestCase("ReadWriteCreate", "ro")]
    [TestCase("ReadWriteCreate", "rw")]
    [TestCase("ReadWriteCreate", "memory")]
    [TestCase("Memory", "ro")]
    [TestCase("Memory", "rw")]
    [TestCase("Memory", "memory")]
    [TestCase("ReadWriteCreate", "invalid")]
    public void UriModePrecedenceMatchesReference(string option, string uriMode)
    {
        string directory = NewDirectory();
        try
        {
            string path = directory + "/uri.db";
            using (var seed = new Native.SqliteConnection($"Data Source={path};Pooling=False"))
            { seed.Open(); Execute(seed, "PRAGMA journal_mode=WAL;CREATE TABLE sentinel(x)"); }
            string cs = $"Data Source=file:{path}?mode={uriMode};Mode={option};Pooling=False";
            object Observe(DbConnection connection)
            {
                using (connection)
                {
                    try { connection.Open(); return Scalar(connection, "SELECT count(*) FROM sqlite_schema WHERE name='sentinel'")!; }
                    catch (DbException error) { return "error:" + (error is SqliteException managed ? managed.SqliteErrorCode : ((Native.SqliteException)error).SqliteErrorCode); }
                }
            }
            Assert.That(Observe(new SqliteConnection(cs)), Is.EqualTo(Observe(new Native.SqliteConnection(cs))));
        }
        finally { Cleanup(directory); }
    }

    [Test]
    public void PermissionDeniedOpenCanRetryAfterPermissionsAreRestored()
    {
        if (OperatingSystem.IsWindows()) { Assert.Ignore("Unix permission fixture"); return; }
        string directory = NewDirectory(); string path = directory + "/permissions.db";
        try
        {
            using (var seed = new SqliteConnection($"Data Source={path};Pooling=False")) { seed.Open(); Execute(seed, "CREATE TABLE t(x)"); }
            var permissions = File.GetUnixFileMode(path);
            try
            {
                File.SetUnixFileMode(path, UnixFileMode.None);
                using var connection = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
                Assert.That(Assert.Throws<SqliteException>(connection.Open)!.SqliteErrorCode, Is.EqualTo(14));
                Assert.That(connection.State, Is.EqualTo(ConnectionState.Closed));
                File.SetUnixFileMode(path, permissions); connection.Open();
                Assert.That(Scalar(connection, "PRAGMA integrity_check"), Is.EqualTo("ok"));
            }
            finally { File.SetUnixFileMode(path, permissions); }
        }
        finally { Cleanup(directory); }
    }

    [TestCase("Mode=ReadOnly")]
    [TestCase("Mode=ReadWrite")]
    [TestCase("Mode=ReadWriteCreate")]
    [TestCase("UriReadOnly")]
    [TestCase("Immutable")]
    public void UnicodeUriModesAndNativeIntegrity(string mode)
    {
        string directory = NewDirectory();
        string path = directory + "/café space 😀.db";
        try
        {
            using (var seed = new Native.SqliteConnection($"Data Source={path};Pooling=False"))
            {
                seed.Open(); Execute(seed, "PRAGMA journal_mode=WAL; CREATE TABLE t(id INTEGER PRIMARY KEY,v); INSERT INTO t VALUES(1,'before'); PRAGMA wal_checkpoint(TRUNCATE)");
            }
            string source = mode is "UriReadOnly" or "Immutable" ? "file:" + Uri.EscapeDataString(path).Replace("%2F", "/", StringComparison.OrdinalIgnoreCase)
                + (mode == "Immutable" ? "?immutable=1" : "?mode=ro") : path;
            using (var connection = new SqliteConnection($"Data Source={source};Pooling=False;" + (mode.StartsWith("Mode=") ? mode : "")))
            {
                connection.Open();
                Assert.That(Scalar(connection, "SELECT v FROM t"), Is.EqualTo("before"));
                if (mode is "Mode=ReadOnly" or "UriReadOnly" or "Immutable")
                    Assert.That(Assert.Throws<SqliteException>(() => Execute(connection, "UPDATE t SET v='after'"))!.SqliteErrorCode, Is.EqualTo(8));
                else Execute(connection, "UPDATE t SET v='after'");
            }
            using var native = new Native.SqliteConnection($"Data Source={path};Pooling=False"); native.Open();
            Assert.That(Scalar(native, "PRAGMA integrity_check"), Is.EqualTo("ok"));
            Assert.That(Scalar(native, "SELECT v FROM t"), Is.EqualTo(mode is "Mode=ReadWrite" or "Mode=ReadWriteCreate" ? "after" : "before"));
        }
        finally { Cleanup(directory); }
    }

    [Test]
    public void ConnectionsObserveCommittedWalChangesAndReadOnlyWal()
    {
        string directory = NewDirectory();
        try
        {
            string cs = $"Data Source={directory}/shared.db;Pooling=False";
            using var first = new SqliteConnection(cs); first.Open();
            Execute(first, "CREATE TABLE t(x); INSERT INTO t VALUES(1)");
            using var second = new SqliteConnection(cs); second.Open();
            using var native = new Native.SqliteConnection(cs + ";Mode=ReadOnly"); native.Open();
            using var readOnly = new SqliteConnection(cs + ";Mode=ReadOnly"); readOnly.Open();
            Execute(second, "INSERT INTO t VALUES(2)");
            foreach (var connection in new DbConnection[] { first, second, native, readOnly })
                Assert.That(Scalar(connection, "SELECT sum(x) FROM t"), Is.EqualTo(3L));
        }
        finally { Cleanup(directory); }
    }

    [TestCase("child.db")]
    [TestCase("|DataDirectory|child.db")]
    public void DataDirectoryResolvesLikeReference(string source)
    {
        string directory = NewDirectory(); object? previous = AppDomain.CurrentDomain.GetData("DataDirectory");
        try
        {
            AppDomain.CurrentDomain.SetData("DataDirectory", directory);
            using var actual = new SqliteConnection($"Data Source={source};Pooling=False"); actual.Open();
            using var reference = new Native.SqliteConnection(actual.ConnectionString); reference.Open();
            Assert.That(actual.DataSource, Is.EqualTo(reference.DataSource));
            Assert.That(File.Exists(Path.Combine(directory, "child.db")), Is.True);
        }
        finally { AppDomain.CurrentDomain.SetData("DataDirectory", previous); Cleanup(directory); }
    }

    [TestCase("Cache=Shared", "PUMA_SHARED_CACHE_UNSUPPORTED")]
    [TestCase("Password=secret", "PUMA_ENCRYPTION_UNSUPPORTED")]
    [TestCase("Vfs=native-custom", "PUMA_NATIVE_VFS_UNSUPPORTED")]
    public void UnsupportedConnectionOptionsHaveNamedBoundaries(string option, string boundary)
    {
        using var connection = new SqliteConnection("Data Source=:memory:;" + option);
        Assert.That(Assert.Catch(connection.Open)!.Message, Does.Contain(boundary));
        Assert.That(connection.State, Is.EqualTo(ConnectionState.Closed));
    }

    [Test]
    public void UriPrivateCacheOverridesSharedConnectionOption()
    {
        const string cs = "Data Source=file:private?mode=memory&cache=private;Cache=Shared;Pooling=False";
        using var reference = new Native.SqliteConnection(cs); reference.Open();
        using var connection = new SqliteConnection(cs); connection.Open();
        Assert.That(Scalar(connection, "SELECT 42"), Is.EqualTo(Scalar(reference, "SELECT 42")));
    }

    [Test]
    public void ConnectionAndCommandDisposalRemainReusable()
    {
        foreach (DbConnection connection in new DbConnection[] { new Native.SqliteConnection("Data Source=:memory:"), new SqliteConnection("Data Source=:memory:") })
        {
            using var command = connection.CreateCommand(); command.CommandText = "SELECT 42";
            connection.Open(); connection.Dispose(); connection.Open(); command.Dispose();
            Assert.That(command.ExecuteScalar(), Is.EqualTo(42L));
            connection.Dispose();
        }
    }
}
