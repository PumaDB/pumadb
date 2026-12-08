extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19AggregateEndpointTests
{
    [Test]
    public void BareAndWrappedExtremaRetainNullRowsTiesBoundsAndReprepare(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values("ASC", "DESC")] string direction,
        [Values("min", "max", "wrapped", "duplicate", "expression", "residual")] string shape)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t(k INT,v INT,label TEXT,flag INT);" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<256) " +
                "INSERT INTO t SELECT 1,CASE WHEN x<200 THEN NULL ELSE x-200 END,printf('r%03d',x),x%2 FROM n;" +
                "INSERT INTO t VALUES(1,1,'duplicate',1),(2,NULL,'a',0),(2,NULL,'b',1),(2,NULL,'c',1),(4,-10,'negative',1),(4,10,'positive',0);" +
                "CREATE INDEX iv ON t(k,v " + direction + ",label,flag);" +
                "CREATE INDEX ie ON t(k,abs(v) " + direction + ",label,flag)");
            string projection = shape switch
            {
                "min" => "label,min(v)", "max" => "label,max(v)",
                "wrapped" => "label||'!',coalesce(min(v),-1)+4",
                "duplicate" => "label,min(v),min(v)",
                "expression" => "label,min(abs(v))",
                _ => "label,min(v)"
            };
            string index = shape == "expression" ? "ie" : "iv";
            string sql = "SELECT " + projection + " FROM t INDEXED BY " + index + " WHERE k=?1" +
                (shape == "residual" ? " AND flag=1" : "");
            using var statement = db.Prepare(sql).Statement!;
            foreach (long key in new long[] { 1, 2, 3, 4, 1 }) Check(key, bounded: true);
            Both("SAVEPOINT s;INSERT INTO t VALUES(1,-99,'new-min',1);DELETE FROM t WHERE label='r256'");
            Check(1, bounded: true);
            Both("ROLLBACK TO s;RELEASE s"); Check(1, bounded: true);
            // Removing the chosen index invalidates the forced plan. The
            // same owned statement must recover after the index is restored.
            Both("DROP INDEX " + index);
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Error)); statement.Reset();
            Both("CREATE INDEX " + index + " ON t(k," + (shape == "expression" ? "abs(v)" : "v") + " " + direction + ",label,flag)");
            Check(1, bounded: true);

            void Check(long key, bool bounded)
            {
                Assert.That(statement.Bind(1, key), Is.EqualTo(ResultCode.Ok));
                using var command = native.CreateCommand(); command.CommandText = sql;
                command.Parameters.AddWithValue("?1", key);
                using var reader = command.ExecuteReader();
                var expected = new List<Cell[]>();
                while (reader.Read()) expected.Add(Enumerable.Range(0, reader.FieldCount).Select(i => Cell.From(reader.GetValue(i))).ToArray());
                long work = 0; db.SetProgressHandler(1, () => { work++; return false; });
                try { Compare.Rows(expected.ToArray(), Read(statement), "ordered", shape + "/" + direction + "/" + key); }
                finally { db.SetProgressHandler(0, null); }
                if (bounded) Assert.That(work, Is.LessThan(40), "Indexed extrema must not enumerate the 199-NULL prefix");
                Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.Zero);
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }

    [Test]
    public void OtherAggregatesFiltersAndHavingRetainAllRequiredInput(
        [Values(Durability.Normal, Durability.Full)] Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(v INT,label TEXT,flag INT);INSERT INTO t VALUES(NULL,'n',1),(1,'a',0),(2,'b',1),(3,'c',1);CREATE INDEX iv ON t(v,label,flag)";
            Execute(native, setup); db.Execute(setup);
            foreach (string sql in new[]
            {
                "SELECT label,min(v),count(v) FROM t",
                "SELECT label,min(v) FILTER(WHERE flag=1) FROM t",
                "SELECT label,min(v) FROM t HAVING count(*)=4",
                "SELECT label,min(v+1) FROM t",
                "SELECT label,min(v),max(v) FROM t"
            })
                Compare.Rows(Query(native, sql), M19DeleteLegacyTests.All(db, sql), "ordered");
        });
    }
}
