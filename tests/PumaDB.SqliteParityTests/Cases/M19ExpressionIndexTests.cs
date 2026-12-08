extern alias Native;

using System.Buffers.Binary;
using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ExpressionIndexTests
{
    // expridx2.test, 1.0..1.7. Original SQL and native CACHE_WRITE goldens;
    // managed work is checked through actual WAL index-page publication.
    private const string Setup = """
        PRAGMA journal_mode=wal;
        CREATE TABLE t1(a INTEGER PRIMARY KEY,b TEXT);
        INSERT INTO t1 VALUES(1,'{a: 10, b: 20, c: 30}');
        INSERT INTO t1 VALUES(2,'{a: 11, b: 21, c: 31}');
        INSERT INTO t1 VALUES(3,'{a: 12, b: 22, c: 32}');
        INSERT INTO t1 VALUES(4,'{a: 13, b: 23, c: 33}');
        CREATE INDEX t1a ON t1((b->>'a'));
        CREATE INDEX t1b ON t1((b->>'b'));
        CREATE INDEX t1c ON t1((b->>'c'));
        CREATE TABLE t2(a INTEGER PRIMARY KEY,b,c);
        CREATE INDEX t2b ON t2(b);
        INSERT INTO t2 VALUES(1,1,1);
        INSERT INTO t2 VALUES(2,2,2);
        INSERT INTO t2 VALUES(3,3,3);
        INSERT INTO t2 VALUES(4,4,4);
        """;
    private static readonly (string Sql, int NativeWrites, string[] ChangedIndexes)[] Steps =
    [
        ("", 0, []),
        ("UPDATE t1 SET b=json_set(b,'$.a',b->>'a'+1)", 2, ["t1a"]),
        ("UPDATE t1 SET b=json_set(json_set(b,'$.a',b->>'a'+1),'$.b',b->>'b'+1)", 3, ["t1a", "t1b"]),
        ("UPDATE t1 SET b='{a:1, b:2, c:3}' WHERE rowid=1", 4, ["t1a", "t1b", "t1c"]),
        ("PRAGMA integrity_check", 0, []),
        ("UPDATE t2 SET b=b+1,c=c+1", 2, ["t2b"]),
        ("UPDATE t2 SET b=b,c=c+1", 2, []),
        ("UPDATE t2 SET c=c+1", 1, [])
    ];

    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray()
            .Single(f => f.GetProperty("path").GetString() == "test/expridx2.test");
        foreach (var assertion in source.GetProperty("cases").EnumerateArray())
        foreach (var parameters in assertion.GetProperty("parameters").EnumerateArray())
        {
            int step = parameters.GetProperty("through").GetInt32();
            var durability = Enum.Parse<Durability>(parameters.GetProperty("durability").GetString()!);
            if (assertion.GetProperty("nativeCacheWrites") is { ValueKind: JsonValueKind.Number } writes &&
                writes.GetInt32() != Steps[step].NativeWrites)
                throw new InvalidDataException("Original expridx2 CACHE_WRITE golden drift");
            yield return new TestCaseData(step, durability).SetName(parameters.GetProperty("managedTest").GetString()!);
        }
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalUpdatePreservesRowsAndUnchangedIndexPages(int through, Durability durability)
    {
        Oracle.Load();
        string directory = Path.Combine(Oracle.Root, "artifacts/m19-implementation/expridx2", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "puma.db");
            using var db = Database.Open(path, new() { Storage = new() { Durability = durability, AutoCheckpointPages = 0 } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(directory, "native.db") + ";Pooling=False");
            native.Open();
            Execute(native, "PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL") + ";PRAGMA wal_autocheckpoint=0");
            db.Execute(Setup); Execute(native, Setup);
            Assert.That(db.Query("PRAGMA journal_mode")[0][0].GetText(), Is.EqualTo("wal"));
            Compare.Rows([[Cell.From("wal")]], Query(native, "PRAGMA journal_mode"), "ordered");
            var roots = db.Query("SELECT name,rootpage FROM sqlite_schema WHERE type='index'")
                .ToDictionary(r => r[0].GetText(), r => (uint)r[1].Integer, StringComparer.Ordinal);
            for (int step = 1; step <= through; step++)
            {
                var item = Steps[step];
                Assert.That(db.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
                Assert.That(SQLitePCL.raw.sqlite3_db_status(native.Handle!, 9, out _, out _, 1), Is.Zero);
                db.Execute(item.Sql); Execute(native, item.Sql);
                Assert.That(SQLitePCL.raw.sqlite3_db_status(native.Handle!, 9, out int writes, out _, 0), Is.Zero);
                Assert.That(writes, Is.EqualTo(item.NativeWrites), $"Original native expridx2-1.{step} CACHE_WRITE golden");
                var written = PublishedPages(path + "-wal");
                foreach (var (name, root) in roots)
                    Assert.That(written.Contains(root), Is.EqualTo(item.ChangedIndexes.Contains(name)),
                        $"expridx2-1.{step}: only changed index keys publish {name} pages");
                Assert.That(db.Changes, Is.EqualTo(Query(native, "SELECT changes()")[0][0].ToValue()));
            }
            foreach (string sql in new[] { "SELECT * FROM t1 ORDER BY a", "SELECT * FROM t2 ORDER BY a", "PRAGMA integrity_check" })
                Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            Compare.Rows([[Cell.From("ok")]], db.Query("PRAGMA integrity_check").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        }
        finally { Directory.Delete(directory, true); }
    }

    internal static HashSet<uint> PublishedPages(string path)
    {
        if (!File.Exists(path)) return [];
        byte[] wal = M19HostDatabase.ReadLive(path);
        if (wal.Length == 0) return [];
        Assert.That(wal.Length, Is.GreaterThanOrEqualTo(32));
        int pageSize = checked((int)BinaryPrimitives.ReadUInt32BigEndian(wal.AsSpan(8)));
        var pages = new HashSet<uint>();
        for (int at = 32; at + 24 + pageSize <= wal.Length; at += 24 + pageSize)
        {
            uint page = BinaryPrimitives.ReadUInt32BigEndian(wal.AsSpan(at));
            if (page == 0) break;
            Assert.That(wal.AsSpan(at + 8, 8).SequenceEqual(wal.AsSpan(16, 8)), Is.True, "Current WAL generation");
            pages.Add(page);
        }
        return pages;
    }

    private static Cell CellValue(SqlValue value) => value.Type switch
    {
        StorageClass.Null => Cell.From(null), StorageClass.Integer => Cell.From(value.Integer),
        StorageClass.Real => Cell.From(value.Real), StorageClass.Blob => Cell.From(value.Bytes.ToArray()),
        _ => Cell.From(value.GetText())
    };
    private static void Execute(NativeConnection db, string sql)
    { using var command = db.CreateCommand(); command.CommandText = sql; command.ExecuteNonQuery(); }
    private static Cell[][] Query(NativeConnection db, string sql)
    {
        using var command = db.CreateCommand(); command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var rows = new List<Cell[]>();
        while (reader.Read()) rows.Add(Enumerable.Range(0, reader.FieldCount).Select(i => Cell.From(reader.GetValue(i))).ToArray());
        return rows.ToArray();
    }
}
