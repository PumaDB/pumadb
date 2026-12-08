using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19VirtualBoundaryTests
{
    [Test]
    public void InspectingCompoundPlansDoesNotReplanArmsOrChangeResetWork()
    {
        using var db = Database.Open(":memory:");
        var module = new LifetimeModule();
        db.RegisterModule("lifetime", module);
        db.Execute("CREATE VIRTUAL TABLE v USING lifetime");
        int plans = 0;
        module.Tables[0].OnPlan = () => plans++;
        using var statement = db.Prepare("SELECT k FROM v UNION ALL SELECT k FROM v ORDER BY k").Statement!;
        Assert.That(plans, Is.EqualTo(2));
        for (int repeat = 0; repeat < 3; repeat++)
        {
            var before = statement.GetQueryPlan().Select(p => p.Detail).ToArray();
            var rows = new List<long>();
            ResultCode code;
            while ((code = statement.Step()) == ResultCode.Row) rows.Add(statement.GetInt64(0));
            Assert.That(code, Is.EqualTo(ResultCode.Done), db.LastError?.Message);
            Assert.That(rows, Is.EqualTo(new long[] { 1, 1, 2, 2, 3, 3 }));
            Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Is.EqualTo(before));
            Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.EqualTo(2));
            Assert.That(plans, Is.EqualTo(2), "Diagnostics must observe the two already prepared arms");
            Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
        }
    }

    [Test]
    public void TriggerVirtualPlansBelongToEachPreparedOwnerAcrossInterleavedResets()
    {
        using var db = Database.Open(":memory:");
        var module = new LifetimeModule();
        db.RegisterModule("lifetime", module);
        db.Execute("CREATE TABLE t(v); CREATE TABLE planning(id INTEGER PRIMARY KEY);" +
            "CREATE VIRTUAL TABLE v USING lifetime;" +
            "CREATE TRIGGER tr BEFORE INSERT ON t BEGIN SELECT k FROM v; END");
        var rowids = new List<long>();
        module.Tables[0].OnPlan = () => rowids.Add(db.Query("INSERT INTO planning DEFAULT VALUES RETURNING rowid")[0][0].Integer);
        using var first = db.Prepare("INSERT INTO t VALUES(?1) RETURNING rowid").Statement!;
        using var second = db.Prepare("INSERT INTO t VALUES(?1+10) RETURNING rowid").Statement!;
        foreach (var owner in new[] { first, first, second, first, second })
        {
            owner.Bind(1, 1L);
            Assert.That(owner.Step(), Is.EqualTo(ResultCode.Row), db.LastError?.Message);
            Assert.That(owner.Step(), Is.EqualTo(ResultCode.Done));
            Assert.That(owner.Reset(), Is.EqualTo(ResultCode.Ok));
        }
        Assert.That(rowids, Is.EqualTo(new long[] { 1, 2 }), "Each outer program plans once; its resets reuse the plan");
        Assert.That(db.Query("SELECT v FROM t ORDER BY rowid").Select(row => row[0].Integer), Is.EqualTo(new long[] { 1, 1, 11, 1, 11 }));
    }

    [TestCase(false, false), TestCase(false, true)]
    [TestCase(true, false), TestCase(true, true)]
    public void VirtualLimitCannotTruncateRowsBeforeAnUnconsumedOffset(bool useLimit, bool useOffset)
    {
        using var db = Database.Open(":memory:");
        var module = new LimitModule(useLimit, useOffset);
        db.RegisterModule("bounded", module);
        db.Execute("CREATE VIRTUAL TABLE v USING bounded");
        foreach (string sql in new[] { "SELECT k FROM v LIMIT 5 OFFSET 3", "SELECT k FROM v LIMIT ?1 OFFSET ?2" })
        {
            using var statement = db.Prepare(sql).Statement!;
            for (int pass = 0; pass < 2; pass++)
            {
                if (statement.ParameterCount != 0) { statement.Bind(1, 5L); statement.Bind(2, 3L); }
                var rows = new List<long>();
                ResultCode code;
                while ((code = statement.Step()) == ResultCode.Row) rows.Add(statement.GetInt64(0));
                Assert.That(code, Is.EqualTo(ResultCode.Done), db.LastError?.Message);
                Assert.That(rows, Is.EqualTo(new long[] { 4, 5, 6, 7, 8 }));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
        }
        Assert.That(module.Plans, Is.EqualTo(useLimit && !useOffset ? 4 : 2), "An unusable LIMIT proposal is replanned without truncation");
    }

    private sealed class LimitModule(bool useLimit, bool useOffset) : VirtualTableModule
    {
        internal int Plans;
        public override VirtualTable Connect(VirtualTableContext context, IReadOnlyList<string> arguments) => new Table(this, useLimit, useOffset);
        private sealed class Table(LimitModule owner, bool useLimit, bool useOffset) : VirtualTable
        {
            public override string Declaration => "CREATE TABLE x(k)";
            public override void BestIndex(VirtualIndexInfo info)
            {
                owner.Plans++;
                int argument = 0;
                var selected = new List<string>();
                foreach (var term in info.Constraints)
                {
                    if (!term.Usable || !(useLimit && term.Operator == VirtualConstraintOperator.Limit || useOffset && term.Operator == VirtualConstraintOperator.Offset)) continue;
                    term.ArgumentIndex = ++argument;
                    term.Omit = true;
                    selected.Add(term.Operator.ToString());
                }
                info.IndexString = string.Join(',', selected);
            }
            public override VirtualTableCursor Open() => new Cursor();
        }
        private sealed class Cursor : VirtualTableCursor
        {
            private long _row, _end;
            public override bool Eof => _row > _end;
            public override long RowId => _row;
            public override SqlValue Column(int ordinal) => SqlValue.FromInteger(_row);
            public override void Next() => _row++;
            public override void Filter(int indexNumber, string? indexString, IReadOnlyList<VirtualTableArgument> arguments)
            {
                long limit = -1, offset = 0;
                var terms = indexString!.Split(',', StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < terms.Length; i++)
                    if (terms[i] == "Limit") limit = arguments[i].Value.Integer;
                    else offset = Math.Max(0, arguments[i].Value.Integer);
                _row = offset + 1;
                _end = limit < 0 ? 10 : Math.Min(10, offset + limit);
            }
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void DroppingAnUnopenedUnionArmInvalidatesItsInstance(bool rollback)
    {
        using var db = Database.Open(":memory:");
        var module = new LifetimeModule();
        db.RegisterModule("lifetime", module);
        db.Execute("CREATE TABLE t(k); INSERT INTO t VALUES(1),(2),(3); CREATE VIRTUAL TABLE v USING lifetime");
        if (rollback) db.Execute("BEGIN");
        using (var reader = db.Prepare("SELECT k FROM t UNION ALL SELECT k FROM v").Statement!)
        {
            Assert.That(reader.Step(), Is.EqualTo(ResultCode.Row));
            Assert.That(reader.GetInt64(0), Is.EqualTo(1));
            Assert.That(reader.Step(), Is.EqualTo(ResultCode.Row));
            Assert.That(reader.GetInt64(0), Is.EqualTo(2));
            db.Execute("DROP TABLE v");
            Assert.That(module.Tables[0].Destroyed, Is.True);
            Assert.That(reader.Step(), Is.EqualTo(ResultCode.Row));
            Assert.That(reader.GetInt64(0), Is.EqualTo(3));
            Assert.That(reader.Step(), Is.EqualTo(ResultCode.Locked));
            Assert.That(module.Tables[0].Events, Does.Not.Contain("open"));
        }
        if (rollback) db.Execute("ROLLBACK");
        else db.Execute("CREATE VIRTUAL TABLE v USING lifetime");
        Assert.That(db.Query("SELECT k FROM v").Select(row => row[0].Integer), Is.EqualTo(new long[] { 1, 2, 3 }));
        Assert.That(module.Tables, Has.Count.EqualTo(2), "A restored definition connects a new instance");
    }

    [Test]
    public void AnOpenedVirtualReaderPreventsDestructionUntilReset()
    {
        using var db = Database.Open(":memory:");
        var module = new LifetimeModule();
        db.RegisterModule("lifetime", module);
        db.Execute("CREATE VIRTUAL TABLE v USING lifetime");
        using var reader = db.Prepare("SELECT k FROM v").Statement!;
        Assert.That(reader.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(Assert.Throws<EngineException>(() => db.Execute("DROP TABLE v"))!.Code, Is.EqualTo(ResultCode.Locked));
        Assert.That(module.Tables[0].Destroyed, Is.False);
        Assert.That(reader.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(reader.GetInt64(0), Is.EqualTo(2));
        reader.Reset();
        db.Execute("DROP TABLE v");
        Assert.That(module.Tables[0].Destroyed, Is.True);
    }

    private sealed class LifetimeModule : VirtualTableModule
    {
        internal readonly List<DemandTable> Tables = [];
        public override VirtualTable Connect(VirtualTableContext context, IReadOnlyList<string> arguments)
        {
            var table = new DemandTable(false);
            Tables.Add(table);
            return table;
        }
    }

    [TestCase(false, "", 0UL)]
    [TestCase(false, " WHERE rowid=2", 0UL)]
    [TestCase(false, " WHERE k=2", 1UL)]
    [TestCase(true, "", 1UL)]
    [TestCase(true, " WHERE k=2", 1UL)]
    public void DeletePlansBeforeBeginAndReadsOnlyItsIdentityAndPredicate(bool withoutRowid, string where, ulong used)
    {
        using var db = Database.Open(":memory:");
        var module = new DemandModule(withoutRowid);
        db.RegisterModule("demand", module);
        db.Execute("CREATE VIRTUAL TABLE v USING demand");
        module.Table.Events.Clear();
        db.Execute("DELETE FROM v" + where);
        Assert.That(module.Table.ColumnsUsed, Is.EqualTo(used));
        Assert.That(module.Table.Events.Take(4), Is.EqualTo(new[] { "plan", "begin", "open", "filter" }));
        Assert.That(module.Table.Events, Does.Not.Contain("column:1"), "Unneeded payload must not be decoded");
        Assert.That(module.Table.Deleted, Is.EqualTo(where.Length == 0 ? new long[] { 1, 2, 3 } : [2L]));
        Assert.That(db.Changes, Is.EqualTo(module.Table.Deleted.Count));
    }

    private sealed class DemandModule(bool withoutRowid) : VirtualTableModule
    {
        internal readonly DemandTable Table = new(withoutRowid);
        public override VirtualTable Connect(VirtualTableContext context, IReadOnlyList<string> arguments) => Table;
    }

    private sealed class DemandTable(bool withoutRowid) : VirtualTable
    {
        internal readonly List<string> Events = [];
        internal readonly List<long> Deleted = [];
        internal ulong ColumnsUsed;
        internal bool Destroyed;
        internal Action? OnPlan;
        public override string Declaration => "CREATE TABLE x(k INTEGER PRIMARY KEY,payload BLOB)" + (withoutRowid ? " WITHOUT ROWID" : "");
        public override bool ReadOnly => false;
        public override void BestIndex(VirtualIndexInfo info)
        {
            OnPlan?.Invoke();
            Events.Add("plan");
            ColumnsUsed = info.ColumnsUsed;
        }
        public override void Begin() => Events.Add("begin");
        public override VirtualTableCursor Open()
        {
            Assert.That(Destroyed, Is.False, "A destroyed instance cannot open another cursor");
            Events.Add("open");
            return new DemandCursor(this);
        }
        public override void Destroy() => Destroyed = true;
        public override long Update(VirtualTableUpdate update)
        {
            Assert.That(update.Delete, Is.True);
            Deleted.Add(withoutRowid ? update.OldKey!.Value.Integer : update.OldRowId!.Value);
            return 0;
        }
    }

    private sealed class DemandCursor(DemandTable table) : VirtualTableCursor
    {
        private long _row;
        public override bool Eof => _row > 3;
        public override long RowId => _row;
        public override void Filter(int indexNumber, string? indexString, IReadOnlyList<VirtualTableArgument> arguments)
        {
            table.Events.Add("filter");
            _row = 1;
        }
        public override SqlValue Column(int ordinal)
        {
            table.Events.Add("column:" + ordinal);
            return ordinal == 0 ? SqlValue.FromInteger(_row) : SqlValue.FromBlob(new byte[1 << 20]);
        }
        public override void Next() => _row++;
    }
}
