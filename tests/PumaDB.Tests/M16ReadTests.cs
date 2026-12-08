using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.BenchmarkFixtures;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M16ReadTests
{
    private static IEnumerable<TestCaseData> Queries() => M16Fixtures.Reads.Select(c => new TestCaseData(c.Sql).SetName("M16_" + c.Name));

    [TestCaseSource(nameof(Queries))]
    public void ReadProbesMatchPinnedNativeAndReset(string sql)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        string setup = M16Fixtures.Setup(1000); db.Execute(setup); native.Execute(setup);
        using var statement = db.Prepare(sql).Statement!;
        for (int repeat = 0; repeat < 2; repeat++)
        {
            var rows = new List<PumaDB.Values.SqlValue[]>(); ResultCode code;
            while ((code = statement.Step()) == ResultCode.Row)
                rows.Add(Enumerable.Range(0, statement.ColumnCount).Select(statement.CopyValue).ToArray());
            Assert.That(code, Is.EqualTo(ResultCode.Done), db.LastError?.Message);
            SqlEngineTests.AssertRows(native.Query(sql).Rows, rows);
            Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
        }
    }
}
