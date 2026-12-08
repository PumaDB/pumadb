using System.Text.Json;
using System.Diagnostics;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using SQLitePCL;

namespace PumaDB.SqliteParityTests;

// These host fixtures call the real platform VFS in both engines. They do not
// reuse the macOS Tcl executable or model Windows/Linux behavior in MemoryVfs.
internal sealed class M19HostDatabase : IDisposable
{
    private readonly Database? _managed;
    private readonly sqlite3? _native;

    internal M19HostDatabase(string engine, string path, Durability mode, bool uri = false,
        bool noFollow = false, string? nativeVfs = null, bool wal = true, int pageSize = 1024)
    {
        Oracle.Load();
        if (engine == "puma")
        {
            Assert.That(nativeVfs, Is.Null, "A native optional VFS is not a managed capability");
            _managed = Database.Open(path, new() { Uri = uri, Storage = new()
                { PageSize = pageSize, Durability = mode, AutoCheckpointPages = 0, NoFollowLinks = noFollow } });
        }
        else
        {
            Assert.That(engine, Is.EqualTo("native"));
            int code = raw.sqlite3_open_v2(path, out var handle, 2 | 4 | (uri ? 64 : 0) | (noFollow ? 0x01000000 : 0), nativeVfs);
            if (code != 0)
            {
                string message = raw.sqlite3_errmsg(handle).utf8_to_string();
                raw.sqlite3_close(handle);
                throw new EngineException((ResultCode)code, message);
            }
            _native = handle;
            raw.sqlite3_extended_result_codes(handle, 1);
        }
        try
        {
            Exec($"PRAGMA page_size={pageSize}; PRAGMA synchronous={(int)mode}; PRAGMA mmap_size=0");
            if (wal)
            {
                Assert.That(Query("PRAGMA journal_mode=WAL"), Is.EqualTo(new[] { "wal" }));
                Exec("PRAGMA wal_autocheckpoint=0");
            }
        }
        catch { Dispose(); throw; }
    }

    internal int TryExec(string sql) => _managed is not null ? (int)_managed.TryExecute(sql) : raw.sqlite3_exec(_native!, sql);

    internal void Exec(string sql) => Assert.That(TryExec(sql), Is.Zero, sql);

    internal void SetDeadline(TimeSpan limit)
    {
        var elapsed = Stopwatch.StartNew();
        if (_managed is not null) _managed.SetProgressHandler(1000, () => elapsed.Elapsed > limit);
        else raw.sqlite3_progress_handler(_native!, 1000, _ => elapsed.Elapsed > limit ? 1 : 0, null);
    }

    internal int TryQuery(string sql, out List<string> values)
    {
        values = [];
        if (_managed is not null)
        {
            try { values.AddRange(_managed.Query(sql).SelectMany(r => r.Select(v => v.GetText()))); return 0; }
            catch (EngineException error) { return (int)error.Code; }
        }
        int code = raw.sqlite3_prepare_v2(_native!, sql, out var statement);
        if (statement is null) return code;
        try
        {
            if (code != 0) return code;
            while ((code = raw.sqlite3_step(statement)) == 100)
                for (int i = 0; i < raw.sqlite3_column_count(statement); i++)
                    values.Add(raw.sqlite3_column_text(statement, i).utf8_to_string() ?? "");
            return code == 101 ? 0 : code;
        }
        finally { raw.sqlite3_finalize(statement); }
    }

    internal string[] Query(string sql)
    {
        Assert.That(TryQuery(sql, out var values), Is.Zero, sql);
        return values.ToArray();
    }

    public void Dispose()
    {
        _managed?.Dispose();
        if (_native is not null) Assert.That(raw.sqlite3_close(_native), Is.Zero, "No native statement may outlive its owner");
    }

    internal static void Original(string name)
    {
        string path = "test/" + name + ".test";
        string source = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", path));
        using var selection = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-selection.json")));
        Assert.That(M19OriginalSchedule.Hash(source), Is.EqualTo(selection.RootElement.GetProperty("files")
            .EnumerateArray().Single(r => r.GetProperty("path").GetString() == path).GetProperty("sourceSha256").GetString()));
    }

    internal static string DirectoryFor(string name)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-m19-" + name + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    internal static byte[] ReadLive(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        byte[] data = new byte[checked((int)file.Length)];
        file.ReadExactly(data);
        return data;
    }
}
