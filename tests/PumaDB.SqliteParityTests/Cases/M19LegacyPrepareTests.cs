extern alias Native;

using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19LegacyPrepareTests
{
    private const string Create = "CREATE TEMP TABLE t2 AS SELECT * FROM t1";
    private const string Rollback = "BEGIN;CREATE TABLE t3(a,b,c);INSERT INTO t1 SELECT * FROM t1;ROLLBACK;";

    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        foreach (var file in ledger.RootElement.GetProperty("files").EnumerateArray()
            .Where(f => f.GetProperty("owner").GetString()!.EndsWith("/M19LegacyPrepareTests.cs", StringComparison.Ordinal)))
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.GetProperty("id").GetString()!,
                Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalLegacySchemaErrorsKeepModernReprepareEquivalent(string id, Durability mode)
    {
        Oracle.Load();
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-legacy-prepare-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = mode } });
            using var native = Open("modern.db");
            using var legacy = Open("legacy.db");
            const string setup = "CREATE TABLE t1(x);INSERT INTO t1 VALUES(1);";
            Execute(legacy, setup); Both(setup);

            // sqlite3_prepare deliberately returns the legacy Step/Finalize
            // error pair. PumaDB owns SQL and follows prepare_v2's reprepare.
            using (var old = new NativeStatement(legacy, Create, modern: false))
            using (var current = new NativeStatement(native, Create, modern: true))
            using (var statement = db.Prepare(Create).Statement!)
            {
                Execute(legacy, Rollback); Both(Rollback);
                Assert.That(old.Step(), Is.EqualTo(1));
                Assert.That(old.Finish(), Is.EqualTo(17));
                Assert.That(Query(legacy, "SELECT name FROM sqlite_temp_schema WHERE name='t2'"), Is.Empty);
                Assert.That(current.Step(), Is.EqualTo(101));
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done), db.LastError?.Message);
                Check("SELECT * FROM temp.t2");
                Assert.That(db.Query("SELECT * FROM temp.t2")[0][0].Integer, Is.EqualTo(1));
                Assert.That(current.Finish(), Is.Zero);
                Assert.That(statement.FinalizeStatement(), Is.EqualTo(ResultCode.Ok));
            }
            Check("SELECT * FROM t1");
            Check("SELECT name FROM sqlite_schema WHERE name='t3'");
            if (id == "misc4-1.2.1") return;

            // Reproduce the original fresh-prepare, DROP/reset/re-execute
            // schedule independently from the modern result above.
            Both("DROP TABLE temp.t2");
            using var oldAgain = new NativeStatement(legacy, Create, modern: false);
            using var currentAgain = new NativeStatement(native, Create, modern: true);
            using var managedAgain = db.Prepare(Create).Statement!;
            Assert.That(oldAgain.Step(), Is.EqualTo(101));
            Assert.That(currentAgain.Step(), Is.EqualTo(101));
            Assert.That(managedAgain.Step(), Is.EqualTo(ResultCode.Done));
            Compare.Rows(Query(legacy, "SELECT * FROM temp.t2"), Query(native, "SELECT * FROM temp.t2"), "ordered");
            Execute(legacy, "DROP TABLE t2"); Both("DROP TABLE t2");
            Assert.That(oldAgain.Reset(), Is.Zero);
            Assert.That(currentAgain.Reset(), Is.Zero);
            Assert.That(managedAgain.Reset(), Is.EqualTo(ResultCode.Ok));
            Assert.That(oldAgain.Step(), Is.EqualTo(1));
            Assert.That(currentAgain.Step(), Is.EqualTo(101));
            Assert.That(managedAgain.Step(), Is.EqualTo(ResultCode.Done));
            Assert.That(Query(legacy, "SELECT name FROM sqlite_temp_schema WHERE name='t2'"), Is.Empty);
            Check("SELECT * FROM temp.t2");
            Assert.That(oldAgain.Finish(), Is.EqualTo(17));
            Assert.That(currentAgain.Finish(), Is.Zero);
            Assert.That(managedAgain.FinalizeStatement(), Is.EqualTo(ResultCode.Ok));
            Check("SELECT changes(),total_changes(),last_insert_rowid()");
            Check("PRAGMA integrity_check");
            Check("PRAGMA temp.integrity_check");

            NativeConnection Open(string name)
            {
                var connection = new NativeConnection("Data Source=" + Path.Combine(folder, name) + ";Pooling=False");
                connection.Open();
                Execute(connection, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (mode == Durability.Full ? "FULL" : "NORMAL"));
                return connection;
            }
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
            void Check(string sql) => Compare.Rows(Query(native, sql),
                db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        }
        finally { Directory.Delete(folder, true); }
    }

    private sealed unsafe class NativeStatement : IDisposable
    {
        private readonly nint _library;
        private readonly delegate* unmanaged[Cdecl]<nint, int> _step, _reset, _finalize;
        private nint _statement;

        internal NativeStatement(NativeConnection connection, string sql, bool modern)
        {
            string name = OperatingSystem.IsWindows() ? "sqlite3.dll" : OperatingSystem.IsLinux() ? "libsqlite3.so" : "libsqlite3.dylib";
            _library = NativeLibrary.Load(Path.Combine(Oracle.Root, "artifacts/native/enabled", name));
            _step = (delegate* unmanaged[Cdecl]<nint, int>)NativeLibrary.GetExport(_library, "sqlite3_step");
            _reset = (delegate* unmanaged[Cdecl]<nint, int>)NativeLibrary.GetExport(_library, "sqlite3_reset");
            _finalize = (delegate* unmanaged[Cdecl]<nint, int>)NativeLibrary.GetExport(_library, "sqlite3_finalize");
            var prepare = (delegate* unmanaged[Cdecl]<nint, byte*, int, nint*, byte**, int>)
                NativeLibrary.GetExport(_library, modern ? "sqlite3_prepare_v2" : "sqlite3_prepare");
            byte[] bytes = Encoding.UTF8.GetBytes(sql + '\0');
            fixed (byte* input = bytes)
            {
                nint statement; byte* tail;
                int code = prepare(connection.Handle!.DangerousGetHandle(), input, -1, &statement, &tail);
                _statement = statement;
                if (code != 0 || *tail != 0)
                {
                    Dispose();
                    Assert.Fail("Native prepare failed or left unexpected SQL: " + code);
                }
            }
        }
        internal int Step() => _step(_statement);
        internal int Reset() => _reset(_statement);
        internal int Finish()
        {
            nint statement = _statement; _statement = 0;
            return statement == 0 ? 0 : _finalize(statement);
        }
        public void Dispose() { Finish(); NativeLibrary.Free(_library); }
    }
}
