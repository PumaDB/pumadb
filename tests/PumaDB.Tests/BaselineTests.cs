using NUnit.Framework;
using PumaDB.Tests.Native;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PumaDB.Tests;

[TestFixture]
[Category("Native")]
public sealed class BaselineTests
{
    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "vendor/sqlite/upstream.json"))) return directory.FullName;
        throw new DirectoryNotFoundException("Repository root not found.");
    }

    [Test]
    public void GeneratedInventoryCoversEveryHeaderApiDeclarationAndConstant()
    {
        string root = RepositoryRoot();
        string header = File.ReadAllText(Path.Combine(root, "vendor/sqlite/amalgamation/sqlite3.h"));
        header = Regex.Replace(header, @"/\*.*?\*/", "", RegexOptions.Singleline);
        using var inventory = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "artifacts/inventories/api.json")));
        var names = inventory.RootElement.EnumerateArray().Select(entry => entry.GetProperty("name").GetString()).ToHashSet();
        var expected = Regex.Matches(header, @"^\s*#\s*define\s+((?:SQLITE\w*|FTS5_\w+))", RegexOptions.Multiline)
            .Select(match => match.Groups[1].Value).ToList();
        foreach (Match match in Regex.Matches(header, @"^SQLITE_API\s+[^;]+;", RegexOptions.Multiline))
        {
            var function = Regex.Match(match.Value, @"\b(sqlite3\w*)\s*\(");
            var variable = Regex.Match(match.Value, @"\b(sqlite3\w*)\s*(?:\[|;)");
            expected.Add((function.Success ? function : variable).Groups[1].Value);
        }
        Assert.That(expected.Where(name => !names.Contains(name)), Is.Empty);
        Assert.That(names, Does.Contain("sqlite3_result_str"));
        Assert.That(names, Does.Contain("sqlite3_incomplete"));
        Assert.That(names, Does.Contain("SQLITE_LIMIT_SCHEMA"));
        Assert.That(names, Does.Contain("SQLITE_LIMIT_TRIGGER_STEPS"));
        Assert.That(names, Does.Contain("sqlite3_int64"));
        Assert.That(names, Does.Contain("sqlite3_filename"));
        Assert.That(names, Does.Contain("FTS5_TOKENIZE_QUERY"));
        foreach (var entry in inventory.RootElement.EnumerateArray())
        {
            string? classification = entry.GetProperty("classification").GetString();
            string? milestone = entry.GetProperty("milestone").GetString();
            if (entry.GetProperty("name").GetString() == "SQLITE_DBCONFIG_RESET_DATABASE")
            {
                Assert.That(classification, Is.EqualTo("deferred"));
                Assert.That(milestone, Is.EqualTo("M19.10"));
            }
            else
            {
                Assert.That(classification, Is.AnyOf("retained", "managed adaptation", "excluded", "deferred M11"));
                Assert.That(milestone, Is.AnyOf("M1", "M10", "M11", "excluded"));
            }
            Assert.That(entry.GetProperty("implementation").GetString(),Is.Not.EqualTo("planned"));
            Assert.That(entry.GetProperty("managed").GetString(),Does.Not.Contain("(M10)"));
        }
    }

    [Test]
    public void ProfilesDistinguishRequestedExtensionsFromBareDefaultAndRuntimeOff()
    {
        string root = RepositoryRoot();
        using var bare = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "artifacts/native/default/metadata.json")));
        using var enabled = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "artifacts/native/enabled/metadata.json")));
        static string[] Modules(JsonDocument document) => document.RootElement.GetProperty("modules").EnumerateArray().Select(row => row[0].GetString()!).ToArray();
        Assert.That(Modules(bare), Does.Not.Contain("fts4"));
        Assert.That(Modules(bare), Does.Not.Contain("fts5"));
        Assert.That(Modules(bare), Does.Not.Contain("rtree"));
        Assert.That(Modules(enabled), Does.Contain("fts4"));
        Assert.That(Modules(enabled), Does.Contain("fts5"));
        Assert.That(Modules(enabled), Does.Contain("rtree"));
        Assert.That(bare.RootElement.GetProperty("runtimeDefaults").GetProperty("foreign_keys")[0][0].GetInt32(), Is.Zero);
        using var db = new NativeDatabase();
        db.Execute("PRAGMA foreign_keys=ON; CREATE TABLE parent(id PRIMARY KEY); CREATE TABLE child(id REFERENCES parent);");
        Assert.That(db.Query("INSERT INTO child VALUES(1)").ExtendedCode, Is.EqualTo(787));
        var defaultFunctions=bare.RootElement.GetProperty("functions").EnumerateArray().Select(row=>row[0].GetString()).ToArray();
        Assert.That(defaultFunctions,Does.Not.Contain("sqrt"));Assert.That(defaultFunctions,Does.Not.Contain("median"));
        Assert.That(db.Query("SELECT sqrt(4)").Rows[0][0].Real, Is.EqualTo(2.0));
        Assert.That(db.Query("SELECT median(1)").Rows[0][0].Real, Is.EqualTo(1.0));
    }

    [Test]
    public void InventoryDistinguishesCoreErrorNamesFromOptionalApisAndSourceOnlyMacros()
    {
        using var inventory = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "artifacts/inventories/api.json")));
        var entries = inventory.RootElement.EnumerateArray().ToDictionary(entry => entry.GetProperty("name").GetString()!);
        foreach (string name in new[] { "SQLITE_BUSY_SNAPSHOT", "SQLITE_ERROR_SNAPSHOT", "SQLITE_LOCKED_SHAREDCACHE", "SQLITE_NOTICE_RECOVER_ROLLBACK" })
            Assert.That(entries[name].GetProperty("classification").GetString(), Is.EqualTo("retained"), name);
        foreach (string name in new[] { "sqlite3_snapshot_get", "sqlite3_snapshot", "SQLITE3_H", "SQLITE_CONFIG_SQLLOG", "SQLITE_CONFIG_SORTERREF_SIZE", "SQLITE_DBCONFIG_ENABLE_FTS3_TOKENIZER" })
            Assert.That(entries[name].GetProperty("classification").GetString(), Is.EqualTo("excluded"), name);
        Assert.That(entries["SQLITE_CONFIG_ROWID_IN_VIEW"].GetProperty("classification").GetString(), Is.EqualTo("managed adaptation"));
        Assert.That(entries["SQLITE_DBCONFIG_ENABLE_FKEY"].GetProperty("classification").GetString(), Is.EqualTo("retained"));
        Assert.That(entries["SQLITE_DBCONFIG_ENABLE_QPSG"].GetProperty("classification").GetString(), Is.EqualTo("retained"));
    }

    [Test]
    public void PinnedEngineAndRequestedModulesAreRunnable()
    {
        Assert.That(NativeDatabase.SourceId, Does.Contain("be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3"));
        using var db = new NativeDatabase();
        db.Execute("CREATE VIRTUAL TABLE f4 USING fts4(body); CREATE VIRTUAL TABLE f5 USING fts5(body); CREATE VIRTUAL TABLE rt USING rtree(id,x1,x2); INSERT INTO f4 VALUES('alpha beta'); INSERT INTO f5 VALUES('alpha beta'); INSERT INTO rt VALUES(1,0,2);");
        foreach (string query in new[] { "SELECT count(*) FROM f4 WHERE f4 MATCH 'alpha'", "SELECT count(*) FROM f5 WHERE f5 MATCH 'alpha'", "SELECT count(*) FROM rt WHERE x1<=1 AND x2>=1" })
            Assert.That(db.Query(query).Rows[0][0].Integer, Is.EqualTo(1));
        Assert.That(db.Query("SELECT typeof(jsonb('{}')),unistr('\\0041'),row_number() OVER ()").ResultCode, Is.Zero);
    }

    [Test]
    public void TypedBindingsPreserveEmptyValuesEmbeddedNulsAndInt64Boundaries()
    {
        using var db = new NativeDatabase();
        NativeValue[] values = [NativeValue.Null, NativeValue.From(long.MinValue), NativeValue.From(long.MaxValue),
            NativeValue.From(1.5), NativeValue.From("a\0λ"), NativeValue.From(""), NativeValue.From(new byte[] { 0, 255 }), NativeValue.From(Array.Empty<byte>())];
        var result = db.Query("SELECT ?1,?2,?3,?4,?5,?6,?7,?8", values);
        Assert.That(result.ResultCode, Is.Zero);
        Assert.That(result.Rows[0].Zip(values).All(pair => pair.First.ContentEquals(pair.Second)), Is.True);
        Assert.That(db.Query("SELECT typeof(?1)", NativeValue.From(double.NaN)).Rows[0][0].Text, Is.EqualTo("null"));
        var malformed = db.Query("SELECT CAST(x'80' AS TEXT)");
        Assert.That(malformed.Rows[0][0].Utf8, Is.EqualTo(new byte[] { 0x80 }));
        Assert.That(malformed.EquivalentTo(db.Query("SELECT CAST(x'81' AS TEXT)")), Is.False);
        Assert.That(db.Query("SELECT ?1", NativeValue.FromUtf8([0x80])).Rows[0][0].Utf8, Is.EqualTo(new byte[] { 0x80 }));
    }

    [Test]
    public void ResultsCaptureExtendedErrorsChangesRowidAndTransactionState()
    {
        using var db = new NativeDatabase();
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT UNIQUE); BEGIN;");
        var inserted = db.Query("INSERT INTO t VALUES(42,'x')");
        Assert.Multiple(() =>
        {
            Assert.That(inserted.Changes, Is.EqualTo(1));
            Assert.That(inserted.LastInsertRowId, Is.EqualTo(42));
            Assert.That(inserted.AutoCommit, Is.False);
        });
        var failed = db.Query("INSERT INTO t VALUES(43,'x')");
        Assert.That(failed.ResultCode, Is.EqualTo(19));
        Assert.That(failed.ExtendedCode, Is.EqualTo(2067));
        Assert.That(failed.Error, Does.Contain("UNIQUE"));
        Assert.That(db.Query("ROLLBACK").AutoCommit, Is.True);
        Assert.That(db.Query("SELECT * FROM t").Rows, Is.Empty);
    }

    [Test]
    public void DifferentialComparisonPreservesOrderTypesAndDuplicateMultiplicity()
    {
        using var left = new NativeDatabase();
        using var right = new NativeDatabase();
        var a = left.Query("SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 1");
        var b = right.Query("SELECT 1 UNION ALL SELECT 1 UNION ALL SELECT 2");
        Assert.That(a.EquivalentTo(b), Is.False);
        Assert.That(a.EquivalentTo(b, ordered: false), Is.True);
        Assert.That(a.EquivalentTo(right.Query("SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 2"), ordered: false), Is.False);
        Assert.That(left.Query("SELECT 1").EquivalentTo(right.Query("SELECT 1.0")), Is.False);
        Assert.That(left.Query("SELECT x'00ff'").EquivalentTo(right.Query("SELECT x'00ff'")), Is.True);
    }

    [Test]
    public void DeterministicFixtureCanBeReopenedAndIntegrityChecked()
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-fixture-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "fixture.db");
            Fixtures.CreateDatabase(path);
            using var db = new NativeDatabase(path, readOnly: true);
            Assert.That(db.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
            Assert.That(db.Query("SELECT count(*) FROM fixture").Rows[0][0].Integer, Is.EqualTo(128));
            Assert.That(db.Query("SELECT data FROM fixture WHERE id=1").Rows[0][0].Blob, Is.EqualTo(Fixtures.Bytes(32)));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }
}
