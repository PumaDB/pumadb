using System.Data;
using System.Data.Common;
using System.Reflection;
using NUnit.Framework;
using Native = Microsoft.Data.Sqlite;
using static PumaDB.Data.Sqlite.Tests.ConnectionTests;

namespace PumaDB.Data.Sqlite.Tests;

[TestFixture, NonParallelizable]
public class CompatibilityBoundaryTests
{
    [TestCase("Password="), TestCase("Vfs="), TestCase("Vfs=' '")]
    public void EmptyBackendOptionsMatchReference(string option)
    {
        using var reference = new Native.SqliteConnection("Data Source=:memory:;" + option);
        using var managed = new SqliteConnection(reference.ConnectionString);
        reference.Open(); managed.Open();
        Assert.That(Scalar(managed, "SELECT 42"), Is.EqualTo(Scalar(reference, "SELECT 42")));
    }
    [TestCase(false), TestCase(true)]
    public void NativeMembersHaveExplicitBoundaries(bool opened)
    {
        using var reference = new Native.SqliteConnection("Data Source=:memory:");
        using var managed = new SqliteConnection("Data Source=:memory:");
        if (opened) { reference.Open(); managed.Open(); }
        Assert.That(typeof(SqliteConnection).GetProperty("Handle", BindingFlags.Public | BindingFlags.Instance), Is.Null);
        Assert.That(typeof(SqliteDataReader).GetProperty("Handle", BindingFlags.Public | BindingFlags.Instance), Is.Null);
        Assert.That(typeof(SqliteException).GetMethod("ThrowExceptionForRC", BindingFlags.Public | BindingFlags.Static), Is.Null);
        Assert.That(typeof(Native.SqliteConnection).GetProperty("Handle"), Is.Not.Null);
        Assert.That(typeof(Native.SqliteDataReader).GetProperty("Handle"), Is.Not.Null);
        foreach (int code in new[] { 0, 100, 101 }) Native.SqliteException.ThrowExceptionForRC(code, reference.Handle);
        Assert.That(Assert.Throws<Native.SqliteException>(() => Native.SqliteException.ThrowExceptionForRC(1, reference.Handle))!.SqliteErrorCode, Is.EqualTo(1));
        reference.EnableExtensions(false); managed.EnableExtensions(false);
        if (opened)
        {
            reference.EnableExtensions();
            Assert.That(Assert.Throws<NotSupportedException>(() => managed.EnableExtensions())!.Message, Does.Contain("PUMA_NATIVE"));
            Assert.Throws<Native.SqliteException>(() => reference.LoadExtension("pumadb_missing_extension"));
            Assert.Throws<NotSupportedException>(() => managed.LoadExtension("pumadb_missing_extension"));
        }
        else
        {
            reference.LoadExtension("pumadb_missing_extension"); managed.LoadExtension("pumadb_missing_extension");
            Assert.Throws<Native.SqliteException>(reference.Open);
            Assert.Throws<NotSupportedException>(managed.Open);
            Assert.That(managed.State, Is.EqualTo(ConnectionState.Closed));
        }
    }

    [TestCase("Password=secret", "InvalidOperationException", "PUMA_ENCRYPTION_UNSUPPORTED")]
    [TestCase("Vfs=invalid", "SqliteException", "PUMA_NATIVE_VFS_UNSUPPORTED")]
    [TestCase("Cache=Shared", "success", "PUMA_SHARED_CACHE_UNSUPPORTED")]
    public void OptionsCompareShippingBackendAndNamedManagedBoundary(string option, string expectedReference, string boundary)
    {
        using var reference = new Native.SqliteConnection("Data Source=:memory:;" + option);
        using var managed = new SqliteConnection(reference.ConnectionString);
        string referenceResult;
        try { reference.Open(); referenceResult = "success"; }
        catch (Exception error) { referenceResult = error.GetType().Name; }
        Assert.That(referenceResult, Is.EqualTo(expectedReference));
        Assert.That(Assert.Catch(managed.Open)!.Message, Does.Contain(boundary));
        Assert.That(managed.State, Is.EqualTo(ConnectionState.Closed));
    }

    [TestCase("", true), TestCase("ReadOnly", true), TestCase("ReadWrite", true)]
    [TestCase("", false), TestCase("ReadOnly", false), TestCase("ReadWrite", false)]
    public void ExistingDatabaseJournalModeIsNeverSilentlyConverted(string mode, bool wal)
    {
        string directory = NewDirectory(), path = Path.Combine(directory, "existing.db");
        try
        {
            using (var native = new Native.SqliteConnection($"Data Source={path};Pooling=False"))
            {
                native.Open(); Execute(native, "PRAGMA journal_mode=" + (wal ? "WAL" : "DELETE") + ";CREATE TABLE t(x);INSERT INTO t VALUES(42)");
            }
            byte[] before = File.ReadAllBytes(path);
            using var connection = new SqliteConnection($"Data Source={path};Pooling=False" + (mode.Length == 0 ? "" : ";Mode=" + mode));
            if (!wal && mode != "ReadOnly")
            {
                Assert.That(Assert.Throws<SqliteException>(connection.Open)!.SqliteErrorCode, Is.EqualTo(8));
                Assert.That(connection.State, Is.EqualTo(ConnectionState.Closed));
            }
            else
            {
                connection.Open(); Assert.That(Scalar(connection, "SELECT x FROM t"), Is.EqualTo(42L));
                // The engine's WAL-only PRAGMA reports its supported mode even
                // for a read-only rollback-format snapshot. Header bytes below
                // prove this does not convert the original file.
                Assert.That(Scalar(connection, "PRAGMA journal_mode"), Is.EqualTo("wal"));
                Assert.That(Scalar(connection, "PRAGMA synchronous"), Is.EqualTo(2L));
                connection.Close();
            }
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(before));
        }
        finally { Cleanup(directory); }
    }

    [TestCase(0), TestCase(32)]
    public void ExistingJournalSidecarsRequireExplicitRecoveryOrVerification(int length)
    {
        string directory = NewDirectory(), path = Path.Combine(directory, "journal.db");
        try
        {
            using (var seed = new Native.SqliteConnection($"Data Source={path};Pooling=False"))
            { seed.Open(); Execute(seed, "PRAGMA journal_mode=WAL;CREATE TABLE t(x)"); }
            byte[] before = File.ReadAllBytes(path), journal = new byte[length];
            File.WriteAllBytes(path + "-journal", journal);
            using var connection = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
            if (length == 0) connection.Open();
            else Assert.That(Assert.Throws<SqliteException>(connection.Open)!.SqliteExtendedErrorCode, Is.EqualTo(776));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(before));
            Assert.That(File.ReadAllBytes(path + "-journal"), Is.EqualTo(journal));
        }
        finally { Cleanup(directory); }
    }

    [TestCase(1), TestCase(2)]
    public void FreshFileUsesWalAndExplicitDurabilityIsPreserved(int synchronous)
    {
        string directory = NewDirectory();
        try
        {
            using var connection = new SqliteConnection($"Data Source={directory}/fresh.db;Pooling=False"); connection.Open();
            Assert.That(Scalar(connection, "PRAGMA journal_mode"), Is.EqualTo("wal"));
            Assert.That(Scalar(connection, "PRAGMA synchronous"), Is.EqualTo(2L));
            Execute(connection, "PRAGMA synchronous=" + synchronous + ";CREATE TABLE t(x);INSERT INTO t VALUES(42)");
            Assert.That(Scalar(connection, "PRAGMA synchronous"), Is.EqualTo((long)synchronous));
            using var reference = new Native.SqliteConnection(connection.ConnectionString); reference.Open();
            Assert.That(Scalar(reference, "SELECT x FROM t"), Is.EqualTo(42L));
            Assert.That(Scalar(reference, "PRAGMA journal_mode"), Is.EqualTo("wal"));
        }
        finally { Cleanup(directory); }
    }

    [Test]
    public void BinaryIdentityIsNotSubstitutableButGenericAdoNetIs()
    {
        using DbConnection connection = new SqliteConnection("Data Source=:memory:");
        Assert.That(typeof(Native.SqliteConnection).IsInstanceOfType(connection), Is.False);
        Assert.That(typeof(SqliteConnection).Assembly.GetName().Name, Is.EqualTo("PumaDB.Data.Sqlite"));
        connection.Open(); Assert.That(Scalar(connection, "SELECT 42"), Is.EqualTo(42L));
        Assert.That(typeof(SqliteConnection).Assembly.GetReferencedAssemblies().Select(a => a.Name),
            Has.None.Contains("SQLitePCL").And.None.EqualTo("Microsoft.Data.Sqlite").And.None.EqualTo("PumaDB.Async"));
    }
}
