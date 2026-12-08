extern alias Native;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19TableFunctionJoinTests
{
    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void VolatileTableArgumentsAreEvaluatedAtFilterAfterTheirDependenciesExist(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE one(x);INSERT INTO one VALUES(1),(2)";
            Execute(native, setup); db.Execute(setup);
            int phase = 1, managedCalls = 0, nativeCalls = 0;
            native.CreateFunction<long, string>("payload", value =>
            {
                nativeCalls++;
                return $"[{phase * 10 + value},{phase * 10 + value + 1}]";
            }, isDeterministic: false);
            using var callback = db.RegisterScalar("payload", 1, (context, arguments) =>
            {
                managedCalls++;
                long value = arguments[0].ToInteger();
                context.SetResult(PumaDB.Values.SqlValue.FromText($"[{phase * 10 + value},{phase * 10 + value + 1}]"));
            });
            foreach (string from in new[] {
                "one,json_each(payload(1)) e",
                "json_each(payload(1)) e,one",
                "one LEFT JOIN json_each(payload(1)) e",
                "one,json_each(payload(one.x)) e",
                "json_each(payload(one.x)) e,one",
                "one LEFT JOIN json_each(payload(one.x)) e" })
            {
                string sql = "SELECT one.x,e.value FROM " + from + " ORDER BY one.x,e.value";
                managedCalls = 0;
                using var statement = db.Prepare(sql).Statement!;
                Assert.That(statement, Is.Not.Null, sql);
                Assert.That(managedCalls, Is.Zero, "Preparing a volatile argument must not execute it");
                for (phase = 1; phase <= 2; phase++)
                {
                    managedCalls = nativeCalls = 0;
                    var expected = Query(native, sql);
                    Compare.Rows(expected, Read(statement), "ordered", sql);
                    Assert.That(managedCalls, Is.InRange(1, 2), "Evaluate once per actual outer-loop filter");
                    Assert.That(nativeCalls, Is.InRange(1, 2));
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void TableArgumentsUseTheirOwnOuterJoinScopeAndDependencies(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            const string setup = """
                CREATE TABLE docs(id INTEGER PRIMARY KEY,j);
                INSERT INTO docs VALUES(1,'[1,2]'),(2,'[]'),(3,NULL),(4,'{"x":3}');
                CREATE TABLE one(x);INSERT INTO one VALUES(1),(2);
                CREATE TABLE zero(y);
                """;
            Execute(native, setup); db.Execute(setup);
            foreach (string from in new[] {
                "one LEFT JOIN json_each(docs.j) e, docs",
                "one LEFT JOIN json_each(docs.j) e ON e.value>1, docs",
                "zero LEFT JOIN json_each(docs.j) e, docs",
                "one LEFT JOIN json_each(docs.j) e, docs LEFT JOIN zero",
                "json_each(docs.j) e, docs LEFT JOIN one",
                "docs LEFT JOIN json_each(docs.j) e" })
            {
                string sql = "SELECT docs.id,e.key,e.value FROM " + from + " ORDER BY docs.id,e.key,e.value";
                var expected = Query(native, sql);
                using var statement = db.Prepare(sql).Statement;
                Assert.That(statement, Is.Not.Null, sql + ": " + db.LastError?.Message);
                for (int repeat = 0; repeat < 2; repeat++)
                { Compare.Rows(expected, Read(statement!), "ordered", sql); Assert.That(statement!.Reset(), Is.EqualTo(ResultCode.Ok)); }
            }
            foreach (string sql in new[] {
                "SELECT * FROM json_each(docs.j) LEFT JOIN docs",
                "SELECT * FROM json_each(docs.j),one LEFT JOIN docs",
                "SELECT * FROM json_each(docs.j) RIGHT JOIN docs",
                "SELECT * FROM json_each(docs.j) FULL JOIN docs",
                "SELECT * FROM one LEFT JOIN json_each(docs.j) e ON one.x=docs.id,docs" })
            {
                Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Query(native, sql));
                string message = SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string();
                Assert.That(db.Prepare(sql).Code, Is.EqualTo(ResultCode.Error), sql);
                Assert.That(db.LastError?.Message, Is.EqualTo(message), sql);
            }
        });
    }
}
