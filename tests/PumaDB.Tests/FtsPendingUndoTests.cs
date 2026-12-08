using System.Collections;
using System.Reflection;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Extensions;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class FtsPendingUndoTests
{
    [TestCase("fts4")][TestCase("fts5")]
    public void RepeatedChangesAndFlushedBatchesRetainOnlyCheckpointState(string module)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        void Both(string sql){native.Execute(sql);db.Execute(sql);}
        void Same(){foreach(string term in new[]{"original","changed","added","again"}){string sql=$"SELECT rowid FROM f WHERE f MATCH '{term}' ORDER BY rowid";BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));}}
        Both("CREATE VIRTUAL TABLE f USING "+module+"(a,prefix='2');INSERT INTO f(rowid,a) VALUES(1,'original row'),(2,'original second');BEGIN;INSERT INTO f(rowid,a) VALUES(3,'original pending');SAVEPOINT outer");
        var table=(FtsTable)db.ResolveTable(new("main","f")).Virtual!.Table;
        var field=typeof(FtsTable).GetField("_pendingUndo",BindingFlags.NonPublic|BindingFlags.Instance)!;
        for(int i=0;i<600;i++)Both("UPDATE f SET a='changed row' WHERE rowid=1");
        Assert.That(((ICollection)field.GetValue(table)!).Count,Is.LessThan(100),"Repeated edits of one row must not retain every previous posting list.");Same();
        Both("SAVEPOINT inner;INSERT INTO f(rowid,a) VALUES(4,'added pending')");
        for(int batch=0;batch<8;batch++)
        {
            Both($"WITH RECURSIVE s(x) AS(VALUES({100+batch*200}) UNION ALL SELECT x+1 FROM s WHERE x<{299+batch*200}) INSERT INTO f(rowid,a) SELECT x,'added token'||x FROM s");
            // FTS4/5 explicit flush has the same publication boundary as the
            // automatic pending threshold, while the savepoint stays open.
            db.Execute("INSERT INTO f(f) VALUES('flush')");
            if(module=="fts5")native.Execute("INSERT INTO f(f) VALUES('flush')");
            Assert.That(((ICollection)field.GetValue(table)!).Count,Is.Zero);
        }
        Same();Both("ROLLBACK TO inner");Same();Both("INSERT INTO f(rowid,a) VALUES(5,'again pending');RELEASE inner");Same();
        Both("ROLLBACK TO outer");Same();Both("UPDATE f SET a='again row' WHERE rowid=2;RELEASE outer;COMMIT");Same();
        Both("INSERT INTO f(f) VALUES('integrity-check')");
    }
}
