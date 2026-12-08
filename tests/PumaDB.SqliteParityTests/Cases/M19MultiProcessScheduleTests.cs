using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19Storage")]
internal sealed class M19MultiProcessScheduleTests
{
    [TestCase("multiwrite01.test", "native", "Normal"), TestCase("multiwrite01.test", "native", "Full")]
    [TestCase("multiwrite01.test", "puma", "Normal"), TestCase("multiwrite01.test", "puma", "Full")]
    [TestCase("crash01.test", "native", "Normal"), TestCase("crash01.test", "native", "Full")]
    [TestCase("crash01.test", "puma", "Normal"), TestCase("crash01.test", "puma", "Full")]
    [TestCase("config01.test", "native", "Normal"), TestCase("config01.test", "native", "Full")]
    [TestCase("config01.test", "puma", "Normal"), TestCase("config01.test", "puma", "Full")]
    [TestCase("config02.test", "native", "Normal"), TestCase("config02.test", "native", "Full")]
    [TestCase("config02.test", "puma", "Normal"), TestCase("config02.test", "puma", "Full")]
    public void CompleteOriginalFiveWriterSchedule(string file, string engine, string mode)
    {
        if (file == "config01.test" && OperatingSystem.IsWindows())
            Assert.Ignore("The original config01 driver is explicitly guarded by the Unix VFS.");
        string relative = "mptest/" + file;
        using var selection = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-selection.json")));
        string folder = Path.Combine(Oracle.Root, "artifacts/m19-storage/mptest-owners", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "test.db");
        var actors = new Dictionary<int, SqlActor>();
        var pending = new Dictionary<int, Task>();
        var finished = new Dictionary<int, TaskCompletionSource>();
        var matched = new ConcurrentDictionary<string, string>();
        var expected = new Dictionary<string, string>();
        var sources = new List<object>();
        var geometries = new List<int>();
        var mmapLimits = new ConcurrentDictionary<int, long>();
        int scheduled = 0, completed = 0, crashes = 0, invocations = 0, processes = 0;
        var allTasks = new List<Task>();
        try
        {
            // Every worker has its own OS process and connection. Request/reply
            // acknowledgments delimit SQL batches; --wait joins the original
            // task population. The original 1/2/5 ms sleeps are also retained.
            for (int i = 0; i <= 5; i++)
            {
                actors.Add(i, Open(i));
            }
            Source(relative);
            WaitAll();
            Task.WhenAll(allTasks).WaitAsync(TimeSpan.FromSeconds(90)).GetAwaiter().GetResult();
            Assert.That(matched.Keys, Is.EquivalentTo(expected.Keys), "Every original --match must execute exactly once");
            Assert.That(crashes, Is.EqualTo(file == "crash01.test" ? 9 : file == "config02.test" ? 7 : 0));
            Assert.That(geometries, Is.EqualTo(file == "config01.test" ? new[] { 8192, 16384 } :
                file == "config02.test" ? new[] { 512, 1024, 2048, 8192, 16384, 512 } : []));
            Assert.That(completed, Is.EqualTo(scheduled));
            foreach (var actor in actors.Values) actor.CloseGracefully();
            File.WriteAllText(Path.Combine(folder, "receipt.json"), JsonSerializer.Serialize(new
            {
                source = relative, sources, engine, mode,
                processes, scheduled, completed, crashes, geometries, mmapLimits,
                adaptation = "Preserve every child schedule, task, wait and match. Config01's rollback journal selectors are excluded; its mmap settings remain. WAL cannot resize pages in place, so quiesce all six processes and use VACUUM INTO at each original page-size boundary, compare the complete catalog, promote the output and restore per-worker mmap limits. All original VACUUM/auto-vacuum operations and subsequent geometry assertions remain.",
                matches = matched.OrderBy(x => x.Key).Select(x => new { id = x.Key, expected = x.Value })
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
        finally
        {
            foreach (var actor in actors.Values) actor.Dispose();
        }

        SqlActor Open(int client)
        {
            var actor = new SqlActor(path, engine);
            actor.Success($"PRAGMA synchronous={mode.ToUpperInvariant()}; PRAGMA busy_timeout=10000");
            if (mmapLimits.TryGetValue(client, out long limit)) actor.Success($"PRAGMA mmap_size={limit}");
            Interlocked.Increment(ref processes);
            return actor;
        }

        void WaitAll() => Task.WhenAll(finished.Values.Select(t => t.Task)).WaitAsync(TimeSpan.FromSeconds(90)).GetAwaiter().GetResult();

        void Source(string source)
        {
            Assert.That(source, Is.AnyOf("mptest/multiwrite01.test", "mptest/crash01.test", "mptest/crash02.subtest", "mptest/config01.test", "mptest/config02.test"));
            string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", source));
            var pin = selection.RootElement.GetProperty("files").EnumerateArray().Single(f => f.GetProperty("path").GetString() == source);
            string hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(original)));
            Assert.That(hash, Is.EqualTo(pin.GetProperty("sourceSha256").GetString()));
            string[] lines = original.Split('\n');
            int invocation = ++invocations;
            sources.Add(new { source, sourceSha256 = hash, invocation });
            foreach (var (line, i) in lines.Select((line, i) => (line, i)))
                if (line.TrimStart().StartsWith("--match ", StringComparison.Ordinal))
                    expected.Add($"{source}:{i + 1}:{invocation}", line.Trim()[8..]);
            Run(source, invocation, lines, 0, lines.Length, 0);
        }

        void ResizePages(int size)
        {
            WaitAll();
            Task.WhenAll(allTasks).WaitAsync(TimeSpan.FromSeconds(90)).GetAwaiter().GetResult();
            foreach (var pair in actors.Where(pair => pair.Key != 0)) { pair.Value.CloseGracefully(); pair.Value.Dispose(); }
            string catalog = JsonSerializer.Serialize(actors[0].Success("SELECT type,name,tbl_name,sql FROM sqlite_schema ORDER BY name"));
            string output = Path.Combine(folder, $"geometry-{geometries.Count}-{size}.db");
            actors[0].Success($"PRAGMA page_size={size}; VACUUM INTO '{output.Replace("'", "''")}'");
            actors[0].CloseGracefully(); actors[0].Dispose(); actors.Clear();
            File.Move(output, path, overwrite: true);
            for (int i = 0; i <= 5; i++) actors.Add(i, Open(i));
            Assert.That(JsonSerializer.Serialize(actors[0].Success("SELECT type,name,tbl_name,sql FROM sqlite_schema ORDER BY name")), Is.EqualTo(catalog));
            foreach (var actor in actors.Values)
                Assert.That(Render(actor.Success("PRAGMA page_size").Single().Single()), Is.EqualTo(size.ToString(CultureInfo.InvariantCulture)));
            Assert.That(Render(actors[0].Success("PRAGMA integrity_check").Single().Single()), Is.EqualTo("ok"));
            geometries.Add(size);
        }

        void Run(string source, int invocation, string[] lines, int first, int end, int client)
        {
            var sql = new StringBuilder();
            var results = new List<string>();
            void Flush()
            {
                if (sql.Length == 0) return;
                string batch = sql.ToString();
                if (source is "mptest/config01.test" or "mptest/config02.test")
                {
                    // These exact original setters return unasserted values in
                    // mptest. Retain the mmap request on the actual connection.
                    batch = Regex.Replace(batch, @"PRAGMA journal_mode=(?:PERSIST|TRUNCATE|MEMORY|OFF);", "");
                    batch = Regex.Replace(batch, @"PRAGMA mmap_size(?:=|\()(\d+)\)?;", match =>
                    {
                        long limit = long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                        var value = actors[client].Success(match.Value).Single().Single();
                        Assert.That(Convert.ToInt64(value.ToValue()), Is.InRange(0L, limit));
                        mmapLimits[client] = limit;
                        return "";
                    });
                    var geometry = Regex.Match(batch, @"PRAGMA page_size=(\d+);\s*(VACUUM;)?");
                    if (geometry.Success)
                    {
                        Assert.That(client, Is.Zero);
                        string before = batch[..geometry.Index];
                        Assert.That(actors[client].Success(before), Is.Empty);
                        ResizePages(int.Parse(geometry.Groups[1].Value, CultureInfo.InvariantCulture));
                        batch = batch[(geometry.Index + geometry.Length)..];
                    }
                    // eval() is a native test helper, not built-in SQL. This
                    // table-valued PRAGMA reads the same owning connection.
                    batch = batch.Replace("eval('PRAGMA page_size')", "(SELECT page_size FROM pragma_page_size)", StringComparison.Ordinal);
                }
                var rows = actors[client].Success(batch);
                results.AddRange(rows.SelectMany(row => row).Select(Render));
                sql.Clear();
            }
            for (int i = first; i < end; i++)
            {
                var directive = Regex.Match(lines[i], @"^\s*--(\w+)(?:\s+(.*))?$");
                if (!directive.Success) { sql.AppendLine(lines[i]); continue; }
                Flush();
                string command = directive.Groups[1].Value, argument = directive.Groups[2].Value.Trim();
                switch (command)
                {
                    case "if":
                        Assert.That(source, Is.EqualTo("mptest/config01.test"));
                        Assert.That(argument, Is.EqualTo("vfsname() GLOB 'unix'"));
                        Assert.That(OperatingSystem.IsWindows(), Is.False);
                        break;
                    case "task":
                        Assert.That(client, Is.Zero);
                        int target = int.Parse(argument.Split(' ')[0], CultureInfo.InvariantCulture);
                        Assert.That(target, Is.InRange(1, 5));
                        int taskFirst = i + 1, taskEnd = taskFirst;
                        while (taskEnd < end && lines[taskEnd].Trim() != "--end") taskEnd++;
                        Assert.That(taskEnd, Is.LessThan(end), "Unterminated original task");
                        var prior = pending.GetValueOrDefault(target, Task.CompletedTask);
                        int capturedEnd = taskEnd;
                        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                        finished[target] = completion;
                        pending[target] = Task.Run(async () =>
                        {
                            try
                            {
                                await prior;
                                Run(source, invocation, lines, taskFirst, capturedEnd, target);
                                Interlocked.Increment(ref completed);
                                completion.TrySetResult();
                            }
                            catch (Exception error) { completion.TrySetException(error); throw; }
                        });
                        allTasks.Add(pending[target]);
                        scheduled++;
                        i = taskEnd;
                        break;
                    case "wait":
                        Assert.That(client, Is.Zero);
                        if (argument == "all") WaitAll();
                        else finished[int.Parse(argument, CultureInfo.InvariantCulture)].Task.WaitAsync(TimeSpan.FromSeconds(90)).GetAwaiter().GetResult();
                        break;
                    case "sleep":
                        int milliseconds = int.Parse(argument, CultureInfo.InvariantCulture);
                        Assert.That(milliseconds, Is.InRange(1, 100));
                        Thread.Sleep(milliseconds);
                        break;
                    case "match":
                        Assert.That(string.Join(' ', results), Is.EqualTo(argument), $"{source}:{i + 1}, client {client}");
                        Assert.That(matched.TryAdd($"{source}:{i + 1}:{invocation}", argument), Is.True, "Duplicate original assertion");
                        results.Clear();
                        break;
                    case "source":
                        Assert.That(client, Is.Zero);
                        Source("mptest/" + argument);
                        break;
                    case "finish":
                        Assert.That(client, Is.EqualTo(1));
                        // mptest marks the task finished before the writer
                        // crashes, letting the original readers run concurrently.
                        finished[client].TrySetResult();
                        break;
                    case "print":
                        TestContext.Out.WriteLine(argument);
                        break;
                    case "exit":
                        Assert.That(client, Is.EqualTo(1));
                        Assert.That(argument, Is.EqualTo("1"));
                        // The SQL reply acknowledges every uncommitted update.
                        // Kill the actual process without disposing its database.
                        actors[client].Dispose();
                        Interlocked.Increment(ref crashes);
                        actors[client] = Open(client);
                        break;
                    default: Assert.Fail($"Unmapped original mptest command {command}"); break;
                }
            }
            Flush();
            Assert.That(results, Is.Empty, "Unasserted final result population");
        }
    }

    private static string Render(Cell cell)
    {
        if (cell.Type == "null") return "nil";
        object value = cell.ToValue();
        string text = Convert.ToString(value, CultureInfo.InvariantCulture)!;
        if (value is double && !text.Contains('.') && !text.Contains('E')) text += ".0";
        return text.Length == 0 || text.Any(char.IsWhiteSpace) ? "'" + text.Replace("'", "''") + "'" : text;
    }
}
