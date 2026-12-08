using System.Diagnostics;
using NUnit.Framework;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.AsyncTests;

[TestFixture, NonParallelizable]
public sealed class AsyncCrashTests
{
    [TestCase(Durability.Normal, "commit-published")]
    [TestCase(Durability.Full, "commit-published")]
    [TestCase(Durability.Full, "commit-synced")]
    [TestCase(Durability.Normal, "checkpoint-page-written")]
    [TestCase(Durability.Full, "checkpoint-page-written")]
    public async Task TerminatedAsyncWorkerLeavesNativeReadableWholeTransactions(Durability durability, string boundary)
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-async-crash-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "crash.db");
        try
        {
            using (var native = new NativeDatabase(path))
                native.Execute("PRAGMA page_size=512; PRAGMA journal_mode=WAL; CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB); " +
                    "INSERT INTO t VALUES(1,zeroblob(32768)); PRAGMA wal_checkpoint(TRUNCATE)");
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (root is not null && !File.Exists(Path.Combine(root.FullName, "PumaDB.slnx"))) root = root.Parent;
            Assert.That(root, Is.Not.Null);
#if DEBUG
            const string configuration = "Debug";
#else
            const string configuration = "Release";
#endif
            string worker = Path.Combine(root!.FullName, "tests/PumaDB.AsyncTests/Worker/bin", configuration, "net10.0/PumaDB.AsyncWorker.dll");
            Assert.That(File.Exists(worker), Is.True, "Build the async worker in " + configuration);
            var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (string argument in new[] { worker, path, durability.ToString(), boundary }) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            var error = process.StandardError.ReadToEndAsync();
            try
            {
                string? ready = await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15));
                Assert.That(ready, Is.EqualTo("READY " + boundary), process.HasExited ? await error : "worker boundary");
            }
            finally
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            }
            using var recovered = new NativeDatabase(path);
            Assert.That(recovered.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
            long count = recovered.Query("SELECT count(*) FROM t").Rows[0][0].Integer;
            Assert.That(count, boundary == "commit-synced" ? Is.InRange(1, 2) : Is.EqualTo(2));
            Assert.That(recovered.Query("SELECT count(*) FROM t WHERE length(b)!=32768").Rows[0][0].Integer, Is.Zero);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }
}
