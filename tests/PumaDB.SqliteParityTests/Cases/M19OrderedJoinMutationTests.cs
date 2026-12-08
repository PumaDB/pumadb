extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19OrderedJoinMutationTests
{
    [TestCase("", Durability.Normal), TestCase("", Durability.Full)]
    [TestCase(" WHERE rowid=2", Durability.Normal), TestCase(" WHERE rowid=2", Durability.Full)]
    [TestCase(" WHERE rowid=1", Durability.Normal), TestCase(" WHERE rowid=1", Durability.Full)]
    [TestCase(" WHERE rowid=3", Durability.Normal), TestCase(" WHERE rowid=3", Durability.Full)]
    public void OriginalDelete9OrderedJoinObservesWritesBetweenReturnedRows(string where, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t5(a,b);CREATE TABLE t6(c,d);" +
                "INSERT INTO t5 VALUES(1,2),(3,4),(5,6);INSERT INTO t6 VALUES('a','b'),('c','d');" +
                "CREATE INDEX i5 ON t5(a);CREATE INDEX i6 ON t6(c)";
            const string sql = "SELECT t5.rowid AS r,c,d FROM t5,t6 ORDER BY a";
            const string prefix = "DELETE FROM t5";
            Execute(native, setup); db.Execute(setup);
            using var statement = db.Prepare(sql).Statement!;
            TestContext.Out.WriteLine(string.Join('\n', statement.GetQueryPlan().Select(p => p.Detail)));
            for (int repeat = 0; repeat < 2; repeat++)
            {
                Execute(native, "SAVEPOINT s"); db.Execute("SAVEPOINT s");
                var expected = new List<Cell[]>(); var actual = new List<Cell[]>();
                int nativeCalls = 0, managedCalls = 0;
                using (var command = native.CreateCommand())
                {
                    command.CommandText = sql;
                    using var reader = command.ExecuteReader();
                    while (reader.Read())
                    {
                        Cell[] row = Enumerable.Range(0, reader.FieldCount).Select(i => Cell.From(reader.GetValue(i))).ToArray();
                        if (row[0].ToValue() is 2L) { Execute(native, prefix + where); nativeCalls++; }
                        expected.Add(row);
                    }
                }
                ResultCode code;
                while ((code = statement.Step()) == ResultCode.Row)
                {
                    Cell[] row = Enumerable.Range(0, statement.ColumnCount).Select(i => CellValue(statement.CopyValue(i))).ToArray();
                    if (row[0].ToValue() is 2L) { db.Execute(prefix + where); managedCalls++; }
                    actual.Add(row);
                }
                Assert.That(code, Is.EqualTo(ResultCode.Done), db.LastError?.Message);
                object?[][] golden = where switch
                {
                    "" => [[1L,"a","b"],[1L,"c","d"],[2L,"a","b"],[null,"c","d"]],
                    " WHERE rowid=2" => [[1L,"a","b"],[1L,"c","d"],[2L,"a","b"],[null,"c","d"],[3L,"a","b"],[3L,"c","d"]],
                    " WHERE rowid=1" => [[1L,"a","b"],[1L,"c","d"],[2L,"a","b"],[2L,"c","d"],[3L,"a","b"],[3L,"c","d"]],
                    _ => [[1L,"a","b"],[1L,"c","d"],[2L,"a","b"],[2L,"c","d"]]
                };
                Compare.Rows(golden.Select(r => r.Select(Cell.From).ToArray()).ToArray(), expected.ToArray(), "ordered");
                Compare.Rows(expected.ToArray(), actual.ToArray(), "ordered");
                Assert.That(managedCalls, Is.EqualTo(nativeCalls));
                Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.Zero);
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                foreach (string check in new[] { "SELECT rowid,* FROM t5 ORDER BY rowid", "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check" })
                    Compare.Rows(Query(native, check), db.Query(check).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
                Execute(native, "ROLLBACK TO s;RELEASE s"); db.Execute("ROLLBACK TO s;RELEASE s");
            }
        });
    }
}
