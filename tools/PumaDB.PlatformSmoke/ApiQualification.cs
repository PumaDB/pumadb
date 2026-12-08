using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;

internal static class ApiQualification
{
    internal static void Run(string folder, Durability mode)
    {
        string path = Path.Combine(folder, "api-" + mode + ".db");
        var options = new DatabaseOptions { Storage = new() { Durability = mode, AutoCheckpointPages = 0 } };
        using (var db = Database.Open(path, options))
        {
            db.Execute("CREATE TABLE t(x INTEGER PRIMARY KEY,v TEXT); INSERT INTO t VALUES(1,'a'),(2,'b'),(3,'c')");
            int destroyed = 0, auxFreed = 0, collationFreed = 0;
            using var old = db.RegisterScalar("f", 1, (c, v) => c.SetResult(v[0]), destroy: _ => destroyed++);
            using var replacement = db.RegisterScalar("f", 1, (c, v) =>
            {
                if (c.GetAuxData<object>(0) == null) c.SetAuxData(0, new object(), _ => auxFreed++);
                c.SetResult(v[0].ToInteger() * 3);
            }, destroy: _ => destroyed++);
            old.Dispose(); Check(destroyed == 1, "replaced registration destroyed exactly once");
            using var collation = db.RegisterCollation("reverse_bytes", (a, b) => -a.SequenceCompareTo(b), () => collationFreed++);
            var states = new List<Sum>();
            using var aggregate = db.RegisterAggregate("custom_sum", 1, () => { var s = new Sum(); states.Add(s); return s; });
            using var window = db.RegisterWindow("window_sum", 1, () => { var s = new Sum(); states.Add(s); return s; });
            GC.Collect(); GC.WaitForPendingFinalizers();
            Check(db.Query("SELECT f(2) FROM t").All(r => r[0].Integer == 6), "scalar and auxdata");
            Check(auxFreed > 0, "auxdata released");
            Check(db.Query("SELECT custom_sum(x) FROM t")[0][0].Integer == 6, "aggregate");
            Check(db.Query("SELECT window_sum(x) OVER(ORDER BY x ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) FROM t ORDER BY x").Select(r => r[0].Integer).SequenceEqual(new long[] { 1, 3, 5 }), "window inverse");
            Check(states.All(s => s.Finished == 1 && s.Disposed == 1), "aggregate/window state lifetime");
            Check(db.Query("SELECT v FROM t ORDER BY v COLLATE reverse_bytes")[0][0].GetText() == "c", "collation");
            collation.Dispose(); Check(collationFreed == 1, "collation destruction");
            db.SetAuthorizer(r => r.Action == "DELETE" ? AuthorizationResult.Deny : AuthorizationResult.Allow);
            Check(db.Prepare("DELETE FROM t").Code == ResultCode.Authorization, "authorizer"); db.SetAuthorizer(null);
            int rollbacks = 0, wal = 0, traces = 0;
            db.SetRollbackHook(() => rollbacks++);
            db.SetCommitHook(() => true);
            Check(db.TryExecute("INSERT INTO t VALUES(4,'d')") == ResultCode.ConstraintCommitHook && rollbacks == 1, "commit veto and rollback");
            db.SetCommitHook(null);
            db.SetWalHook((_, _, frames) => { Check(frames > 0, "WAL frames"); wal++; return ResultCode.Ok; });
            db.SetTrace(TraceEvents.Statement | TraceEvents.Profile, _ => traces++);
            db.Execute("INSERT INTO t VALUES(4,'d')");
            Check(wal == 1 && traces >= 2, "WAL and trace hooks"); db.SetTrace(TraceEvents.None, null);
            db.SetProgressHandler(1, () => true);
            Check(db.TryExecute("SELECT * FROM t") == ResultCode.Interrupt, "progress cancellation");
            db.SetProgressHandler(0, null);
            Check(db.Query("SELECT count(*) FROM t")[0][0].Integer == 4, "reuse after cancellation");
            using var bad = db.RegisterScalar("bad", 0, (_, _) => throw new InvalidOperationException("callback"));
            Check(db.TryExecute("SELECT bad()") == ResultCode.Error, "callback exception mapping");
            using (var clone = Database.Deserialize(db.Serialize())) Check(clone.Query("SELECT count(*) FROM t")[0][0].Integer == 4, "serialized image");
            using (var destination = Database.Open(Path.Combine(folder, "backup-" + mode + ".db"), options))
            {
                using (var backup = db.BeginBackup(destination))
                {
                    ResultCode rc; int steps = 0;
                    do { rc = backup.Step(1); Check(++steps < 100, "backup bound"); } while (rc == ResultCode.Ok);
                    Check(rc == ResultCode.Done, "incremental backup");
                }
                Check(destination.Query("SELECT count(*) FROM t")[0][0].Integer == 4, "backup contents");
            }
            replacement.Dispose(); Check(destroyed == 2, "replacement destruction");
        }
        // close_v2 semantics: a prepared child keeps registrations and client
        // state alive after the connection refuses new work.
        var closing = Database.Open(path, options); int freed = 0;
        closing.SetClientData("owned", new object(), _ => freed++);
        var registration = closing.RegisterScalar("alive", 0, (c, _) => c.SetResult(42L), destroy: _ => freed++);
        var statement = closing.Prepare("SELECT alive()").Statement!;
        Check(closing.TryClose() == ResultCode.Busy, "close with live child");
        closing.Dispose(); GC.Collect(); GC.WaitForPendingFinalizers();
        Check(freed == 0 && closing.Prepare("SELECT 1").Code == ResultCode.Misuse, "deferred close");
        Check(statement.Step() == ResultCode.Row && statement.GetInt64(0) == 42, "child survives close");
        statement.Dispose(); registration.Dispose(); closing.Dispose(); Check(freed == 2, "last child releases state exactly once");
        Console.WriteLine($"{mode}: scalar/aggregate/window/collation/auxdata ownership, authorizer, hooks, cancellation, callback exceptions, image, incremental backup and deferred close passed.");
    }
    private static void Check(bool condition, string operation)
    { if (!condition) throw new InvalidOperationException("API qualification failed: " + operation); }
    private sealed class Sum : WindowFunction
    {
        private long total;
        internal int Finished, Disposed;
        public override void Step(FunctionContext context, ReadOnlySpan<SqlValue> values) => total += values[0].ToInteger();
        public override void Inverse(FunctionContext context, ReadOnlySpan<SqlValue> values) => total -= values[0].ToInteger();
        public override void Value(FunctionContext context) => context.SetResult(total);
        public override void Finish(FunctionContext context) { Finished++; context.SetResult(total); }
        public override void Dispose() => Disposed++;
    }
}
