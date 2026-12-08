using System.Text.Json;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19")]
internal sealed class M19ForeignKeyOriginalTests
{
    private static readonly Lazy<JsonElement[]> Reviews = new(() =>
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        return document.RootElement.GetProperty("files").EnumerateArray().Where(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19ForeignKeyOriginalTests.cs", StringComparison.Ordinal))
            .Select(f => f.Clone()).ToArray();
    });
    private readonly M19OriginalSchedule _schedule = new();

    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (var source in Reviews.Value)
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(source.GetProperty("path").GetString()!, item.Clone(), parameter.GetProperty("durability").GetString()!)
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    private static IEnumerable<TestCaseData> ExcludedCases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/exclusions.json")));
        foreach (var source in Reviews.Value)
        {
            string path = source.GetProperty("path").GetString()!;
            var review = document.RootElement.GetProperty("sources").GetProperty(path);
            Assert.That(review.GetProperty("sourceSha256").GetString(), Is.EqualTo(source.GetProperty("sourceSha256").GetString()));
            foreach (var item in review.GetProperty("cases").EnumerateArray())
                yield return new TestCaseData(item.GetProperty("reason").GetString()!)
                    .SetName($"M19Excluded[{path}/{item.GetProperty("id").GetString()}]");
        }
    }

    [TestCaseSource(nameof(ExcludedCases))]
    public void PrivateRenameHelperIsOutsideThePublicApi(string reason) => Assert.Ignore(reason);

    [TestCaseSource(nameof(Cases))]
    public void CompleteOriginalForeignKeySchedule(string path, JsonElement item, string mode)
    {
        var source = Reviews.Value.Single(f => f.GetProperty("path").GetString() == path);
        _schedule.Verify(source, item, mode, () => CheckWork(Enum.Parse<Durability>(mode), path.Contains("without_rowid", StringComparison.Ordinal)));
    }

    private static void CheckWork(Durability mode, bool withoutRowid)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            string suffix = withoutRowid ? " WITHOUT ROWID" : "";
            Both("PRAGMA foreign_keys=ON;CREATE TABLE pp(a PRIMARY KEY,b)" + suffix + ";" +
                "CREATE TABLE cc(x,y REFERENCES pp DEFERRABLE INITIALLY DEFERRED);" +
                "INSERT INTO pp VALUES(1,'one'),(2,'two');INSERT INTO cc VALUES('neung',1),('song',2)");
            // Original 15.1.2/.3/.4/.6/.7, with real progress work instead
            // of a fabricated value for SQLite's private seek/found counters.
            Bounded("INSERT INTO pp VALUES(3,'three')", 64);
            Both("BEGIN;INSERT INTO cc VALUES('see',4)");
            Bounded("INSERT INTO pp VALUES(5,'five')", 64);
            Both("DELETE FROM cc WHERE x='see'");
            Bounded("INSERT INTO pp VALUES(6,'six')", 64);
            Both("COMMIT;BEGIN");
            Bounded("DELETE FROM cc WHERE x='neung';ROLLBACK", 64);
            Both("BEGIN;DELETE FROM pp WHERE a=2");
            Bounded("DELETE FROM cc WHERE x='neung';ROLLBACK", 64);
            Check("SELECT * FROM pp ORDER BY a"); Check("SELECT * FROM cc ORDER BY x");
            Both("BEGIN;WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<1024) " +
                "INSERT INTO cc SELECT 'extra'||x,1 FROM n;COMMIT");
            Bounded("INSERT INTO pp VALUES(7,'seven')", 64);
            Both("BEGIN;INSERT INTO cc VALUES('missing',99)");
            Bounded("INSERT INTO pp VALUES(8,'eight')", 64);
            var failure = Assert.Throws<EngineException>(() => db.Execute("COMMIT"));
            Assert.That(failure!.Code, Is.EqualTo(ResultCode.ConstraintForeignKey));
            Assert.Catch<Exception>(() => Execute(native, "COMMIT"));
            Both("INSERT INTO pp VALUES(99,'repaired');COMMIT");
            Check("SELECT * FROM cc ORDER BY x"); Check("PRAGMA foreign_key_check"); Check("PRAGMA integrity_check");

            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
            void Check(string sql) => Compare.Rows(M19DeleteLegacyTests.All(native, sql), M19DeleteLegacyTests.All(db, sql), "ordered");
            void Bounded(string sql, int maximum)
            {
                long work = 0;
                Execute(native, sql);
                db.SetProgressHandler(1, () => { work++; return false; });
                try { db.Execute(sql); }
                finally { db.SetProgressHandler(0, null); }
                Assert.That(work, Is.LessThan(maximum), sql + ": unrelated child rows must not add a scan");
                Check("SELECT changes(),total_changes(),last_insert_rowid()");
            }
        });
    }
}
