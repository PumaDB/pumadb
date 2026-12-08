extern alias Native;

using System.Text;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19FileOpenContractTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
            yield return new TestCaseData(mode).SetName($"M19Equivalent[misc5-4.1:{mode}]");
    }

    [TestCaseSource(nameof(Cases))]
    public void SmallNonDatabaseFileIsRejectedWithoutOverwritingItsBytes(Durability durability)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-small-file-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            // Exact original Tcl `puts` payload, including its final newline.
            byte[] bytes = Encoding.UTF8.GetBytes("This is not really a database\n");
            string np = Path.Combine(folder, "native.db"), mp = Path.Combine(folder, "managed.db");
            File.WriteAllBytes(np, bytes); File.WriteAllBytes(mp, bytes);
            using (var native = new NativeConnection("Data Source=" + np + ";Pooling=False"))
            {
                native.Open(); // sqlite3_open defers header validation to SQL.
                var error = Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(native, "CREATE TABLE t1(a,b,c)"));
                Assert.That(error!.SqliteErrorCode, Is.EqualTo((int)ResultCode.NotADatabase));
                Assert.That(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string(), Is.EqualTo("file is not a database"));
            }
            // The managed API validates the header while opening; journal
            // selection has not begun in either requested durability mode.
            var managed = Assert.Throws<EngineException>(() =>
            {
                using var unexpected = Database.Open(mp, new() { Storage = new() { Durability = durability } });
            });
            Assert.That(managed!.Code, Is.EqualTo(ResultCode.NotADatabase));
            Assert.That(managed.Message, Is.EqualTo("file is not a database"));
            Assert.That(File.ReadAllBytes(np), Is.EqualTo(bytes));
            Assert.That(File.ReadAllBytes(mp), Is.EqualTo(bytes));
            Assert.That(Directory.GetFiles(folder).Select(Path.GetFileName), Is.EquivalentTo(new[] { "native.db", "managed.db" }));
        }
        finally { Directory.Delete(folder, true); }
    }
}
