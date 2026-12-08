using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class M19InvalidUtfSchemaTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void InvalidUtfVirtualNamesHaveExplicitNormalizedCatalogOwnership(Durability durability)
    {
        string directory = StorageTests.NewDirectory();
        try
        {
            byte[] create = [.. "CREATE VIRTUAL TABLE "u8, 0xc8, .. " USING fts4"u8];
            byte[] collision = [.. "CREATE VIRTUAL TABLE "u8, 0xc9, .. " USING s"u8];
            using var native = new NativeDatabase();
            native.Execute("PRAGMA encoding='UTF16'");
            native.Execute(create);
            var reference = Assert.Throws<InvalidOperationException>(() => native.Execute(collision));
            Assert.That(reference!.Message, Does.StartWith("SQLite 11: malformed database schema").And.Contain("already exists"));

            string path = Path.Combine(directory, "owned.db");
            using (var db = Database.Open(path, new() { Storage = new() { Durability = durability } }))
            {
                db.Execute("PRAGMA encoding='UTF16'");
                Assert.That(db.TryExecute(create), Is.EqualTo(ResultCode.Ok));
                var before = db.Query("SELECT type,name,tbl_name,sql FROM sqlite_schema ORDER BY name");
                Assert.That(db.Query("SELECT name FROM sqlite_schema WHERE sql LIKE 'CREATE VIRTUAL%'")[0][0].GetText(),
                    Is.EqualTo("\ufffd"));
                Assert.That(db.TryExecute(collision), Is.EqualTo(ResultCode.Error));
                Assert.That(db.LastError?.Message, Is.EqualTo("no such module: s"));
                Assert.That(db.Query("SELECT type,name,tbl_name,sql FROM sqlite_schema ORDER BY name")
                        .SelectMany(row => row.Select(value => value.GetText())),
                    Is.EqualTo(before.SelectMany(row => row.Select(value => value.GetText()))));
                // Owned catalog strings normalize the invalid identifier before
                // their UTF-16 storage round trip. Prove the resulting image is
                // usable by SQLite, instead of accepting an arbitrary error.
                db.Execute("INSERT INTO \"\ufffd\" VALUES('retained payload')");
                Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
            }
            using var persisted = new NativeDatabase(path);
            Assert.That(persisted.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
            Assert.That(persisted.Query("SELECT * FROM \"\ufffd\" WHERE \"\ufffd\" MATCH 'retained'").Rows[0][0].Text,
                Is.EqualTo("retained payload"));
        }
        finally { Directory.Delete(directory, true); }
    }
}
