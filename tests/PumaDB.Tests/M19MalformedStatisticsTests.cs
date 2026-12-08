using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class M19MalformedStatisticsTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void RtreeCanReadAnUnusualVirtualStat1WithTheRequiredColumns(Durability durability)
    {
        using var db = Database.Open(":memory:", new() { Storage = new() { Durability = durability } });
        using var native = new NativeDatabase();
        const string setup = """
            PRAGMA writable_schema=ON;
            CREATE VIRTUAL TABLE sqlite_stat1 USING fts5(tbl,idx,stat);
            PRAGMA writable_schema=OFF;
            INSERT INTO sqlite_stat1 VALUES('r_rowid',NULL,'1234');
            CREATE VIRTUAL TABLE r USING rtree(id,x0,x1);
            INSERT INTO r VALUES(1,2,3);
            """;
        native.Execute(setup);
        db.Execute(setup);
        var info = new VirtualIndexInfo([], [], 0, 0);
        db.ResolveTable(new("main", "r")).Virtual!.Table.BestIndex(info);
        Assert.That(info.EstimatedRows, Is.EqualTo(1234));
        BuiltinFunctionTests.AssertRows(native.Query("SELECT * FROM r").Rows, db.Query("SELECT * FROM r"));
    }

    [TestCase("main", Durability.Normal), TestCase("main", Durability.Full)]
    [TestCase("aux", Durability.Normal), TestCase("aux", Durability.Full)]
    public void RtreeRejectsVirtualStat1WithoutLeavingPartialShadowTables(string schema, Durability durability)
    {
        using var db = Database.Open(":memory:", new() { Storage = new() { Durability = durability } });
        using var native = new NativeDatabase();
        string setup = $"""
            ATTACH ':memory:' AS aux;
            PRAGMA writable_schema=ON;
            CREATE VIRTUAL TABLE {schema}.sqlite_stat1 USING fts5(a);
            PRAGMA writable_schema=OFF;
            INSERT INTO {schema}.sqlite_stat1 VALUES('original payload');
            """;
        db.Execute(setup);
        native.Execute(setup);
        string sql = $"CREATE VIRTUAL TABLE {schema}.r USING rtree(id,x0,x1)";
        var reference = native.Query(sql);
        Assert.That(reference.ResultCode, Is.EqualTo(1));
        Assert.That(reference.Error, Is.EqualTo("no such column: stat"));
        Assert.That(db.TryExecute(sql), Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError?.Message, Is.EqualTo(reference.Error));
        Assert.That(db.Query($"SELECT name FROM {schema}.sqlite_schema WHERE name GLOB 'r*'"), Is.Empty);
        Assert.That(db.Query($"SELECT a FROM {schema}.sqlite_stat1 WHERE sqlite_stat1 MATCH 'original'")[0][0].GetText(),
            Is.EqualTo("original payload"));
        Assert.That(db.Query($"PRAGMA {schema}.integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [TestCase("main", Durability.Normal), TestCase("main", Durability.Full)]
    [TestCase("aux", Durability.Normal), TestCase("aux", Durability.Full)]
    public void AnalyzeRejectsVirtualStat1WithoutCreatingADuplicateCatalogEntry(string schema, Durability durability)
    {
        using var db = Database.Open(":memory:", new() { Storage = new() { Durability = durability } });
        using var native = new NativeDatabase();
        string setup = $"""
            ATTACH ':memory:' AS aux;
            CREATE TABLE {schema}.t(a);
            INSERT INTO {schema}.t VALUES(123);
            PRAGMA writable_schema=ON;
            CREATE VIRTUAL TABLE {schema}.sqlite_stat1 USING fts5(a);
            PRAGMA writable_schema=OFF;
            INSERT INTO {schema}.sqlite_stat1 VALUES('original payload');
            """;
        db.Execute(setup);
        native.Execute(setup);
        string catalog = $"SELECT type,name,sql FROM {schema}.sqlite_schema ORDER BY name";
        var before = db.Query(catalog);
        Assert.That(native.Query($"ANALYZE {schema}").ResultCode, Is.EqualTo(11));
        Assert.That(db.TryExecute($"ANALYZE {schema}"), Is.EqualTo(ResultCode.Corrupt));
        BuiltinFunctionTests.AssertRows(native.Query(catalog).Rows, before);
        BuiltinFunctionTests.AssertRows(native.Query(catalog).Rows, db.Query(catalog));
        Assert.That(db.Query($"SELECT a FROM {schema}.sqlite_stat1 WHERE sqlite_stat1 MATCH 'original'")[0][0].GetText(),
            Is.EqualTo("original payload"));
        Assert.That(db.Query($"SELECT * FROM {schema}.t")[0][0].Integer, Is.EqualTo(123));
        Assert.That(db.Query($"PRAGMA {schema}.integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }
}
