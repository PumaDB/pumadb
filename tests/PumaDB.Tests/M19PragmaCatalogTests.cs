using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class M19PragmaCatalogTests
{
    private sealed class FailingModule(ResultCode failure) : VirtualTableModule
    {
        internal int Attempts;
        public override VirtualTable Connect(VirtualTableContext context, IReadOnlyList<string> arguments)
        {
            Attempts++;
            throw new EngineException(failure, "Catalog module initialization failed");
        }
    }

    [TestCase(ResultCode.Error, Durability.Normal), TestCase(ResultCode.Error, Durability.Full)]
    [TestCase(ResultCode.NoMemory, Durability.Normal), TestCase(ResultCode.NoMemory, Durability.Full)]
    public void TableListRetainsUnavailableModulesButPropagatesAllocationFailure(ResultCode failure, Durability mode)
    {
        using var db = Database.Open(":memory:", new() { Storage = new() { Durability = mode } });
        var module = new FailingModule(failure);
        db.RegisterModule("unavailable", module);
        const string setup = """
            PRAGMA writable_schema=ON;
            INSERT INTO sqlite_schema(type,name,tbl_name,rootpage,sql)
            VALUES('table','broken','broken',0,'CREATE VIRTUAL TABLE broken USING unavailable');
            PRAGMA writable_schema=RESET;
            """;
        db.Execute(setup);
        const string query = "SELECT name,type,ncol,wr,strict FROM pragma_table_list() WHERE name='broken'";
        if (failure == ResultCode.NoMemory)
            Assert.That(db.TryExecute(query), Is.EqualTo(ResultCode.NoMemory));
        else
        {
            using var native = new NativeDatabase();
            native.Execute(setup);
            BuiltinFunctionTests.AssertRows(native.Query(query).Rows, db.Query(query));
            Assert.That(db.Query(query)[0][2].Integer, Is.Zero);
        }
        Assert.That(module.Attempts, Is.GreaterThan(0));
        Assert.That(db.Query("SELECT 1")[0][0].Integer, Is.EqualTo(1));
    }

    [TestCase("nosuchfunc(a)", "t1", "main", Durability.Normal)]
    [TestCase("nosuchfunc(a)", "t1", "main", Durability.Full)]
    [TestCase("nosuchfunc(a)", "t1", "aux", Durability.Normal)]
    [TestCase("nosuchfunc(a)", "t1", "aux", Durability.Full)]
    [TestCase("a", "missing", "main", Durability.Normal)]
    [TestCase("a", "missing", "main", Durability.Full)]
    [TestCase("a", "missing", "aux", Durability.Normal)]
    [TestCase("a", "missing", "aux", Durability.Full)]
    [TestCase("a", "v1", "main", Durability.Normal)]
    [TestCase("a", "v1", "main", Durability.Full)]
    [TestCase("a", "v1", "aux", Durability.Normal)]
    [TestCase("a", "v1", "aux", Durability.Full)]
    public void TableListRetainsInvalidViewsWithoutLeakingTheirResolutionErrors(
        string expression, string source, string schema, Durability mode)
    {
        var log = new List<(int Code, string Message)>();
        using var db = Database.Open(":memory:", new()
        {
            Storage = new() { Durability = mode },
            Log = (code, message) => log.Add((code, message))
        });
        using var native = new NativeDatabase();
        string setup = $"""
            ATTACH ':memory:' AS aux;
            CREATE TABLE {schema}.t1(a INT PRIMARY KEY,b INT);
            INSERT INTO {schema}.t1 VALUES(7,8);
            CREATE VIEW {schema}.v1 AS SELECT abs(a) FROM t1;
            PRAGMA writable_schema=ON;
            UPDATE {schema}.sqlite_schema SET sql='CREATE VIEW v1 AS SELECT {expression} FROM {source}' WHERE name='v1';
            PRAGMA writable_schema=RESET;
            """;
        db.Execute(setup); native.Execute(setup);

        // Prove that the observer is connected, then isolate internal metadata
        // resolution from a genuine application preparation failure.
        Assert.That(db.Prepare("SELECT log_probe_missing_function()").Code, Is.EqualTo(ResultCode.Error));
        Assert.That(log, Is.Not.Empty);
        log.Clear();
        string sql = $"SELECT schema,name,type,ncol,wr,strict FROM pragma_table_list() WHERE schema='{schema}' ORDER BY name";
        for (int repeat = 0; repeat < 2; repeat++)
            BuiltinFunctionTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
        Assert.That(log, Is.Empty);
        Assert.That(db.Query($"SELECT ncol FROM pragma_table_list() WHERE schema='{schema}' AND name='v1'")[0][0].Integer,
            Is.Zero);
        Assert.That(db.Prepare($"SELECT * FROM {schema}.v1").Code, Is.EqualTo(ResultCode.Error));
        Assert.That(log, Is.Not.Empty, "The invalid view must still fail when an application selects from it");

        string repair = $"PRAGMA writable_schema=ON;UPDATE {schema}.sqlite_schema SET sql='CREATE VIEW v1 AS SELECT abs(a) FROM t1' WHERE name='v1';PRAGMA writable_schema=RESET";
        db.Execute(repair); native.Execute(repair);
        BuiltinFunctionTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
        Assert.That(db.Query($"SELECT * FROM {schema}.v1")[0][0].Integer, Is.EqualTo(7));
    }
}
