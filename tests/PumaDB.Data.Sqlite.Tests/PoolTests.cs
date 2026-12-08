using System.Data.Common;
using NUnit.Framework;
using Native = Microsoft.Data.Sqlite;
using static PumaDB.Data.Sqlite.Tests.ConnectionTests;

namespace PumaDB.Data.Sqlite.Tests;

[TestFixture, NonParallelizable]
public class PoolTests
{
    [Test]
    public void PhysicalHandleIsReusedAndExactStringsAreSeparate()
    {
        string directory = NewDirectory();
        try
        {
            string cs = $"Data Source={directory}/pool.db";
            using var connection = new SqliteConnection(cs); connection.Open();
            var handle = connection.Handle; connection.Close(); connection.Open();
            Assert.That(connection.Handle, Is.SameAs(handle));
            connection.Close();
            using var alias = new SqliteConnection(cs.Replace("Data Source", "Filename")); alias.Open();
            Assert.That(alias.Handle, Is.Not.SameAs(handle));
            connection.Open(); Assert.That(connection.Handle, Is.SameAs(handle));
        }
        finally { Cleanup(directory); }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ClearInvalidatesIdleAndActiveLeases(bool all)
    {
        string directory = NewDirectory();
        try
        {
            string cs = $"Data Source={directory}/pool.db";
            using var first = new SqliteConnection(cs); using var second = new SqliteConnection(cs);
            first.Open(); second.Open(); var firstHandle = first.Handle; var secondHandle = second.Handle;
            second.Close();
            if (all) SqliteConnection.ClearAllPools(); else SqliteConnection.ClearPool(first);
            first.Close(); first.Open(); second.Open();
            Assert.That(first.Handle, Is.Not.SameAs(firstHandle).And.Not.SameAs(secondHandle));
            Assert.That(second.Handle, Is.Not.SameAs(firstHandle).And.Not.SameAs(secondHandle));
        }
        finally { Cleanup(directory); }
    }

    [Test]
    public void ResetMatchesObservedReferencePersistence()
    {
        string directory = NewDirectory();
        try
        {
            var results = new List<object?[]>();
            foreach (bool native in new[] { true, false })
            {
                string cs = $"Data Source={directory}/{native}.db";
                using DbConnection first = native ? new Native.SqliteConnection(cs) : new SqliteConnection(cs);
                first.Open();
                Execute(first, "CREATE TABLE t(x); CREATE TEMP TABLE local(x); INSERT INTO local VALUES(17); ATTACH ':memory:' AS auxiliary; CREATE TABLE auxiliary.a(x); INSERT INTO auxiliary.a VALUES(19); PRAGMA cache_size=321; PRAGMA recursive_triggers=1; PRAGMA busy_timeout=1234;");
                using (var transaction = first.BeginTransaction())
                {
                    using var command = first.CreateCommand(); command.Transaction = transaction; command.CommandText = "INSERT INTO t VALUES(1)"; command.ExecuteNonQuery();
                    first.Close();
                }
                using DbConnection next = native ? new Native.SqliteConnection(cs) : new SqliteConnection(cs); next.Open();
                results.Add(new[] { Scalar(next, "SELECT count(*) FROM t"), Scalar(next, "SELECT x FROM local"), Scalar(next, "SELECT x FROM auxiliary.a"), Scalar(next, "PRAGMA cache_size"), Scalar(next, "PRAGMA recursive_triggers"), Scalar(next, "PRAGMA busy_timeout") });
            }
            Assert.That(results[1], Is.EqualTo(results[0]));
        }
        finally { Cleanup(directory); }
    }

    [Test]
    public void RegistrationsAreDetachedAndReappliedOnLogicalReopen()
    {
        string directory = NewDirectory();
        try
        {
            string cs = $"Data Source={directory}/callbacks.db";
            using var first = new SqliteConnection(cs); first.CreateFunction("own", () => 42, isDeterministic: true); first.Open();
            Assert.That(Scalar(first, "SELECT own()"), Is.EqualTo(42L));
            var handle = first.Handle; first.Close();
            using (var second = new SqliteConnection(cs))
            {
                second.Open(); Assert.That(second.Handle, Is.SameAs(handle));
                Assert.Throws<SqliteException>(() => Scalar(second, "SELECT own()"));
            }
            first.Open(); Assert.That(Scalar(first, "SELECT own()"), Is.EqualTo(42L));
        }
        finally { Cleanup(directory); }
    }

    [Test]
    public void BlobOwnerPreventsReuseAndCanOutliveLogicalClose()
    {
        string directory = NewDirectory();
        try
        {
            string cs = $"Data Source={directory}/blob.db";
            using var first = new SqliteConnection(cs); first.Open(); Execute(first, "CREATE TABLE t(b BLOB); INSERT INTO t VALUES(zeroblob(100))");
            var handle = first.Handle;
            using var blob = new SqliteBlob(first, "t", "b", 1, readOnly: true);
            first.Close();
            using var second = new SqliteConnection(cs); second.Open();
            Assert.That(second.Handle, Is.Not.SameAs(handle));
            Assert.That(blob.ReadByte(), Is.Zero);
        }
        finally { Cleanup(directory); }
    }

    [Test]
    public void ReplacedFileDiscardsCachedHandle()
    {
        string directory = NewDirectory();
        try
        {
            string path = directory + "/pool.db";
            using var connection = new SqliteConnection($"Data Source={path}"); connection.Open();
            Execute(connection, "CREATE TABLE t(x); INSERT INTO t VALUES(1); PRAGMA wal_checkpoint(TRUNCATE)");
            var old = connection.Handle; connection.Close();
            string replacement = directory + "/replacement.db";
            using (var seed = new Native.SqliteConnection($"Data Source={replacement};Pooling=False"))
            { seed.Open(); Execute(seed, "PRAGMA journal_mode=WAL; CREATE TABLE t(x); INSERT INTO t VALUES(2); PRAGMA wal_checkpoint(TRUNCATE)"); }
            if (OperatingSystem.IsWindows())
            {
                VerifyWindowsNativeFileSharing(directory, replace: true);
                // Windows retains a non-delete-sharing OS handle while pooled.
                Assert.Throws<UnauthorizedAccessException>(() => File.Move(replacement, path, overwrite: true));
                connection.Open();
                Assert.That(Scalar(connection, "SELECT x FROM t"), Is.EqualTo(1L));
                connection.Close();
                SqliteConnection.ClearPool(connection);
            }
            File.Move(replacement, path, overwrite: true);
            connection.Open();
            Assert.That(connection.Handle, Is.Not.SameAs(old));
            Assert.That(Scalar(connection, "SELECT x FROM t"), Is.EqualTo(2L));
        }
        finally { Cleanup(directory); }
    }

    [Test]
    public void DeletedFileIsRecreatedInsteadOfRentingTheUnlinkedHandle()
    {
        string directory = NewDirectory();
        try
        {
            string path = directory + "/deleted.db";
            using var connection = new SqliteConnection($"Data Source={path}");
            connection.Open();
            Execute(connection, "CREATE TABLE sentinel(x); PRAGMA wal_checkpoint(TRUNCATE)");
            var old = connection.Handle;
            connection.Close();
            if (OperatingSystem.IsWindows())
            {
                VerifyWindowsNativeFileSharing(directory, replace: false);
                Assert.Throws<IOException>(() => File.Delete(path));
                SqliteConnection.ClearPool(connection);
            }
            File.Delete(path);
            connection.Open();
            Assert.That(connection.Handle, Is.Not.SameAs(old));
            Assert.That(File.Exists(path), Is.True);
            Assert.That(Scalar(connection, "SELECT count(*) FROM sqlite_schema WHERE name='sentinel'"), Is.EqualTo(0L));
        }
        finally { Cleanup(directory); }
    }

    [TestCase(false), TestCase(true)]
    public void ClearingPoolImmediatelyReleasesCollectedOwners(bool all)
    {
        string directory = NewDirectory();
        try
        {
            string cs = $"Data Source={directory}/leaked.db";
            using var key = new SqliteConnection(cs);
            var (owner, database) = Leak(cs);
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            Assert.That(owner.TryGetTarget(out _), Is.False);
            if (all) SqliteConnection.ClearAllPools(); else SqliteConnection.ClearPool(key);
            Assert.That(database.TryExecute("SELECT 1"), Is.EqualTo(PumaDB.Core.ResultCode.Misuse));
            File.Delete(directory + "/leaked.db");
            key.Open();
            Assert.That(Scalar(key, "SELECT 42"), Is.EqualTo(42L));
        }
        finally { Cleanup(directory); }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static (WeakReference<SqliteConnection>, PumaDB.Api.Database) Leak(string cs)
        {
            var connection = new SqliteConnection(cs); connection.Open();
            return (new(connection), connection.Handle!);
        }
    }

    private static void VerifyWindowsNativeFileSharing(string directory, bool replace)
    {
        string path = Path.Combine(directory, "native-sharing.db"), source = Path.Combine(directory, "native-replacement.db");
        using var connection = new Native.SqliteConnection($"Data Source={path};Pooling=True");
        connection.Open(); Execute(connection, "PRAGMA journal_mode=WAL;CREATE TABLE native_sentinel(x)"); connection.Close();
        if (replace)
        {
            File.WriteAllBytes(source, []);
            Assert.Throws<UnauthorizedAccessException>(() => File.Move(source, path, overwrite: true));
        }
        else Assert.Throws<IOException>(() => File.Delete(path));
        Native.SqliteConnection.ClearPool(connection);
        if (replace) File.Move(source, path, overwrite: true);
        File.Delete(path);
    }

    [Test]
    public void ConcurrentLeasesAreExclusiveAndRetentionIsBounded()
    {
        string directory = NewDirectory();
        try
        {
            string cs = $"Data Source={directory}/concurrent.db";
            using (var seed = new SqliteConnection(cs)) { seed.Open(); Execute(seed, "CREATE TABLE t(x)"); }
            var connections = Enumerable.Range(0, 24).Select(_ => new SqliteConnection(cs)).ToArray();
            try
            {
                Parallel.ForEach(connections, connection => { connection.Open(); Assert.That(Scalar(connection, "SELECT 42"), Is.EqualTo(42L)); });
                Assert.That(connections.Select(c => c.Handle).Distinct().Count(), Is.EqualTo(connections.Length));
                Parallel.ForEach(connections, connection => connection.Close());
                Assert.That(connections[0].PoolGroup.IdleCount, Is.LessThanOrEqualTo(SqliteConnectionPoolGroup.MaximumIdleHandles));
            }
            finally { foreach (var connection in connections) connection.Dispose(); }
        }
        finally { Cleanup(directory); }
    }

    [TestCase("Data Source=:memory:")]
    [TestCase("Data Source=")]
    [TestCase("Data Source=private;Mode=Memory")]
    public void PrivateMemoryAndTemporaryHandlesAreNotPooled(string cs)
    {
        using var connection = new SqliteConnection(cs); connection.Open(); var first = connection.Handle;
        connection.Close(); connection.Open(); Assert.That(connection.Handle, Is.Not.SameAs(first));
    }

    [Test]
    public void InterruptedHandleIsDiscarded()
    {
        string directory = NewDirectory();
        try
        {
            using var connection = new SqliteConnection($"Data Source={directory}/interrupt.db"); connection.Open();
            var handle = connection.Handle!; handle.Interrupt(); connection.Close(); connection.Open();
            Assert.That(connection.Handle, Is.Not.SameAs(handle));
        }
        finally { Cleanup(directory); }
    }

    [Test]
    public void EvictingOldKeysKeepsRecentPoolsAndInvalidatesOutstandingLeases()
    {
        string directory = NewDirectory();
        try
        {
            using var old = new SqliteConnection($"Data Source={directory}/old.db"); old.Open(); var oldHandle = old.Handle;
            for (int i = 0; i <= SqliteConnectionFactory.MaximumPoolGroups; i++)
            {
                using var connection = new SqliteConnection($"Data Source={directory}/{i}.db"); connection.Open();
                Execute(connection, "CREATE TABLE t(x)");
            }
            Assert.That(old.PoolGroup.Retired, Is.True);
            old.Close(); old.Open(); Assert.That(old.Handle, Is.Not.SameAs(oldHandle));
            var current = old.Handle; old.Close(); old.Open(); Assert.That(old.Handle, Is.SameAs(current));
        }
        finally { Cleanup(directory); }
    }
}
