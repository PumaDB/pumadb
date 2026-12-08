using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.SqliteParity;
using PumaDB.Storage;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19Storage")]
internal sealed class M19RecoveryTimeoutTests
{
    private static string Source()
    {
        const string path = "test/walsetlk_recover.test";
        string source = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", path));
        using var selection = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-selection.json")));
        Assert.That(M19OriginalSchedule.Hash(source), Is.EqualTo(selection.RootElement.GetProperty("files")
            .EnumerateArray().Single(row => row.GetProperty("path").GetString() == path).GetProperty("sourceSha256").GetString()));
        return source;
    }

    [Test]
    public void NativeOriginalRecoveryTimeoutRetainsEveryTimingAndSleepAssertion()
    {
        var rows = M19OriginalSchedule.Assertions(M19TclAdapterTests.Run(Source(), "native",
            sourceFileName: "walsetlk_recover.test", nativeProfile: "sqlite-default", retainSqlTrace: false));
        Assert.That(rows.Count, Is.EqualTo(5));
        Assert.That(rows.Keys.Where(k => !k.Item1.StartsWith("walsetlk_recover-1.3.", StringComparison.Ordinal)),
            Is.EquivalentTo(new[] { ("walsetlk_recover-1.0", 1), ("walsetlk_recover-1.2", 1),
                ("walsetlk_recover-1.4", 1), ("walsetlk_recover-1.5.2", 1) }));
        Assert.That(rows.Keys.Count(k => Regex.IsMatch(k.Item1, @"^walsetlk_recover-1\.3\.\([0-9]+\)$")), Is.EqualTo(1));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void AcknowledgedRecoveryReaderRetainsLockAcrossHalfSecondBusyTimeout(Durability mode)
    {
        string original = Source();
        string setup = Regex.Match(original, @"do_execsql_test 1\.0 \{(.*?)\} \{wal\}", RegexOptions.Singleline).Groups[1].Value;
        Assert.That(setup, Does.Contain("INSERT INTO t1 VALUES(5, 6)"));
        string root = Path.Combine(Oracle.Root, "artifacts/m19-storage/recovery-timeout", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string path = Path.Combine(root, "test.db");
        using (var seed = new SqlActor(path, "puma"))
        {
            seed.Success($"PRAGMA synchronous={mode}");
            seed.Success(setup);
        }
        Assert.That(new FileInfo(path + "-wal").Length, Is.GreaterThan(32));
        File.Delete(path + "-shm");
        string worker = Path.Combine(TestContext.CurrentContext.TestDirectory, "worker/PumaDB.SqliteParityWorker.dll");
        if (!File.Exists(worker)) worker = Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/Worker/bin/Release/net10.0/PumaDB.SqliteParityWorker.dll");
        var start = new ProcessStartInfo("dotnet") { RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string arg in new[] { worker, "recovery-hold", path, mode.ToString() }) start.ArgumentList.Add(arg);
        start.Environment["DOTNET_GCHeapHardLimit"] = "10000000";
        using var child = Process.Start(start)!;
        var errors = child.StandardError.ReadToEndAsync();
        try
        {
            string? line = child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20)).GetAwaiter().GetResult();
            Assert.That(line, Is.Not.Null, "Recovery child did not reach its first WAL read");
            using var held = JsonDocument.Parse(line!);
            Assert.That(held.RootElement.GetProperty("kind").GetString(), Is.EqualTo("held"));
            Assert.That(held.RootElement.GetProperty("pid").GetInt32(), Is.EqualTo(child.Id));
            using (var shm = PlatformVfs.Default.Open(path + "-shm", create: false))
                Assert.That(shm.QueryExternalLock(122, 1) ?? shm.QueryLock(122, 1), Is.EqualTo(VfsLockKind.Exclusive));
            var timer = Stopwatch.StartNew();
            List<int> attempts = [];
            var opened = Database.TryOpen(path, new() { Storage = new() { Durability = mode, BusyHandler = attempt =>
            {
                attempts.Add(attempt);
                if (timer.ElapsedMilliseconds >= 500) return false;
                Thread.Sleep(5);
                return true;
            } } });
            opened.Database?.Dispose();
            timer.Stop();
            Assert.That(opened.Code, Is.EqualTo(ResultCode.BusyRecovery));
            Assert.That(opened.Error?.Message, Is.EqualTo("database is locked"));
            Assert.That(timer.Elapsed.TotalMilliseconds, Is.GreaterThan(400).And.LessThan(2000));
            Assert.That(attempts, Is.EqualTo(Enumerable.Range(0, attempts.Count)));
            Assert.That(attempts.Count, Is.GreaterThan(1));
            using (var shm = PlatformVfs.Default.Open(path + "-shm", create: false))
                Assert.That(shm.QueryExternalLock(122, 1) ?? shm.QueryLock(122, 1), Is.EqualTo(VfsLockKind.Exclusive));
            child.StandardInput.WriteLine("release"); child.StandardInput.Flush();
            string? completed = child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20)).GetAwaiter().GetResult();
            using var done = JsonDocument.Parse(completed!);
            Assert.That(done.RootElement.GetProperty("kind").GetString(), Is.EqualTo("complete"));
            Assert.That(done.RootElement.GetProperty("rows").EnumerateArray().Select(r => r.GetInt32()),
                Is.EqualTo(new[] { 1, 2, 3, 4, 5, 6 }));
            Assert.That(child.WaitForExit(5000), Is.True);
            Assert.That(child.ExitCode, Is.Zero, errors.GetAwaiter().GetResult());
            using (var db = Database.Open(path))
            {
                Assert.That(db.Query("SELECT * FROM t1").SelectMany(r => r).Select(v => v.Integer),
                    Is.EqualTo(new long[] { 1, 2, 3, 4, 5, 6 }));
                Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
            }
            using (var native = new SqlActor(path, "native"))
            {
                Assert.That(native.Success("SELECT * FROM t1").SelectMany(r => r).Select(v => v.ToValue()),
                    Is.EqualTo(new object[] { 1L, 2L, 3L, 4L, 5L, 6L }));
                native.CloseGracefully();
            }
            File.WriteAllText(Path.Combine(root, "receipt.json"), JsonSerializer.Serialize(new
                { mode, pid = child.Id, milliseconds = timer.Elapsed.TotalMilliseconds, attempts,
                    sourceSha256 = M19OriginalSchedule.Hash(original), held = held.RootElement, complete = done.RootElement }));
        }
        finally { if (!child.HasExited) { child.Kill(true); child.WaitForExit(); } }
    }
}
