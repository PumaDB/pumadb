extern alias Native;

using System.Data.Common;
using SQLitePCL;
using System.Text;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

// Engine contracts extracted from tester1.c-pp.js. JS object identity, pointer
// wrappers, browser storage and rendering are recorded separately in the ledger.
[TestFixture, NonParallelizable, Category("SqliteParity"), Category("M19Reconciliation")]
internal sealed class M19BindingSourceTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void JniOriginalBindingVectorsAndUtf8TailsRetainTheirValues(Durability mode)
    {
        Pair(mode,(native,managed)=>
        {
            foreach(object[] values in new object[][]
            {
                [99L,100L,101L],
                // Java's unsuffixed 0xffffffff is the signed int -1. The
                // original long loop therefore binds -1, 0 and 1.
                [-1L,0L,1L], [1.5,2.5,3.5,4.5],
                ["hell🤩","w😃rld","!🤩"], [new byte[]{0x32,0x33,0x34}]
            })
            {
                Both(native,managed,"DROP TABLE IF EXISTS t;CREATE TABLE t(a)");
                foreach(object value in values) Equal(native,managed,"INSERT INTO t(a) VALUES(?)",value);
                Equal(native,managed,"SELECT a FROM t ORDER BY a DESC");
            }
            using var expanded=managed.Session.Prepare("SELECT ?").Statement!;
            expanded.BindText(1,"hell😃");
            Assert.That(expanded.ExpandedSql,Is.EqualTo("SELECT 'hell😃'"));
            byte[] sql=Encoding.UTF8.GetBytes("CREATE TABLE t2(a); INSERT INTO t2(a) VALUES(1),(2),(3)");
            int[] lengths=[19,36];int ordinal=0;
            while(sql.Length>0)
            {
                var prepared=managed.Session.Prepare(sql);
                using var statement=prepared.Statement!;
                Assert.That(prepared.ConsumedUtf8Bytes,Is.EqualTo(lengths[ordinal++]));
                Assert.That(statement.Step(),Is.EqualTo(ResultCode.Done));
                sql=sql[prepared.ConsumedUtf8Bytes..];
            }
            Assert.That(ordinal,Is.EqualTo(2));
            Assert.That(managed.Session.Prepare("/* empty input*/\n-- comments only").Statement,Is.Null);
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void WasmTemplateModulesRetainAllTenRowsAndLimitVariants(Durability mode)
    {
        Pair(mode,(native,managed)=>
        {
            using var first=managed.Session.RegisterModuleOwned("testvtab",new TemplateModule());
            using var second=managed.Session.RegisterModuleOwned("testmodule",new TemplateModule());
            managed.Session.Execute("CREATE VIRTUAL TABLE testvtab2 USING testmodule");
            Execute(native,"CREATE TABLE testvtab(a,b);WITH RECURSIVE c(x) AS(VALUES(0) UNION ALL SELECT x+1 FROM c WHERE x<9) INSERT INTO testvtab SELECT 1000+x,2000+x FROM c;CREATE TABLE testvtab2 AS SELECT * FROM testvtab;CREATE TABLE testmodule AS SELECT * FROM testvtab");
            foreach(string sql in new[]{
                "SELECT a,b FROM testvtab where a<9999 and b>1 order by a,b",
                "SELECT a,b FROM testvtab2 where a<9999 and b>1 order by a,b",
                "SELECT a,b FROM testvtab2 where a<9999 and b>1 order by b,a limit 5",
                "SELECT a,b FROM testmodule where a<9999 and b>1 order by b,a limit 1"})
                Equal(native,managed,sql);
            managed.Session.Execute("DROP TABLE testvtab2");
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void WasmTableResultsBindingsAndReturningRetainOriginalValues(Durability mode)
    {
        Pair(mode, (native, managed) =>
        {
            Both(native, managed, "CREATE TABLE t(a,b)");
            Equal(native, managed, "INSERT INTO t(a,b) VALUES(1,2),(3,4),(?,?)", 5L, 6L);
            Equal(native, managed, "INSERT INTO t(a,b) values('blob',X'6869') RETURNING 13");
            Equal(native, managed, "select a from t order by a limit $L", 2L);
            Equal(native, managed, "select b from t where a='blob'");
            Equal(native, managed, "select ?1", new byte[] { 97, 0, 98, 0, 99 });
            foreach (string sql in new[] { "SELECT a a, b b FROM t", "SELECT a a, b B FROM t WHERE 0",
                "SELECT -1 UNION ALL SELECT -2 UNION ALL SELECT -3 ORDER BY 1 DESC", "SELECT 1 WHERE 0",
                "select a, b from t where b=-1", "pragma table_info('t')" })
                Equal(native, managed, sql);
            foreach (long value in new[] { -9007199254740991L, 9007199254740991L, 18014398509481982L, long.MaxValue })
                Equal(native, managed, "SELECT ?", value);
            Equal(native, managed, "select a, b from t where a=?", 5L);
            Equal(native, managed, "select a A, b b from t where b=?", 6L);
            Equal(native, managed, "select a, b from t where a=? or b=? order by a", 1L, 4L);
            Equal(native, managed, "select a, b from t where a=? or b=? order by a", 99L, 99L);
            Equal(native, managed, "INSERT INTO t(a,b) VALUES(83,84) RETURNING a as AA");
            Equal(native, managed, "UPDATE T set a=85 WHERE a=83 RETURNING b as BB");
            Equal(native, managed, "UPDATE T set a=a*1 RETURNING a");
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void WasmStatementConversionsMetadataAndResetKeepOwnedResults(Durability mode)
    {
        Pair(mode, (native, managed) =>
        {
            using var statement = managed.Session.Prepare(Encoding.UTF8.GetBytes("select 3 as a")).Statement!;
            Assert.That(statement.GetColumnName(0), Is.EqualTo("a"));
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
            Assert.That(statement.GetInt64(0), Is.EqualTo(3));
            Assert.That(statement.GetDouble(0), Is.EqualTo(3d));
            Assert.That(statement.GetText(0), Is.EqualTo("3"));
            Assert.That(statement.GetBlob(0).ToArray(), Is.EqualTo(new byte[] { 51 }));
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
            statement.Reset();
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
            statement.Reset();
            Equal(native, managed, "select '1' one, '2.2' two, 3 three");
            Both(native, managed, "create table t(a doggiebiscuits); insert into t values(123)");
            Equal(native, managed, "select a, a+1 from t");
            Equal(native, managed, "select ?1", new byte[53]);
            using var bound = managed.Session.Prepare("insert into t(a) values($a)").Statement!;
            Assert.That(bound.ParameterCount, Is.EqualTo(1));
            Assert.That(bound.FindParameter("$a"u8), Is.EqualTo(1));
            Assert.That(bound.FindParameter(":a"u8), Is.Zero);
            Assert.That(bound.GetParameterName(1), Is.EqualTo("$a"));
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void WasmScalarAggregateAndCollationCallbacksRetainOriginalQueries(Durability mode)
    {
        Pair(mode, (native, managed) =>
        {
            native.CreateFunction<long, long, long>("foo", (a,b) => a+b);
            managed.CreateFunction<long, long, long>("foo", (a,b) => a+b);
            native.CreateFunction<object?, object?>("asis", value => value);
            managed.CreateFunction<object?, object?>("asis", value => value);
            Equal(native, managed, "select foo(3,4)");
            Equal(native, managed, "select foo(3,?)", 2L);
            Equal(native, managed, "select foo(?,?2)", 1L, 4L);
            Equal(native, managed, "select foo($a,$b)", 0L, 5L);
            foreach (string sql in new[] { "select asis('hi')", "select null", "select asis(null)",
                "select 3.0 + 0.1", "select asis(1 + 0.3)", "select asis(X'6869')" })
                Equal(native, managed, sql);
            Equal(native, managed, "select asis(?1)", new byte[] { 0x68, 0x69 });
            native.CreateAggregate<long, long>("summer", 0L, (sum,value) => sum+value);
            managed.CreateAggregate<long, long>("summer", 0L, (sum,value) => sum+value);
            Equal(native, managed, "with cte(v) as (select 3 union all select 5 union all select 7) select summer(v), summer(v+1) from cte");
            Equal(native, managed, "with cte(v) as (select 9007199254740991 union all select 1 union all select 2) select summer(v), summer(v+1) from cte");
            native.CreateCollation("mycollation", StringComparer.OrdinalIgnoreCase.Compare);
            managed.CreateCollation("mycollation", StringComparer.OrdinalIgnoreCase.Compare);
            foreach (string sql in new[] { "select 'hi' = 'HI' collate mycollation", "select 'hii' = 'HI' collate mycollation", "select 'hi' = 'HIi' collate mycollation" })
                Equal(native, managed, sql);
            native.CreateCollation("MYCOLLATION", (_,_) => 0);
            managed.CreateCollation("MYCOLLATION", (_,_) => 0);
            Equal(native, managed, "select 'a' = 'b' collate mycollation");
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void WasmWindowCallbackRetainsEveryOriginalFrame(Durability mode)
    {
        Pair(mode, (native, managed) =>
        {
            Both(native, managed, "CREATE TEMP TABLE twin(x,y);INSERT INTO twin VALUES('a',4),('b',5),('c',3),('d',8),('e',1)");
            using var function = managed.Session.RegisterWindow("winsumint", 1, () => new SumWindow());
            const string sql = "SELECT x, winsumint(y) OVER (ORDER BY x ROWS BETWEEN 1 PRECEDING AND 1 FOLLOWING) AS sum_y FROM twin ORDER BY x";
            var expected = Read(native, sql.Replace("winsumint", "sum", StringComparison.Ordinal));
            var actual = Read(managed, sql);
            Compare.Rows(expected, actual, "ordered");
            Assert.That(actual.Select(row => row[1]), Is.EqualTo(new[] {9L,12L,16L,12L,9L}.Select(value => Cell.From(value))));
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void WasmFtsDeleteSubqueryRetainsTheOriginalRegression(Durability mode)
    {
        Pair(mode, (native, managed) =>
        {
            Both(native, managed, "create virtual table f using fts5(path);insert into f(path) values('abc'),('def'),('ghi')");
            Equal(native, managed, "SELECT * FROM f order by path");
            Equal(native, managed, "delete from f where rowid in (select rowid from f where path = :path)", "def");
            Equal(native, managed, "SELECT * FROM f order by path");
            Compare.Rows([[Cell.From("abc")],[Cell.From("ghi")]], Read(managed, "SELECT * FROM f order by path"), "ordered");
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void WasmReadonlyWriteFailureLeavesConnectionReadable(Durability mode)
    {
        string folder = M19HostDatabase.DirectoryFor("binding-readonly");
        try
        {
            string path = Path.Combine(folder,"source.db");
            using (var seed = Database.Open(path,new(){Storage=new(){Durability=mode}}))
                seed.Execute("create table t(a);insert into t(a) values('abc'),('def'),('ghi')");
            using var db = Database.Open(path,new(){Storage=new(){ReadOnly=true,Durability=mode}});
            var error = Assert.Throws<EngineException>(() => db.Execute("insert into t(a) values(1)"));
            Assert.That((int)error!.Code & 255, Is.EqualTo((int)ResultCode.ReadOnly));
            Assert.That(db.Query("select a from t").Select(row=>row[0].GetText()), Is.EqualTo(new[]{"abc","def","ghi"}));
        }
        finally { Directory.Delete(folder,true); }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void JniTransactionStatesAndLimitRoundtripRetainOriginalSequence(Durability mode)
    {
        Pair(mode, (native, managed) =>
        {
            var db = managed.Session;
            Assert.That(db.AutoCommit, Is.True);
            Assert.That(db.GetTransactionState(), Is.EqualTo(TransactionState.None));
            db.Execute("BEGIN");
            Assert.That(db.AutoCommit, Is.False);
            Assert.That(db.GetTransactionState(), Is.EqualTo(TransactionState.None));
            db.Query("SELECT * FROM sqlite_schema");
            Assert.That(db.GetTransactionState("main"), Is.EqualTo(TransactionState.Read));
            db.Execute("CREATE TABLE t(a)");
            Assert.That(db.GetTransactionState(), Is.EqualTo(TransactionState.Write));
            db.Execute("ROLLBACK");
            Assert.That(db.AutoCommit, Is.True);
            Assert.That(db.GetTransactionState(), Is.EqualTo(TransactionState.None));
            int limit = db.Limits.Set(LimitCategory.Length, -1);
            Assert.That(limit, Is.GreaterThan(0));
            Assert.That(db.Limits.Set(LimitCategory.Length, limit - 1), Is.EqualTo(limit));
            Assert.That(db.Limits.Set(LimitCategory.Length, -1), Is.EqualTo(limit - 1));

            // prepare_multi is a foreign binding convenience. Walk the owned
            // UTF-8 tail, retaining all three original statements and rows.
            byte[] tail = Encoding.UTF8.GetBytes("create table t(a); insert into t(a) values(1),(2),(3);select a from t;");
            int statements = 0;
            List<long> rows = [];
            while (tail.Length != 0)
            {
                var prepared = db.Prepare(tail);
                using var statement = prepared.Statement!;
                Assert.That(prepared.ConsumedUtf8Bytes, Is.GreaterThan(0));
                ResultCode code;
                while ((code = statement.Step()) == ResultCode.Row) rows.Add(statement.GetInt64(0));
                Assert.That(code, Is.EqualTo(ResultCode.Done));
                tail = tail[prepared.ConsumedUtf8Bytes..];
                statements++;
            }
            Assert.That(statements, Is.EqualTo(3));
            Assert.That(rows, Is.EqualTo(new long[] { 1, 2, 3 }));
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void WasmAttachmentCallbacksAndCreateWriteControlsRetainOriginalSequence(Durability mode)
    {
        Pair(mode, (native, managed) =>
        {
            var db = managed.Session;
            string attached = Path.Combine(Path.GetDirectoryName(managed.DataSource)!, "attached.db");
            string attach = "ATTACH '" + attached.Replace("'", "''", StringComparison.Ordinal) + "' AS foo";
            db.Configure(DatabaseSetting.AttachCreate, false);
            Assert.That(db.TryExecute(attach), Is.Not.EqualTo(ResultCode.Ok));
            db.Configure(DatabaseSetting.AttachCreate, true);
            db.Execute(attach + ";CREATE TABLE foo.bar(a);INSERT INTO foo.bar VALUES(1),(2),(3)");
            Assert.That(db.Query("SELECT a FROM foo.bar ORDER BY a").Select(row => row[0].Integer),
                Is.EqualTo(new long[] { 1, 2, 3 }));
            Assert.That(db.Query("SELECT a FROM foo.bar WHERE a>1 ORDER BY a")[0][0].Integer, Is.EqualTo(2));
            int rows = 0;
            Assert.That(db.TryExecute("SELECT a,a*2 FROM foo.bar", (values, names) =>
            {
                Assert.That(values.Count, Is.EqualTo(2));
                Assert.That(names.Count, Is.EqualTo(2));
                Assert.That(values[1].Integer, Is.EqualTo(2 * values[0].Integer));
                rows++;
                return true;
            }), Is.EqualTo(ResultCode.Ok));
            Assert.That(rows, Is.EqualTo(3));
            Assert.That(db.TryExecute("SELECT a FROM foo.bar", (_, _) => false), Is.EqualTo(ResultCode.Abort));
            db.Execute("DETACH foo");
            Assert.That(db.TryExecute("SELECT * FROM foo.bar"), Is.EqualTo(ResultCode.Error));
            db.Configure(DatabaseSetting.AttachWrite, false);
            db.Execute(attach);
            Assert.That(db.TryExecute("INSERT INTO foo.bar VALUES(4)"), Is.EqualTo(ResultCode.ReadOnly));
            db.Configure(DatabaseSetting.AttachWrite, true);
            db.Execute("DETACH foo;" + attach + ";INSERT INTO foo.bar VALUES(4);DROP TABLE foo.bar;DETACH foo");
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void JniIncrementalBlobVectorsAndBufferSlicesRetainEveryByte(Durability mode)
    {
        Pair(mode, (native, managed) =>
        {
            var db = managed.Session;
            db.Execute("CREATE TABLE t(a BLOB);INSERT INTO t(rowid,a) VALUES(1,'def'),(2,'XYZ')");
            using (var blob = db.OpenBlob("t", "a", db.LastInsertRowId, true))
            {
                Assert.That(blob.Length, Is.EqualTo(3));
                Assert.That(blob.TryWrite(0, new byte[] { 100, 101, 102 }), Is.EqualTo(ResultCode.Ok));
                Assert.That(blob.Close(), Is.EqualTo(ResultCode.Ok));
                Assert.That(blob.TryRead(0, new byte[3]), Is.EqualTo(ResultCode.Misuse));
            }
            Assert.That(db.Query("SELECT length(a),a FROM t ORDER BY a")[0].Select(value => value.GetText()),
                Is.EqualTo(new[] { "3", "def" }));
            using (var blob = db.OpenBlob("t", "a", db.LastInsertRowId))
            {
                blob.Reopen(2);
                Assert.That(blob.ReadAll(), Is.EqualTo(new byte[] { 100, 101, 102 }));
            }
            db.Execute("UPDATE t SET a=zeroblob(10)");
            using var buffer = db.OpenBlob("t", "a", 1, true);
            byte[] digits = Enumerable.Range(48, 10).Select(value => (byte)value).ToArray();
            Assert.That(buffer.TryWrite(1, digits), Is.EqualTo(ResultCode.Error));
            Assert.That(buffer.TryWrite(-1, digits), Is.EqualTo(ResultCode.Error));
            Assert.That(buffer.TryWrite(1, digits.AsSpan(1, 8)), Is.EqualTo(ResultCode.Ok));
            foreach ((int offset, int count) in new[] { (0, 12), (-1, 3), (5, 6), (4, 7) })
                Assert.That(buffer.TryRead(offset, new byte[count]), Is.EqualTo(ResultCode.Error));
            byte[] expected = [0, 49, 50, 51, 52, 53, 54, 55, 56, 0];
            Assert.That(buffer.ReadAll(), Is.EqualTo(expected));
            foreach ((int offset, int count) in new[] { (4, 6), (0, 10), (0, 5) })
            {
                byte[] bytes = new byte[count];
                Assert.That(buffer.TryRead(offset, bytes), Is.EqualTo(ResultCode.Ok));
                Assert.That(bytes, Is.EqualTo(expected.AsSpan(offset, count).ToArray()));
            }
        });
    }

    private static void Pair(Durability mode, Action<NativeConnection,ManagedConnection> action)
    {
        Oracle.Load();
        string folder = M19HostDatabase.DirectoryFor("binding");
        try
        {
            using var native = new NativeConnection("Data Source="+Path.Combine(folder,"native.db")+";Pooling=False");
            native.Open(); Execute(native,"PRAGMA journal_mode=WAL;PRAGMA synchronous="+(int)mode);
            using var managed = new ManagedConnection("Data Source="+Path.Combine(folder,"puma.db")) { Options = new(){Storage=new(){Durability=mode}} };
            managed.Open(); action(native,managed);
        }
        finally { Directory.Delete(folder,true); }
    }

    private static void Both(NativeConnection native, ManagedConnection managed, string sql)
    { Execute(native,sql); managed.Session.Execute(sql); }

    private static void Equal(NativeConnection native, ManagedConnection managed, string sql, params object[] values)
        => Compare.Rows(Read(native,sql,values),Read(managed,sql,values),"ordered");

    private static Cell[][] Read(DbConnection db, string sql, params object[] values)
    {
        List<Cell[]> rows = [];
        if (db is ManagedConnection managed)
        {
            using var statement = managed.Session.Prepare(sql).Statement!;
            for (int i=0;i<values.Length;i++) Assert.That(statement.BindValue(i+1,ManagedConnection.Value(values[i])),Is.EqualTo(ResultCode.Ok));
            ResultCode code;
            while ((code=statement.Step())==ResultCode.Row)
                rows.Add(Enumerable.Range(0,statement.ColumnCount).Select(i=>Cell.From(ManagedConnection.Object(statement.GetValue(i)))).ToArray());
            Assert.That(code,Is.EqualTo(ResultCode.Done),sql);
        }
        else
        {
            Assert.That(raw.sqlite3_prepare_v2(((NativeConnection)db).Handle,sql,out var statement),Is.Zero,sql);
            using (statement)
            {
                for (int i=0;i<values.Length;i++)
                {
                    int code=values[i] switch
                    {
                        long n=>raw.sqlite3_bind_int64(statement,i+1,n),
                        double n=>raw.sqlite3_bind_double(statement,i+1,n),
                        string s=>raw.sqlite3_bind_text(statement,i+1,s),
                        byte[] bytes=>raw.sqlite3_bind_blob(statement,i+1,bytes),
                        _=>throw new InvalidDataException("Unreviewed binding")
                    };
                    Assert.That(code,Is.Zero);
                }
                int result;
                while ((result=raw.sqlite3_step(statement))==raw.SQLITE_ROW)
                    rows.Add(Enumerable.Range(0,raw.sqlite3_column_count(statement)).Select(i=>Cell.From(raw.sqlite3_column_type(statement,i) switch
                    {
                        raw.SQLITE_INTEGER => (object)raw.sqlite3_column_int64(statement,i),
                        raw.SQLITE_FLOAT => raw.sqlite3_column_double(statement,i),
                        raw.SQLITE_TEXT => raw.sqlite3_column_text(statement,i).utf8_to_string(),
                        raw.SQLITE_BLOB => raw.sqlite3_column_blob(statement,i).ToArray(),
                        _=>DBNull.Value
                    })).ToArray());
                Assert.That(result,Is.EqualTo(raw.SQLITE_DONE),sql);
            }
        }
        return rows.ToArray();
    }

    private sealed class SumWindow : WindowFunction
    {
        private long sum;
        public override void Step(FunctionContext context, ReadOnlySpan<SqlValue> arguments) => sum += arguments[0].ToInteger();
        public override void Inverse(FunctionContext context, ReadOnlySpan<SqlValue> arguments) => sum -= arguments[0].ToInteger();
        public override void Value(FunctionContext context) => context.SetResult(sum);
        public override void Finish(FunctionContext context) => context.SetResult(sum);
    }

    private sealed class TemplateModule : VirtualTableModule
    {
        public override bool Eponymous => true;
        public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)=>new TemplateTable();
    }
    private sealed class TemplateTable : VirtualTable
    {
        public override string Declaration=>"CREATE TABLE ignored1(a,b)";
        public override void BestIndex(VirtualIndexInfo info)=>info.EstimatedRows=10;
        public override VirtualTableCursor Open()=>new TemplateCursor();
    }
    private sealed class TemplateCursor : VirtualTableCursor
    {
        private int row;
        public override bool Eof=>row>=10;
        public override long RowId=>row;
        public override void Filter(int number,string? text,IReadOnlyList<VirtualTableArgument> arguments)=>row=0;
        public override SqlValue Column(int ordinal)=>SqlValue.FromInteger((ordinal+1)*1000+row);
        public override void Next()=>row++;
    }
}
