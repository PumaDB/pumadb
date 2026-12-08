using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.SqliteParity;

// Exhaust descriptors only in this dedicated child. The controller's pipes,
// runtime and native reference must retain their own resource limits.
internal static class Misc7OpenExhaustion
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Limit { internal ulong Soft, Hard; }

    [DllImport("libSystem.B.dylib", SetLastError = true)]
    private static extern int getrlimit(int resource, out Limit limit);
    [DllImport("libSystem.B.dylib", SetLastError = true)]
    private static extern int setrlimit(int resource, ref Limit limit);
    [DllImport("libSystem.B.dylib", SetLastError = true)]
    private static extern int open(string path, int flags);
    [DllImport("libSystem.B.dylib", SetLastError = true)]
    private static extern int close(int descriptor);

    [DllImport("libc", EntryPoint = "getrlimit", SetLastError = true)]
    private static extern int LinuxGetLimit(int resource, out Limit limit);
    [DllImport("libc", EntryPoint = "setrlimit", SetLastError = true)]
    private static extern int LinuxSetLimit(int resource, ref Limit limit);
    [DllImport("libc", EntryPoint = "open", SetLastError = true)]
    private static extern int LinuxOpen(string path, int flags);
    [DllImport("libc", EntryPoint = "close", SetLastError = true)]
    private static extern int LinuxClose(int descriptor);

    private static int GetLimit(out Limit limit) => OperatingSystem.IsLinux() ? LinuxGetLimit(7, out limit) : getrlimit(8, out limit);
    private static int SetLimit(ref Limit limit) => OperatingSystem.IsLinux() ? LinuxSetLimit(7, ref limit) : setrlimit(8, ref limit);
    private static int OpenDescriptor(string path) => OperatingSystem.IsLinux() ? LinuxOpen(path, 0) : open(path, 0);
    private static int CloseDescriptor(int descriptor) => OperatingSystem.IsLinux() ? LinuxClose(descriptor) : close(descriptor);

    internal static void Run(string folder, string mode, string sqlHex)
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("The descriptor owner requires POSIX RLIMIT_NOFILE.");
        string path = Path.Combine(Path.GetFullPath(folder), "test.db");
        string sql = Encoding.UTF8.GetString(Convert.FromHexString(sqlHex));
        if (sql.Length > 4096 || !File.Exists(path)) throw new InvalidDataException("Invalid descriptor workload");
        var vfs = new TclWorker.FtsFaultVfs(PlatformVfs.Default);
        var options = new DatabaseOptions { Vfs = vfs, Storage = new()
            { Durability = Enum.Parse<Durability>(mode), PageSize = 1024, TestPendingByte = 65536 } };
        // Resolve the exact SQL/runtime paths before the OS boundary. This
        // independent warmup image never substitutes for the original fixture.
        string warmPath = Path.Combine(folder, "m19-descriptor-warm.db");
        using (var warm = Database.Open(warmPath, options))
        {
            warm.Execute("CREATE TABLE abc(a PRIMARY KEY,b,c)");
            warm.Execute(sql);
        }
        foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(warmPath + suffix);
        if (GetLimit(out var original) != 0) throw new InvalidDataException("Cannot read descriptor limit");
        var bounded = new Limit { Soft = Math.Min(original.Soft, 256), Hard = original.Hard };
        var held = new List<int>(256);
        var attempts = new List<object>(256);
        int exhaustedError = 0, released = 0;
        bool success = false;
        if (SetLimit(ref bounded) != 0) throw new InvalidDataException("Cannot bound descriptor limit");
        try
        {
            for (int i = 0; i <= 256; i++)
            {
                int fd = OpenDescriptor(path);
                if (fd < 0) { exhaustedError = Marshal.GetLastPInvokeError(); break; }
                held.Add(fd);
            }
            if (exhaustedError != 24 || held.Count == 0) throw new InvalidDataException("The child did not reach actual EMFILE");
            for (int position = 1; position <= held.Count + 1; position++)
            {
                ResultCode code;
                int nativeError;
                string? message;
                string stage = "open";
                var opened = Database.TryOpen(path, options);
                code = opened.Code; nativeError = opened.Error?.NativeError ?? 0; message = opened.Error?.Message;
                if (opened.Database is { } database)
                {
                    stage = "sql";
                    using (database)
                    {
                        try { database.Execute(sql); code = ResultCode.Ok; nativeError = 0; message = null; }
                        catch (EngineException failure)
                        { code = failure.Code; nativeError = database.LastError?.NativeError ?? 0; message = failure.Message; }
                    }
                }
                attempts.Add(new { position, released, stage, code = (int)code, nativeError, message, openFiles = vfs.OpenFiles });
                if (vfs.OpenFiles != 0) throw new InvalidDataException("Descriptor attempt leaked an owned file");
                if (code == ResultCode.Ok) { success = true; break; }
                bool deniedOpen = code == ResultCode.CannotOpen && message == "unable to open database file";
                // SQLite ignores directory-open failure. PumaDB's documented
                // durability contract reports it; accept only that exact
                // error, with real EMFILE, during open or the original SQL.
                // A failed SQL attempt disposes its complete transaction
                // before the next retry; final rows verify no partial write.
                bool deniedDirectorySync = code == ResultCode.IoErrorDirectoryFsync && message == "disk I/O error";
                if ((!deniedOpen && !deniedDirectorySync) || nativeError != 24)
                    throw new InvalidDataException($"Unexpected descriptor failure at {stage}/{position}: {code}/{nativeError}/{message}");
                if (released == held.Count) break;
                if (CloseDescriptor(held[released++]) != 0) throw new InvalidDataException("Descriptor release failed");
            }
        }
        finally
        {
            foreach (int fd in held.Skip(released)) CloseDescriptor(fd);
            if (SetLimit(ref original) != 0) throw new InvalidDataException("Descriptor limit restoration failed");
        }
        if (!success || attempts.Count < 2) throw new InvalidDataException("Descriptor schedule lacks failure or terminal success");
        using var reopened = Database.Open(path, options);
        var contents = reopened.Query("SELECT a,b,c FROM abc ORDER BY a").SelectMany(r => r.Select(v => v.Integer)).ToArray();
        if (!contents.SequenceEqual(new long[] { 1,2,3,2,3,4,3,2,3,4,3,4 }) ||
            reopened.Query("PRAGMA integrity_check")[0][0].GetText() != "ok")
            throw new InvalidDataException("Descriptor recovery lost original complete rows");
        reopened.Dispose();
        Console.WriteLine(JsonSerializer.Serialize(new { pid = Environment.ProcessId, limit = bounded.Soft,
            held = held.Count, exhaustedError, attempts, sqlHex, contents, integrity = "ok", openFiles = vfs.OpenFiles }));
    }
}
