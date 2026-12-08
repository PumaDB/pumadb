namespace PumaDB.Tests.Native;

public static class Fixtures
{
    public const uint Seed = 0x504D4442;
    public const string Version = "typed-v1";

    public static byte[] Bytes(int count, uint seed = Seed)
    {
        var result = new byte[count];
        for (int i = 0; i < count; i++)
        {
            seed ^= seed << 13;
            seed ^= seed >> 17;
            seed ^= seed << 5;
            result[i] = (byte)seed;
        }
        return result;
    }

    public static void CreateDatabase(string path, int rows = 128, string sync = "FULL")
    {
        if (sync is not ("FULL" or "NORMAL")) throw new ArgumentOutOfRangeException(nameof(sync));
        using var db = new NativeDatabase(path);
        db.Execute($"PRAGMA page_size=4096; PRAGMA journal_mode=WAL; PRAGMA synchronous={sync}; PRAGMA wal_autocheckpoint=0; CREATE TABLE fixture(id INTEGER PRIMARY KEY, value TEXT NOT NULL, data BLOB NOT NULL) STRICT; BEGIN IMMEDIATE;");
        for (int i = 0; i < rows; i++)
        {
            var result = db.Query("INSERT INTO fixture VALUES(?1,?2,?3)", NativeValue.From(i + 1L), NativeValue.From($"row-{i:D6}-λ"), NativeValue.From(Bytes(32, Seed + (uint)i)));
            if (result.ResultCode != 0) throw new InvalidOperationException(result.Error);
        }
        db.Execute("COMMIT; PRAGMA wal_checkpoint(TRUNCATE);");
    }

    public static byte[] Flip(byte[] source, int offset, byte mask = 0x80)
    {
        byte[] clone = (byte[])source.Clone();
        clone[offset] ^= mask;
        return clone;
    }
}
