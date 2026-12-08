extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using NativeException = Native::Microsoft.Data.Sqlite.SqliteException;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19CompoundOrderTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        (string Name, string Sql, bool Valid)[] cases =
        [
            ("right-rowid", "SELECT count(*) FROM t UNION ALL SELECT a FROM t ORDER BY rowid", true),
            ("right-oid", "SELECT count(*) FROM t UNION ALL SELECT a FROM t ORDER BY oid DESC", true),
            ("qualified-rowid", "SELECT count(*) FROM t UNION ALL SELECT q.a FROM t q ORDER BY q._rowid_", true),
            ("expression-rowid", "SELECT a+1 FROM t UNION ALL SELECT a+1 FROM t ORDER BY rowid+1", true),
            ("union-rowid", "SELECT a FROM t UNION SELECT a FROM t ORDER BY _rowid_", true),
            ("except-rowid", "SELECT a FROM t EXCEPT SELECT a FROM t WHERE a=2 ORDER BY oid", true),
            ("intersect-rowid", "SELECT a FROM t INTERSECT SELECT a FROM t WHERE a=2 ORDER BY rowid", true),
            ("implicit-spellings", "SELECT rowid FROM u UNION ALL SELECT oid FROM u ORDER BY _rowid_", true),
            ("alias-priority", "SELECT a AS k FROM t UNION ALL SELECT a AS other FROM t ORDER BY k", true),
            ("right-alias", "SELECT a+1 AS k FROM t UNION ALL SELECT a+1 AS other FROM t ORDER BY other", true),
            ("aggregate", "SELECT count(*) FROM t UNION ALL SELECT count(*) FROM u ORDER BY count(*)", true),
            ("collation", "SELECT a FROM t UNION ALL SELECT a FROM t ORDER BY rowid COLLATE binary DESC", true),
            ("projected-collation", "SELECT b COLLATE nocase FROM t UNION ALL SELECT b FROM t ORDER BY b", true),
            ("nested-order-collations", "SELECT a FROM t UNION ALL SELECT a FROM t ORDER BY rowid COLLATE nocase COLLATE binary", true),
            ("constant-expression", "SELECT 1+2 FROM t UNION ALL SELECT 1+2 FROM t ORDER BY 1+2", true),
            ("explicit-expression-alias", "SELECT a+1 AS 'a+1' FROM t UNION ALL SELECT a+1 FROM t ORDER BY \"a+1\"", true),
            ("explicit-ambiguous-alias", "SELECT t.a AS a FROM t,v UNION ALL SELECT t.a FROM t,v ORDER BY a", true),
            ("values-label", "VALUES(1) UNION ALL SELECT 2 ORDER BY column1", false),
            ("star-alias", "SELECT t.*,1+2 AS three FROM t UNION ALL SELECT t.*,1+2 FROM t ORDER BY three", true),
            ("nested-fold-expression", "SELECT abs(1+2)+a FROM t UNION ALL SELECT abs(1+2)+a FROM t ORDER BY abs(1+2)+a", true),
            ("using-expression", "SELECT a+1 FROM t JOIN v USING(a) UNION ALL SELECT a+1 FROM t JOIN v USING(a) ORDER BY a+1", true),
            ("full-join-expression", "SELECT a+1 FROM t FULL JOIN v USING(a) UNION ALL SELECT a+1 FROM t FULL JOIN v USING(a) ORDER BY a+1", true),
            ("derived-rowid", "SELECT q.a FROM (SELECT * FROM t) q UNION ALL SELECT a FROM t ORDER BY rowid", true),
            ("cte-rowid", "WITH c AS(SELECT a FROM t) SELECT a FROM c UNION ALL SELECT a FROM t ORDER BY _rowid_", true),
            ("declared-rowid", "SELECT rowid FROM s UNION ALL SELECT rowid FROM s ORDER BY rowid", true),
            ("without-rowid-column", "SELECT id FROM w UNION ALL SELECT id FROM w ORDER BY id", true),
            ("wrong-qualifier", "SELECT a FROM t UNION ALL SELECT a FROM t ORDER BY missing.a", false),
            ("wrong-expression-source", "SELECT t.a+1 FROM t,v UNION ALL SELECT t.a+1 FROM t,v ORDER BY v.a+1", false),
            ("ambiguous-expression", "SELECT t.a+1 FROM t,v UNION ALL SELECT t.a+1 FROM t,v ORDER BY a+1", false),
            ("shadowed-rowid", "SELECT id FROM s UNION ALL SELECT id FROM s ORDER BY rowid", false),
            ("without-rowid", "SELECT id FROM w UNION ALL SELECT id FROM w ORDER BY rowid", false),
            ("non-equivalent", "SELECT a+1 FROM t UNION ALL SELECT a+1 FROM t ORDER BY 1+a", false),
            ("folded-different-expression", "SELECT 1+2 FROM t UNION ALL SELECT 1+2 FROM t ORDER BY 2+1", false),
            ("generated-expression-label", "SELECT a+1 FROM t UNION ALL SELECT a+1 FROM t ORDER BY \"a+1\"", false),
            ("ambiguous-column", "SELECT t.a FROM t,v UNION ALL SELECT t.a FROM t,v ORDER BY a", false),
            ("folded-star-expression", "SELECT t.*,1+2 FROM t UNION ALL SELECT t.*,1+2 FROM t ORDER BY 2+1", false),
            ("different-nested-fold", "SELECT abs(1+2)+a FROM t UNION ALL SELECT abs(1+2)+a FROM t ORDER BY abs(2+1)+a", false),
            ("distinct-aggregate", "SELECT count(DISTINCT b) FROM t UNION ALL SELECT count(DISTINCT b) FROM t ORDER BY count(b)", false),
            ("filtered-aggregate", "SELECT count(*) FILTER(WHERE a=1) FROM t UNION ALL SELECT count(*) FILTER(WHERE a=1) FROM t ORDER BY count(*) FILTER(WHERE a=2)", false),
            ("nested-collation", "SELECT (b COLLATE nocase)||'x' FROM t UNION ALL SELECT (b COLLATE nocase)||'x' FROM t ORDER BY b||'x'", false),
            ("scalar-subquery", "SELECT (SELECT 1) FROM t UNION ALL SELECT (SELECT 1) FROM t ORDER BY (SELECT 1)", false),
            ("missing-subquery-source", "SELECT a FROM t UNION ALL SELECT a FROM t ORDER BY (SELECT 1 FROM missing)", false),
            ("missing-window-source", "SELECT a FROM t INTERSECT SELECT a FROM t ORDER BY (SELECT nth_value(a,2) OVER w WINDOW w AS(ORDER BY (SELECT 1 FROM missing)))", false),
            ("valid-window-source", "SELECT a FROM t INTERSECT SELECT a FROM t ORDER BY (SELECT nth_value(a,2) OVER w WINDOW w AS(ORDER BY (SELECT 1 FROM u)))", false),
            ("missing-source-before-function", "SELECT a FROM t UNION ALL SELECT a FROM t ORDER BY (SELECT missing_function() FROM missing)", false),
            ("invalid-subquery-column", "SELECT a FROM t UNION ALL SELECT a FROM t ORDER BY (SELECT missing_column FROM u)", false),
            ("cte-subquery-source", "WITH c AS(SELECT 1) SELECT a FROM t UNION ALL SELECT a FROM t ORDER BY (SELECT * FROM c)", false),
            ("unused-cte-source", "SELECT a FROM t UNION ALL SELECT a FROM t ORDER BY (WITH c AS(SELECT 1 FROM missing) SELECT 1)", false),
            ("unprojected", "SELECT a FROM t UNION ALL SELECT a FROM t ORDER BY b", false),
            ("ordinal-range", "SELECT a FROM t UNION ALL SELECT a FROM t ORDER BY 2", false)
        ];
        string wide = string.Join(",", Enumerable.Range(0, 70).Select(i => $"a+{i} AS k{i}"));
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        {
            foreach (var item in cases)
                yield return new TestCaseData(item.Sql,item.Valid,mode).SetName($"M19CompoundOrder[{item.Name}:{mode}]");
            // Exercise alias metadata beyond the compact 64-column mask, also
            // after wildcard expansion changes the projected ordinals.
            foreach (string projection in new[] { wide, "t.*," + wide })
                yield return new TestCaseData($"SELECT {projection} FROM t UNION ALL SELECT {projection} FROM t ORDER BY k69 DESC,k63", true, mode)
                    .SetName($"M19CompoundOrder[wide-alias:{projection.StartsWith("t.*", StringComparison.Ordinal)}:{mode}]");
        }
    }

    [TestCaseSource(nameof(Cases))]
    public void CompoundOrderResolvesEachArmBeforeComparingColumnIdentities(string sql,bool valid,Durability mode)
    {
        Oracle.Load();
        string folder=Path.Combine(Path.GetTempPath(),"pumadb-m19-compound-order-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db=Database.Open(Path.Combine(folder,"managed.db"),new(){Storage=new(){Durability=mode}});
            using var native=new NativeConnection("Data Source="+Path.Combine(folder,"native.db")+";Pooling=False");native.Open();
            Execute(native,"PRAGMA journal_mode=WAL;PRAGMA synchronous="+(mode==Durability.Full?"FULL":"NORMAL"));
            Both("CREATE TABLE t(a INTEGER PRIMARY KEY,b);INSERT INTO t VALUES(1,11),(2,22);"+
                "CREATE TABLE u(b);INSERT INTO u VALUES('x'),('y');CREATE TABLE v(a);INSERT INTO v VALUES(1),(7);"+
                "CREATE TABLE s(id INTEGER PRIMARY KEY,rowid TEXT);INSERT INTO s VALUES(3,'declared');"+
                "CREATE TABLE w(id INTEGER PRIMARY KEY) WITHOUT ROWID;INSERT INTO w VALUES(4)");
            var prepared=db.Prepare(sql);
            if(!valid)
            {
                using var unexpected=prepared.Statement;
                var error=Assert.Throws<NativeException>(()=>Query(native,sql));
                Assert.That(prepared.Code,Is.EqualTo(ResultCode.Error));
                Assert.That(error!.Message,Does.Contain(db.LastError?.Message));
                return;
            }
            Assert.That(prepared.Code,Is.EqualTo(ResultCode.Ok),db.LastError?.Message);
            using var statement=prepared.Statement!;
            for(int repeat=0;repeat<2;repeat++)
            {
                var rows=new List<Cell[]>();ResultCode code;
                while((code=statement.Step())==ResultCode.Row)
                    rows.Add(Enumerable.Range(0,statement.ColumnCount).Select(i=>CellValue(statement.CopyValue(i))).ToArray());
                Assert.That(code,Is.EqualTo(ResultCode.Done),db.LastError?.Message);
                Compare.Rows(Query(native,sql),rows.ToArray(),"ordered");
                statement.Reset();
            }
            void Both(string text){Execute(native,text);db.Execute(text);}
        }
        finally{Directory.Delete(folder,true);}
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void OriginalWhere9RowidMutationCanReadItsCompoundResultBeforeRollback(Durability mode)
    {
        Oracle.Load();
        string folder=Path.Combine(Path.GetTempPath(),"pumadb-m19-rowid-union-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db=Database.Open(Path.Combine(folder,"managed.db"),new(){Storage=new(){Durability=mode}});
            using var native=new NativeConnection("Data Source="+Path.Combine(folder,"native.db")+";Pooling=False");native.Open();
            Execute(native,"PRAGMA journal_mode=WAL;PRAGMA synchronous="+(mode==Durability.Full?"FULL":"NORMAL"));
            Both("CREATE TABLE t1(a INTEGER PRIMARY KEY);WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<99) INSERT INTO t1 SELECT x FROM n;"+
                "BEGIN;UPDATE t1 SET a=a+100 WHERE a IN(5,31,57,82,83,84,85,86,87)");
            const string sql="SELECT count(*) FROM t1 UNION ALL SELECT a FROM t1 WHERE a%100 IN(5,31,57,82,83,84,85,86,87) ORDER BY rowid";
            var expected=new long[]{99,105,131,157,182,183,184,185,186,187}.Select(x=>new[]{Cell.From(x)}).ToArray();
            Compare.Rows(expected,Query(native,sql),"ordered");
            Compare.Rows(expected,db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
            Both("ROLLBACK");
            foreach(string check in new[]{"SELECT count(*),min(a),max(a) FROM t1","PRAGMA integrity_check"})
                Compare.Rows(Query(native,check),db.Query(check).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
            void Both(string text){Execute(native,text);db.Execute(text);}
        }
        finally{Directory.Delete(folder,true);}
    }
}
