extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19VirtualRowValueTests
{
    [Test]
    public void QueryInputsKeepTuplePairingResidualsNullsAndOwnedCursorLifetimes(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values(false, true)] bool partial,
        [Values(false, true)] bool allAtOnce)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE data(a,b,label);INSERT INTO data VALUES(1,'x','1x'),(1,'y','1y'),(2,'x','2x'),(2,'y','2y'),(NULL,'x','nx');" +
                "CREATE TABLE rhs(a,b);INSERT INTO rhs VALUES(1,'x'),(2,'y'),(1,'x'),(NULL,'y'),(9,NULL)";
            Both(setup);
            var module = new RowsModule(db.Query("SELECT * FROM data"), partial, allAtOnce);
            db.RegisterModule("row_values", module);
            db.Execute("CREATE VIRTUAL TABLE v USING row_values");
            foreach (string predicate in new[]
            {
                "(a,b) IN (SELECT a,b FROM rhs)",
                "(a,b) IN (SELECT a,b FROM rhs WHERE 0)",
                "(+a,b) IN (SELECT a,b FROM rhs)",
                "(a,+b) IN (SELECT a,b FROM rhs)",
                "(a,b) IN (SELECT a,b FROM rhs) AND a IN(1,2)",
                "(a,b)=(SELECT a,b FROM rhs LIMIT 1)",
                "(a,b)=(SELECT a,b FROM rhs WHERE 0)",
                "(a,b)<(2,'x')", "(a,b)<=(2,'x')", "(a,b)>(1,'x')",
                "(a,b) BETWEEN (1,'y') AND (2,'x')",
                "(a,b) BETWEEN (1,NULL) AND (2,'x')",
                "(a,b) BETWEEN (NULL,'y') AND (2,'x')",
                "(a,b) NOT BETWEEN (1,'y') AND (2,'x')",
                "(+a,b) BETWEEN (1,'y') AND (2,'x')"
            })
            {
                string sql = "SELECT label FROM v WHERE " + predicate + " ORDER BY label";
                string original = sql.Replace("FROM v ", "FROM data ", StringComparison.Ordinal);
                using var statement = db.Prepare(sql).Statement!;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    module.Filtered.Clear();
                    Compare.Rows(Query(native, original), Read(statement), "ordered");
                    if (!partial && !allAtOnce && predicate == "(a,b) IN (SELECT a,b FROM rhs)")
                        Assert.That(module.Filtered.Select(row => string.Join(',', row.Select(v => v.Value.GetText()))),
                            Is.EqualTo(new[] { "1,x", "2,y" }), "No invented (1,y)/(2,x) filter inputs or duplicate keys");
                    if (!partial && predicate == "(a,b) BETWEEN (1,'y') AND (2,'x')")
                        Assert.That(module.Filtered.Single().Select(v => v.Value.Integer), Is.EqualTo(new long[] { 1, 2 }),
                            "Tuple BETWEEN supplies both inclusive prefix bounds and retains the tail residual");
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            const string rebound = "SELECT label FROM v WHERE (a,b) IN (SELECT a,b FROM rhs WHERE a>=?1) ORDER BY label";
            using (var statement = db.Prepare(rebound).Statement!)
                foreach (long bound in new long[] { 1, 2, 99, 1 })
                {
                    statement.Bind(1, bound);
                    Compare.Rows(Query(native, rebound.Replace("FROM v ", "FROM data ", StringComparison.Ordinal).Replace("?1", bound.ToString())), Read(statement), "ordered");
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            // Correlated subqueries retain the ordinary residual path. Mutating
            // RHS rows between executions must invalidate execution-owned sets.
            const string correlated = "SELECT o.a,v.label FROM rhs AS o CROSS JOIN v WHERE (v.a,v.b) IN (SELECT r.a,r.b FROM rhs AS r WHERE r.a=o.a) ORDER BY o.a,v.label";
            Check(correlated);
            Both("SAVEPOINT s;DELETE FROM rhs;INSERT INTO rhs VALUES(1,'y')");
            Check("SELECT label FROM v WHERE (a,b) IN (SELECT a,b FROM rhs) ORDER BY label");
            Both("ROLLBACK TO s;RELEASE s");
            Check("SELECT label FROM v WHERE (a,b) IN (SELECT a,b FROM rhs) ORDER BY label");
            Both("WITH RECURSIVE n(x) AS(VALUES(10) UNION ALL SELECT x+1 FROM n WHERE x<1010) INSERT INTO rhs SELECT x,'x' FROM n");
            using (var statement = db.Prepare("SELECT label FROM v WHERE (a,b) IN (SELECT a,b FROM rhs) LIMIT 1").Statement!)
            {
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                Assert.That(statement.GetStatus(StatementStatus.SpillBytes), Is.Positive, "Owned spill bytes are reported when Reset releases the execution");
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
            }
            Assert.That(module.OpenCursors, Is.Zero);
            Check("SELECT label FROM v WHERE (a,b) IN (SELECT a,b FROM rhs) ORDER BY label");
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
            void Check(string sql) => Compare.Rows(Query(native, sql.Replace("CROSS JOIN v ", "CROSS JOIN data AS v ", StringComparison.Ordinal)
                    .Replace("FROM v ", "FROM data ", StringComparison.Ordinal)),
                db.Query(sql).Select(row => row.Select(CellValue).ToArray()).ToArray(), "ordered");
        }, queryMemoryBytes: 1024);
    }

    private sealed class RowsModule(IReadOnlyList<SqlValue[]> rows, bool partial, bool allAtOnce) : VirtualTableModule
    {
        internal IReadOnlyList<SqlValue[]> Rows => rows;
        internal bool Partial => partial;
        internal bool AllAtOnce => allAtOnce;
        internal readonly List<VirtualTableArgument[]> Filtered = [];
        internal int OpenCursors;
        private readonly List<VirtualConstraint[]> _plans = [];
        public override VirtualTable Connect(VirtualTableContext context, IReadOnlyList<string> arguments) => new Table(this);
        private sealed class Table(RowsModule module) : VirtualTable
        {
            public override string Declaration => "CREATE TABLE x(a,b,label)";
            public override void BestIndex(VirtualIndexInfo info)
            {
                var used = new List<VirtualConstraint>();
                foreach (var constraint in info.Constraints)
                    if (constraint.Usable && constraint.Column is 0 or 1 && (!module.Partial || constraint.Column == 1) &&
                        constraint.Operator is VirtualConstraintOperator.Equal or VirtualConstraintOperator.GreaterOrEqual or VirtualConstraintOperator.LessOrEqual)
                    {
                        constraint.ArgumentIndex = used.Count + 1;
                        constraint.Omit = true;
                        constraint.HandleIn = constraint.IsIn && module.AllAtOnce;
                        used.Add(constraint);
                    }
                info.IndexNumber = module._plans.Count;
                module._plans.Add(used.ToArray());
            }
            public override VirtualTableCursor Open() { module.OpenCursors++; return new Cursor(module); }
        }
        private sealed class Cursor(RowsModule module) : VirtualTableCursor
        {
            private int _at;
            private int[] _matches = [];
            private bool _disposed;
            public override bool Eof => _at == _matches.Length;
            public override long RowId => _matches[_at] + 1;
            public override SqlValue Column(int ordinal) => module.Rows[_matches[_at]][ordinal];
            public override void Filter(int indexNumber, string? indexString, IReadOnlyList<VirtualTableArgument> arguments)
            {
                module.Filtered.Add(arguments.ToArray());
                var plan = module._plans[indexNumber];
                _matches = Enumerable.Range(0, module.Rows.Count).Where(row =>
                {
                    for (int i = 0; i < plan.Length; i++)
                    {
                        var value = module.Rows[row][plan[i].Column];
                        var choices = arguments[i].InValues ?? [arguments[i].Value];
                        if (!choices.Any(candidate => Matches(value, candidate, plan[i].Operator))) return false;
                    }
                    return true;
                }).ToArray();
                _at = 0;
            }
            private static bool Matches(SqlValue value, SqlValue candidate, VirtualConstraintOperator operation)
            {
                if (value.Type == StorageClass.Null || candidate.Type == StorageClass.Null) return false;
                int comparison = SqlValue.Compare(value, candidate);
                return operation switch { VirtualConstraintOperator.Equal => comparison == 0, VirtualConstraintOperator.GreaterOrEqual => comparison >= 0, _ => comparison <= 0 };
            }
            public override void Next() => _at++;
            public override void Dispose() { if (!_disposed) { _disposed = true; module.OpenCursors--; } }
        }
    }
}
