using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class M17FtsWriteTests
{
    [TestCase("fts4(a,b,notindexed=b,prefix='2,3')")]
    [TestCase("fts5(a,b UNINDEXED,prefix='2 3')")]
    [TestCase("fts5(a,b UNINDEXED,locale=1,prefix='2 3')")]
    [TestCase("fts5(a,b UNINDEXED,content='',contentless_delete=1,contentless_unindexed=1)")]
    [TestCase("fts5(a,b UNINDEXED,columnsize=0)")]
    [TestCase("fts5(a,b UNINDEXED,detail=column)")]
    [TestCase("fts5(a,b UNINDEXED,detail=none)")]
    public void ShadowSqlAndNormalizationSurviveReuseFlushAndRenameRollback(string definition)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        void Both(string sql)
        {
            foreach(string command in sql.Split(';',StringSplitOptions.RemoveEmptyEntries))
            {
                TestContext.WriteLine(command);native.Execute(command);db.Execute(command);
                // Pinned SQLite's fts5StorageRename only renames _content for
                // CONTENT_NORMAL, omitting contentless_unindexed's table.
                // Repair only the oracle's shadow name so mutation/rollback
                // comparisons still exercise this supported PumaDB mode.
                if(command=="ALTER TABLE f RENAME TO moved" && definition.Contains("contentless_unindexed=1",StringComparison.Ordinal))
                    native.Execute("ALTER TABLE f_content RENAME TO moved_content");
            }
        }
        void Same(string name="f")
        {
            foreach(string term in new[]{"alpha","replacement","nested","unused"})
            {
                string sql="SELECT rowid,a,b FROM "+name+" WHERE "+name+" MATCH '"+term+"' ORDER BY rowid";
                BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
            }
            Both("INSERT INTO "+name+"("+name+") VALUES('integrity-check')");
        }
        Both("CREATE VIRTUAL TABLE f USING "+definition);
        bool locale=definition.Contains("locale=1",StringComparison.Ordinal);
        string value=locale?"fts5_locale('en',?2)":"?2";
        string insert="INSERT INTO f(rowid,a,b) VALUES(?1,"+value+",?3)";
        using(var statement=db.Prepare(insert).Statement!)
        {
            foreach(long id in new long[]{9,-20,0,long.MinValue,long.MaxValue,7})
            {
                string text=string.Join(' ',Enumerable.Repeat("alpha",id==7?16384:id==9?128:1));
                Assert.That(native.Query(insert,NativeValue.From(id),NativeValue.From(text),NativeValue.From("owned"+id)).ResultCode,Is.Zero);
                statement.Bind(1,id);statement.BindValue(2,SqlValue.FromText(text));statement.BindValue(3,SqlValue.FromText("owned"+id));Assert.That(statement.Step(),Is.EqualTo(PumaDB.Core.ResultCode.Done));statement.Reset();
            }
        }
        Same();
        Both("BEGIN;SAVEPOINT s;INSERT OR REPLACE INTO f(rowid,a,b) VALUES(9,'replacement','new');SAVEPOINT inner;INSERT INTO f(rowid,a,b) VALUES(3,'nested','tmp');INSERT INTO f(f) VALUES('optimize');ROLLBACK TO inner;RELEASE inner;ROLLBACK TO s;RELEASE s;COMMIT");Same();
        Both("BEGIN;ALTER TABLE f RENAME TO moved;INSERT OR REPLACE INTO moved(rowid,a,b) VALUES(-20,'replacement','moved');ROLLBACK");Same();
        Both("ALTER TABLE f RENAME TO moved;INSERT OR REPLACE INTO moved(rowid,a,b) VALUES(-20,'replacement','moved');DELETE FROM moved WHERE rowid=9");Same("moved");
    }

}
