using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19SchemaRelocationTests
{
    [TestCase(Durability.Normal, 1)]
    [TestCase(Durability.Full, 1)]
    [TestCase(Durability.Normal, 2)]
    [TestCase(Durability.Full, 2)]
    public void DroppingSeveralRootsDoesNotResurrectADeletedIndex(Durability durability, int vacuum)
    {
        string directory = Path.Combine(Path.GetTempPath(), "puma-drop-roots-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string sql = $"PRAGMA auto_vacuum={vacuum};" +
                "CREATE TABLE doomed(k PRIMARY KEY,v UNIQUE);" +
                "CREATE TABLE survivor(a INTEGER PRIMARY KEY,b);" +
                "CREATE TABLE tail(c PRIMARY KEY,d);" +
                "INSERT INTO doomed VALUES('gone',zeroblob(10000));" +
                "INSERT INTO survivor VALUES(7,'retained');INSERT INTO tail VALUES('key','tail');" +
                "BEGIN;DROP TABLE doomed;CREATE TABLE after_drop(x);INSERT INTO after_drop VALUES(99);COMMIT;";
            const string catalog = "SELECT group_concat(type||':'||name,'|') FROM (SELECT type,name FROM sqlite_schema ORDER BY type,name)";
            using var native = new NativeDatabase(Path.Combine(directory, "native.db"));
            native.Execute("PRAGMA journal_mode=WAL;" + sql);
            string expected = native.Query(catalog).Rows[0][0].Text!;
            string path = Path.Combine(directory, "managed.db");
            var options = new DatabaseOptions();
            using (var db = Database.Open(path, options with { Storage = options.Storage with { Durability = durability } }))
            {
                db.Execute(sql);
                Assert.That(db.Query(catalog)[0][0].GetText(), Is.EqualTo(expected));
            }
            using var reopened = Database.Open(path);
            Assert.That(reopened.Query(catalog)[0][0].GetText(), Is.EqualTo(expected));
            Assert.That(reopened.Query("SELECT b||':'||d||':'||x FROM survivor,tail,after_drop")[0][0].GetText(),
                Is.EqualTo("retained:tail:99"));
            Assert.That(reopened.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        }
        finally { Directory.Delete(directory, true); }
    }
}
