using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Api;
namespace PumaDB.SqliteParity;
public static class Oracle
{
    public static string Root
    {
        get
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "PumaDB.slnx"))) return dir.FullName;
            throw new InvalidOperationException("Repository not found");
        }
    }
    private static bool _loaded;
    public static string BinarySha256 { get; private set; } = "";
    public static void Load(bool fts4 = false)
    {
        if (_loaded) return;
        string path = Path.Combine(Root, "artifacts/native/enabled", OperatingSystem.IsWindows() ? "sqlite3.dll" : OperatingSystem.IsLinux() ? "libsqlite3.so" : "libsqlite3.dylib");
        if (!File.Exists(path)) throw new FileNotFoundException("Run python3 tools/native/build.py before parity tests", path);
        NativeLibrary.SetDllImportResolver(typeof(SQLitePCL.SQLite3Provider_e_sqlite3).Assembly,
            (name, _, _) => name == "e_sqlite3" ? NativeLibrary.Load(path) : 0);
        SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_e_sqlite3());
        if (SQLitePCL.raw.sqlite3_libversion().utf8_to_string() != EngineInfo.SqliteVersion ||
            SQLitePCL.raw.sqlite3_sourceid().utf8_to_string() != EngineInfo.SqliteSourceId)
            throw new InvalidDataException("The native oracle does not match PumaDB's pinned SQLite source");
        BinarySha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
        _loaded = true;
    }
}
