extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19JoinPredicateBoundaryTests
{
    private const string Setup = "PRAGMA automatic_index=OFF;CREATE TABLE a(v);CREATE TABLE b(v,keep);" +
        "INSERT INTO a VALUES('a');INSERT INTO b VALUES('a',1)";

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void CursorLocalRejectionMustNotHideAnEarlierLikeError(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Execute(native, Setup); db.Execute(Setup);
            const string sql = "SELECT a.v FROM a CROSS JOIN b WHERE a.v LIKE b.v ESCAPE 'xy' AND b.keep=0";
            Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Query(native, sql));
            string expected = SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string();
            Assert.That(Assert.Throws<EngineException>(() => db.Query(sql))!.Message, Is.EqualTo(expected));
        });
    }

    [TestCase("like", Durability.Normal), TestCase("collation", Durability.Normal), TestCase("scalar", Durability.Normal)]
    [TestCase("like", Durability.Full), TestCase("collation", Durability.Full), TestCase("scalar", Durability.Full)]
    public void CursorLocalRejectionRetainsLikeAndCollationCallbacks(string kind, Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Execute(native, Setup); db.Execute(Setup);
            int managedCalls = 0, nativeCalls = 0;
            bool collation = kind == "collation";
            string function = kind == "like" ? "like" : "tracked";
            using var callback = collation ? db.RegisterCollation("tracked", (left, right) =>
                { managedCalls++; return left.SequenceCompareTo(right); }) :
                db.RegisterScalar(function, 2, (context, _) => { managedCalls++; context.SetResult(1L); });
            if (collation) native.CreateCollation("tracked", (left, right) =>
                { nativeCalls++; return string.CompareOrdinal(left, right); });
            else native.CreateFunction<string, string, long>(function, (_, _) => { nativeCalls++; return 1L; });
            string predicate = kind switch
            {
                "collation" => "a.v=b.v COLLATE tracked", "like" => "a.v LIKE b.v", _ => "tracked(a.v,b.v)"
            };
            foreach (bool callbackFirst in new[] { true, false })
            {
                string sql = "SELECT a.v FROM a CROSS JOIN b WHERE " +
                    (callbackFirst ? predicate + " AND b.keep=0" : "b.keep=0 AND " + predicate);
                using var statement = db.Prepare(sql).Statement!;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    nativeCalls = managedCalls = 0;
                    Compare.Rows(Query(native, sql), Read(statement), "ordered");
                    Assert.That(nativeCalls, Is.EqualTo(callbackFirst ? 1 : 0), "Preserve the original predicate order");
                    Assert.That(managedCalls, Is.EqualTo(nativeCalls));
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void OrdinaryRejectionPrecedesCorrelatedSubqueryErrorsAndCallbacks(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Execute(native, Setup); db.Execute(Setup);
            int managedCalls = 0, nativeCalls = 0;
            using var callback = db.RegisterScalar("tracked", 0, (context, _) =>
                { managedCalls++; context.SetResult(1L); });
            native.CreateFunction<long>("tracked", () => { nativeCalls++; return 1L; });
            foreach (string expression in new[] { "abs(-9223372036854775808)", "tracked()" })
            foreach (bool subqueryFirst in new[] { true, false })
            foreach (string predicate in new[]
            {
                "(SELECT " + expression + " WHERE a.v=b.v)>0",
                "EXISTS(SELECT 1 WHERE a.v=b.v AND " + expression + ">0)",
                "((SELECT " + expression + " WHERE a.v=b.v)>0 OR a.v<>b.v)"
            })
            {
                string sql = "SELECT a.v FROM a CROSS JOIN b WHERE " +
                    (subqueryFirst ? predicate + " AND b.keep=0" : "b.keep=0 AND " + predicate);
                using var statement = db.Prepare(sql).Statement!;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    nativeCalls = managedCalls = 0;
                    var expected = Query(native, sql);
                    Assert.That(expected, Is.Empty, "wherecode.c delays correlated subquery restrictions");
                    Compare.Rows(expected, Read(statement), "ordered");
                    Assert.That(nativeCalls, Is.Zero);
                    Assert.That(managedCalls, Is.Zero);
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void AcceptedOrdinaryFiltersRetainCorrelatedCallbacks(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Execute(native, Setup); db.Execute(Setup);
            int managedCalls = 0, nativeCalls = 0;
            using var callback = db.RegisterScalar("tracked", 0, (context, _) =>
                { managedCalls++; context.SetResult(1L); });
            native.CreateFunction<long>("tracked", () => { nativeCalls++; return 1L; });
            foreach (string predicate in new[]
            {
                "(SELECT tracked() WHERE a.v=b.v)>0",
                "EXISTS(SELECT 1 WHERE a.v=b.v AND tracked()>0)",
                "((SELECT tracked() WHERE a.v=b.v)>0 OR a.v<>b.v)"
            })
            {
                string sql = "SELECT a.v FROM a CROSS JOIN b WHERE " + predicate + " AND b.keep=1";
                using var statement = db.Prepare(sql).Statement!;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    nativeCalls = managedCalls = 0;
                    var expected = Query(native, sql);
                    Assert.That(expected, Has.Length.EqualTo(1));
                    Compare.Rows(expected, Read(statement), "ordered");
                    Assert.That(nativeCalls, Is.EqualTo(1));
                    Assert.That(managedCalls, Is.EqualTo(nativeCalls));
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
        });
    }

    [TestCase(Durability.Normal, false), TestCase(Durability.Full, false)]
    [TestCase(Durability.Normal, true), TestCase(Durability.Full, true)]
    public void OuterCorrelatedFiltersStayBeforeLaterInnerRejection(Durability mode, bool deterministic)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Execute(native, Setup); db.Execute(Setup);
            int managedCalls = 0, nativeCalls = 0;
            using var callback = db.RegisterScalar("tracked", 1, (context, _) =>
                { managedCalls++; context.SetResult(1L); }, deterministic ? FunctionFlags.Deterministic : FunctionFlags.None);
            native.CreateFunction<string, long>("tracked", _ => { nativeCalls++; return 1L; }, isDeterministic: deterministic);
            const string sql = "SELECT a.v FROM a CROSS JOIN b WHERE (SELECT tracked(a.v) WHERE a.v='a')>0 AND b.keep=0";
            using var statement = db.Prepare(sql).Statement!;
            for (int repeat = 0; repeat < 2; repeat++)
            {
                nativeCalls = managedCalls = 0;
                var expected = Query(native, sql);
                Assert.That(expected, Is.Empty);
                Compare.Rows(expected, Read(statement), "ordered");
                Assert.That(nativeCalls, Is.EqualTo(1), "The outer loop evaluates its subquery before opening b");
                Assert.That(managedCalls, Is.EqualTo(nativeCalls));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            const string error = "SELECT a.v FROM a CROSS JOIN b WHERE (SELECT abs(-9223372036854775808) WHERE a.v='a')>0 AND b.keep=0";
            Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Query(native, error));
            string message = SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string();
            Assert.That(Assert.Throws<EngineException>(() => db.Query(error))!.Message, Is.EqualTo(message));
        });
    }
}
