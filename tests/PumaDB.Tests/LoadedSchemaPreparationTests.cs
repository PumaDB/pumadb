using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class LoadedSchemaPreparationTests
{
    [Test]
    public void PreparingAgainstLoadedSchemaDoesNotOpenStorageOrHoldASnapshot()
    {
        var vfs = new MemoryVfs();
        using var database = Database.Open("/loaded-schema", new() { Vfs = vfs });
        database.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,v); INSERT INTO t VALUES(1,7)");
        using (var initial = database.Prepare("SELECT v FROM t").Statement!) { }
        vfs.ClearOperations();
        for (int i = 0; i < 8; i++)
        {
            var result = database.Prepare("SELECT v FROM t WHERE id=?1");
            using var statement = result.Statement;
            Assert.That(result.Code, Is.EqualTo(ResultCode.Ok));
            Assert.That(statement!.GetColumnName(0), Is.EqualTo("v"));
        }
        Assert.That(vfs.Operations, Is.Empty);
        Assert.That(database.GetTransactionState(), Is.EqualTo(TransactionState.None));
    }

    [TestCase("ALTER TABLE t ADD COLUMN extra INT DEFAULT 9", "SELECT extra FROM t", 9)]
    [TestCase("CREATE TABLE added(n); INSERT INTO added VALUES(12)", "SELECT n FROM added", 12)]
    public void FailedNameResolutionRefreshesExternallyChangedSchema(string change, string sql, long expected)
        => WithPair((managed, native, managedPath, nativePath) =>
        {
            Change(managedPath, change); Change(nativePath, change);
            var oracle = native.InspectPrepare(sql);
            var result = managed.Prepare(sql);
            using var statement = result.Statement;
            Assert.That((int)result.Code, Is.EqualTo(oracle.Code));
            Assert.That(result.Code, Is.EqualTo(ResultCode.Ok), managed.LastError?.Message);
            Assert.That(statement!.GetColumnName(0), Is.EqualTo(oracle.Columns[0]));
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
            Assert.That(statement.GetInt64(0), Is.EqualTo(expected));
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
            Assert.That(native.Query(sql).Rows[0][0].Integer, Is.EqualTo(expected));
        });

    [Test]
    public void StarMetadataReusesLoadedSchemaThenRepreparesAtStepLikeNative()
        => WithPair((managed, native, managedPath, nativePath) =>
        {
            const string sql = "SELECT * FROM t";
            const string change = "ALTER TABLE t ADD COLUMN extra INT DEFAULT 9";
            Change(managedPath, change); Change(nativePath, change);
            var oracle = native.InspectPrepare(sql);
            var result = managed.Prepare(sql);
            using var statement = result.Statement!;
            Assert.That(result.Code, Is.EqualTo(ResultCode.Ok));
            Assert.That(Enumerable.Range(0, statement.ColumnCount).Select(statement.GetColumnName), Is.EqualTo(oracle.Columns));
            Assert.That(statement.ColumnCount, Is.EqualTo(2));
            var nativeRow = native.Query(sql).Rows[0];
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
            Assert.That(statement.ColumnCount, Is.EqualTo(nativeRow.Length));
            Assert.That(statement.ColumnCount, Is.EqualTo(3));
            Assert.That(statement.GetColumnName(2), Is.EqualTo("extra"));
            Assert.That(statement.GetInt64(2), Is.EqualTo(nativeRow[2].Integer));
        });

    [Test]
    public void ExternalSchemaChangeDoesNotReplaceAnActiveReadSnapshot()
        => WithPair((managed, native, managedPath, nativePath) =>
        {
            managed.Execute("BEGIN; SELECT * FROM t"); native.Execute("BEGIN; SELECT * FROM t");
            const string change = "ALTER TABLE t ADD COLUMN extra INT DEFAULT 9";
            Change(managedPath, change); Change(nativePath, change);
            Assert.That((int)managed.Prepare("SELECT extra FROM t").Code,
                Is.EqualTo(native.InspectPrepare("SELECT extra FROM t").Code));
            using (var statement = managed.Prepare("SELECT * FROM t").Statement!)
            {
                Assert.That(statement.ColumnCount, Is.EqualTo(2));
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
                Assert.That(statement.ColumnCount, Is.EqualTo(2));
            }
            managed.Execute("ROLLBACK"); native.Execute("ROLLBACK");
            Assert.That(managed.Query("SELECT extra FROM t")[0][0].Integer, Is.EqualTo(9));
            Assert.That(native.Query("SELECT extra FROM t").Rows[0][0].Integer, Is.EqualTo(9));
        });

    [Test]
    public void RolledBackSchemaAndLoweredLimitsInvalidateLoadedMetadata()
    {
        using var database = Database.Open(":memory:");
        database.Execute("CREATE TABLE t(a); SAVEPOINT s; ALTER TABLE t ADD COLUMN b");
        using var prior = database.Prepare("SELECT * FROM t").Statement!;
        Assert.That(prior.ColumnCount, Is.EqualTo(2));
        database.Execute("ROLLBACK TO s; RELEASE s");
        using var current = database.Prepare("SELECT * FROM t").Statement!;
        Assert.That(current.ColumnCount, Is.EqualTo(1));
        Assert.That(prior.Step(), Is.EqualTo(ResultCode.Done));
        Assert.That(prior.ColumnCount, Is.EqualTo(1));
        database.Limits.Set(LimitCategory.Schema, 0);
        Assert.That(database.Prepare("SELECT * FROM t").Code, Is.EqualTo(ResultCode.Error));
    }

    [Test]
    public void MaximumSchemaCookieStillAllowsExplicitInvalidation()
    {
        using var database = Database.Open(":memory:");
        database.Execute("CREATE TABLE t(a); BEGIN IMMEDIATE");
        var schema = database.Main;
        schema.Tree.SchemaCookie = uint.MaxValue;
        schema.Refresh();
        long revision = schema.Revision;
        schema.Invalidate(); schema.EnsureLoaded();
        Assert.That(schema.Revision, Is.GreaterThan(revision));
        database.Execute("ROLLBACK");
    }

    private static void Change(string path, string sql)
    {
        // Native and managed locks must not share process-owned POSIX locks.
        using var writer = new StorageTests.NativeChild(path);
        writer.Run(sql + ";");
    }

    private static void WithPair(Action<Database, NativeDatabase, string, string> test)
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-loaded-schema-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string managedPath = Path.Combine(directory, "managed.db"), nativePath = Path.Combine(directory, "native.db");
            foreach (string path in new[] { managedPath, nativePath })
            {
                using var setup = new NativeDatabase(path);
                setup.Execute("PRAGMA journal_mode=WAL; CREATE TABLE t(id INTEGER PRIMARY KEY,v); INSERT INTO t VALUES(1,7)");
            }
            using var managed = Database.Open(managedPath);
            using var native = new NativeDatabase(nativePath);
            using (var initial = managed.Prepare("SELECT * FROM t").Statement!) { }
            Assert.That(native.InspectPrepare("SELECT * FROM t").Code, Is.Zero);
            test(managed, native, managedPath, nativePath);
        }
        finally { Directory.Delete(directory, true); }
    }
}
