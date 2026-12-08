using System.Text;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Async;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Values;

namespace PumaDB.AsyncTests;

[TestFixture, NonParallelizable]
public sealed class AsyncAdapterTests
{
    [Test]
    public async Task ConfigurationDiagnosticsAndHooksUseSerializedWorkerAccess()
    {
        await using var db = await AsyncDatabase.OpenAsync("/controls", new() { Vfs = new MemoryVfs() });
        int trace = 0, updates = 0, commits = 0, rollbacks = 0, wal = 0, destroyed = 0;
        (await db.ConfigureAsync(DatabaseSetting.ForeignKeys, true)).ThrowIfFailed();
        Assert.That((await db.ConfigureAsync(DatabaseSetting.ForeignKeys)).Value, Is.True);
        (await db.SetTraceAsync(TraceEvents.Statement, _ => trace++)).ThrowIfFailed();
        (await db.SetUpdateHookAsync(_ => updates++)).ThrowIfFailed();
        (await db.SetCommitHookAsync(() => { commits++; return false; })).ThrowIfFailed();
        (await db.SetRollbackHookAsync(() => rollbacks++)).ThrowIfFailed();
        (await db.SetWalHookAsync((_, _, _) => { wal++; return ResultCode.Ok; })).ThrowIfFailed();
        (await db.SetBusyHandlerAsync(_ => false)).ThrowIfFailed();
        (await db.SetClientDataAsync("context", "owned", _ => destroyed++)).ThrowIfFailed();
        Assert.That((await db.GetClientDataAsync<string>("context")).Value, Is.EqualTo("owned"));
        (await db.SetClientDataAsync<string>("context", null)).ThrowIfFailed();
        await db.ExecuteAsync("CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT); INSERT INTO t VALUES(1,'one')");
        await using (var transaction = await db.BeginTransactionAsync()) await transaction.ExecuteAsync("INSERT INTO t VALUES(2,'two')");
        Assert.That(trace, Is.GreaterThan(0)); Assert.That(updates, Is.GreaterThan(0));
        Assert.That(commits, Is.GreaterThan(0)); Assert.That(rollbacks, Is.GreaterThan(0));
        Assert.That(wal, Is.GreaterThan(0)); Assert.That(destroyed, Is.EqualTo(1));
        Assert.That((await db.GetTableColumnMetadataAsync("t", "v")).Value.DeclaredType, Is.EqualTo("TEXT"));
        Assert.That((await db.GetDatabasesAsync()).Value!.Count, Is.EqualTo(1));
        Assert.That((await db.GetStatusAsync(DatabaseStatus.SchemaObjects)).Value.Current, Is.GreaterThan(0));
        Assert.That((await db.ControlFileAsync(FileControl.VfsName)).Code, Is.EqualTo(ResultCode.Ok));
        Assert.That((await db.SetLastInsertRowIdAsync(123)).Snapshot.LastInsertRowId, Is.EqualTo(123));
        (await db.SetAuthorizerAsync(_ => AuthorizationResult.Deny)).ThrowIfFailed();
        Assert.That((await db.TryExecuteAsync("SELECT * FROM t")).Code, Is.EqualTo(ResultCode.Authorization));
        (await db.SetAuthorizerAsync(null)).ThrowIfFailed();
        (await db.SetAutoCheckpointAsync(1000)).ThrowIfFailed();
        (await db.FlushCacheAsync()).ThrowIfFailed();
        (await db.ReleaseMemoryAsync()).ThrowIfFailed();
        await using var statement = (await db.PrepareAsync("SELECT v FROM t WHERE id=?1")).Value!.Statement!;
        statement.Bind(1, 1L);
        Assert.That((await statement.GetQueryPlanAsync()).Value, Is.Not.Empty);
        Assert.That((await statement.GetColumnMetadataAsync()).Value![0].Origin, Is.EqualTo("v"));
        Assert.That((await statement.RunAsync([SqlValue.FromInteger(1)])).Value![0][0].GetText(), Is.EqualTo("one"));
        Assert.That((await statement.GetStatusAsync(StatementStatus.Runs)).Value, Is.GreaterThan(0));
    }

    [Test]
    public async Task AggregateWindowCollationAndExtensionAdaptersAreUsable()
    {
        await using var db = await AsyncDatabase.OpenAsync(":memory:");
        await using var aggregate = (await db.RegisterAggregateAsync("sum_a", 1, () => new Sum())).ThrowIfFailed()!;
        await using var window = (await db.RegisterWindowAsync("sum_w", 1, () => new Sum())).ThrowIfFailed()!;
        await using var collation = (await db.RegisterCollationAsync("reverse", (a, b) => b.SequenceCompareTo(a))).ThrowIfFailed()!;
        await using var module = (await db.RegisterModuleAsync("single", new OneModule())).ThrowIfFailed()!;
        await using var tokenizer = (await db.RegisterFtsTokenizerAsync("whole", _ => new WholeTokenizer())).ThrowIfFailed()!;
        await using var auxiliary = (await db.RegisterFtsFunctionAsync("matched_row", (context, _) => SqlValue.FromInteger(context.RowId))).ThrowIfFailed()!;
        await using var geometry = (await db.RegisterRtreeQueryAsync("everything", (context, _) => context.Within = RtreeWithin.Fully)).ThrowIfFailed()!;
        await using var vacuum = (await db.SetAutoVacuumHandlerAsync(_ => 0)).ThrowIfFailed()!;
        Assert.That((await db.QueryAsync("SELECT sum_a(x) FROM (SELECT 1 x UNION ALL SELECT 2)"))[0][0].Integer, Is.EqualTo(3));
        Assert.That((await db.QueryAsync("SELECT sum_w(x) OVER(ORDER BY x) FROM (SELECT 1 x UNION ALL SELECT 2)"))[1][0].Integer, Is.EqualTo(3));
        Assert.That((await db.QueryAsync("SELECT x FROM (SELECT 'a' x UNION ALL SELECT 'b') ORDER BY x COLLATE reverse"))[0][0].GetText(), Is.EqualTo("b"));
        Assert.That((await db.QueryAsync("SELECT x FROM single"))[0][0].Integer, Is.EqualTo(7));
        await db.ExecuteAsync("CREATE VIRTUAL TABLE docs USING fts5(body,tokenize='whole'); INSERT INTO docs VALUES('hello')");
        Assert.That((await db.QueryAsync("SELECT matched_row(docs) FROM docs WHERE docs MATCH 'hello'"))[0][0].Integer, Is.EqualTo(1));
        await db.ExecuteAsync("CREATE VIRTUAL TABLE boxes USING rtree(id,x0,x1); INSERT INTO boxes VALUES(1,0,1)");
        Assert.That((await db.QueryAsync("SELECT id FROM boxes WHERE id MATCH everything()"))[0][0].Integer, Is.EqualTo(1));
        (await db.SetCollationNeededAsync((raw, name) => raw.RegisterCollation(name, (a, b) =>
            string.Compare(Encoding.UTF8.GetString(a), Encoding.UTF8.GetString(b), StringComparison.OrdinalIgnoreCase)))).ThrowIfFailed();
        Assert.That((await db.QueryAsync("SELECT 'a'='A' COLLATE dynamic"))[0][0].Integer, Is.EqualTo(1));
    }

    private sealed class Sum : WindowFunction
    {
        private long _value;
        public override void Step(FunctionContext context, ReadOnlySpan<SqlValue> arguments) => _value += arguments[0].ToInteger();
        public override void Inverse(FunctionContext context, ReadOnlySpan<SqlValue> arguments) => _value -= arguments[0].ToInteger();
        public override void Value(FunctionContext context) => context.SetResult(_value);
        public override void Finish(FunctionContext context) => context.SetResult(_value);
    }
    private sealed class WholeTokenizer : FtsTokenizer
    {
        public override void Tokenize(ReadOnlySpan<byte> text, FtsTokenizeContext context, FtsTokenCallback emit)
            => emit(text, 0, text.Length, FtsTokenFlags.None);
    }
    private sealed class OneModule : VirtualTableModule
    {
        public override bool EponymousOnly => true;
        public override VirtualTable Connect(VirtualTableContext context, IReadOnlyList<string> arguments) => new OneTable();
    }
    private sealed class OneTable : VirtualTable
    {
        public override string Declaration => "CREATE TABLE x(x INTEGER)";
        public override void BestIndex(VirtualIndexInfo info) { info.EstimatedRows = 1; info.EstimatedCost = 1; }
        public override VirtualTableCursor Open() => new OneCursor();
    }
    private sealed class OneCursor : VirtualTableCursor
    {
        private bool _done;
        public override void Filter(int number, string? text, IReadOnlyList<VirtualTableArgument> arguments) => _done = false;
        public override bool Eof => _done;
        public override long RowId => 1;
        public override SqlValue Column(int column) => SqlValue.FromInteger(7);
        public override void Next() => _done = true;
    }
}
