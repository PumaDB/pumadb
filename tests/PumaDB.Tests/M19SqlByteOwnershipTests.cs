using System.Text;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19SqlByteOwnershipTests
{
    [TestCase("STORED")]
    [TestCase("VIRTUAL")]
    public void MalformedLiteralBytesSurviveSchemaReopenAndAlter(string generated)
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-m19-utf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string filename = Path.Combine(directory, "puma.db");
        try
        {
            using var native = new NativeDatabase(Path.Combine(directory, "native.db"));
            byte[] create = [.. Encoding.UTF8.GetBytes("CREATE TABLE t(a TEXT DEFAULT('"), 0xff, 0xe2, 0x82,
                .. Encoding.UTF8.GetBytes("'),b AS(a||'"), 0xfe, .. Encoding.UTF8.GetBytes($"') {generated});INSERT INTO t DEFAULT VALUES;")];
            using (var db = Database.Open(filename))
            {
                native.Execute(create);
                Assert.That(db.TryExecute(create), Is.EqualTo(ResultCode.Ok), db.LastError?.Message);
                Compare(db, native, "SELECT hex(a),hex(b) FROM t");
            }
            using (var db = Database.Open(filename))
            {
                foreach (string sql in new[] {
                    "ALTER TABLE t RENAME COLUMN a TO renamed",
                    "ALTER TABLE t ADD COLUMN extra INT DEFAULT 7",
                    "ALTER TABLE t RENAME TO renamed_table",
                    "INSERT INTO renamed_table DEFAULT VALUES" })
                { native.Execute(sql); db.Execute(sql); }
                Compare(db, native, "SELECT hex(renamed),hex(b),extra FROM renamed_table ORDER BY rowid");
                Compare(db, native, "PRAGMA integrity_check");
            }
            using var interoperable = new NativeDatabase(filename);
            Assert.That(interoperable.Query("SELECT hex(renamed),hex(b),extra FROM renamed_table ORDER BY rowid").Rows
                .SelectMany(r => r).Select(v => v.Text ?? v.Integer.ToString()), Is.EqualTo(native.Query("SELECT hex(renamed),hex(b),extra FROM renamed_table ORDER BY rowid").Rows
                .SelectMany(r => r).Select(v => v.Text ?? v.Integer.ToString())));
        }
        finally { Directory.Delete(directory, true); }
    }

    private static void Compare(Database db, NativeDatabase native, string sql)
    {
        var expected = native.Query(sql);
        Assert.That(expected.ResultCode, Is.Zero, expected.Error);
        Assert.That(db.Query(sql).SelectMany(r => r).Select(v => v.GetText()),
            Is.EqualTo(expected.Rows.SelectMany(r => r).Select(v => v.Text ?? v.Integer.ToString())), sql);
    }
}
