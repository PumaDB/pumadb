// Adapted from SQLite 3.53.4 test/null.test and test/coalesce.test.
// The authors disclaim copyright. See Upstream/NOTICE.md and cases.json
// for original IDs, source hashes, setup dependencies and adaptation notes.
extern alias Native;
using System.Data.Common;
using System.Globalization;
using SqliteConnection = PumaDB.SqliteParity.ManagedConnection;
using SqliteException = PumaDB.SqliteParity.ManagedException;
using SqliteBlob = PumaDB.SqliteParity.ManagedBlob;
using ReferenceConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;

namespace PumaDB.SqliteParityTests;

[TestFixture, Category("SqliteParity"), Category("Fast"), NonParallelizable]
internal sealed class NullAndCoalesceTests
{
    private const string NullSetup = """
        CREATE TABLE t1(a,b,c);
        INSERT INTO t1 VALUES(1,0,0),(2,0,1),(3,1,0),(4,1,1),
          (5,NULL,0),(6,NULL,1),(7,NULL,NULL);
        """;
    private const string CoalesceSetup = """
        CREATE TABLE t1(a INTEGER PRIMARY KEY,b,c,d);
        INSERT INTO t1 VALUES(1,NULL,NULL,NULL),(2,2,99,99),(3,NULL,3,99),
          (4,NULL,NULL,4),(5,NULL,NULL,NULL),(6,22,99,99),(7,NULL,33,99),(8,NULL,NULL,44);
        """;

    internal sealed record Port(string Id, string Setup, string Query, object?[][] Expected);
    private static IEnumerable<TestCaseData> Cases()
    {
        Port[] ports = [
            new("null-3.1", NullSetup, "SELECT count(*),count(b),count(c),sum(b),sum(c),avg(b),avg(c),min(b),max(b) FROM t1", [[7L,4L,6L,2L,3L,0.5d,0.5d,0L,1L]]),
            new("null-3.2", NullSetup, "SELECT sum(b),total(b) FROM t1 WHERE b<0", [[null,0.0d]]),
            new("null-5.1", NullSetup, "SELECT DISTINCT b FROM t1 ORDER BY b", [[null],[0L],[1L]]),
            new("coalesce-1.0", CoalesceSetup, "SELECT coalesce(b,c,d) FROM t1 ORDER BY a", [[null],[2L],[3L],[4L],[null],[22L],[33L],[44L]]),
            new("coalesce-1.1", CoalesceSetup, "SELECT coalesce(d+c+b,d+c,d) FROM t1 ORDER BY a", [[null],[200L],[102L],[4L],[null],[220L],[132L],[44L]]),
            new("coalesce-1.2", CoalesceSetup, "SELECT ifnull(d+c+b,ifnull(d+c,d)) FROM t1 ORDER BY a", [[null],[200L],[102L],[4L],[null],[220L],[132L],[44L]]),
            new("coalesce-1.8", CoalesceSetup, "SELECT coalesce(CASE WHEN b=2 THEN 123 END,CASE WHEN b=3 THEN 234 END,CASE WHEN c=3 THEN 345 WHEN c=33 THEN 456 END,d) FROM t1 ORDER BY a", [[null],[123L],[345L],[4L],[null],[99L],[456L],[44L]])
        ];
        foreach (var port in ports)
            yield return AdmissionLanes.Case(new TestCaseData(port), "SQLiteParity[" + port.Id + "]")
                .SetProperty("UpstreamId", port.Id).SetProperty("UpstreamVersion", "3.53.4");
    }

    [TestCaseSource(nameof(Cases))]
    public void PreservesOriginalExpectationAndNativeTypes(Port port)
    {
        using var actual = new SqliteConnection("Data Source=:memory:;Pooling=False");
        using var reference = new ReferenceConnection("Data Source=:memory:;Pooling=False");
        actual.Open(); reference.Open();
        var expected = port.Expected.Select(row => row.Select(Cell).ToArray()).ToArray();
        Assert.That(Run(reference, port), Is.EqualTo(expected), "Original upstream expectation on the pinned native engine");
        Assert.That(Run(actual, port), Is.EqualTo(expected), "PumaDB storage classes, values, row boundaries and order");
    }

    private static string[][] Run(DbConnection connection, Port port)
    {
        bool reduced = PumaDB.Testing.TestSynchronous.Apply(connection, applicable: true);
        TestContext.Out.WriteLine($"syncMode={PumaDB.Testing.TestSynchronous.Mode}; reducedSync={reduced}");
        using var setup = connection.CreateCommand();
        setup.CommandTimeout = 5; setup.CommandText = port.Setup; setup.ExecuteNonQuery();
        using var command = connection.CreateCommand();
        command.CommandTimeout = 5; command.CommandText = port.Query;
        using var reader = command.ExecuteReader();
        var rows = new List<string[]>();
        while (reader.Read())
        {
            Assert.That(rows.Count, Is.LessThan(100), "Pilot result bound");
            rows.Add(Enumerable.Range(0, reader.FieldCount).Select(i => Cell(reader.GetValue(i))).ToArray());
        }
        Assert.That(reader.NextResult(), Is.False, "Pilot expects one result set");
        return rows.ToArray();
    }

    private static string Cell(object? value) => value switch
    {
        null or DBNull => "null",
        long integer => "integer:" + integer.ToString(CultureInfo.InvariantCulture),
        double real => "real:" + BitConverter.DoubleToInt64Bits(real).ToString("x16", CultureInfo.InvariantCulture),
        string text => "text:" + text,
        byte[] blob => "blob:" + Convert.ToHexString(blob),
        _ => throw new InvalidOperationException("Unexpected SQLite storage value: " + value.GetType())
    };
}
