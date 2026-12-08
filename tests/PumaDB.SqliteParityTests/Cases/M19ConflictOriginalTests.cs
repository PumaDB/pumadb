extern alias Native;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19")]
internal sealed class M19ConflictOriginalTests
{
    private static readonly Dictionary<string, Lazy<JsonElement[]>> Originals = new(StringComparer.Ordinal)
    {
        ["test/conflict.test"] = Original("conflict.test"),
        ["test/conflict2.test"] = Original("conflict2.test")
    };

    private static Lazy<JsonElement[]> Original(string file) => new(() => M19TclAdapterTests.Run(
        File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test", file)), "native", sourceFileName: file));

    private static JsonElement[] Sources()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        return document.RootElement.GetProperty("files").EnumerateArray().Where(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19ConflictOriginalTests.cs", StringComparison.Ordinal)).Select(f => f.Clone()).ToArray();
    }

    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (var source in Sources())
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(source, item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [Test]
    public void TemporaryOpenObserverSeesRealSorterSpills()
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-conflict-spill-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var vfs = new ObservedVfs(Path.Combine(folder, "managed.db"));
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Vfs = vfs, QueryMemoryBytes = 1024 });
            db.Execute("CREATE TABLE t(x);WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<512) " +
                "INSERT INTO t SELECT printf('%0128d',x) FROM n");
            long before = vfs.TemporaryOpens;
            using var statement = db.Prepare("SELECT x FROM t ORDER BY +x DESC").Statement!;
            Assert.That(M19CteMaterializationPlanTests.Read(statement), Has.Length.EqualTo(512));
            Assert.That(statement.GetStatus(StatementStatus.SpillBytes), Is.Positive);
            Assert.That(vfs.TemporaryOpens, Is.GreaterThan(before));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Test]
    public void TableCheckAcceptsButIgnoresItsDeclaredConflictAction(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values("ROLLBACK", "ABORT", "FAIL", "IGNORE", "REPLACE")] string policy)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            string sql = "CREATE TABLE t(a INT,CONSTRAINT valid CHECK(a!=5) ON CONFLICT " + policy + ")";
            Execute(native, sql); db.Execute(sql);
            foreach (string insert in new[] { "INSERT", "INSERT OR REPLACE" })
            {
                string bad = insert + " INTO t VALUES(4),(5),(6)";
                Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(native, bad));
                Assert.That(Assert.Throws<EngineException>(() => db.Execute(bad))!.Message, Is.EqualTo("CHECK constraint failed: valid"));
                Assert.That(Query(native, "SELECT * FROM t"), Is.Empty);
                Assert.That(db.Query("SELECT * FROM t"), Is.Empty);
            }
            const string keep = "INSERT OR IGNORE INTO t VALUES(4),(5),(6)";
            Execute(native, keep); db.Execute(keep);
            Compare.Rows(Query(native, "SELECT * FROM t ORDER BY a"), M19DeleteLegacyTests.All(db, "SELECT * FROM t ORDER BY a"), "ordered");
            string column = "CREATE TABLE invalid(a INT CHECK(a!=5) ON CONFLICT " + policy + ")";
            Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(native, column));
            var rejected = db.Prepare(column);
            Assert.That(rejected.Code, Is.EqualTo(ResultCode.Error));
            Assert.That(rejected.Statement, Is.Null);
        });
    }

    [Test]
    public void CompleteOriginalConflictPopulationsAndTimelinesRemainOwned()
    {
        foreach (var source in Sources())
        {
            string file = source.GetProperty("path").GetString()!;
            var events = Originals[file].Value;
            var assertions = events.Where(e => e.GetProperty("kind").GetString() == "assertion-end").ToArray();
            var cases = source.GetProperty("cases").EnumerateArray().ToArray();
            Assert.That(cases.Length, Is.EqualTo(file == "test/conflict.test" ? 153 : 139));
            Assert.That(assertions.Length, Is.EqualTo(cases.Length));
            for (int i = 0; i < cases.Length; i++) CheckOriginal(cases[i], assertions[i]);
            var calls = events.Where(e => e.GetProperty("kind").GetString() == "sql-start").ToArray();
            Assert.That(calls.Length, Is.EqualTo(source.GetProperty("sqlCalls").GetArrayLength()));
            for (int i = 0; i < calls.Length; i++)
            {
                using var detail = JsonDocument.Parse(calls[i].GetProperty("detail").GetString()!);
                Assert.That(detail.RootElement.GetProperty("sql").GetString(), Is.EqualTo(source.GetProperty("sqlCalls")[i].GetProperty("sql").GetString()));
                Assert.That(detail.RootElement.GetProperty("parameters").GetArrayLength(), Is.Zero);
            }
        }
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalConflictScheduleRetainsRowsErrorsCountersAndRollback(JsonElement source, JsonElement item, Durability mode)
    {
        string file = source.GetProperty("path").GetString()!, id = item.GetProperty("id").GetString()!;
        var originalCase = Originals[file].Value.Where(e => e.GetProperty("kind").GetString() == "assertion-end" && e.GetProperty("id").GetString() == id)
            .ElementAt(item.GetProperty("occurrence").GetInt32() - 1);
        CheckOriginal(item, originalCase);
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-conflict-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var vfs = new ObservedVfs(Path.Combine(folder, "managed.db"));
        NativeConnection? original = null, modern = null;
        Database? db = null;
        try
        {
            Open();
            var reopen = source.GetProperty("reopenCalls").EnumerateArray().Select(v => v.GetInt32()).ToHashSet();
            int first = item.GetProperty("startCall").GetInt32(), end = item.GetProperty("endCall").GetInt32();
            long? temporaryBefore = null;
            // Every prefix uses the original full population. A reset_db
            // boundary starts a fresh file; the sixteen close/reopen events
            // preserve data while resetting each connection's counters.
            for (int call = first; call <= end; call++)
            {
                if (reopen.Contains(call)) { Close(); Open(); }
                var receipt = source.GetProperty("sqlCalls")[call - 1];
                if (receipt.GetProperty("owner").GetString() == id) temporaryBefore ??= vfs.TemporaryOpens;
                string sql = receipt.GetProperty("sql").GetString()!;
                if (mode == Durability.Full) sql = sql.Replace("synchronous=NORMAL", "synchronous=FULL", StringComparison.Ordinal);
                string retained = Modern(sql);
                int code = receipt.GetProperty("code").GetInt32();
                if (code == 0)
                {
                    Compare.Rows(ReceiptRows(receipt.GetProperty("rows")), M19DeleteLegacyTests.All(original!, sql), "ordered", "Original call " + call);
                    Compare.Rows(M19DeleteLegacyTests.All(modern!, retained), M19DeleteLegacyTests.All(db!, retained), "ordered", "Retained call " + call);
                }
                else
                {
                    Assert.That(receipt.GetProperty("rows").GetArrayLength(), Is.Zero, "A partial-row error requires an explicit owner");
                    foreach (var (connection, text) in new[] { (original!, sql), (modern!, retained) })
                    {
                        var error = Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => M19DeleteLegacyTests.All(connection, text));
                        Assert.That(error!.SqliteExtendedErrorCode, Is.EqualTo(code), "Native error code at call " + call);
                        Assert.That(SQLitePCL.raw.sqlite3_errmsg(connection.Handle!).utf8_to_string(), Is.EqualTo(receipt.GetProperty("error").GetString()));
                    }
                    var failed = Assert.Throws<EngineException>(() => M19DeleteLegacyTests.All(db!, retained));
                    Assert.That((int)failed!.Code, Is.EqualTo(code), "Managed error code at call " + call);
                    Assert.That(failed.Message, Is.EqualTo(receipt.GetProperty("error").GetString()), "Managed error at call " + call);
                }
                var counters = receipt.GetProperty("counters").EnumerateArray().Select(v => v.GetInt64()).ToArray();
                Assert.That(Counters(original!), Is.EqualTo(counters), "Original counters at call " + call);
                Assert.That(Counters(modern!), Is.EqualTo(counters), "Modern native counters at call " + call);
                Assert.That(new[] { db!.Changes, db.TotalChanges, db.LastInsertRowId }, Is.EqualTo(counters), "Managed counters at call " + call);
            }
            if (item.GetProperty("temporaryCounter").GetBoolean())
            {
                Assert.That(temporaryBefore, Is.Not.Null);
                Assert.That(vfs.TemporaryOpens - temporaryBefore!.Value, Is.Zero, "Real managed temporary opens for the original small conflict statement");
            }
            foreach (var row in Query(modern!, "SELECT name FROM sqlite_schema WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name"))
            {
                string name = ((string)row[0].ToValue()!).Replace("\"", "\"\"", StringComparison.Ordinal);
                string sql = "SELECT * FROM \"" + name + "\"";
                Compare.Rows(Query(original!, sql), Query(modern!, sql), "multiset");
                Compare.Rows(Query(modern!, sql), M19DeleteLegacyTests.All(db!, sql), "multiset");
            }
            Compare.Rows(Query(modern!, "PRAGMA integrity_check"), M19DeleteLegacyTests.All(db!, "PRAGMA integrity_check"), "ordered");
        }
        finally { Close(); Directory.Delete(folder, true); }

        void Open()
        {
            original = NativeOpen("original"); modern = NativeOpen("modern");
            db = Database.Open(Path.Combine(folder, "managed.db"), new() { Vfs = vfs, Storage = new() { Durability = mode, PageSize = 1024 } });
        }
        NativeConnection NativeOpen(string name)
        {
            var connection = new NativeConnection("Data Source=" + Path.Combine(folder, name + ".db") + ";Pooling=False");
            connection.Open(); Execute(connection, "PRAGMA page_size=1024;PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (mode == Durability.Full ? "FULL" : "NORMAL"));
            return connection;
        }
        void Close() { db?.Dispose(); original?.Dispose(); modern?.Dispose(); db = null; original = modern = null; }
    }

    private static long[] Counters(NativeConnection db) => [SQLitePCL.raw.sqlite3_changes(db.Handle!), SQLitePCL.raw.sqlite3_total_changes(db.Handle!), SQLitePCL.raw.sqlite3_last_insert_rowid(db.Handle!)];
    private static string Modern(string sql) => sql.Replace("PRAGMA count_changes=on;", "", StringComparison.Ordinal)
        .Replace("PRAGMA count_changes=0;", "", StringComparison.Ordinal);

    private static void CheckOriginal(JsonElement item, JsonElement observed)
    {
        Assert.That(observed.GetProperty("status").GetString(), Is.EqualTo("passed"));
        Assert.That(observed.GetProperty("id").GetString(), Is.EqualTo(item.GetProperty("id").GetString()));
        using var detail = JsonDocument.Parse(observed.GetProperty("detail").GetString()!);
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(detail.RootElement.GetProperty("command").GetString()!))),
            Is.EqualTo(item.GetProperty("commandSha256").GetString()));
        Assert.That(detail.RootElement.GetProperty("expected").GetString(), Is.EqualTo(item.GetProperty("originalExpected").GetString()));
    }
    private static Cell[][] ReceiptRows(JsonElement rows) => JsonSerializer.Deserialize<Cell[][]>(rows.GetRawText())!.Select(row => row.Select(cell =>
        cell.Type == "text-utf8" ? Cell.From(new UTF8Encoding(false, true).GetString(Convert.FromHexString(cell.Value))) : cell).ToArray()).ToArray();

    private sealed class ObservedVfs(string database) : IVfs
    {
        internal long TemporaryOpens;
        public IVfsFile Open(string path, bool readOnly = false, bool create = true)
        {
            string full = Path.GetFullPath(path);
            if (full != database && full != database + "-wal" && full != database + "-shm") TemporaryOpens++;
            return PlatformVfs.Default.Open(path, readOnly, create);
        }
        public bool Exists(string path) => PlatformVfs.Default.Exists(path);
        public void Delete(string path) => PlatformVfs.Default.Delete(path);
        public void SyncDirectory(string path) => PlatformVfs.Default.SyncDirectory(path);
        public void FillRandom(Span<byte> destination) => PlatformVfs.Default.FillRandom(destination);
        public DateTimeOffset UtcNow => PlatformVfs.Default.UtcNow;
        public VfsCapabilities Capabilities => PlatformVfs.Default.Capabilities;
    }
}
