using System.Data;
using NUnit.Framework;
using PumaDB.Platform;
using static PumaDB.Data.Sqlite.Tests.ConnectionTests;

namespace PumaDB.Data.Sqlite.Tests;

[TestFixture, NonParallelizable]
public class FailureTests
{
    [TestCase(10)]
    [TestCase(13)]
    public void StorageWriteFailureUsesProviderExceptionAndAllowsRecovery(int code)
    {
        using var fixture = new FaultFixture();
        var connection = fixture.Connection;
        Execute(connection, "CREATE TABLE t(id INTEGER PRIMARY KEY,v); INSERT INTO t VALUES(1,'before')");
        fixture.Vfs.EnqueueFault(new(VfsOperationKind.Write, ResultCode: code, Path: "/provider.db-wal"));
        var error = Assert.Throws<SqliteException>(() => Execute(connection, "UPDATE t SET v='after' WHERE id=1"))!;
        Assert.That(error.SqliteErrorCode, Is.EqualTo(code));
        fixture.Vfs.ClearFaults();
        Assert.That(Scalar(connection, "SELECT v FROM t"), Is.EqualTo("before"));
        Assert.That(Execute(connection, "UPDATE t SET v='recovered' WHERE id=1"), Is.EqualTo(1));
    }

    [Test]
    public void FailedOpenRegistrationDiscardsPhysicalHandleAndLogicalConnectionCanRetry()
    {
        string directory = NewDirectory();
        try
        {
            using var connection = new SqliteConnection($"Data Source={directory}/failure.db");
            connection.EnableExtensions();
            Assert.Throws<NotSupportedException>(connection.Open);
            Assert.That(connection.State, Is.EqualTo(ConnectionState.Closed));
            Assert.That(connection.Handle, Is.Null);
            Assert.That(connection.PoolGroup.IdleCount, Is.Zero);
            connection.EnableExtensions(false); connection.Open();
            Assert.That(Scalar(connection, "SELECT 42"), Is.EqualTo(42L));
        }
        finally { Cleanup(directory); }
    }

    [Test]
    public void InterruptedOperationPoisonsPoolLeaseEvenAfterSuccessfulRetry()
    {
        string directory = NewDirectory();
        try
        {
            using var connection = new SqliteConnection($"Data Source={directory}/interrupted.db"); connection.Open();
            var handle = connection.Handle!;
            handle.SetProgressHandler(1, () => true);
            Assert.That(Assert.Throws<SqliteException>(() => Scalar(connection, "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<10000) SELECT sum(x) FROM n"))!.SqliteErrorCode, Is.EqualTo(9));
            handle.SetProgressHandler(0, null);
            Assert.That(Scalar(connection, "SELECT 42"), Is.EqualTo(42L));
            connection.Close(); connection.Open(); Assert.That(connection.Handle, Is.Not.SameAs(handle));
        }
        finally { Cleanup(directory); }
    }

    [Test]
    public void UnfinalizedStatementCannotEscapeIntoPool()
    {
        string directory = NewDirectory();
        try
        {
            using var connection = new SqliteConnection($"Data Source={directory}/owner.db"); connection.Open();
            var handle = connection.Handle!;
            using var statement = handle.Prepare("SELECT 42").Statement!;
            connection.Close(); connection.Open(); Assert.That(connection.Handle, Is.Not.SameAs(handle));
        }
        finally { Cleanup(directory); }
    }
}
