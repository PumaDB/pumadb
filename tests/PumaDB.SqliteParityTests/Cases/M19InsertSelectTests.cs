extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19InsertSelectTests
{
    private static IEnumerable<TestCaseData> OriginalCases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        foreach (var file in ledger.RootElement.GetProperty("files").EnumerateArray()
            .Where(f => f.GetProperty("owner").GetString()!.EndsWith("/M19InsertSelectTests.cs", StringComparison.Ordinal)))
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), file.GetProperty("setupSql").GetString()!,
                Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(OriginalCases))]
    public void OriginalInsertInputProgramsKeepNativeGoldensAndMutations(JsonElement item, string setup, Durability mode)
    {
        using var fixture = new Fixture(mode);
        fixture.Both(setup);
        string sql = item.GetProperty("sql").GetString()!;
        Assert.That(Query(fixture.Native, "EXPLAIN " + sql).Any(r => r[1].ToValue() as string == "OpenEphemeral"),
            Is.EqualTo(item.GetProperty("nativeBuffered").GetBoolean()), "Original positive/negative native golden");
        using var statement = fixture.Db.Prepare(sql).Statement!;
        for (int repeat = 0; repeat < 2; repeat++)
        {
            fixture.Both("SAVEPOINT s");
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done), fixture.Db.LastError?.Message);
            Execute(fixture.Native, sql);
            fixture.Check("SELECT rowid,* FROM b ORDER BY rowid");
            fixture.Check("SELECT rowid,* FROM main ORDER BY rowid");
            fixture.Check("SELECT changes(),total_changes(),last_insert_rowid()");
            Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.LessThanOrEqualTo(10));
            Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.Zero);
            fixture.Both("ROLLBACK TO s;RELEASE s");
            statement.Reset();
        }
        fixture.Check("PRAGMA integrity_check");
    }

    private static IEnumerable<TestCaseData> InputShapes()
    {
        (string Query, bool Buffered)[] queries =
        [
            ("SELECT observe(v) FROM src", false),
            ("SELECT observe(v) FROM src_view", false),
            ("WITH q AS(SELECT * FROM src) SELECT observe(v) FROM q", false),
            ("SELECT observe(v) FROM dst", true),
            ("SELECT observe(v) FROM dst_view", true),
            ("SELECT observe(v+(SELECT count(*) FROM dst)) FROM src", true),
            ("SELECT observe(v) FROM src WHERE EXISTS(SELECT 1 FROM dst WHERE dst.v=src.v)", true),
            ("SELECT observe(v) FROM src WHERE v IN(SELECT v FROM dst)", true),
            ("WITH q AS(SELECT * FROM dst) SELECT observe(v) FROM q", true),
            ("SELECT observe(v) FROM src UNION ALL SELECT observe(v) FROM dst", true),
            ("SELECT observe(v) FROM src LIMIT (SELECT count(*) FROM dst)", true),
            ("SELECT observe(v) FROM src LIMIT 3 OFFSET (SELECT count(*)-3 FROM dst)", true)
        ];
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        foreach (var (query, buffered) in queries)
            yield return new TestCaseData(query, buffered, mode);
    }

    [TestCaseSource(nameof(InputShapes))]
    public void InputOwnershipMatchesNativeReadWriteOrder(string query, bool buffered, Durability mode)
    {
        using var fixture = new Fixture(mode);
        fixture.Both("CREATE TABLE src(v);CREATE TABLE dst(v);INSERT INTO src VALUES(1),(2),(3);" +
            "INSERT INTO dst SELECT * FROM src;CREATE VIEW src_view AS SELECT * FROM src;CREATE VIEW dst_view AS SELECT * FROM dst");
        var reads = new List<int>(); var nativeReads = new List<int>();
        int writes = 0, nativeWrites = 0;
        using var callback = fixture.Db.RegisterScalar("observe", 1, (context, args) =>
        { reads.Add(writes); context.SetResult(args[0]); });
        fixture.Native.CreateFunction("observe", (long value) => { nativeReads.Add(nativeWrites); return value; });
        fixture.Db.SetUpdateHook(e => { if (e.Table == "dst") writes++; });
        SQLitePCL.raw.sqlite3_update_hook(fixture.Native.Handle!, (_, _, _, table, _) =>
        { if (table.utf8_to_string() == "dst") nativeWrites++; }, null);
        string sql = "INSERT INTO dst " + query;
        Assert.That(Query(fixture.Native, "EXPLAIN " + sql).Any(r => r[1].ToValue() as string == "OpenEphemeral"),
            Is.EqualTo(buffered), "Native readsTable/trigger buffering decision");
        using var statement = fixture.Db.Prepare(sql).Statement!;
        for (int repeat = 0; repeat < 2; repeat++)
        {
            fixture.Both("SAVEPOINT s");
            reads.Clear(); nativeReads.Clear(); writes = nativeWrites = 0;
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done), fixture.Db.LastError?.Message);
            Execute(fixture.Native, sql);
            Assert.That(reads, Is.EqualTo(nativeReads), "Input callbacks must observe the same preceding writes");
            Assert.That(reads, Is.EqualTo(buffered ? Enumerable.Repeat(0, writes) : Enumerable.Range(0, writes)));
            Assert.That(writes, Is.EqualTo(nativeWrites));
            fixture.Check("SELECT rowid,v FROM dst ORDER BY rowid");
            fixture.Check("SELECT changes(),total_changes(),last_insert_rowid()");
            fixture.Both("ROLLBACK TO s;RELEASE s");
            statement.Reset();
        }
        fixture.Db.SetUpdateHook(null);
        SQLitePCL.raw.sqlite3_update_hook(fixture.Native.Handle!, (SQLitePCL.delegate_update?)null, null);
        fixture.Check("PRAGMA integrity_check");
    }

    [TestCase(Durability.Normal, false)]
    [TestCase(Durability.Full, false)]
    [TestCase(Durability.Normal, true)]
    [TestCase(Durability.Full, true)]
    public void SelfAndTriggerInputsSpillBeforeWritesAndRecoverAfterAbort(Durability mode, bool trigger)
    {
        using var fixture = new Fixture(mode, 1024);
        fixture.Both("CREATE TABLE src(v,b);CREATE TABLE dst(v,b);" +
            "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<100) " +
            "INSERT INTO src SELECT x,zeroblob(128) FROM n;INSERT INTO dst SELECT * FROM src");
        if (trigger)
            fixture.Both("CREATE TRIGGER capture AFTER INSERT ON dst BEGIN DELETE FROM src WHERE v=new.v+1;END");
        string sql = "INSERT INTO dst SELECT v,b FROM " + (trigger ? "src" : "dst");
        using var statement = fixture.Db.Prepare(sql).Statement!;
        for (int repeat = 0; repeat < 2; repeat++)
        {
            fixture.Both("SAVEPOINT s");
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done), fixture.Db.LastError?.Message);
            Execute(fixture.Native, sql);
            Assert.That(fixture.Db.Changes, Is.EqualTo(100));
            Assert.That(statement.GetStatus(StatementStatus.SpillBytes, reset: true), Is.GreaterThan(0),
                "The mutation input must honor the configured query memory budget");
            fixture.Check("SELECT rowid,v,length(b) FROM dst ORDER BY rowid");
            fixture.Check("SELECT rowid,v FROM src ORDER BY rowid");
            fixture.Both("ROLLBACK TO s;RELEASE s");
            statement.Reset();
        }

        // A failure during the write phase must dispose the spilled input and
        // leave the original rows and the surrounding savepoint usable.
        fixture.Both("DROP TRIGGER IF EXISTS capture;CREATE TRIGGER reject BEFORE INSERT ON dst " +
            "WHEN new.v=50 BEGIN SELECT raise(ABORT,'stop');END;SAVEPOINT s");
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.ConstraintTrigger));
        Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(fixture.Native, sql));
        fixture.Check("SELECT rowid,v,length(b) FROM dst ORDER BY rowid");
        fixture.Both("ROLLBACK TO s;RELEASE s;DROP TRIGGER reject");
        statement.Reset();
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done), fixture.Db.LastError?.Message);
        Execute(fixture.Native, sql);
        fixture.Check("SELECT rowid,v,length(b) FROM dst ORDER BY rowid");
        fixture.Check("PRAGMA integrity_check");
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void PreparedInputRechecksTriggerAndViewDependencies(Durability mode)
    {
        using var fixture = new Fixture(mode);
        fixture.Both("CREATE TABLE src(v);CREATE TABLE dst(v);INSERT INTO src VALUES(1),(2),(3);" +
            "INSERT INTO dst SELECT * FROM src;CREATE VIEW input AS SELECT * FROM src");
        int writes = 0;
        var observed = new List<int>();
        using var callback = fixture.Db.RegisterScalar("observe", 1, (context, args) =>
        { observed.Add(writes); context.SetResult(args[0]); });
        fixture.Native.CreateFunction("observe", (long value) => value);
        fixture.Db.SetUpdateHook(e => { if (e.Table == "dst") writes++; });
        const string sql = "INSERT INTO dst SELECT observe(v) FROM input";
        using var statement = fixture.Db.Prepare(sql).Statement!;
        Run(false);
        fixture.Both("CREATE TRIGGER capture AFTER INSERT ON dst BEGIN DELETE FROM src WHERE v=new.v+1;END");
        Run(true);
        fixture.Both("DROP TRIGGER capture");
        Run(false);
        fixture.Both("DROP VIEW input;CREATE VIEW input AS SELECT * FROM dst");
        Run(true);
        fixture.Both("DROP VIEW input;CREATE VIEW input AS SELECT * FROM src");
        Run(false);
        fixture.Db.SetUpdateHook(null);

        void Run(bool buffered)
        {
            fixture.Both("SAVEPOINT s"); writes = 0; observed.Clear();
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done), fixture.Db.LastError?.Message);
            Execute(fixture.Native, sql);
            Assert.That(writes, Is.EqualTo(3));
            Assert.That(observed, Is.EqualTo(buffered ? new[] { 0, 0, 0 } : new[] { 0, 1, 2 }));
            fixture.Check("SELECT rowid,v FROM dst ORDER BY rowid");
            fixture.Check("SELECT rowid,v FROM src ORDER BY rowid");
            fixture.Both("ROLLBACK TO s;RELEASE s"); statement.Reset();
        }
    }

    [TestCase(Durability.Normal, "ABORT")]
    [TestCase(Durability.Full, "ABORT")]
    [TestCase(Durability.Normal, "FAIL")]
    [TestCase(Durability.Full, "FAIL")]
    public void StreamingConflictStopsInputAtTheNativeErrorBoundary(Durability mode, string conflict)
    {
        using var fixture = new Fixture(mode);
        fixture.Both("CREATE TABLE src(v);CREATE TABLE dst(v UNIQUE);INSERT INTO src VALUES(1),(2),(2),(3);SAVEPOINT s");
        var reads = new List<long>(); var nativeReads = new List<long>();
        using var callback = fixture.Db.RegisterScalar("observe", 1, (context, args) =>
        { reads.Add(args[0].Integer); context.SetResult(args[0]); });
        fixture.Native.CreateFunction("observe", (long value) => { nativeReads.Add(value); return value; });
        string sql = "INSERT OR " + conflict + " INTO dst SELECT observe(v) FROM src";
        using var statement = fixture.Db.Prepare(sql).Statement!;
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.ConstraintUnique));
        var error = Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(fixture.Native, sql))!;
        Assert.That(error.SqliteExtendedErrorCode, Is.EqualTo((int)ResultCode.ConstraintUnique));
        Assert.That(reads, Is.EqualTo(nativeReads));
        Assert.That(reads, Is.EqualTo(new long[] { 1, 2, 2 }), "No later input callback after the conflicting row");
        fixture.Check("SELECT v FROM dst ORDER BY v");
        fixture.Check("SELECT changes(),total_changes(),last_insert_rowid()");
        fixture.Both("ROLLBACK TO s;RELEASE s;DELETE FROM src WHERE rowid=3");
        statement.Reset(); reads.Clear(); nativeReads.Clear();
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done), fixture.Db.LastError?.Message);
        Execute(fixture.Native, sql);
        fixture.Check("SELECT v FROM dst ORDER BY v");
        Assert.That(reads, Is.EqualTo(nativeReads));
        fixture.Check("PRAGMA integrity_check");
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-insert-select-" + Guid.NewGuid().ToString("N"));
        internal Database Db { get; }
        internal NativeConnection Native { get; }

        internal Fixture(Durability mode, long budget = 2 * 1024 * 1024)
        {
            Oracle.Load(); Directory.CreateDirectory(_folder);
            Db = Database.Open(Path.Combine(_folder, "managed.db"), new() { QueryMemoryBytes = budget, Storage = new() { Durability = mode } });
            Native = new("Data Source=" + Path.Combine(_folder, "native.db") + ";Pooling=False"); Native.Open();
            Execute(Native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (mode == Durability.Full ? "FULL" : "NORMAL"));
        }

        internal void Both(string sql) { Execute(Native, sql); Db.Execute(sql); }
        internal void Check(string sql) => Compare.Rows(Query(Native, sql), Db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        public void Dispose() { Db.Dispose(); Native.Dispose(); Directory.Delete(_folder, true); }
    }
}
