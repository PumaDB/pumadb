using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private uint _storagePendingByte = DatabaseConstants.PendingByte;
    private uint _storageRandomState = 1;
    private readonly Dictionary<string, IVfsFile> _storageShmLocks = [];

    private void StorageShmLock(JsonElement request)
    {
        string name = request.GetProperty("db").GetString()!;
        int slot = request.GetProperty("slot").GetInt32(), count = request.GetProperty("count").GetInt32();
        if (slot is < 0 or > 7 || count < 1 || slot + count > 8)
            throw new InvalidDataException("Invalid wal-index lock range");
        if (!_storageShmLocks.TryGetValue(name, out var file))
        {
            string path = _databases[name].GetDatabases().Single(db => db.Schema == "main").Filename;
            // vfs_shmlock tests raw VFS lock owners after SQL read locks end.
            // Each fixture owner has its own actual OS-backed SHM file handle.
            file = (_databases[name].Options.Vfs ?? PlatformVfs.Default).Open(path + "-shm", false, false);
            _storageShmLocks.Add(name, file);
        }
        int result = 0;
        if (request.GetProperty("unlock").GetBoolean()) file.Unlock(120 + slot, count);
        else if (!file.TryLock(120 + slot, count, request.GetProperty("exclusive").GetBoolean())) result = 5;
        Send(new { kind = "result", code = 0, value = result });
    }

    private void RegisterStorageRandomString(JsonElement request)
    {
        if (request.TryGetProperty("seed", out var seed))
            _storageRandomState = seed.GetUInt32();
        string database = request.GetProperty("db").GetString()!;
        var key = (database, "randstr", 2);
        _callbacks.TryGetValue(key, out var previous);
        _callbacks[key] = _databases[database].RegisterScalar("randstr", 2, (context, arguments) =>
        {
            int minimum = (int)Math.Clamp(arguments[0].ToInteger(), 0, 999);
            int maximum = (int)Math.Clamp(arguments[1].ToInteger(), minimum, 999);
            int length = minimum;
            if (maximum > minimum) length += (int)((NextWord() & 0x7fffffff) % (maximum + 1 - minimum));
            // Same LCG, alphabet and bounds as runner.tcl. Crash children
            // may supply a recorded independent seed so they do not replay
            // the parent's primary-key population. The
            // stream belongs to this fixture process, so reopening db does
            // not reset it. Avoid per-character Tcl/IPC work in fault prep.
            const string alphabet = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.-!,:*^+=_|?/<> ";
            context.SetText(string.Create(length, this, static (chars, worker) =>
            {
                foreach (ref char character in chars)
                    character = alphabet[(int)((worker.NextWord() >> 24) % alphabet.Length)];
            }));
        });
        previous?.Dispose();
        Send(new { kind = "result", code = 0, seed = _storageRandomState });
    }

    private uint NextWord() => _storageRandomState = unchecked(1664525 * _storageRandomState + 1013904223);

    private void RegisterStorageErrorAggregate(JsonElement request)
    {
        string name = request.GetProperty("db").GetString()!;
        _callbacks[(name, "test_agg_errmsg16", 0)] = _databases[name].RegisterAggregate(
            "test_agg_errmsg16", 0, () => new ErrorTextAggregate());
        Send(new { kind = "result", code = 0 });
    }

    private sealed class ErrorTextAggregate : AggregateFunction
    {
        public override void Step(FunctionContext context, ReadOnlySpan<SqlValue> arguments) { }
        public override void Finish(FunctionContext context)
        {
            // test_func.c reads the owning connection's actual error and
            // returns an owned UTF-16 result. Native allocator counts do not
            // represent managed resources and are not fabricated here.
            byte[] state = new byte[2048];
            string error = context.Database.LastError?.Message ?? "not an error";
            context.SetText(System.Text.Encoding.Unicode.GetBytes(error), TextEncoding.Utf16LittleEndian);
            GC.KeepAlive(state);
        }
    }

    private void StoragePendingByte(JsonElement request)
    {
        uint value = request.GetProperty("value").GetUInt32();
        if (value is not (0x10000 or 210944 or 0x1000000 or 0x10000000 or DatabaseConstants.PendingByte))
            throw new InvalidDataException("Unreviewed storage reserved-page position");
        uint previous = _storagePendingByte;
        _storagePendingByte = value;
        Send(new { kind = "result", code = 0, value = previous });
    }

    private void StorageVarintFixture(JsonElement request)
    {
        // test3.c:btree_varint_test. Keep all 5,000 values per source case
        // and its twenty reads per write, including unsigned wraparound.
        ulong value = (ulong)request.GetProperty("start").GetUInt32()
            * request.GetProperty("multiplier").GetUInt32();
        int count = checked((int)request.GetProperty("count").GetUInt32());
        uint increment = request.GetProperty("increment").GetUInt32();
        Span<byte> buffer = stackalloc byte[100];
        for (int i = 0; i < count; i++)
        {
            int written = SqliteVarint.Write(buffer, value);
            if (written is < 1 or > 9) throw new InvalidDataException("Invalid varint length");
            for (int read = 0; read < 20; read++)
            {
                ulong actual = SqliteVarint.Read(buffer, out int consumed);
                if (actual != value || consumed != written)
                    throw new InvalidDataException($"Varint roundtrip failed for {value:x16}");
            }
            if (value <= uint.MaxValue)
            {
                // PumaDB has one bounded decoder; its checked narrowing is
                // the managed equivalent of native getVarint32's result.
                uint actual = checked((uint)SqliteVarint.Read(buffer, out int consumed));
                if (actual != value || consumed != written)
                    throw new InvalidDataException("32-bit varint roundtrip failed");
            }
            value = unchecked(value + increment);
        }
        Send(new { kind = "result", code = 0 });
    }
}
