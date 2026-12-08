using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;

internal static class ExtensionCallbackQualification
{
    internal static void Run(string folder, Durability mode)
    {
        int tokenizerCreated = 0, tokenizerDisposed = 0, factoryFreed = 0, functionFreed = 0, auxFreed = 0;
        int queryFreed = 0, geometryFreed = 0, moduleFreed = 0;
        var counts = new Counts();
        using (var db = Database.Open(Path.Combine(folder, "extension-callbacks-" + mode + ".db"),
                   new() { Storage = new() { Durability = mode, AutoCheckpointPages = 0 } }))
        {
            using var tokenizer = db.RegisterFtsTokenizer("managed_words", _ =>
            { tokenizerCreated++; return new Tokenizer(db.CreateFtsTokenizer("unicode61"), () => tokenizerDisposed++); }, () => factoryFreed++);
            using var function = db.RegisterFtsFunction("owned_match", (context, _) =>
            { context.SetAuxData(new object(), _ => auxFreed++); return SqlValue.FromInteger(context.RowId); }, destroy: _ => functionFreed++);
            db.Execute("CREATE VIRTUAL TABLE f USING fts5(body,tokenize='managed_words'); INSERT INTO f(rowid,body) VALUES(7,'alpha beta')");
            GC.Collect(); GC.WaitForPendingFinalizers();
            Check(db.Query("SELECT owned_match(f) FROM f WHERE f MATCH 'alpha'")[0][0].Integer == 7, "FTS factory/auxiliary callback");
            Check(auxFreed == 1, "FTS auxdata destruction");
            using var failure = db.RegisterFtsFunction("fail_match", (context, _) =>
            { context.SetAuxData(new object(), _ => auxFreed++); throw new InvalidOperationException("callback"); });
            Check(db.TryExecute("SELECT fail_match(f) FROM f WHERE f MATCH 'alpha'") == ResultCode.Error && auxFreed == 2, "FTS failure cleanup");
            db.Execute("CREATE VIRTUAL TABLE r USING rtree(id,x0,x1); INSERT INTO r VALUES(1,0,10)");
            using var geometry = db.RegisterRtreeQuery("managed_box", (context, coordinates) =>
            {
                if (context.QueryData == null) { context.QueryData = new object(); context.DestroyQueryData = _ => queryFreed++; }
                context.Within = RtreeWithin.Fully; context.Score = coordinates[0];
            }, destroy: _ => geometryFreed++);
            Check(db.Query("SELECT id FROM r WHERE id MATCH managed_box()")[0][0].Integer == 1 && queryFreed == 1, "RTREE callback/query state");
            using var badGeometry = db.RegisterRtreeQuery("fail_box", (context, _) =>
            { context.QueryData = new object(); context.DestroyQueryData = _ => queryFreed++; throw new InvalidOperationException("callback"); });
            Check(db.TryExecute("SELECT id FROM r WHERE id MATCH fail_box()") == ResultCode.Error && queryFreed == 2, "RTREE failure cleanup");
            using var module = db.RegisterModuleOwned("managed_rows", new Module(counts), () => moduleFreed++);
            db.Execute("CREATE VIRTUAL TABLE vt USING managed_rows");
            Check(db.Query("SELECT x FROM vt")[0][0].Integer == 42, "managed virtual table");
            Check(counts.Cursors > 0 && counts.Cursors == counts.ClosedCursors, "virtual cursor lifetime");
            // Close while registrations are still alive: subsequent handle
            // disposal must not double-destroy their state.
            db.Dispose();
        }
        Check(tokenizerCreated > 0 && tokenizerCreated == tokenizerDisposed && factoryFreed == 1, "tokenizer lifetime");
        Check(functionFreed == 1 && geometryFreed == 1 && moduleFreed == 1, "extension registration lifetime");
        Check(counts.Tables > 0 && counts.Tables == counts.ClosedTables, "virtual table lifetime");
        Console.WriteLine($"{mode}: managed virtual module/cursor, tokenizer, FTS auxiliary and RTREE callback lifetimes and failure cleanup passed.");
    }
    private static void Check(bool condition, string operation)
    { if (!condition) throw new InvalidOperationException("Extension callback qualification failed: " + operation); }
    private sealed class Tokenizer(FtsTokenizer inner, Action disposed) : FtsTokenizer
    {
        public override void Tokenize(ReadOnlySpan<byte> text, FtsTokenizeContext context, FtsTokenCallback emit) => inner.Tokenize(text, context, emit);
        public override void Dispose() { inner.Dispose(); disposed(); }
    }
    private sealed class Counts { internal int Tables, ClosedTables, Cursors, ClosedCursors; }
    private sealed class Module(Counts counts) : VirtualTableModule
    {
        public override VirtualTable Connect(VirtualTableContext context, IReadOnlyList<string> arguments)
        { counts.Tables++; return new Table(counts); }
    }
    private sealed class Table(Counts counts) : VirtualTable
    {
        public override string Declaration => "CREATE TABLE x(x)";
        public override void BestIndex(VirtualIndexInfo info) { info.EstimatedRows = 1; info.EstimatedCost = 1; }
        public override VirtualTableCursor Open() { counts.Cursors++; return new Cursor(counts); }
        public override void Dispose() => counts.ClosedTables++;
    }
    private sealed class Cursor(Counts counts) : VirtualTableCursor
    {
        private bool done;
        public override void Filter(int number, string? text, IReadOnlyList<VirtualTableArgument> arguments) => done = false;
        public override bool Eof => done;
        public override long RowId => 1;
        public override SqlValue Column(int ordinal) => SqlValue.FromInteger(42);
        public override void Next() => done = true;
        public override void Dispose() => counts.ClosedCursors++;
    }
}
