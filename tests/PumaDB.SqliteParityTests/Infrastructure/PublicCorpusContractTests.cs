using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using SQLitePCL;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("M19PublicContracts")]
internal sealed class PublicCorpusContractTests
{
    [TestCase("", "6B4E03423667DBB73B6E15454F0EB1ABD4597F9A1B078E3F5B5A6BC7")]
    [TestCase("abc", "E642824C3F8CF24AD09234EE7D3C766FC9A3A5168D0C94AD73B46FDF")]
    public void OriginalSelftestHashUsesSha3_224(string input, string expected)
    {
        var hash = new CorpusSha3(); hash.Append(Encoding.UTF8.GetBytes(input));
        Assert.That(hash.Finish(), Is.EqualTo(expected));
    }

    [Test]
    public unsafe void EveryCombinedPayloadMatchesTheUnmodifiedCDecoder()
    {
        Oracle.Load();
        raw.sqlite3_open_v2(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/fuzzdata8.db"), out var db, raw.SQLITE_OPEN_READONLY, null);
        using (db)
        {
            raw.sqlite3_prepare_v2(db, "SELECT sqlid,CAST(sqltext AS BLOB) FROM xsql ORDER BY sqlid", out var statement);
            using (statement)
            {
                int count = 0;
                while (raw.sqlite3_step(statement) == raw.SQLITE_ROW)
                {
                    byte[] payload = raw.sqlite3_column_blob(statement, 1).ToArray();
                    var decoded = FuzzInput.Decode(payload);
                    fixed (byte* bytes = payload)
                    {
                        int classification = ((delegate* unmanaged[Cdecl]<byte*, int, int>)FuzzConnection.Fixture("pumadb_fuzz_is_combined"))(bytes, payload.Length);
                        Assert.That(FuzzInput.IsCombined(payload), Is.EqualTo(classification != 0));
                        byte* image = null; int length = 0;
                        int offset = ((delegate* unmanaged[Cdecl]<byte*, int, byte**, int*, int>)FuzzConnection.Fixture("pumadb_fuzz_decode"))(bytes, payload.Length, &image, &length);
                        try
                        {
                            Assert.That(decoded?.Offset ?? -1, Is.EqualTo(offset));
                            if (decoded is not null)
                            {
                                Assert.That(decoded.Image.Length, Is.EqualTo(length));
                                Assert.That(FuzzCorpus.Hash(decoded.Image), Is.EqualTo(FuzzCorpus.Hash(new ReadOnlySpan<byte>(image, length))));
                                Assert.That(decoded.Sql, Is.EqualTo(payload[offset..]));
                            }
                        }
                        finally { ((delegate* unmanaged[Cdecl]<void*, void>)FuzzConnection.Export("sqlite3_free"))(image); }
                    }
                    count++;
                }
                Assert.That(count, Is.EqualTo(749));
            }
        }
    }

    [TestCase("SELECT 1 AS a,NULL AS b,'text' AS c")]
    [TestCase("SELECT $int_21 AS a,$text_test AS b")]
    [TestCase("SELECT 1 AS a,2 AS a,3 AS a,4 AS a")]
    [TestCase("SELECT NULL AS x GROUP BY 1")]
    public unsafe void ManagedInvariantSqlMatchesOriginalGenerator(string sql)
    {
        Oracle.Load(); using var reference = new FuzzConnection(true, [], false, false);
        using var managed = new FuzzConnection(false, [], false, false);
        using var n = reference.Prepare(Encoding.UTF8.GetBytes(sql), out int nc, out _)!;
        using var p = managed.Prepare(Encoding.UTF8.GetBytes(sql), out int pc, out _)!;
        Assert.That(nc, Is.Zero); Assert.That(pc, Is.Zero); n.BindDebug(); p.BindDebug();
        Assert.That(n.Step(), Is.EqualTo(raw.SQLITE_ROW)); Assert.That(p.Step(), Is.EqualTo(raw.SQLITE_ROW));
        for (int ordinal = 0; ordinal < 4 * (p.Managed!.ColumnCount + 1) + 1; ordinal++)
        {
            nint text = ((delegate* unmanaged[Cdecl]<nint, int, nint>)FuzzConnection.Fixture("pumadb_fuzz_invariant_sql"))(n.Native!.DangerousGetHandle(), ordinal);
            try { Assert.That(FuzzInvariants.Sql(managed.Managed!, p.Managed, ordinal), Is.EqualTo(text == 0 ? null : Marshal.PtrToStringUTF8(text))); }
            finally { ((delegate* unmanaged[Cdecl]<nint, void>)FuzzConnection.Export("sqlite3_free"))(text); }
        }
    }

    [Test]
    public void RunSqlContinuesAfterErrorsAndOssStopsAtFirstError()
    {
        Oracle.Load(); byte[] sql = "CREATE TABLE t(x); INSERT INTO absent VALUES(1); INSERT INTO t VALUES(42); SELECT * FROM t"u8.ToArray();
        foreach (bool native in new[] { true, false })
        {
            var continuing = FuzzCorpus.Execute(native, [], sql, "runSql", null, "NORMAL");
            var stopping = FuzzCorpus.Execute(native, [], sql, "oss-fuzz", null, "NORMAL");
            Assert.That(continuing.Rows, Is.EqualTo(1)); Assert.That(stopping.Rows, Is.Zero);
            Assert.That(stopping.Attempts, Is.EqualTo(2)); Assert.That(continuing.Attempts, Is.EqualTo(4));
        }
    }

    [Test]
    public void CompleteStatementsPreserveTriggerBodiesAndEmbeddedNulsStopExecution()
    {
        Oracle.Load();
        byte[] sql = "CREATE TRIGGER tr AFTER INSERT ON t BEGIN SELECT 1; SELECT 2; END; SELECT 3;"u8.ToArray();
        Assert.That(FuzzCorpus.CompleteStatements(sql).Count(), Is.EqualTo(2));
        int callbacks = 0;
        Assert.That(FuzzCorpus.CompleteStatements(sql, () => { callbacks++; return false; }).Count(), Is.EqualTo(2));
        Assert.That(callbacks, Is.EqualTo(4), "Original progress checks include incomplete trigger semicolons");
        callbacks = 0;
        Assert.That(FuzzCorpus.CompleteStatements(sql, () => ++callbacks == 2).Count(), Is.Zero,
            "A progress stop before END must not execute an incomplete trigger");
        foreach (bool native in new[] { true, false })
            Assert.That(FuzzCorpus.Execute(native, [], "SELECT 1;\0 SELECT 2"u8.ToArray(), "runSql", null, "NORMAL").Rows, Is.EqualTo(1));
    }
    [TestCase("21tail", 21)]
    [TestCase("-42xyz", -42)]
    [TestCase("4294967297", 1)]
    [TestCase("text", 0)]
    public void DebugIntegerBindingRetainsOriginalAtoiPrefixes(string text, int value)
        => Assert.That(FuzzStatement.DebugInteger(text), Is.EqualTo(value));

    [Test]
    public void OssSelectorControlsForeignKeysAndCallbackBudget()
    {
        Oracle.Load();
        foreach (bool native in new[] { true, false })
        {
            byte[] script = Encoding.UTF8.GetBytes("CREATE TABLE p(x PRIMARY KEY); CREATE TABLE c(y REFERENCES p); INSERT INTO c VALUES(1); SELECT * FROM c");
            var off = FuzzCorpus.Execute(native, [], [0, (byte)'\n', .. script], "oss-fuzz", null, "NORMAL");
            var on = FuzzCorpus.Execute(native, [], [1, (byte)'\n', .. script], "oss-fuzz", null, "NORMAL");
            Assert.That(off.Errors, Is.Zero); Assert.That(off.Rows, Is.EqualTo(1));
            Assert.That(on.Errors, Is.EqualTo(1)); Assert.That(on.Rows, Is.Zero);
            var budget = FuzzCorpus.Execute(native, [], [0, (byte)'\n', .. "SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3"u8.ToArray()], "oss-fuzz", null, "NORMAL");
            Assert.That(budget.Rows, Is.EqualTo(2)); Assert.That(budget.Errors, Is.EqualTo(1));
        }
    }

    [Test]
    public void DeterministicInputsReplayAndCannotLeakStatementsOrConnections()
    {
        Oracle.Load();
        foreach (bool native in new[] { true, false })
        foreach (string mode in new[] { "NORMAL", "FULL" })
        {
            byte[] sql = "CREATE TABLE t(x); INSERT INTO t VALUES(1),(2); SELECT * FROM t; SELECT * FROM missing; SELECT 3"u8.ToArray();
            var first = FuzzCorpus.Execute(native, [], sql, "runSql", null, mode);
            var second = FuzzCorpus.Execute(native, [], sql, "runSql", null, mode);
            Assert.That(first.Attempts, Is.EqualTo(second.Attempts));
            Assert.That(first.Rows, Is.EqualTo(3)); Assert.That(second.Rows, Is.EqualTo(3));
            Assert.That(first.Errors, Is.EqualTo(1)); Assert.That(second.Errors, Is.EqualTo(1));
            using var connection = new FuzzConnection(native, [], false, false, mode);
            var outcome = PublicSeedCorpus.Query(connection, "PRAGMA synchronous", false);
            Assert.That(outcome.Rows, Is.EqualTo(new[] { mode == "FULL" ? "I2" : "I1" }));
            connection.VerifyClosedStatements();
        }
    }

    [Test]
    public void SupervisorRejectsIncompleteCrashedAndResourceLimitedProcesses()
    {
        var start = new System.Diagnostics.ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3")
        { WorkingDirectory = Oracle.Root, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("tools/m19/test_public_supervisor.py");
        start.Environment["PYTHONUTF8"] = "1";
        start.Environment["PUMADB_CORPUS_WORKER"] = typeof(FuzzCorpus).Assembly.Location;
        using var process = System.Diagnostics.Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(60_000)) { process.Kill(true); Assert.Fail("Supervisor contract test deadline"); }
        Assert.That(process.ExitCode, Is.Zero, stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult());
    }

    [Test]
    public void NativeFtsPrivateStatementCacheClosesButExternalLeaksFail()
    {
        Oracle.Load();
        using var connection = new FuzzConnection(true, [], false, false);
        Assert.That(PublicSeedCorpus.Query(connection, "CREATE VIRTUAL TABLE f USING fts5(x); INSERT INTO f VALUES('word'); SELECT * FROM f WHERE f MATCH 'word'", false).Code, Is.EqualTo(raw.SQLITE_DONE));
        Assert.DoesNotThrow(connection.VerifyClosedStatements);
        using (var leaked = connection.Prepare("SELECT 1"u8, out _, out _))
            Assert.Throws<InvalidDataException>(connection.VerifyClosedStatements);
        Assert.DoesNotThrow(connection.VerifyClosedStatements);
        // Dispose requires successful sqlite3_close, as fuzzcheck does.
    }

}
