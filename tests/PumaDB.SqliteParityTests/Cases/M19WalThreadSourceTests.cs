using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParity.WalThreadSource;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteStress"), Category("M19StorageWalThreadSource")]
internal sealed class M19WalThreadSourceTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (string engine in new[] { "native", "puma" })
        foreach (string mode in new[] { "Normal", "Full" })
        foreach (int stage in Enumerable.Range(1, 5))
        foreach (bool processes in stage is 1 or 2 or 4 ? new[] { false, true } : new[] { false })
            yield return new TestCaseData(engine, mode, stage, processes)
                .SetName($"M19WalThreadSource[{stage}:{(processes ? "processes" : "threads")}:{engine}:{mode}]");
    }

    [Test]
    public void CompleteUnchangedNativeWalThreadSourceRetainsAllOriginalRoles()
    {
        string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/walthread.test"));
        var rows = M19TclAdapterTests.Run(original, "native", sourceFileName: "walthread.test",
            nativeProfile: "sqlite-default", timeoutSeconds: 600, retainSqlTrace: false);
        var names = M19OriginalSchedule.Assertions(rows).Keys.Select(k => k.Item1).ToArray();
        var expected = new List<string>();
        foreach (int stage in Enumerable.Range(1, 5))
        foreach (bool processes in stage is 1 or 2 or 4 ? new[] { false, true } : new[] { false })
        {
            string prefix = $"walthread-{stage}" + (stage is 1 or 2 or 4 ? processes ? "-processes" : "-threads" : "");
            expected.AddRange(Roles(stage).Select(r => $"{prefix}.{r.Role}.{r.Ordinal}"));
            expected.Add(prefix + ".check");
        }
        Assert.That(names, Is.EqualTo(expected));
    }

    [TestCaseSource(nameof(Cases))]
    public async Task OriginalFullPopulationsRunOnAcknowledgedIndependentOwners(string engine, string mode, int stage, bool processes)
    {
        Oracle.Load();
        string folder = Path.Combine(Oracle.Root, "artifacts/m19-storage/walthread-source", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "test.db");
        long walBytes = Setup(path, engine, mode, stage);
        var roles = Roles(stage);
        int leaderThread = Environment.CurrentManagedThreadId;
        Result[] results = processes ? await Processes(path, engine, mode, stage, roles) : await Threads(path, engine, mode, stage, roles);
        Assert.That(results.Select(r => (r.Role, r.Ordinal)), Is.EqualTo(roles));
        Assert.That(results.Select(r => r.Iterations), Is.All.Positive);
        Assert.That(results.Select(r => (r.ProcessId, r.ThreadId)).Distinct().Count(), Is.EqualTo(roles.Length));
        Assert.That(results.Select(r => r.ProcessId).Distinct().Count(), Is.EqualTo(processes ? roles.Length : 1));
        if (processes) Assert.That(results.Select(r => r.ProcessId), Has.None.EqualTo(Environment.ProcessId));
        else Assert.That(results.Select(r => r.ThreadId), Has.None.EqualTo(leaderThread));
        if (stage != 5) Assert.That(results.Select(r => r.ElapsedMs), Is.All.GreaterThanOrEqualTo(20000));
        using (var check = new Session(path, engine, mode))
        {
            check.Integrity();
            long count = check.Number("SELECT count(*) FROM t1");
            switch (stage)
            {
                case 1:
                    Assert.That(results.Where(r => r.Role == "main").Select(r => r.Reads), Is.All.Positive);
                    Assert.That(results.Where(r => r.Role == "main").Select(r => r.Writes), Is.All.Positive);
                    Assert.That(results.Single(r => r.Role == "ckpt").Checkpoints, Is.Positive);
                    Assert.That(count, Is.EqualTo(3 + 3 * results.Sum(r => r.Writes)));
                    Assert.That(check.Digest(true), Is.EqualTo(check.Scalar("SELECT x FROM t1 WHERE rowid=(SELECT max(rowid) FROM t1)")));
                    break;
                case 2:
                    Assert.That(count, Is.EqualTo(results.Sum(r => r.Writes)));
                    foreach (var result in results)
                        Assert.That(check.Number($"SELECT count(*) FROM t1 WHERE length(y)={(result.Role == "RB" ? 100 : 110) + result.Ordinal}"), Is.EqualTo(result.Writes));
                    Assert.That(results.Select(r => r.Writes), Is.All.Positive);
                    break;
                case 3:
                    Assert.That(results.Select(r => r.Writes), Is.All.Positive);
                    Assert.That(results.Sum(r => r.Checkpoints), Is.Positive);
                    Assert.That(count, Is.EqualTo(1 + results.Sum(r => r.Writes)));
                    long c = 0, s1 = 0, s2 = 0;
                    foreach (var row in check.Rows("SELECT cnt,sum1,sum2 FROM t1 ORDER BY cnt"))
                    {
                        Assert.That(row, Is.EqualTo(new object[] { c, s1, s2 }));
                        s2 += s1; s1 += c; c++;
                    }
                    break;
                case 4:
                    Assert.That(count, Is.EqualTo(9));
                    Assert.That(check.Number("SELECT count(*) FROM t1 WHERE a BETWEEN 1 AND 9 AND length(b)=300"), Is.EqualTo(9));
                    Assert.That(results.Single(r => r.Role == "r").Reads, Is.Positive);
                    Assert.That(results.Single(r => r.Role == "w").Writes, Is.GreaterThanOrEqualTo(9));
                    Assert.That(results.Single(r => r.Role == "w").Checkpoints, Is.Positive);
                    break;
                case 5:
                    Assert.That(count, Is.EqualTo(65536));
                    Assert.That(check.Number("SELECT sum(length(x)) FROM t1"), Is.EqualTo(65536L * 900));
                    Assert.That(results.Select(r => r.Reads), Is.All.EqualTo(1));
                    break;
            }
        }
        // Check the persisted image independently after every original role
        // has closed, including after multi-process recovery/open churn.
        using (var native = new Session(path, "native", mode)) native.Integrity();
        File.WriteAllText(Path.Combine(folder, "receipt.json"), JsonSerializer.Serialize(new
        {
            source = "test/walthread.test", sourceSha256 = Hash("vendor/sqlite/source/test/walthread.test"),
            ownerSha256 = Hash("tests/PumaDB.SqliteParityTests/Cases/M19WalThreadSourceTests.cs"),
            workerSha256 = Hash("tests/PumaDB.SqliteParityTests/Worker/WalThreadSource.cs"),
            engine, mode, stage, processes, durationMs = stage == 5 ? 1000 : 20000, walBytes, results,
            boundary = "Original full roles and durations; DELETE selector becomes WAL. All payloads, recurrence, checkpoint hooks, MD5 snapshots and 65536-row recovery retained."
        }, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(Oracle.Root, path))));
    private static (string Role, int Ordinal)[] Roles(int stage) => stage switch
    {
        1 => [.. Enumerable.Range(1, 10).Select(i => ("main", i)), ("ckpt", 1)],
        2 => [("RB", 1), ("RB", 2), ("WAL", 1), ("WAL", 2)],
        3 => [.. Enumerable.Range(1, 10).Select(i => ("t", i))],
        4 => [("r", 1), ("w", 1)],
        5 => [.. Enumerable.Range(1, 5).Select(i => ("T", i))],
        _ => throw new ArgumentOutOfRangeException(nameof(stage))
    };

    private static long Setup(string path, string engine, string mode, int stage)
    {
        using (var db = new Session(path, engine, mode))
        {
            switch (stage)
            {
                case 1:
                    db.Execute("CREATE TABLE t1(x PRIMARY KEY);INSERT INTO t1 VALUES(randomblob(100));INSERT INTO t1 VALUES(randomblob(100))");
                    db.Execute($"INSERT INTO t1 VALUES('{db.Digest()}')");
                    break;
                case 2: db.Execute("CREATE TABLE t1(x INTEGER PRIMARY KEY,y UNIQUE)"); break;
                case 3: db.Execute("CREATE TABLE t1(cnt PRIMARY KEY,sum1,sum2);CREATE INDEX i1 ON t1(sum1);CREATE INDEX i2 ON t1(sum2);INSERT INTO t1 VALUES(0,0,0)"); break;
                case 4: db.Execute("CREATE TABLE t1(a INTEGER PRIMARY KEY,b UNIQUE)"); break;
                case 5:
                    db.Execute("CREATE TABLE t1(x);BEGIN;INSERT INTO t1 VALUES(randomblob(900))");
                    for (int i = 0; i < 16; i++) db.Execute("INSERT INTO t1 SELECT randomblob(900) FROM t1");
                    db.Execute("COMMIT");
                    File.Copy(path, path + ".saved"); File.Copy(path + "-wal", path + ".saved-wal");
                    break;
            }
        }
        if (stage != 5) return 0;
        File.Copy(path + ".saved", path, overwrite: true);
        File.Copy(path + ".saved-wal", path + "-wal", overwrite: true);
        File.Delete(path + "-shm");
        long bytes = new FileInfo(path + "-wal").Length;
        Assert.That(bytes, Is.GreaterThanOrEqualTo(12L + (1024 + 16) * 65536));
        return bytes;
    }

    private static async Task<Result[]> Threads(string path, string engine, string mode, int stage, (string Role, int Ordinal)[] roles)
    {
        using var ready = new CountdownEvent(roles.Length);
        using var go = new ManualResetEventSlim();
        var tasks = roles.Select(role => Task.Factory.StartNew(() =>
        {
            ready.Signal();
            if (!go.Wait(TimeSpan.FromSeconds(30))) throw new TimeoutException("Missing thread start acknowledgement");
            return Work(path, engine, mode, stage, role.Role, role.Ordinal);
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
        try
        {
            Assert.That(ready.Wait(TimeSpan.FromSeconds(15)), Is.True);
            go.Set();
            return await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(230));
        }
        finally
        {
            go.Set();
            await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(230));
        }
    }

    private static async Task<Result[]> Processes(string path, string engine, string mode, int stage, (string Role, int Ordinal)[] roles)
    {
        var children = new List<(Process Process, Task<string> Errors)>();
        try
        {
            foreach (var role in roles)
            {
                var start = new ProcessStartInfo("dotnet") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
                foreach (string argument in new[] { Path.Combine(Oracle.Root, "tests/PumaDB.SqliteParityTests/Worker/bin/Release/net10.0/PumaDB.SqliteParityWorker.dll"),
                    "wal-source-role", path, engine, mode, stage.ToString(), role.Role, role.Ordinal.ToString() }) start.ArgumentList.Add(argument);
                var process = Process.Start(start)!;
                children.Add((process, process.StandardError.ReadToEndAsync()));
            }
            foreach (var (process, _) in children)
                Assert.That(await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30)), Is.EqualTo("ready"));
            foreach (var (process, _) in children) { await process.StandardInput.WriteLineAsync("go"); await process.StandardInput.FlushAsync(); }
            var answers = children.Select(async child =>
            {
                string? line = await child.Process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(230));
                await child.Process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
                Assert.That(child.Process.ExitCode, Is.Zero, await child.Errors);
                var result = JsonSerializer.Deserialize<Result>(line!)!;
                Assert.That(result.ProcessId, Is.EqualTo(child.Process.Id));
                return result;
            });
            return await Task.WhenAll(answers);
        }
        finally
        {
            foreach (var (process, _) in children)
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                process.Dispose();
            }
        }
    }
}
