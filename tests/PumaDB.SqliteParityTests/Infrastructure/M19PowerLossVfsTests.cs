using PumaDB.Platform;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, Category("ParityHarness"), Category("SqliteFast")]
internal sealed class M19PowerLossVfsTests
{
    [Test]
    public void CrashReceiptsAllowPidReuseButRejectRepeatedProcessInstances()
    {
        var instances = new M19CrashProcessIdentity();
        instances.Add(123, 100);
        instances.Add(123, 200);
        Assert.Throws<AssertionException>(() => instances.Add(123, 100));
        Assert.Throws<AssertionException>(() => instances.Add(0, 300));
        Assert.Throws<AssertionException>(() => instances.Add(123, 0));
        var vfs = new PowerLossVfs(new MemoryVfs(), 1, _ => throw new InvalidOperationException());
        var receipt = vfs.ApplyCrash();
        Assert.That(receipt.ProcessId, Is.EqualTo(Environment.ProcessId));
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        Assert.That(receipt.ProcessStartTimeUtcTicks, Is.EqualTo(process.StartTime.ToUniversalTime().Ticks));
    }

    [TestCase(0), TestCase(-1), TestCase(7)]
    public void NativeCrashAdapterPreservesSuccessAndRejectsUnexpectedExitStatus(int exitCode)
    {
        bool rejected = OperatingSystem.IsWindows() && exitCode == 7;
        string assertion = rejected
            ? "list $failed [string match {*Unexpected native crash child status*} $message]"
            : exitCode == 0 ? "list $failed $message"
            : "list $failed [lindex [dict get $options -errorcode] 0] [lindex [dict get $options -errorcode] 2]";
        string expected = rejected ? "1 1" : exitCode == 0 ? "0 {}" : $"1 CHILDSTATUS {(exitCode == -1 ? 255 : exitCode)}";
        M19TclAdapterTests.Run($$"""
            set f [open crash.tcl w]
            puts $f {exit {{exitCode}}}
            close $f
            do_test native-exit {
              set failed [catch {exec [info nameofexec] crash.tcl} message options]
              {{assertion}}
            } "{{expected}}"
            finish_test
            """, "native", sourceFileName: "crash2.test");
    }

    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void AbandonedWriterUsesAnActualHostProcessCutAndRecovers(string backend, string mode)
    {
        // Exercise the same cut used by trans/avtrans, including its complete
        // acknowledgment and flushed uncommitted frames, on each actual host.
        var events = M19TclAdapterTests.Run("""
            db eval {
              CREATE TABLE t2(x,y,z);
              WITH RECURSIVE n(x) AS (VALUES(0) UNION ALL SELECT x+1 FROM n WHERE x<1000)
              INSERT INTO t2 SELECT x,zeroblob(256),'committed' FROM n;
              PRAGMA wal_checkpoint(TRUNCATE);
            }
            db close
            set fd [open test.tcl w]
            puts $fd {
              sqlite3 db test.db
              db eval {
                PRAGMA cache_size=20;
                BEGIN;
                CREATE TABLE t3 AS SELECT * FROM t2;
                DELETE FROM t2;
              }
              sqlite_abort
            }
            close $fd
            do_test avtrans-8.1 {
              m19_abort_transaction_script test.tcl
              sqlite3 db test.db
              db eval {SELECT count(*),sum(x) FROM t2}
            } {1001 500500}
            do_execsql_test recovered-schema {SELECT count(*) FROM sqlite_schema WHERE name='t3'} 0
            do_execsql_test recovered-integrity {PRAGMA integrity_check} ok
            finish_test
            """, backend, sourceFileName: "avtrans.test", durability: mode);
        M19PowerLossEvidence.Check("test/avtrans.test", events);
    }

    [TestCase("sequential", PowerLossVfs.Device.Sequential)]
    [TestCase("safe_append", PowerLossVfs.Device.SafeAppend)]
    [TestCase("sequential safe_append", PowerLossVfs.Device.Sequential | PowerLossVfs.Device.SafeAppend)]
    public void EmptyWriteListStillTerminatesAtTheActualNativeCrashBoundary(string characteristics, PowerLossVfs.Device device)
    {
        string folder = Path.Combine(Oracle.Root, "artifacts/m19-storage/empty-crash-list", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string script = Path.Combine(folder, "crash.tcl");
        File.WriteAllText(script, $"sqlite3_crash_enable 1\nsqlite3_crashparams -c {{{characteristics}}} 1 unused.db\nsqlite3_crash_now\n");
        var start = new System.Diagnostics.ProcessStartInfo(Path.Combine(Oracle.Root, "artifacts/native/m19-crash-helper/testfixture"))
            { WorkingDirectory = folder, RedirectStandardError = true, RedirectStandardOutput = true };
        M19Host.ConfigureTcl(start, Path.Combine(Oracle.Root, "artifacts/native/m19-crash-helper"));
        start.ArgumentList.Add(script);
        using var child = System.Diagnostics.Process.Start(start)!;
        try
        {
            Assert.That(child.WaitForExit(5000), Is.True);
            // test6.c calls exit(-1): POSIX retains eight bits, Windows all 32.
            Assert.That(child.ExitCode, Is.EqualTo(OperatingSystem.IsWindows() ? -1 : 255), child.StandardError.ReadToEnd());
        }
        finally { if (!child.HasExited) { child.Kill(true); child.WaitForExit(5000); } }
        var managed = new PowerLossVfs(new MemoryVfs(), 1, _ => throw new InvalidOperationException());
        managed.Configure(4096, device, 0, "");
        var receipt = managed.ApplyCrash();
        Assert.That(receipt.PendingEntries, Is.Zero);
        Assert.That(receipt.Actions, Is.Empty);
        Assert.That(receipt.Written + receipt.Omitted + receipt.Torn, Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SyncFlushesOnlyItsFileOrTheSequentialPrefix(bool sequential)
    {
        var disk = new MemoryVfs();
        var vfs = new PowerLossVfs(disk, 1, _ => throw new InvalidOperationException());
        vfs.Configure(4096, sequential ? PowerLossVfs.Device.Sequential : PowerLossVfs.Device.None, 0, "");
        using var a = vfs.Open("a");
        using var b = vfs.Open("b");
        b.Write(0, [10]); a.Write(0, [20]); b.Write(1, [30]);
        Assert.That(Read(a), Is.EqualTo(new byte[] { 20 }));
        Assert.That(Read(b), Is.EqualTo(new byte[] { 10, 30 }));
        using var rawA = disk.Open("a");
        using var rawB = disk.Open("b");
        Assert.That(rawA.Length, Is.Zero);
        a.Sync();
        Assert.That(Read(rawA), Is.EqualTo(new byte[] { 20 }));
        Assert.That(Read(rawB), Is.EqualTo(sequential ? new byte[] { 10 } : Array.Empty<byte>()));
        Assert.That(vfs.PendingCount, Is.EqualTo(sequential ? 1 : 2));
        b.Dispose();
        Assert.That(Read(rawB), Is.EqualTo(new byte[] { 10, 30 }));
        Assert.That(vfs.PendingCount, Is.Zero);
    }

    [Test]
    public void CrashesCanOmitWriteOrTearEveryOverlappingSector()
    {
        var observed = new HashSet<string>();
        for (int seed = 1; seed <= 64; seed++)
        {
            var disk = new MemoryVfs();
            using var raw = disk.Open("a");
            raw.Write(0, Enumerable.Repeat((byte)7, 8192).ToArray());
            var vfs = new PowerLossVfs(disk, seed, _ => throw new InvalidOperationException());
            vfs.Configure(512, PowerLossVfs.Device.None, 0, "");
            using var file = vfs.Open("a");
            file.Write(500, Enumerable.Repeat((byte)9, 20).ToArray());
            var receipt = vfs.ApplyCrash();
            string action = receipt.Actions.Single().Action;
            observed.Add(action);
            byte[] actual = Read(raw);
            Assert.That(actual[1024..], Is.All.EqualTo((byte)7));
            if (action == "tear")
            {
                Assert.That(actual[..500], Is.Not.All.EqualTo((byte)7), "First overlapping sector must tear outside the write extent");
                Assert.That(actual[520..1024], Is.Not.All.EqualTo((byte)7), "Second overlapping sector must also tear");
            }
            else
            {
                Assert.That(actual[..500], Is.All.EqualTo((byte)7));
                Assert.That(actual[500..520], Is.All.EqualTo((byte)(action == "write" ? 9 : 7)));
                Assert.That(actual[520..], Is.All.EqualTo((byte)7));
            }
        }
        Assert.That(observed, Is.EquivalentTo(new[] { "write", "omit", "tear" }));
    }

    [TestCase(PowerLossVfs.Device.Atomic)]
    [TestCase(PowerLossVfs.Device.Sequential)]
    [TestCase(PowerLossVfs.Device.SafeAppend)]
    public void DevicePromisesRestrictCrashActions(PowerLossVfs.Device device)
    {
        for (int seed = 1; seed <= 64; seed++)
        {
            var disk = new MemoryVfs();
            var vfs = new PowerLossVfs(disk, seed, _ => throw new InvalidOperationException());
            vfs.Configure(512, device, 0, "");
            using var file = vfs.Open("a");
            for (int index = 0; index < 8; index++) file.Write(index * 512, new byte[512]);
            var receipt = vfs.ApplyCrash();
            Assert.That(receipt.PendingEntries, Is.EqualTo(8));
            if (device is PowerLossVfs.Device.Atomic or PowerLossVfs.Device.SafeAppend)
                Assert.That(receipt.Torn, Is.Zero);
            if (device is PowerLossVfs.Device.Sequential or PowerLossVfs.Device.SafeAppend)
            {
                string[] actions = receipt.Actions.Select(a => a.Action).ToArray();
                int firstNotWritten = Array.FindIndex(actions, a => a != "write");
                if (firstNotWritten >= 0) Assert.That(actions.Skip(firstNotWritten + 1), Is.All.EqualTo("omit"));
            }
        }
    }

    [Test]
    public void TruncationIsQueuedAndCannotBeSectorTorn()
    {
        for (int seed = 1; seed <= 32; seed++)
        {
            var disk = new MemoryVfs();
            using var raw = disk.Open("a"); raw.Write(0, new byte[4096]);
            var vfs = new PowerLossVfs(disk, seed, _ => throw new InvalidOperationException());
            using var file = vfs.Open("a");
            file.Truncate(1024);
            Assert.That(file.Length, Is.EqualTo(1024));
            Assert.That(raw.Length, Is.EqualTo(4096));
            var receipt = vfs.ApplyCrash();
            Assert.That(receipt.Torn, Is.Zero);
            Assert.That(raw.Length, Is.EqualTo(receipt.Written == 1 ? 1024 : 4096));
        }
    }

    private static byte[] Read(IVfsFile file)
    {
        byte[] bytes = new byte[checked((int)file.Length)];
        Assert.That(file.Read(0, bytes), Is.EqualTo(bytes.Length));
        return bytes;
    }
}
