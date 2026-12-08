extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using NativeException = Native::Microsoft.Data.Sqlite.SqliteException;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ReentrantRowTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        foreach (bool delete in new[] { false, true })
        foreach (string shape in new[] { "scan", "reverse", "point", "in", "index", "index-implicit", "index-read", "covering", "covering-desc", "without-rowid", "without-rowid-reverse", "key-move", "without-rowid-key", "join", "outer-join", "nested", "expression", "subquery", "where", "where-index", "where-index-reordered", "two-callbacks", "materialized" })
            yield return new TestCaseData(shape, delete, mode);
    }

    [TestCaseSource(nameof(Cases))]
    public void LaterColumnReadsObserveCallbackWritesWithoutChangingEarlierValues(string shape, bool delete, Durability mode)
    {
        Oracle.Load();
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-live-row-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = mode, CachePages = 1 } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False");
            native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (mode == Durability.Full ? "FULL" : "NORMAL"));
            Both("CREATE TABLE t(id INTEGER PRIMARY KEY,k,y)" + (shape.StartsWith("without-rowid",StringComparison.Ordinal) ? " WITHOUT ROWID" : "") +
                ";INSERT INTO t VALUES(1,11,101),(2,22,102),(3,33,103);CREATE INDEX ik ON t(k);" +
                "CREATE TABLE u(x);INSERT INTO u VALUES(7)" + (shape.StartsWith("covering",StringComparison.Ordinal)?";CREATE INDEX icy ON t(k,y)":""));
            var managedCalls = new List<long>(); var nativeCalls = new List<long>();
            using var callback = db.RegisterScalar("mutate", 1, (context, args) =>
            {
                long id = args[0].ToInteger(); managedCalls.Add(id);
                db.Execute(Mutation(id)); context.SetResult(SqlValue.FromInteger(0));
            });
            native.CreateFunction("mutate", (long id) => { nativeCalls.Add(id); Execute(native, Mutation(id)); return 0L; });
            using var observe = db.RegisterScalar("observe", 3, (context, args) =>
                context.SetText(string.Join('/', args.ToArray().Select(v => v.Type == StorageClass.Null ? "NULL" : v.ToInteger().ToString()))));
            native.CreateFunction("observe", (long? a, long? b, long? c) =>
                string.Join('/', new[] { a, b, c }.Select(v => v?.ToString() ?? "NULL")));
            string sql = shape switch
            {
                "reverse" or "without-rowid-reverse" => "SELECT id,mutate(id),y,id FROM t ORDER BY id DESC",
                "point" => "SELECT id,mutate(id),y,id FROM t WHERE id=2",
                "in" => "SELECT id,mutate(id),y,id FROM t WHERE id IN(1,2,3)",
                "index" => "SELECT id,mutate(id),y,id FROM t INDEXED BY ik WHERE k>0 ORDER BY k",
                "index-implicit" => "SELECT rowid,mutate(rowid),y,rowid FROM t INDEXED BY ik WHERE k>0 ORDER BY k",
                "index-read" => "SELECT id,y,mutate(id),y,id FROM t INDEXED BY ik WHERE k>0 ORDER BY k",
                "covering" => "SELECT id,y,mutate(id),y,id FROM t INDEXED BY icy WHERE k>0 ORDER BY k",
                "covering-desc" => "SELECT id,y,mutate(id),y,id FROM t INDEXED BY icy WHERE k>0 ORDER BY k DESC,y DESC",
                "join" => "SELECT t.id,mutate(t.id),t.y,t.id,u.x FROM t CROSS JOIN u",
                "outer-join" => "SELECT t.id,mutate(t.id),t.y,t.id,u.x FROM t LEFT JOIN u ON u.x=t.k",
                "nested" => "SELECT id,observe(y,mutate(id),y),y,id FROM t",
                "expression" => "SELECT id,y+mutate(id)+y,y,id FROM t",
                "subquery" => "SELECT id,(SELECT mutate(t.id)),y,id FROM t",
                "where" => "SELECT id,y FROM t WHERE mutate(id)=0",
                "where-index" => "SELECT id,y FROM t INDEXED BY ik WHERE k>0 AND mutate(id)=0 AND y>=0",
                "where-index-reordered" => "SELECT id,y FROM t INDEXED BY ik WHERE k>0 AND y>=0 AND mutate(id)=0",
                "two-callbacks" => "SELECT id,y,mutate(2),y,mutate(2),y,id FROM t WHERE id=2",
                "materialized" => "WITH q AS MATERIALIZED(SELECT * FROM t) SELECT id,mutate(id),y,id FROM q",
                _ => "SELECT id,mutate(id),y,id FROM t"
            };
            using var statement = db.Prepare(sql).Statement!;
            for (int repeat = 0; repeat < 2; repeat++)
            {
                Both("SAVEPOINT s"); managedCalls.Clear(); nativeCalls.Clear();
                int ticks = 0;
                db.SetProgressHandler(1, () => ++ticks > 1000);
                var actual = new List<Cell[]>(); ResultCode code;
                try
                {
                    while((code=statement.Step())==ResultCode.Row)
                        actual.Add(Enumerable.Range(0,statement.ColumnCount).Select(i=>CellValue(statement.CopyValue(i))).ToArray());
                }
                finally { db.SetProgressHandler(0, null); }
                var expected = new List<Cell[]>(); int nativeCode=101;
                try
                {
                    using var command=native.CreateCommand();command.CommandText=sql;
                    using var reader=command.ExecuteReader();
                    while(reader.Read())expected.Add(Enumerable.Range(0,reader.FieldCount).Select(i=>Cell.From(reader.GetValue(i))).ToArray());
                }
                catch(NativeException error){nativeCode=error.SqliteExtendedErrorCode;}
                Assert.That((int)code,Is.EqualTo(nativeCode),db.LastError?.Message);
                Compare.Rows(expected.ToArray(), actual.ToArray(), "ordered");
                Assert.That(managedCalls, Is.EqualTo(nativeCalls));
                foreach (string check in new[] { "SELECT id,k,y FROM t ORDER BY id", "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check" })
                    Compare.Rows(Query(native, check), db.Query(check).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
                // SQLite's missing deferred table row raises CORRUPT and can
                // poison savepoint rollback. Compare that error and its visible
                // state, then close; successful shapes also cover reset/reuse.
                if(code!=ResultCode.Done){Assert.That(code,Is.EqualTo(ResultCode.Corrupt));break;}
                Both("ROLLBACK TO s;RELEASE s"); statement.Reset();
            }

            string Mutation(long id) => (delete ? "DELETE FROM t WHERE id=" : shape=="covering"
                ? "UPDATE t SET y=y-1000 WHERE id=" : shape is "key-move" or "without-rowid-key"
                    ? "UPDATE t SET id=id-1000 WHERE id=" : "UPDATE t SET y=y+1000 WHERE id=") + id;
            void Both(string text) { Execute(native, text); db.Execute(text); }
        }
        finally { Directory.Delete(folder, true); }
    }
}
