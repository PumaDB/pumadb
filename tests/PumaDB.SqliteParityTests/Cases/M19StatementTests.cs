extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19StatementTests
{
    [Test]
    public void TableRenameRetainsQualifiedStarSourceIdentityAcrossAliasesAndCtes()
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        string setup="CREATE TABLE t(a);CREATE TABLE q(a);INSERT INTO t VALUES(11);INSERT INTO q VALUES(22);"+
            "CREATE VIEW direct AS SELECT t.* FROM t;CREATE VIEW aliased AS SELECT t.* FROM q AS t;"+
            "CREATE VIEW common AS WITH t AS(SELECT * FROM q) SELECT t.* FROM t;"+
            "CREATE TEMP VIEW temporary AS SELECT t.* FROM t;"+
            "CREATE TRIGGER tr AFTER DELETE ON t BEGIN SELECT t.* FROM t;END;SAVEPOINT s";
        Execute(native,setup);db.Execute(setup);
        foreach(string sql in new[]{"ALTER TABLE t RENAME TO renamed","DELETE FROM renamed","ROLLBACK TO s;RELEASE s"})
        {
            Execute(native,sql);db.Execute(sql);
            foreach(string query in new[]{"SELECT * FROM direct UNION ALL SELECT * FROM aliased UNION ALL SELECT * FROM common UNION ALL SELECT * FROM temporary",
                "SELECT name,sql FROM sqlite_schema WHERE type IN('view','trigger') ORDER BY name","SELECT name,sql FROM sqlite_temp_schema ORDER BY name"})
                Compare.Rows(Query(native,query),db.Query(query).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        }
    }

    [Test]
    public void InnerJoinRangePropagationRetainsAffinityCollationAndOuterJoinBarriers()
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        string setup="CREATE TABLE t1(id INTEGER PRIMARY KEY,a INT);CREATE INDEX t1a ON t1(a,id);CREATE TABLE t2(id INTEGER PRIMARY KEY);CREATE TABLE t3(id INTEGER PRIMARY KEY);"+
            "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048) INSERT INTO t1 SELECT x,777 FROM n;"+
            "INSERT INTO t2 SELECT id FROM t1;INSERT INTO t3 SELECT id FROM t1";
        db.Execute(setup);Execute(native,setup);
        foreach(string query in new[]{
            "SELECT t1.id,a FROM t1 JOIN t2 USING(id) WHERE a=777 AND t2.id>2040 ORDER BY t1.id",
            "SELECT t1.id,a FROM t1 CROSS JOIN t2 ON t1.id=t2.id WHERE a=777 AND 2040<t2.id ORDER BY t1.id",
            "SELECT t1.id,a FROM t1 JOIN t2 USING(id) JOIN t3 USING(id) WHERE a=777 AND t3.id>2040 ORDER BY t1.id"})
        {
            using var statement=db.Prepare(query).Statement!;
            Assert.That(statement.GetQueryPlan().Any(p=>p.Detail.Contains("COVERING INDEX t1a (a=? AND id>?)",StringComparison.Ordinal)),Is.True);
            int ticks=0;db.SetProgressHandler(1,()=>{ticks++;return false;});var rows=new List<Cell[]>();ResultCode result;
            while((result=statement.Step())==ResultCode.Row)rows.Add(Enumerable.Range(0,statement.ColumnCount).Select(i=>CellValue(statement.CopyValue(i))).ToArray());
            db.SetProgressHandler(0,null);Assert.That(result,Is.EqualTo(ResultCode.Done));
            Compare.Rows(Query(native,query),rows.ToArray(),"ordered");
            Assert.That(statement.GetStatus(StatementStatus.FullScanSteps),Is.Zero);
            Assert.That(ticks,Is.LessThan(150),"The first loop must use the propagated bound, not visit all duplicate index keys");
        }
        foreach(var (left,right) in new[]{("TEXT","INTEGER"),("TEXT COLLATE NOCASE","TEXT COLLATE NOCASE"),("TEXT COLLATE RTRIM","TEXT"),("BLOB","BLOB")})
        {
            string fixture=$"CREATE TABLE l(x {left});CREATE INDEX lx ON l(x);CREATE TABLE r(x {right});CREATE INDEX rx ON r(x);"+
                "INSERT INTO l VALUES(NULL),('001'),('2'),('10'),('a'),('A'),('a ');INSERT INTO r SELECT x FROM l";
            db.Execute(fixture);Execute(native,fixture);
            foreach(string query in new[]{
                "SELECT l.rowid,r.rowid FROM l JOIN r ON l.x=r.x WHERE r.x>'2' ORDER BY l.rowid,r.rowid",
                "SELECT l.rowid,r.rowid FROM l JOIN r ON l.x=r.x WHERE r.x<=2 ORDER BY l.rowid,r.rowid",
                "SELECT l.rowid,r.rowid FROM l LEFT JOIN r ON l.x=r.x AND r.x>'2' ORDER BY l.rowid,r.rowid",
                "SELECT l.rowid,r.rowid FROM l FULL JOIN r ON l.x=r.x WHERE r.x>'2' OR l.x IS NULL ORDER BY l.rowid,r.rowid"})
                Compare.Rows(Query(native,query),db.Query(query).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
            db.Execute("DROP TABLE l;DROP TABLE r");Execute(native,"DROP TABLE l;DROP TABLE r");
        }
    }

    [TestCase("ASC",Durability.Normal)]
    [TestCase("DESC",Durability.Normal)]
    [TestCase("ASC",Durability.Full)]
    [TestCase("DESC",Durability.Full)]
    public void TuplePrefixSeeksKeepFullResidualNullAffinityAndCollationRules(string direction,Durability durability)
    {
        string folder=Path.Combine(Path.GetTempPath(),"pumadb-m19-tuples-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try
        {
            using var db=Database.Open(Path.Combine(folder,"managed.db"),new(){Storage=new(){Durability=durability}});
            using var native=new NativeConnection("Data Source="+Path.Combine(folder,"native.db")+";Pooling=False");native.Open();
            Execute(native,"PRAGMA journal_mode=WAL;PRAGMA synchronous="+(durability==Durability.Full?"FULL":"NORMAL"));
            string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,a INT,b TEXT COLLATE NOCASE);CREATE INDEX ab ON t(a "+direction+",b DESC);"+
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048) INSERT INTO t SELECT x,x,CASE x%2 WHEN 0 THEN 'aa' ELSE 'AA' END FROM n;"+
                "INSERT INTO t VALUES(3000,NULL,NULL),(3001,NULL,'z'),(3002,2040,NULL),(3003,'2040','Z');";
            db.Execute(setup);Execute(native,setup);
            foreach(string predicate in new[]{"(a,b) IS (NULL,NULL)","(a,b) IS (NULL,'Z')","(a,b) IS ('2040',NULL)",
                "(a,b)>('2040','aa')","('2040','aa')<(a,b)","(a,b)>=(2040,NULL)",
                "(a,b)<=(2,'aa')","(a,b) BETWEEN (2040,'aa') AND (2041,'AA')",
                "(a COLLATE BINARY,b COLLATE BINARY)>(2040,'AA')"})
            {
                string sql="SELECT id,a,b FROM t WHERE "+predicate+" ORDER BY id";
                Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
            }
            foreach(string predicate in new[]{"(id,b)>(3000,'a')","(a,b)>(2040,'aa')"})
            {
                string sql="SELECT id,a,b FROM t WHERE "+predicate+" ORDER BY id";
                using var statement=db.Prepare(sql).Statement!;
                Assert.That(statement.GetQueryPlan().Any(p=>p.Detail.StartsWith("SEARCH t USING ",StringComparison.Ordinal)),Is.True);
                int ticks=0;db.SetProgressHandler(1,()=>{ticks++;return false;});var rows=new List<Cell[]>();ResultCode result;
                while((result=statement.Step())==ResultCode.Row)rows.Add(Enumerable.Range(0,statement.ColumnCount).Select(i=>CellValue(statement.CopyValue(i))).ToArray());
                db.SetProgressHandler(0,null);Assert.That(result,Is.EqualTo(ResultCode.Done));
                Compare.Rows(Query(native,sql),rows.ToArray(),"ordered");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps),Is.Zero);
                Assert.That(ticks,Is.LessThan(150),"Tuple residual must operate only on the bounded prefix candidates");
            }
        }
        finally{Directory.Delete(folder,true);}
    }

    [TestCase("main")]
    [TestCase("aux")]
    public void TableRenameRewritesBoundTempObjectsAndRollsBackAmbiguity(string schema)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        string setup="ATTACH ':memory:' AS aux;CREATE TABLE main.t(a);CREATE TABLE aux.t(a);"+
            "INSERT INTO main.t VALUES(11);INSERT INTO aux.t VALUES(22);"+
            "CREATE TEMP VIEW v AS SELECT main.t.a AS m,aux.t.a AS n FROM main.t,aux.t;"+
            "CREATE TEMP TABLE log(x);CREATE TEMP TRIGGER tr AFTER INSERT ON "+schema+".t BEGIN INSERT INTO log VALUES(new.a);END;";
        db.Execute(setup);Execute(native,setup);
        string rename=$"ALTER TABLE {schema}.t RENAME TO renamed";
        db.Execute("SAVEPOINT s");Execute(native,"SAVEPOINT s");
        Check(rename);Check($"INSERT INTO {schema}.renamed VALUES(33)");Observe();
        Check("ROLLBACK TO s;RELEASE s");Observe();
        Check("CREATE TEMP VIEW ambiguous AS SELECT renamed.a,t.a FROM "+schema+".t AS renamed,"+schema+".t");
        var original=Query(native,"SELECT sql FROM sqlite_temp_schema ORDER BY rowid");
        Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Execute(native,rename));
        var error=Assert.Throws<EngineException>(()=>db.Execute(rename));
        Assert.That(error!.Message,Is.EqualTo("error in view ambiguous after rename: ambiguous column name: renamed.a"));
        Compare.Rows(original,db.Query("SELECT sql FROM sqlite_temp_schema ORDER BY rowid").Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        Observe();
        void Check(string sql){Execute(native,sql);db.Execute(sql);}
        void Observe()
        {
            foreach(string query in new[]{"SELECT * FROM v ORDER BY m,n","SELECT x FROM log ORDER BY rowid","SELECT sql FROM sqlite_temp_schema ORDER BY rowid","PRAGMA integrity_check","PRAGMA temp.integrity_check"})
                Compare.Rows(Query(native,query),db.Query(query).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        }
    }

    [TestCase("content=''")]
    [TestCase("content='',contentless_delete=1")]
    [TestCase("content='content'")]
    public void Fts5ImplicitExternalRowidReservesDocsizeAndCountsBothWrites(string options)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        string setup="CREATE TABLE content(a);CREATE VIRTUAL TABLE f USING fts5(a,"+options+");BEGIN";
        db.Execute(setup);Execute(native,setup);
        foreach(string sql in new[]{"INSERT INTO f(a) VALUES('alpha')","INSERT INTO f(rowid,a) VALUES(4,'beta')","SAVEPOINT s","INSERT INTO f(a) VALUES('gamma')","ROLLBACK TO s","RELEASE s","COMMIT"})
        {
            db.Execute(sql);Execute(native,sql);
            const string counters="SELECT changes(),total_changes(),last_insert_rowid()";
            Compare.Rows(Query(native,counters),db.Query(counters).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        }
        foreach(string query in new[]{"SELECT rowid FROM f WHERE f MATCH 'alpha'","SELECT rowid FROM f WHERE f MATCH 'gamma'","SELECT id FROM f_docsize ORDER BY id"})
            Compare.Rows(Query(native,query),db.Query(query).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
    }

    [TestCase("id INTEGER PRIMARY KEY AUTOINCREMENT,value")]
    [TestCase("id INTEGER,value,PRIMARY KEY(id AUTOINCREMENT)")]
    public void EmptyAutoincrementInsertInitializesSequenceWithoutUserChanges(string definition)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        string setup="CREATE TABLE t("+definition+");CREATE TABLE source(id,value);BEGIN";
        db.Execute(setup);Execute(native,setup);
        const string sql="INSERT INTO t SELECT * FROM source";
        db.Execute(sql);Execute(native,sql);
        foreach(string query in new[]{"SELECT * FROM sqlite_sequence","SELECT changes(),total_changes(),last_insert_rowid()"})
            Compare.Rows(Query(native,query),db.Query(query).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        db.Execute("ROLLBACK");Execute(native,"ROLLBACK");
        Assert.That(db.Query("SELECT * FROM sqlite_sequence"),Is.Empty);
    }

    [Test]
    public void WritableSchemaInsertUsesTheSameWriteGuardAsUpdateAndDelete()
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string sql="INSERT INTO sqlite_schema VALUES('view','v','v',0,'CREATE VIEW v AS SELECT 7 AS x')";
        Assert.That(db.Prepare(sql).Code,Is.EqualTo(ResultCode.Error));
        Assert.That(Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Execute(native,sql))!.SqliteErrorCode,Is.EqualTo(1));
        db.Execute("PRAGMA writable_schema=ON");Execute(native,"PRAGMA writable_schema=ON");
        db.Execute(sql);Execute(native,sql);
        const string schema="SELECT type,name,tbl_name,rootpage,sql FROM sqlite_schema";
        Compare.Rows(Query(native,schema),db.Query(schema).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        db.Execute("PRAGMA writable_schema=RESET");Execute(native,"PRAGMA writable_schema=RESET");
        Compare.Rows(Query(native,"SELECT * FROM v"),db.Query("SELECT * FROM v").Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        db.Execute("PRAGMA writable_schema=ON");db.Defensive=true;
        Assert.That(db.Prepare(sql).Code,Is.EqualTo(ResultCode.Error));
        Assert.That(db.Query("SELECT count(*) FROM sqlite_schema")[0][0].Integer,Is.EqualTo(1));
    }

    [TestCase("source")]
    [TestCase("other,source")]
    [TestCase("other,(SELECT * FROM source)")]
    public void AlterResolvesTriggerSourcesWithoutCompilingItsUpdateTargets(string sources)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        string setup="CREATE TABLE t(x);CREATE TABLE source(y);CREATE TABLE other(z);CREATE TRIGGER tr AFTER INSERT ON t BEGIN UPDATE t SET missing='x' FROM "+sources+";END";
        db.Execute(setup);Execute(native,setup);
        const string rename="ALTER TABLE source RENAME TO renamed";
        db.Execute(rename);Execute(native,rename);
        const string schema="SELECT sql FROM sqlite_schema WHERE type='trigger'";
        Compare.Rows(Query(native,schema),db.Query(schema).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        // The deliberately invalid SET target must still fail when compiled
        // for execution, after ALTER has correctly rewritten the source name.
        Assert.That(db.TryExecute("INSERT INTO t VALUES(1)"),Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError?.Message,Is.EqualTo("no such column: missing"));
        Assert.That(Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Execute(native,"INSERT INTO t VALUES(1)"))!.Message,Does.Contain("no such column: missing"));
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer,Is.Zero);
    }

    [TestCase("UPDATE t SET a=(SELECT * FROM (SELECT b,2))<3", "row value misused")]
    [TestCase("UPDATE t SET a=NULL WHERE a<(SELECT * FROM (SELECT b,2))", "sub-select returns 2 columns - expected 1")]
    [TestCase("SELECT * FROM t WHERE a=(SELECT * FROM t)", "row value misused")]
    [TestCase("SELECT a<(SELECT * FROM t) FROM t", "row value misused")]
    [TestCase("UPDATE t SET a=NULL WHERE a<(SELECT a,b FROM t)", "row value misused")]
    [TestCase("UPDATE t SET a=NULL WHERE a BETWEEN (SELECT a,b FROM t) AND 3", "row value misused")]
    [TestCase("DELETE FROM t WHERE a<(SELECT * FROM (SELECT b,2))", "sub-select returns 2 columns - expected 1")]
    [TestCase("INSERT INTO t VALUES(1,(SELECT 1,2)<3)", "row value misused")]
    [TestCase("INSERT INTO t VALUES(1,2) ON CONFLICT(a) DO UPDATE SET b=(SELECT 3,4)", "sub-select returns 2 columns - expected 1")]
    [TestCase("UPDATE t SET a=1 RETURNING (SELECT 1,2)", "sub-select returns 2 columns - expected 1")]
    [TestCase("DELETE FROM t RETURNING (SELECT 1,2)", "sub-select returns 2 columns - expected 1")]
    [TestCase("SELECT (2,(2,0)) IS (2,(2,0))", "row value misused")]
    public void RowValueWidthsAreValidatedBeforeEmptyMutations(string sql,string message)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(a PRIMARY KEY,b)";
        db.Execute(setup);Execute(native,setup);
        Assert.That(db.Prepare(sql).Code,Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError?.Message,Is.EqualTo(message));
        Assert.That(Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Query(native,sql))!.Message,Does.Contain(message));
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer,Is.Zero);
    }

    [TestCase("SELECT 1 WHERE (2,(2,0)) IS (2,(2,0))")]
    [TestCase("SELECT a FROM t WHERE (a,(b,0)) IS (a,(b,0)) ORDER BY a")]
    [TestCase("SELECT a FROM t WHERE (a,(b,0))=(a,(b,0)) AND a='a' ORDER BY a")]
    [TestCase("SELECT (SELECT +b,1)>=(a,1),(a,1)<=(SELECT +b,1) FROM t ORDER BY a")]
    [TestCase("SELECT (SELECT b COLLATE binary,1)>=(a,1) FROM t ORDER BY a")]
    [TestCase("SELECT a FROM t WHERE (SELECT +b,1)>=(a,1) ORDER BY a")]
    public void RowComparisonsPreservePredicateExpansionAndSubqueryCollation(string sql)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(a COLLATE nocase,b);INSERT INTO t VALUES('a','A'),('b',NULL),('c','C')";
        db.Execute(setup);Execute(native,setup);
        Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        const string original="SELECT (SELECT +b,1)>=(a,1),(a,1)<=(SELECT +b,1) FROM t WHERE a='a'";
        Assert.That(db.Query(original)[0].Select(v=>v.Integer),Is.EqualTo(new long[]{1,1}));
    }

    [TestCase("81")]
    [TestCase("E282")]
    [TestCase("F0908080FF")]
    public void ByteBatchExecutionPreservesOriginalBytesAndOffsets(string malformedHex)
    {
        using var db=Database.Open(":memory:");
        byte[] name=Convert.FromHexString(malformedHex);
        byte[] sql=[.."CREATE TABLE t(\""u8,..name,.."\");INSERT INTO t VALUES(7);SELECT * FROM t;"u8];
        var prepared=db.Prepare(sql);
        Assert.That(prepared.Code,Is.EqualTo(ResultCode.Ok));
        // sqlite3_prepare_v2 returns a pointer into the supplied bytes. A
        // replacement-character display must not change the batch offset.
        Assert.That(prepared.ConsumedUtf8Bytes,Is.EqualTo("CREATE TABLE t(\""u8.Length+name.Length+"\");"u8.Length));
        Assert.That(prepared.Statement!.GetSqlUtf8(),Is.EqualTo(sql));
        prepared.Statement!.Dispose();
        var values=new List<long>();
        Assert.That(db.TryExecute(sql,(row,_)=>{values.Add(row[0].Integer);return true;}),Is.EqualTo(ResultCode.Ok),db.LastError?.Message);
        Assert.That(values,Is.EqualTo(new long[]{7}));
        byte[] fail=[.."INSERT INTO t VALUES(8);SELECT \""u8,..name,.."\" FROM t;SELECT absent FROM t;INSERT INTO t VALUES(9)"u8];
        Assert.That(db.TryExecute(fail),Is.EqualTo(ResultCode.Error));
        Assert.That(db.Query("SELECT * FROM t ORDER BY 1").Select(r=>r[0].Integer),Is.EqualTo(new long[]{7,8}));
    }

    [TestCase("zeroblob(3)")]
    [TestCase("length('x')")]
    public void ScalarFunctionsCannotBeUsedAsWindowsInValues(string expression)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        string sql=$"VALUES(1),({expression} OVER ())";
        Assert.That(db.Prepare(sql).Code,Is.EqualTo(ResultCode.Error));
        string message=expression[..expression.IndexOf('(')]+"() may not be used as a window function";
        Assert.That(db.LastError?.Message,Is.EqualTo(message));
        Assert.That(Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Query(native,sql))!.Message,Does.Contain(message));
    }

    [TestCase("VALUES(3),(row_number() OVER()+2),(sum(8) OVER()),(7)")]
    [TestCase("VALUES(row_number() OVER()),(2),(3),(row_number() OVER())")]
    [TestCase("SELECT column1 FROM (VALUES(8),(row_number() OVER()),(9)) ORDER BY 1")]
    [TestCase("WITH v(x) AS (VALUES(3),(count(*) OVER()),(4)) SELECT a.x,b.x FROM v a,v b ORDER BY 1,2")]
    [TestCase("VALUES(2),(CASE WHEN 1 THEN row_number() OVER() ELSE 9 END) UNION ALL SELECT 4")]
    public void WindowsInsideValuesUseIndependentSingletonPartitions(string sql)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        const string setup="CREATE TABLE t(a,b);BEGIN";
        db.Execute(setup);Execute(native,setup);
        const string insert="INSERT INTO t VALUES(1,2),(3,row_number() OVER()),(4,5),(6,sum(9) OVER()) RETURNING a,b";
        Compare.Rows(Query(native,insert),db.Query(insert).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        Compare.Rows(Query(native,"SELECT changes(),total_changes()"),db.Query("SELECT changes(),total_changes()").Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        db.Execute("ROLLBACK");Execute(native,"ROLLBACK");
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer,Is.Zero);
    }

    [Test]
    public void ReindexRejectsARedirectedWithoutRowidPrimaryRoot()
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="""
            CREATE TABLE t(a PRIMARY KEY,b UNIQUE) WITHOUT ROWID;
            PRAGMA writable_schema=ON;
            UPDATE sqlite_schema SET name='sqlite_autoindex_t_1' WHERE name='sqlite_autoindex_t_2';
            PRAGMA writable_schema=RESET;
            """;
        db.Execute(setup);Execute(native,setup);
        Assert.That(db.TryExecute("REINDEX"),Is.EqualTo(ResultCode.Corrupt));
        Assert.That(db.LastError?.Message,Is.EqualTo("database disk image is malformed"));
        Assert.That(Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Execute(native,"REINDEX"))!.SqliteErrorCode,Is.EqualTo(11));
    }

    [TestCase("CREATE TABLE t(a)", "b CHECK(missing_function(a))", "unknown function: missing_function()")]
    [TestCase("CREATE TABLE t(a)", "b CHECK(absent>0)", "error in table t after add column: no such column: absent")]
    [TestCase("CREATE TABLE t(a INTEGER) STRICT;INSERT INTO t VALUES(1)", "b INTEGER DEFAULT 'text'", "type mismatch on DEFAULT")]
    public void AlterValidatesAddedExpressionsAndStrictDefaultsBeforePublishingSchema(string setup,string definition,string message)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        db.Execute(setup);Execute(native,setup);
        string sql="ALTER TABLE t ADD COLUMN "+definition;
        Assert.That(Assert.Throws<EngineException>(()=>db.Execute(sql))!.Message,Is.EqualTo(message));
        Assert.That(Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Execute(native,sql))!.Message,Does.Contain(message));
        foreach(string query in new[]{"SELECT sql FROM sqlite_schema WHERE name='t'","SELECT * FROM t","PRAGMA integrity_check"})
            Compare.Rows(Query(native,query),db.Query(query).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
    }

    [Test]
    public void CheckConstraintsCanReferToUnshadowedRowidButGeneratedColumnsCannot()
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(a CHECK(rowid>0));INSERT INTO t(rowid,a) VALUES(5,8);ALTER TABLE t ADD COLUMN b CHECK(_rowid_>0)";
        db.Execute(setup);Execute(native,setup);
        Compare.Rows(Query(native,"SELECT rowid,* FROM t"),db.Query("SELECT rowid,* FROM t").Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        foreach(string sql in new[]{"CREATE TABLE w(a PRIMARY KEY CHECK(rowid>0)) WITHOUT ROWID","CREATE TABLE g(a,b AS(rowid))"})
        {
            Assert.That(db.Prepare(sql).Code,Is.EqualTo(ResultCode.Error));
            Assert.That(db.LastError?.Message,Is.EqualTo("no such column: rowid"));
            Assert.That(Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Execute(native,sql))!.Message,Does.Contain("no such column: rowid"));
        }
    }

    [TestCase("a")]
    [TestCase("abs(1)")]
    [TestCase("(SELECT 1)")]
    public void NonconstantWindowOffsetsFailAtExecutionAndRankingMayIgnoreTheFrame(string offset)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        string sql=$"SELECT count() OVER(ROWS BETWEEN {offset} PRECEDING AND CURRENT ROW) FROM (VALUES(1),(2))";
        var prepared=db.Prepare(sql);Assert.That(prepared.Code,Is.EqualTo(ResultCode.Ok));using var statement=prepared.Statement!;
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Error));
        const string message="frame starting offset must be a non-negative integer";
        Assert.That(db.LastError?.Message,Is.EqualTo(message));
        Assert.That(Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Query(native,sql))!.Message,Does.Contain(message));
        string ranked=sql.Replace("count()","row_number()",StringComparison.Ordinal);
        Compare.Rows(Query(native,ranked),db.Query(ranked).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
    }

    [TestCase("REINDEX i1", 3)]
    [TestCase("REINDEX expressions", 6)]
    public void ReindexRebuildsOnlyTheRequestedIndexes(string sql,int expectedCalls)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        int managedCalls=0,nativeCalls=0;
        using var callback=db.RegisterScalar("observe",1,(context,args)=>{managedCalls++;context.SetResult(args[0]);},FunctionFlags.Deterministic);
        native.CreateFunction("observe",(long value)=>{nativeCalls++;return value;},isDeterministic:true);
        const string setup="CREATE TABLE t(a,b);INSERT INTO t VALUES(1,4),(2,5),(3,6);CREATE INDEX i1 ON t(observe(a));CREATE INDEX i2 ON t(observe(b))";
        db.Execute(setup);Execute(native,setup);managedCalls=nativeCalls=0;
        db.Execute(sql);Execute(native,sql);
        Assert.That(managedCalls,Is.EqualTo(expectedCalls));Assert.That(nativeCalls,Is.EqualTo(expectedCalls));
        Compare.Rows(Query(native,"SELECT a,b FROM t INDEXED BY i1 ORDER BY observe(a)"),
            db.Query("SELECT a,b FROM t INDEXED BY i1 ORDER BY observe(a)").Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
    }

    [Test]
    public void FilterRemainsAResultAliasOutsideAggregateFilterSyntax()
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(x);INSERT INTO t VALUES(1),(2),(3)";
        db.Execute(setup);Execute(native,setup);
        foreach(string sql in new[]{"SELECT sum(x) filter FROM t","SELECT sum(x) FILTER(WHERE x>1) filter FROM t"})
            Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
    }

    [TestCase("CREATE TABLE t(x,y,UNIQUE(y,substr(x,1,2)))", "expressions prohibited in PRIMARY KEY and UNIQUE constraints")]
    [TestCase("CREATE TABLE t(x,y,PRIMARY KEY(y,substr(x,1,2))) WITHOUT ROWID", "expressions prohibited in PRIMARY KEY and UNIQUE constraints")]
    [TestCase("CREATE TEMP TRIGGER main.tr AFTER INSERT ON t BEGIN SELECT 1;END", "temporary trigger may not have qualified name")]
    [TestCase("ATTACH ':memory:' AS temp", "database temp is already in use")]
    [TestCase("REINDEX absent", "unable to identify the object to be reindexed")]
    public void SchemaBoundaryDiagnosticsMatchNativeWithoutPublishingObjects(string sql,string message)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        if(sql.Contains("TRIGGER",StringComparison.Ordinal)){db.Execute("CREATE TABLE t(x)");Execute(native,"CREATE TABLE t(x)");}
        Assert.That(Assert.Throws<EngineException>(()=>db.Execute(sql))!.Message,Is.EqualTo(message));
        Assert.That(Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Execute(native,sql))!.Message,Does.Contain(message));
        Compare.Rows(Query(native,"PRAGMA database_list"),db.Query("PRAGMA database_list").Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
    }

    [Test]
    public void ExponentialViewReferencesRejectBeforeAllocatingTheirExpandedTrees()
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t1(x);INSERT INTO t1 VALUES(5);CREATE VIEW v1 AS SELECT x*2 FROM t1";
        db.Execute(setup);Execute(native,setup);
        for(int count=2;count<=32768;count*=2)
        {
            string sql=$"CREATE VIEW v{count} AS SELECT * FROM v{count/2} UNION SELECT * FROM v{count/2}";
            db.Execute(sql);Execute(native,sql);
        }
        const string query="SELECT * FROM v32768 UNION SELECT * FROM v32768";
        Assert.That(db.Prepare(query).Code,Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError?.Message,Is.EqualTo("too many references to \"v1\": max 65535"));
        Assert.That(Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Execute(native,query))!.Message,
            Does.Contain("too many references to \"v1\": max 65535"));
        // A lexical CTE shadows the large view; unused definitions never expand.
        const string shadow="WITH v32768(x) AS(VALUES(7)),unused AS(SELECT * FROM main.v32768) SELECT * FROM v32768";
        Compare.Rows(Query(native,shadow),db.Query(shadow).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        db.SetProgressHandler(1000,()=>true);
        Assert.That(Assert.Throws<EngineException>(()=>db.Query("SELECT * FROM v32768"))!.Code,Is.EqualTo(ResultCode.Interrupt));
    }

    [Test]
    public void ViewReferencePreflightPreservesAttachedNamesAndIndependentVolatileOwners()
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        int managedCalls=0,nativeCalls=0;
        using var callback=db.RegisterScalar("observe",0,(context,args)=>context.SetResult(++managedCalls));
        native.CreateFunction("observe",()=>++nativeCalls);
        const string setup="ATTACH ':memory:' AS aux;CREATE TABLE aux.t(x);INSERT INTO aux.t VALUES(8);"+
            "CREATE VIEW aux.v AS SELECT x,observe() AS n FROM t;CREATE TEMP TABLE t(x);INSERT INTO t VALUES(99)";
        db.Execute(setup);Execute(native,setup);
        const string sql="SELECT * FROM aux.v a,aux.v b";
        Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        Assert.That(managedCalls,Is.EqualTo(nativeCalls));Assert.That(managedCalls,Is.EqualTo(2));
        db.Execute("CREATE VIEW cyclic AS SELECT * FROM cyclic");
        Assert.That(db.Prepare("SELECT * FROM cyclic").Code,Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError?.Message,Is.EqualTo("view cyclic is circularly defined"));
    }

    [TestCase("-(-9223372036854775808)")]
    [TestCase("CAST('17' AS INTEGER)")]
    [TestCase("-(-(+5))")]
    [TestCase("TRUE")]
    [TestCase("X'CAFE'")]
    public void AlterAcceptsNativeLiteralDefaultsThroughCastAndUnarySigns(string expression)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(a);INSERT INTO t VALUES(1)";db.Execute(setup);Execute(native,setup);
        string alter="ALTER TABLE t ADD COLUMN b DEFAULT ("+expression+")";db.Execute(alter);Execute(native,alter);
        const string sql="SELECT typeof(b),b FROM t";
        Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
    }

    [TestCase("b AS (a+2) STORED")]
    [TestCase("b DEFAULT (abs(-7))")]
    [TestCase("b NOT NULL")]
    [TestCase("b REFERENCES parent(x) DEFAULT 5")]
    public void AlterEmptyTablePermitsDefinitionsThatCannotRewriteExistingRows(string definition)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="PRAGMA foreign_keys=ON;CREATE TABLE parent(x PRIMARY KEY);INSERT INTO parent VALUES(5);CREATE TABLE t(a)";
        db.Execute(setup);Execute(native,setup);
        string sql="ALTER TABLE t ADD COLUMN "+definition;db.Execute(sql);Execute(native,sql);
        Compare.Rows(Query(native,"PRAGMA table_xinfo(t)"),db.Query("PRAGMA table_xinfo(t)").Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
    }

    [TestCase("")]
    [TestCase(" CHECK(c)")]
    public void GeneratedCyclesFailDuringCreatePreparationWithoutPublishingTheTable(string check)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        string sql="CREATE TABLE t(a,b AS(a+c),c AS(b)"+check+")";
        Assert.That(db.Prepare(sql).Code,Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError?.Message,Is.EqualTo("generated column loop on \"c\""));
        Assert.That(Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Execute(native,sql))!.Message,Does.Contain("generated column loop on \"c\""));
        Assert.That(db.Query("SELECT name FROM sqlite_schema WHERE name='t'"),Is.Empty);
    }

    [Test]
    public void GeneratedDependenciesUseNamesRatherThanCastTypesOrCollations()
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(a,text AS(CAST(a AS text)),nocase AS(a COLLATE nocase),b AS(c+1),c AS(a+1));INSERT INTO t(a) VALUES(3)";
        db.Execute(setup);Execute(native,setup);
        Compare.Rows(Query(native,"SELECT * FROM t"),db.Query("SELECT * FROM t").Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
    }

    [Test]
    public void ExpressionIndexConflictIdentifiesTheIndexAndViewUpsertRejectsBeforeItsTarget()
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(a,b);CREATE UNIQUE INDEX \"expression key\" ON t(a+b);INSERT INTO t VALUES(1,2);"+
            "CREATE VIEW v AS SELECT a FROM t;CREATE TRIGGER tr INSTEAD OF INSERT ON v BEGIN SELECT 1;END";
        db.Execute(setup);Execute(native,setup);
        foreach(var (sql,message) in new[]{("INSERT INTO t VALUES(2,1)","UNIQUE constraint failed: index 'expression key'"),
            ("INSERT INTO v VALUES(3) ON CONFLICT(absent) DO NOTHING","cannot UPSERT a view")})
        {
            Assert.That(Assert.Throws<EngineException>(()=>db.Execute(sql))!.Message,Is.EqualTo(message));
            Assert.That(Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Execute(native,sql))!.Message,Does.Contain(message));
        }
    }

    [TestCase("observe(x)", 100)]
    [TestCase("+observe(x)", 200)]
    [TestCase("observe(x+0)", 200)]
    public void OrderByReusesOnlyTheMatchingVolatileProjection(string order,int calls)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        int managedCalls=0,nativeCalls=0;
        using var callback=db.RegisterScalar("observe",1,(context,args)=>context.SetResult(++managedCalls));
        native.CreateFunction("observe",(long x)=>++nativeCalls);
        const string setup="CREATE TABLE t(x);WITH RECURSIVE c(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<100) INSERT INTO t SELECT x FROM c";
        db.Execute(setup);Execute(native,setup);
        string sql="SELECT observe(x) AS y FROM t ORDER BY "+order;
        Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        Assert.That(managedCalls,Is.EqualTo(calls));Assert.That(nativeCalls,Is.EqualTo(calls));
    }

    [TestCase("SELECT * FROM t WHERE x IN ()", 0)]
    [TestCase("SELECT * FROM t LEFT JOIN t b ON t.x=b.x WHERE t.x IN ()", 0)]
    [TestCase("SELECT count(*),sum(x),total(x) FROM t WHERE x IN ()", 1)]
    [TestCase("SELECT count(*) FROM t WHERE x IN () GROUP BY x", 0)]
    public void EmptyInAvoidsScanningWhilePreservingEmptyAggregateResults(string sql,int rows)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(x);INSERT INTO t VALUES(1),(2),(3)";
        db.Execute(setup);Execute(native,setup);
        using var statement=db.Prepare(sql).Statement!;
        var actual=new List<Cell[]>();ResultCode status;
        while((status=statement.Step())==ResultCode.Row)actual.Add(Enumerable.Range(0,statement.ColumnCount).Select(i=>CellValue(statement.CopyValue(i))).ToArray());
        Assert.That(status,Is.EqualTo(ResultCode.Done));Assert.That(actual,Has.Count.EqualTo(rows));
        Compare.Rows(Query(native,sql),actual.ToArray(),"ordered");
        Assert.That(statement.GetStatus(StatementStatus.FullScanSteps),Is.Zero);
    }

    [TestCase("a,b")]
    [TestCase("(a,b)")]
    [TestCase("a LEFT JOIN (b JOIN c)")]
    [TestCase("a RIGHT JOIN (b LEFT JOIN c)")]
    [TestCase("(a RIGHT JOIN (b LEFT JOIN c))")]
    public void NestedJoinLabelsPreserveOriginAndMaterializedDuplicateNames(string from)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE a(c0);CREATE TABLE b(c0);CREATE TABLE c(c0);INSERT INTO a VALUES(1);INSERT INTO b VALUES(2);INSERT INTO c VALUES(3)";
        db.Execute(setup);Execute(native,setup);
        using var command=native.CreateCommand();command.CommandText="SELECT * FROM "+from;
        using var reader=command.ExecuteReader();using var statement=db.Prepare(command.CommandText).Statement!;
        Assert.That(Enumerable.Range(0,statement.ColumnCount).Select(statement.GetColumnName),
            Is.EqualTo(Enumerable.Range(0,reader.FieldCount).Select(reader.GetName)));
        while(reader.Read())
        {
            Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
            for(int i=0;i<reader.FieldCount;i++)Assert.That(CellValue(statement.CopyValue(i)),Is.EqualTo(Cell.From(reader.GetValue(i))));
        }
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Done));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void EmptyInnerJoinStopsBeforeTheCartesianPrefixButOuterJoinsPreserveRows(bool withoutRowid)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        int population=withoutRowid?3:100;
        string setup="CREATE TABLE t(x INTEGER PRIMARY KEY);"+
            $"WITH RECURSIVE c(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<{population}) INSERT INTO t SELECT x FROM c;"+
            "CREATE TABLE e(x INTEGER PRIMARY KEY)"+(withoutRowid?" WITHOUT ROWID":"");
        db.Execute(setup);Execute(native,setup);
        foreach(string from in new[]{"t,t,t,t,t,t,e","t,t LEFT JOIN t,e","t,t LEFT JOIN e",
            "t,e RIGHT JOIN (SELECT 123 x) r ON 1", "t,e FULL JOIN (SELECT 123 x) r ON 1"})
        {
            int callbacks=0;db.SetProgressHandler(1000,()=>++callbacks>=100);
            string sql="SELECT count(*) FROM "+from;
            Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
            db.SetProgressHandler(0,null);
            Assert.That(callbacks,Is.LessThan(100),from);
        }
        // The proof is read from the current transaction, never cached on the
        // prepared plan: inserting, then rolling back, changes the answer.
        using var statement=db.Prepare("SELECT count(*) FROM t,e").Statement!;
        for(int stage=0;stage<3;stage++)
        {
            long expected=stage==1?population:0;
            Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
            Assert.That(statement.CopyValue(0).Integer,Is.EqualTo(expected));
            Assert.That(statement.Step(),Is.EqualTo(ResultCode.Done));statement.Reset();
            if(stage==0)db.Execute("BEGIN;INSERT INTO e VALUES(1)");
            else if(stage==1)db.Execute("ROLLBACK");
        }
    }

    [TestCase("RIGHT")]
    [TestCase("FULL")]
    public void UsingRejectsAmbiguousColumnsInANestedJoin(string join)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        const string setup = "CREATE TABLE a(x);CREATE TABLE b(x);CREATE TABLE c(x)";
        db.Execute(setup);
        Execute(native, setup);
        string sql = $"SELECT * FROM a {join} JOIN (b JOIN c) USING(x)";
        Assert.That(db.Prepare(sql).Code, Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError?.Message, Is.EqualTo("ambiguous column name: x"));
        Assert.That(Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Query(native, sql))!.Message,
            Does.Contain("ambiguous column name: x"));
    }

    [Test]
    public void ForeignKeyParentViewProducesMismatchAtPreparation()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        const string setup = "PRAGMA foreign_keys=ON;CREATE TABLE c(x REFERENCES v(y));CREATE VIEW v AS SELECT x AS y FROM c";
        db.Execute(setup);
        Execute(native, setup);
        const string message = "foreign key mismatch - \"c\" referencing \"v\"";
        var prepared = db.Prepare("INSERT INTO c DEFAULT VALUES");
        Assert.That(prepared.Code, Is.EqualTo(ResultCode.Error));
        Assert.That(prepared.Statement, Is.Null);
        Assert.That(db.LastError?.Message, Is.EqualTo(message));
        Assert.That(Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(native, "INSERT INTO c DEFAULT VALUES"))!.Message, Does.Contain(message));
        const string check = "PRAGMA foreign_key_check(c)";
        Assert.That(Assert.Throws<EngineException>(() => db.Query(check))!.Message, Is.EqualTo(message));
        Assert.That(Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Query(native, check))!.Message, Does.Contain(message));
        Assert.That(db.Query("SELECT * FROM c"), Is.Empty);
    }

    [TestCase("INSERT", "new")]
    [TestCase("UPDATE", "old")]
    [TestCase("UPDATE", "new")]
    [TestCase("DELETE", "old")]
    public void TriggerDerivedColumnsRetainTheirAffinityAndCollation(string triggerEvent, string row)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        string setup = $"""
            CREATE TABLE t(x TEXT COLLATE nocase);
            CREATE TABLE log(value);
            INSERT INTO t VALUES('a');
            CREATE TRIGGER tr AFTER {triggerEvent} ON t BEGIN
              INSERT INTO log SELECT y FROM (SELECT {row}.x y) WHERE y='A';
              INSERT INTO log SELECT y FROM (SELECT CAST({row}.x AS TEXT) y) WHERE y='A';
              INSERT INTO log SELECT y FROM (SELECT +{row}.x y) WHERE y='A';
              INSERT INTO log SELECT y FROM (SELECT {row}.rowid y);
            END;
            """;
        db.Execute(setup);
        Execute(native, setup);
        string mutation = triggerEvent switch
        {
            "INSERT" => "INSERT INTO t VALUES('a')",
            "UPDATE" => "UPDATE t SET x='A'",
            _ => "DELETE FROM t"
        };
        db.Execute(mutation);
        Execute(native, mutation);
        Compare.Rows(Query(native, "SELECT * FROM log ORDER BY rowid"),
            db.Query("SELECT * FROM log ORDER BY rowid").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        Assert.That(db.Query("SELECT * FROM log"), Has.Count.EqualTo(4));
    }

    [TestCase("SELECT 1 /*first*/, 2 /*last*/; SELECT 99")]
    [TestCase("SELECT 'é' /*雪*/, '雨' /*末*/  ")]
    [TestCase("SELECT 1, 2 /* ")]
    [TestCase("SELECT 1 -- last comment\n")]
    [TestCase("SELECT 1 /*before alias*/ AS one, 2 /*implicit*/ two")]
    [TestCase("SELECT (1 + 2) /*first arm*/ UNION ALL SELECT 4")]
    public void UnaliasedColumnLabelsIncludeTrailingCommentsWithoutSqlTail(string sql)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        using var command = native.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        using var statement = db.Prepare(sql).Statement!;
        Assert.That(statement.ColumnCount, Is.EqualTo(reader.FieldCount));
        for (int i = 0; i < reader.FieldCount; i++)
            Assert.That(statement.GetColumnName(i), Is.EqualTo(reader.GetName(i)));
        while (reader.Read())
        {
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
            for (int i = 0; i < reader.FieldCount; i++)
                Assert.That(CellValue(statement.CopyValue(i)), Is.EqualTo(Cell.From(reader.GetValue(i))));
        }
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void IndexedMutationsBoundCandidatesAndRetainTheCompleteReloadedRow(bool update)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,k,other);CREATE INDEX tk ON t(k);"+
            "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<512) INSERT INTO t SELECT x,x%16,'payload-'||x FROM n";
        db.Execute(setup);Execute(native,setup);
        foreach(string hint in new[]{""," NOT INDEXED"})
        {
            db.Execute("SAVEPOINT trial");Execute(native,"SAVEPOINT trial");
            string sql=update?$"UPDATE t{hint} SET id=id+1000 WHERE k=7 RETURNING id,k,other":$"DELETE FROM t{hint} WHERE k=7 RETURNING id,k,other";
            using var statement=db.Prepare(sql).Statement!;
            var rows=new List<Cell[]>();ResultCode result;
            while((result=statement.Step())==ResultCode.Row)rows.Add(Enumerable.Range(0,statement.ColumnCount).Select(i=>CellValue(statement.CopyValue(i))).ToArray());
            Assert.That(result,Is.EqualTo(ResultCode.Done));
            Compare.Rows(Query(native,sql),rows.ToArray(),"ordered");
            Assert.That(statement.GetStatus(StatementStatus.FullScanSteps),hint.Length==0?Is.Zero:Is.EqualTo(512));
            Assert.That(statement.GetQueryPlan()[0].Detail,Does.Contain(hint.Length==0?"INDEX tk":"SCAN t"));
            foreach(string check in new[]{"SELECT * FROM t ORDER BY id","PRAGMA integrity_check","SELECT changes(),total_changes(),last_insert_rowid()"})
                Compare.Rows(Query(native,check),db.Query(check).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
            db.Execute("ROLLBACK TO trial;RELEASE trial");Execute(native,"ROLLBACK TO trial;RELEASE trial");
        }
    }

    [TestCase("3")]
    [TestCase("'3'")]
    [TestCase("'3.0'")]
    public void IndexRowidSuffixSeeksOneDuplicateInsteadOfScanningThePrefix(string key)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,a,b TEXT);CREATE INDEX ti ON t(a,b);"+
            "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048) INSERT INTO t SELECT x,1,1 FROM n";
        db.Execute(setup);Execute(native,setup);
        string sql="SELECT id,a,b FROM t INDEXED BY ti WHERE a=1 AND b=1 AND id="+key;
        int work=0;db.SetProgressHandler(1,()=>{work++;return false;});
        Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        db.SetProgressHandler(0,null);
        Assert.That(work,Is.LessThan(64),"The bounded seek must not visit all 2,048 duplicate keys");
        using var statement=db.Prepare(sql).Statement!;
        Assert.That(statement.GetQueryPlan()[0].Detail,Does.Contain("a=? AND b=? AND rowid=?"));
    }

    [TestCase(false,false)]
    [TestCase(false,true)]
    [TestCase(true,false)]
    [TestCase(true,true)]
    public void WithoutRowidIndexSuffixBoundsPreserveDirectionCollationAndCoveringReads(bool descending,bool reverse)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        string direction=descending?"DESC":"ASC";
        string setup=$"CREATE TABLE t(a TEXT COLLATE NOCASE,b INTEGER,c,payload,PRIMARY KEY(a {direction},b {direction})) WITHOUT ROWID;CREATE INDEX ti ON t(c);"+
            "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048) INSERT INTO t SELECT 'Key',x,1,'payload-'||x FROM n";
        db.Execute(setup);Execute(native,setup);
        string order=descending^reverse?"DESC":"ASC";
        foreach(string projection in new[]{"a,b,c","a,b,c,payload"})
        {
            string sql=$"SELECT {projection} FROM t INDEXED BY ti WHERE c=1 AND a='KEY' AND b>2044 AND b<=2047 ORDER BY b {order}";
            int work=0;db.SetProgressHandler(1,()=>{work++;return false;});
            using var statement=db.Prepare(sql).Statement!;
            var rows=new List<Cell[]>();ResultCode result;
            while((result=statement.Step())==ResultCode.Row)rows.Add(Enumerable.Range(0,statement.ColumnCount).Select(i=>CellValue(statement.CopyValue(i))).ToArray());
            db.SetProgressHandler(0,null);
            Assert.That(result,Is.EqualTo(ResultCode.Done));Compare.Rows(Query(native,sql),rows.ToArray(),"ordered");
            Assert.That(rows.Count,Is.EqualTo(3));
            Assert.That(work,Is.LessThan(64),"The primary-key range must not scan all 2,048 equal secondary keys");
            Assert.That(statement.GetStatus(StatementStatus.Sorts),Is.Zero,"The primary-key suffix supplies the requested order");
            Assert.That(statement.GetQueryPlan()[0].Detail,Does.Contain("c=? AND a=? AND b>? AND b<?"));
        }
        const string changed="UPDATE t SET b=b+3000 WHERE c=1 AND a='key' AND b>=2046 RETURNING a,b,payload";
        Compare.Rows(Query(native,changed),db.Query(changed).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"multiset");
        Compare.Rows(Query(native,"PRAGMA integrity_check"),db.Query("PRAGMA integrity_check").Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
    }

    [Test]
    public void SchemaTokenCollectionIsIsolatedFromConcurrentOrdinaryPreparation()
    {
        using var rendezvous=new Barrier(2);
        var rename=Task.Run(()=>
        {
            using var db=Database.Open(":memory:");
            db.Execute("CREATE TABLE t(a);CREATE VIEW v AS SELECT a FROM t;INSERT INTO t VALUES(7)");
            rendezvous.SignalAndWait();
            for(int i=0;i<100;i++)db.Execute("ALTER TABLE t RENAME a TO b;ALTER TABLE t RENAME b TO a");
            Assert.That(db.Query("SELECT a FROM v")[0][0].Integer,Is.EqualTo(7));
        });
        using var other=Database.Open(":memory:");other.Execute("CREATE TABLE t(a);INSERT INTO t VALUES(9)");
        rendezvous.SignalAndWait();
        for(int i=0;i<1000;i++)Assert.That(other.Query("SELECT DISTINCT a FROM t ORDER BY a")[0][0].Integer,Is.EqualTo(9));
        rename.GetAwaiter().GetResult();
    }

    [Test]
    public void RenameUsesColumnBindingsAcrossTriggersSubqueriesAndCompoundOrdering()
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="""
            CREATE TABLE t(a,b);CREATE TABLE owner(a);CREATE TABLE log(value);
            CREATE TRIGGER tr AFTER INSERT ON owner BEGIN
              INSERT INTO log SELECT a FROM t UNION SELECT b FROM t ORDER BY a;
              UPDATE owner SET a=(SELECT a FROM t) WHERE a<0;
              SELECT new.a;
            END;
            CREATE VIEW v AS SELECT (SELECT a FROM owner) AS original,t.a FROM t
              WHERE a IN () OR (a>1 AND 0);
            INSERT INTO t VALUES(7,8);
            ALTER TABLE t RENAME a TO renamed;
            INSERT INTO owner VALUES(4);
            """;
        db.Execute(setup);Execute(native,setup);
        foreach(string sql in new[]{"SELECT sql FROM sqlite_schema ORDER BY name","SELECT * FROM log ORDER BY value","SELECT * FROM owner","SELECT * FROM v"})
            Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
    }

    [Test]
    public void RenameChecksStoredNamesWithoutCompilingFunctionExecution()
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(a);CREATE VIEW v AS SELECT absent_function(a) FROM t;ALTER TABLE t RENAME a TO a;ALTER TABLE t RENAME TO renamed;";
        db.Execute(setup);Execute(native,setup);
        Compare.Rows(Query(native,"SELECT sql FROM sqlite_schema ORDER BY name"),db.Query("SELECT sql FROM sqlite_schema ORDER BY name").Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        Assert.Throws<EngineException>(()=>db.Query("SELECT * FROM v"));
        Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Query(native,"SELECT * FROM v"));
        const string invalid="DROP VIEW v;CREATE VIEW v AS SELECT sum(a) FROM renamed WINDOW unused AS (ORDER BY absent)";
        db.Execute(invalid);Execute(native,invalid);
        Assert.Throws<EngineException>(()=>db.Execute("ALTER TABLE renamed RENAME TO other"));
        Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Execute(native,"ALTER TABLE renamed RENAME TO other"));
        Compare.Rows(Query(native,"SELECT sql FROM sqlite_schema ORDER BY name"),db.Query("SELECT sql FROM sqlite_schema ORDER BY name").Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
    }

    [Test]
    public void SchemaChangesDoNotRetroactivelyEnforceUnrelatedForeignKeys()
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="PRAGMA foreign_keys=OFF;CREATE TABLE invalid(a REFERENCES absent);INSERT INTO invalid VALUES(1);CREATE TABLE parent(a PRIMARY KEY);CREATE TABLE child(a REFERENCES parent);PRAGMA foreign_keys=ON;ALTER TABLE parent RENAME a TO b;CREATE TABLE other(a);INSERT INTO parent VALUES(2);INSERT INTO child VALUES(2);";
        db.Execute(setup);Execute(native,setup);
        foreach(string sql in new[]{"SELECT sql FROM sqlite_schema ORDER BY name","SELECT * FROM child","SELECT * FROM invalid"})
            Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        Assert.Throws<EngineException>(()=>db.Execute("INSERT INTO child VALUES(3)"));
        Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Execute(native,"INSERT INTO child VALUES(3)"));
        Compare.Rows(Query(native,"SELECT * FROM child"),db.Query("SELECT * FROM child").Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
    }

    [TestCase("BEFORE")]
    [TestCase("AFTER")]
    public void InvalidTriggerWhenPreservesPreviousChangeCounters(string timing)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        string setup=$"CREATE TABLE t(a);INSERT INTO t VALUES(1),(2);CREATE TRIGGER bad {timing} INSERT ON t WHEN absent BEGIN SELECT 1;END;";
        db.Execute(setup);Execute(native,setup);
        Assert.Throws<EngineException>(()=>db.Execute("INSERT INTO t VALUES(3)"));
        Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Execute(native,"INSERT INTO t VALUES(3)"));
        foreach(string sql in new[]{"SELECT changes(),total_changes(),last_insert_rowid()","SELECT * FROM t"})
            Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
    }

    [TestCase("EXPLAIN DELETE FROM t",false)]
    [TestCase("EXPLAIN DELETE FROM t",true)]
    [TestCase("EXPLAIN QUERY PLAN DELETE FROM t",false)]
    [TestCase("EXPLAIN SELECT * FROM t",true)]
    [TestCase("EXPLAIN CREATE TABLE other(a)",true)]
    public void ExplainPublishesInnerMutationCountersOnlyWhenHalted(string sql,bool earlyDispose)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(a);INSERT INTO t VALUES(1),(2),(3)";
        db.Execute(setup);Execute(native,setup);
        using(var command=native.CreateCommand())
        {
            command.CommandText=sql;
            using var reader=command.ExecuteReader();using var statement=db.Prepare(sql).Statement!;
            bool nativeRow=reader.Read();var result=statement.Step();
            if(nativeRow && result==ResultCode.Row)
                Compare.Rows(Query(native,"SELECT changes()"),[[Cell.From(db.Changes)]],"ordered");
            if(!earlyDispose)
            {
                while(reader.Read()){}
                while(result==ResultCode.Row)result=statement.Step();
                Assert.That(result,Is.EqualTo(ResultCode.Done));
            }
        }
        foreach(string check in new[]{"SELECT changes(),total_changes(),last_insert_rowid()","SELECT * FROM t"})
            Compare.Rows(Query(native,check),db.Query(check).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
    }

    [TestCase("SELECT absent IN (),absent NOT IN ()",1)]
    [TestCase("SELECT sum(a) IN () FROM t",1)]
    [TestCase("SELECT 0 AND sum(a) FROM t",1)]
    [TestCase("SELECT observe() IN () FROM t",3)]
    [TestCase("SELECT observe() NOT IN () FROM t",3)]
    public void EmptyMembershipElidesValuesButRetainsAggregateQueryShape(string sql,int expectedRows)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        int calls=0,nativeCalls=0;using var callback=db.RegisterScalar("observe",0,(context,_)=>context.SetResult(++calls));
        native.CreateFunction("observe",()=>++nativeCalls);
        const string setup="CREATE TABLE t(a);INSERT INTO t VALUES(1),(2),(3)";db.Execute(setup);Execute(native,setup);
        var rows=db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray();
        Compare.Rows(Query(native,sql),rows,"ordered");Assert.That(rows,Has.Length.EqualTo(expectedRows));
        Assert.That(calls,Is.Zero);Assert.That(nativeCalls,Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ExplicitUniqueOnIntegerPrimaryKeyRetainsItsIndex(bool withoutRowid)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        string setup="CREATE TABLE t(a INTEGER UNIQUE PRIMARY KEY,b UNIQUE,UNIQUE(a))"+(withoutRowid?" WITHOUT ROWID":"")+";INSERT INTO t VALUES(123,'value')";
        db.Execute(setup);Execute(native,setup);
        foreach(string sql in new[]{"SELECT name,tbl_name,sql FROM sqlite_schema ORDER BY name","PRAGMA index_list(t)","SELECT * FROM t","PRAGMA integrity_check"})
            Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
    }

    [TestCase("b")]
    [TestCase("\"b\"")]
    [TestCase("[b]")]
    public void RenameColumnPreservesIdentifierQuoting(string replacement)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(a INTEGER PRIMARY KEY,\"other\");CREATE TABLE c(x REFERENCES t(a));CREATE INDEX i ON t(a+1);CREATE VIEW v AS SELECT a,\"a\" FROM t;INSERT INTO t VALUES(7,9);";
        db.Execute(setup);Execute(native,setup);
        string rename="ALTER TABLE t RENAME a TO "+replacement;db.Execute(rename);Execute(native,rename);
        foreach(string sql in new[]{"SELECT sql FROM sqlite_schema ORDER BY name","SELECT * FROM v","PRAGMA foreign_key_list(c)"})
            Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
    }

    [Test]
    public void CteDependenciesUseTheirDefinitionScope()
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string sql="WITH x1 AS(SELECT 10),x2 AS(SELECT * FROM x1),x3 AS(WITH x1 AS(SELECT 11) SELECT * FROM x2 UNION ALL SELECT * FROM x1) SELECT * FROM x3";
        var rows=db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray();
        Compare.Rows(Query(native,sql),rows,"ordered");Compare.Rows([[Cell.From(10L)],[Cell.From(11L)]],rows,"ordered");
    }

    [Test]
    public void BooleanProjectionMetadataPreservesDeclaredNamesAndLiteralSemantics()
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE dual(dummy);INSERT INTO dual VALUES('X');CREATE TABLE named(\"TRUE\");INSERT INTO named VALUES(42)";
        db.Execute(setup);Execute(native,setup);
        foreach(string sql in new[]{
            "SELECT column1,column2 FROM (SELECT TRUE,FALSE)",
            "WITH c(\"TRUE\") AS(SELECT 42) SELECT column1,2 IS TRUE FROM c",
            "SELECT column1 FROM (SELECT \"TRUE\" FROM named)",
            "WITH c AS(SELECT TRUE,(WITH d AS(SELECT avg(DISTINCT TRUE) FROM dual) SELECT 2571 FROM d) AS s FROM dual GROUP BY 1) SELECT (SELECT 1324 FROM c) FROM c"})
            Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
    }

    [TestCase("c",0)]
    [TestCase("d",1)]
    public void OrderedLimitScanAccountsForResidualTableLookups(string indexColumn,int expectedSorts)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        string setup="CREATE TABLE t(a,b,c,d);WITH RECURSIVE n(x) AS(VALUES(0) UNION ALL SELECT x+1 FROM n WHERE x<100) INSERT INTO t SELECT x/10,x%10,x%19,x FROM n;CREATE INDEX i ON t(a,b,"+indexColumn+")";
        db.Execute(setup);Execute(native,setup);
        const string sql="SELECT * FROM t WHERE c=4 ORDER BY a,b LIMIT 2";
        using var statement=db.Prepare(sql).Statement!;var rows=new List<Cell[]>();
        while(statement.Step()==ResultCode.Row)rows.Add(Enumerable.Range(0,statement.ColumnCount).Select(i=>CellValue(statement.CopyValue(i))).ToArray());
        Compare.Rows(Query(native,sql),rows.ToArray(),"ordered");
        Assert.That(statement.GetStatus(StatementStatus.Sorts),Is.EqualTo(expectedSorts));
    }

    [Test]
    public void CompoundColumnLivenessRetainsCountFilterInputs()
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(a,b);INSERT INTO t VALUES(1,'one'),(2,NULL),(3,'three');";
        db.Execute(setup);Execute(native,setup);
        const string sql="SELECT count(*) FILTER(WHERE b IS NULL),count() FILTER(WHERE a=1) FROM (SELECT a,b FROM t UNION ALL SELECT a,b FROM t)";
        var rows=db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray();
        Compare.Rows(Query(native,sql),rows,"ordered");Compare.Rows([[Cell.From(2L),Cell.From(2L)]],rows,"ordered");
    }

    [TestCase("UNION ALL", "a", 0)]
    [TestCase("UNION ALL", "x", 2)]
    [TestCase("UNION", "a", 2)]
    [TestCase("UNION ALL", "a", 2, true)]
    public void UnusedCompoundProjectionHonorsSetAndOrderingBarriers(string operation,string projection,int expectedCalls,bool ordered=false)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        int managedCalls=0,nativeCalls=0;
        using var callback=db.RegisterScalar("observe",0,(context,_)=>context.SetResult(++managedCalls));
        native.CreateFunction("observe",()=>++nativeCalls);
        string sql=$"SELECT {projection} FROM (SELECT 2 AS a,observe() AS x {operation} SELECT 1,observe()"+(ordered?" ORDER BY x":"")+")";
        Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        Assert.That(managedCalls,Is.EqualTo(expectedCalls));Assert.That(nativeCalls,Is.EqualTo(expectedCalls));
    }

    [Test]
    public void Fts5CreationPublishesTheShadowConstructorRowid()
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string sql="CREATE TABLE t(x);INSERT INTO t(rowid,x) VALUES(123,1);CREATE VIRTUAL TABLE f USING fts5(x)";
        db.Execute(sql);Execute(native,sql);
        const string counters="SELECT last_insert_rowid(),changes(),total_changes()";
        Compare.Rows(Query(native,counters),db.Query(counters).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        Assert.That(db.LastInsertRowId,Is.EqualTo(10));
    }

    [Test]
    public void QualifiedIntegrityCheckIsLocalWhileFullCheckStillDetectsSharedRoots()
    {
        string folder=Path.Combine(Path.GetTempPath(),"pumadb-m19-integrity-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try
        {
            string path=Path.Combine(folder,"puma.db");
            using(var db=Database.Open(path))
                db.Execute("CREATE TABLE t(a INT) STRICT;CREATE TABLE alias(a);INSERT INTO t VALUES(1);"+
                    "PRAGMA writable_schema=ON;UPDATE sqlite_schema SET rootpage=(SELECT rootpage FROM sqlite_schema WHERE name='t') WHERE name='alias'");
            using var reopened=Database.Open(path);
            Assert.That(reopened.Query("PRAGMA quick_check(t)")[0][0].GetText(),Is.EqualTo("ok"));
            Assert.That(reopened.Query("PRAGMA quick_check")[0][0].GetText(),Is.Not.EqualTo("ok"));
        }
        finally{Directory.Delete(folder,true);}
    }

    [Test]
    public void CompoundMergeKeepsBoundedSearchesWithoutStatistics()
    {
        using var db=Database.Open(":memory:");
        using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,k);CREATE TABLE u(id INTEGER PRIMARY KEY,k);"+
            "CREATE INDEX tk ON t(k);CREATE INDEX uk ON u(k);"+
            "WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2000) INSERT INTO t SELECT x,x%100 FROM n;"+
            "INSERT INTO u SELECT * FROM t;";
        db.Execute(setup);Execute(native,setup);
        const string sql="SELECT k FROM t WHERE id<32 INTERSECT SELECT k FROM u WHERE id<64";
        using var statement=db.Prepare(sql).Statement!;var rows=new List<Cell[]>();
        while(statement.Step()==ResultCode.Row)rows.Add([CellValue(statement.CopyValue(0))]);
        Compare.Rows(Query(native,sql),rows.ToArray(),"ordered");
        Assert.That(statement.GetStatus(StatementStatus.FullScanSteps),Is.LessThan(100),
            "A synthesized compound order must not turn narrow ranges into full index scans");
    }

    [TestCase("DELETE FROM outer_t", null)]
    [TestCase("UPDATE outer_t SET b=9", 9L)]
    public void StreamingJoinReloadsOuterValuesAfterNestedMutation(string mutation,long? expected)
    {
        using var db=Database.Open(":memory:");
        using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE outer_t(a,b);CREATE TABLE inner_t(c,d);INSERT INTO outer_t VALUES(1,2);INSERT INTO inner_t VALUES(3,4),(5,6);";
        db.Execute(setup);Execute(native,setup);
        const string sql="SELECT CASE WHEN c=5 THEN b ELSE NULL END,c,d FROM outer_t CROSS JOIN inner_t";
        using var statement=db.Prepare(sql).Statement!;
        Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!,sql,out var prepared),Is.Zero);
        using var nativeStatement=prepared;
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
        Assert.That(SQLitePCL.raw.sqlite3_step(nativeStatement),Is.EqualTo(100));
        db.Execute(mutation);Execute(native,mutation);
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
        Assert.That(SQLitePCL.raw.sqlite3_step(nativeStatement),Is.EqualTo(100));
        Assert.That(statement.GetColumnType(0),Is.EqualTo(expected is null?ColumnType.Null:ColumnType.Integer));
        Assert.That(SQLitePCL.raw.sqlite3_column_type(nativeStatement,0),Is.EqualTo(expected is null?5:1));
        if(expected is { } value)
        {
            Assert.That(statement.GetInt64(0),Is.EqualTo(value));
            Assert.That(SQLitePCL.raw.sqlite3_column_int64(nativeStatement,0),Is.EqualTo(value));
        }
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Done));
        Assert.That(SQLitePCL.raw.sqlite3_step(nativeStatement),Is.EqualTo(101));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void VacuumSchemaInsertPublishesRowidAndPreservesChangeCounters(bool logicalObject)
    {
        using var db=Database.Open(":memory:");
        using var native=new NativeConnection("Data Source=:memory:");native.Open();
        string setup="CREATE TABLE a(x);CREATE TABLE b(y);INSERT INTO b(rowid,y) VALUES(234,2);"+
            (logicalObject?"CREATE VIEW v AS SELECT * FROM a;":"");
        db.Execute(setup);Execute(native,setup);db.Execute("VACUUM");Execute(native,"VACUUM");
        const string query="SELECT last_insert_rowid(),changes(),total_changes()";
        Compare.Rows(Query(native,query),db.Query(query).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        Assert.That(db.LastInsertRowId,Is.EqualTo(logicalObject?3:234));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void NonCoveringOrderedIndexAvoidsSortingWithoutChangingRows(bool descending)
    {
        using var db=Database.Open(":memory:");
        using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(a,b,c,UNIQUE(b,c));INSERT INTO t VALUES('third',2,3),('first',1,1),('second',1,2),('null',NULL,9);";
        db.Execute(setup);Execute(native,setup);
        string sql="SELECT * FROM t ORDER BY b"+(descending?" DESC":"")+",c"+(descending?" DESC":"");
        using var statement=db.Prepare(sql).Statement!;var rows=new List<Cell[]>();
        while(statement.Step()==ResultCode.Row)rows.Add(Enumerable.Range(0,statement.ColumnCount).Select(i=>CellValue(statement.CopyValue(i))).ToArray());
        Compare.Rows(Query(native,sql),rows.ToArray(),"ordered");
        Assert.That(statement.GetStatus(StatementStatus.Sorts),Is.Zero,"The index provides the complete order");
        Assert.That(db.Query("EXPLAIN QUERY PLAN "+sql).Any(r=>r[3].GetText().Contains("USING INDEX sqlite_autoindex_t_1",StringComparison.Ordinal)),Is.True);
    }

    [TestCase("done", false, Durability.Normal)]
    [TestCase("reset", false, Durability.Normal)]
    [TestCase("finalize", false, Durability.Normal)]
    [TestCase("done", true, Durability.Normal)]
    [TestCase("reset", true, Durability.Normal)]
    [TestCase("finalize", true, Durability.Normal)]
    [TestCase("done", false, Durability.Full)]
    [TestCase("reset", false, Durability.Full)]
    [TestCase("finalize", false, Durability.Full)]
    [TestCase("done", true, Durability.Full)]
    [TestCase("reset", true, Durability.Full)]
    [TestCase("finalize", true, Durability.Full)]
    public void ReturningPublishesOwnCountersOnlyWhenTheStatementFinishes(string finish,bool trigger,Durability durability)
    {
        // changes2-1.1/1.2 plus reset/finalize and trigger companions. Use the
        // public native step API so the provider cannot prefetch the last row.
        string folder=Path.Combine(Path.GetTempPath(),"pumadb-m19-returning-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db=Database.Open(Path.Combine(folder,"puma.db"),new(){Storage=new(){Durability=durability}});
            using var native=new NativeConnection("Data Source="+Path.Combine(folder,"native.db")+";Pooling=False");native.Open();
            Execute(native,"PRAGMA journal_mode=WAL;PRAGMA synchronous="+(durability==Durability.Full?"FULL":"NORMAL"));
            string setup="CREATE TABLE t(id INTEGER PRIMARY KEY);CREATE TABLE log(x);INSERT INTO t VALUES(1);"+
                (trigger?"CREATE TRIGGER tr AFTER INSERT ON t BEGIN INSERT INTO log VALUES(new.id);END;":"");
            db.Execute(setup);Execute(native,setup);
            const string sql="INSERT INTO t VALUES(2),(3),(4) RETURNING id";
            using var statement=db.Prepare(sql).Statement!;
            Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!,sql,out var prepared),Is.Zero);
            using var nativeStatement=prepared;
            Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
            Assert.That(SQLitePCL.raw.sqlite3_step(nativeStatement),Is.EqualTo(100));
            Counters(1,trigger?4:1);
            if(finish=="done")
            {
                while(statement.Step()==ResultCode.Row) { }
                while(SQLitePCL.raw.sqlite3_step(nativeStatement)==100) { }
            }
            else if(finish=="reset")
            {
                Assert.That(statement.Reset(),Is.EqualTo(ResultCode.Ok));
                Assert.That(SQLitePCL.raw.sqlite3_reset(nativeStatement),Is.Zero);
            }
            else
            {
                Assert.That(statement.FinalizeStatement(),Is.EqualTo(ResultCode.Ok));
                Assert.That(SQLitePCL.raw.sqlite3_finalize(nativeStatement),Is.Zero);
            }
            Counters(3,trigger?7:4);
            Compare.Rows(Query(native,"SELECT id FROM t ORDER BY id"),db.Query("SELECT id FROM t ORDER BY id").Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");

            void Counters(long changes,long total)
            {
                Compare.Rows([[Cell.From(changes),Cell.From(total)]],Query(native,"SELECT changes(),total_changes()"),"ordered");
                Assert.That((db.Changes,db.TotalChanges),Is.EqualTo((changes,total)));
            }
        }
        finally{Directory.Delete(folder,true);}
    }

    [TestCase(1024)]
    [TestCase(2*1024*1024)]
    public void MultipleWindowOrdersPreserveInnerTraversalForOuterTies(int budget)
    {
        // window9-1.4/1.5, with an owned payload forcing the small-budget spill
        // path. The original NOCASE peer groups retain both spellings.
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=budget});
        using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE fruits(name TEXT COLLATE NOCASE,color TEXT COLLATE NOCASE,pad);"+
            "INSERT INTO fruits VALUES('apple','RED',zeroblob(2048)),('APPLE','yellow',zeroblob(2048)),('pear','YELLOW',zeroblob(2048)),('PEAR','green',zeroblob(2048));";
        db.Execute(setup);Execute(native,setup);
        const string sql="SELECT name,color,dense_rank() OVER(ORDER BY name),dense_rank() OVER(PARTITION BY name ORDER BY color) FROM fruits";
        Cell[][] golden=[
            [Cell.From("apple"),Cell.From("RED"),Cell.From(1L),Cell.From(1L)],
            [Cell.From("APPLE"),Cell.From("yellow"),Cell.From(1L),Cell.From(2L)],
            [Cell.From("PEAR"),Cell.From("green"),Cell.From(2L),Cell.From(1L)],
            [Cell.From("pear"),Cell.From("YELLOW"),Cell.From(2L),Cell.From(2L)]];
        Compare.Rows(golden,Query(native,sql),"ordered");
        Compare.Rows(golden,db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        foreach(string query in new[]{sql+" ORDER BY color",sql.Replace("dense_rank()","row_number()")})
            Compare.Rows(Query(native,query),db.Query(query).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
    }

    [TestCase(true)]
    [TestCase(false)]
    public void SingletonCteLimitUsesTheBoundedOuterLoopAndAnIndexedProbe(bool recursive)
    {
        // with3-3.1.2: the CTE's LIMIT bounds its output even when a recursive
        // arm has no terminating WHERE. Do not build an automatic tree and
        // scan the 1,000-row table to join this one-row input.
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE y1(a,b);CREATE INDEX y1a ON y1(a);"+
            "WITH cnt(i) AS(SELECT 1 UNION ALL SELECT i+1 FROM cnt LIMIT 1000) INSERT INTO y1 SELECT i%10,i FROM cnt;ANALYZE";
        db.Execute(setup);Execute(native,setup);
        string sql="WITH cnt(i) AS(SELECT 1"+(recursive?" UNION ALL SELECT i+1 FROM cnt":"")+" LIMIT 1) SELECT * FROM cnt,y1 WHERE i=a";
        Assert.That(Query(native,"EXPLAIN QUERY PLAN "+sql).Select(r=>r[3].ToValue()),Does.Contain("SEARCH y1 USING INDEX y1a (a=?)"));
        using var statement=db.Prepare(sql).Statement!;
        Assert.That(statement.GetQueryPlan().Select(p=>p.Detail),Does.Contain("SEARCH y1 USING INDEX y1a (a=?)"));
        var rows=new List<Cell[]>();ResultCode code;
        while((code=statement.Step())==ResultCode.Row)
            rows.Add(Enumerable.Range(0,statement.ColumnCount).Select(i=>CellValue(statement.CopyValue(i))).ToArray());
        Assert.That(code,Is.EqualTo(ResultCode.Done),db.LastError?.Message);
        Compare.Rows(Query(native,sql),rows.ToArray(),"multiset");
        Assert.That(rows,Has.Count.EqualTo(100));
        Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows),Is.Zero);
        Assert.That(statement.GetStatus(StatementStatus.FullScanSteps),Is.LessThanOrEqualTo(1));
    }

    [TestCase("LIMIT 0")]
    [TestCase("LIMIT -1")]
    [TestCase("LIMIT 1 OFFSET 2")]
    [TestCase("LIMIT +1")]
    [TestCase("LIMIT '1'")]
    [TestCase("LIMIT 1.0")]
    public void CteLimitCostingPreservesLimitAndOffsetSemantics(string clause)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string setup="CREATE TABLE t(x PRIMARY KEY);INSERT INTO t VALUES(1),(2),(3),(4),(5)";
        db.Execute(setup);Execute(native,setup);
        string sql="WITH cnt(i) AS(SELECT 1 UNION ALL SELECT i+1 FROM cnt WHERE i<5 "+clause+") SELECT i,x FROM cnt,t WHERE i=x ORDER BY i";
        Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
    }

    [TestCase("a,b", "5,*", "table c has 1 values for 2 columns")]
    [TestCase("a,b", "5,t.*", "table c has 1 values for 2 columns")]
    [TestCase("a,b", "missing(),*", "table c has 1 values for 2 columns")]
    [TestCase("a,b", "missing()", "table c has 1 values for 2 columns")]
    [TestCase("a,b", "*", "no tables specified")]
    [TestCase("a", "5,*", "no tables specified")]
    public void EmptyFromCteChecksItsExpandedWidthBeforeNameErrors(string columns,string projection,string expected)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        string sql=$"WITH c({columns}) AS(SELECT {projection}) SELECT * FROM c";
        var error=Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Query(native,sql));
        Assert.That(error!.Message,Does.Contain(expected));
        var prepared=db.Prepare(sql);prepared.Statement?.Dispose();
        Assert.That(prepared.Code,Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError?.Message,Is.EqualTo(expected));
    }

    [TestCase("SELECT x FROM absent1 UNION ALL SELECT y FROM absent2", "no such table: absent2")]
    [TestCase("SELECT x FROM absent1 UNION SELECT y FROM absent2 UNION SELECT z FROM absent3", "no such table: absent3")]
    [TestCase("SELECT missing FROM t UNION SELECT y FROM absent2", "no such table: absent2")]
    [TestCase("SELECT missing_function() FROM t UNION SELECT y FROM absent2", "no such table: absent2")]
    [TestCase("SELECT x FROM absent1 UNION SELECT missing FROM t", "no such table: absent1")]
    [TestCase("SELECT missing1 FROM t UNION SELECT missing2 FROM t", "no such column: missing2")]
    [TestCase("WITH c AS(SELECT x FROM absent1 UNION SELECT y FROM absent2) SELECT * FROM c", "no such table: absent2")]
    [TestCase("WITH c AS(SELECT 1) SELECT missing FROM c UNION SELECT x FROM absent2", "no such table: absent2")]
    [TestCase("WITH c(a,b) AS(SELECT 1 UNION SELECT missing()) SELECT * FROM c", "table c has 1 values for 2 columns")]
    [TestCase("WITH c(a,b) AS(SELECT missing1() UNION SELECT missing2()) SELECT * FROM c", "table c has 1 values for 2 columns")]
    [TestCase("WITH c(a,b) AS(SELECT 1,2 UNION SELECT missing()) SELECT * FROM c", "no such function: missing")]
    public void CompoundSourcesExpandBeforeExpressionBinding(string sql,string expected)
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        db.Execute("CREATE TABLE t(a)");Execute(native,"CREATE TABLE t(a)");
        Assert.That(Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Query(native,sql))!.Message,Does.Contain(expected));
        var prepared=db.Prepare(sql);prepared.Statement?.Dispose();
        Assert.That(prepared.Code,Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError?.Message,Is.EqualTo(expected));
    }

    private static Cell CellValue(SqlValue value)=>value.Type switch
    {
        StorageClass.Null=>Cell.From(null),StorageClass.Integer=>Cell.From(value.Integer),
        StorageClass.Real=>Cell.From(value.Real),StorageClass.Blob=>Cell.From(value.Bytes.ToArray()),_=>Cell.From(value.GetText())
    };
    private static void Execute(NativeConnection db,string sql)
    {using var command=db.CreateCommand();command.CommandText=sql;command.ExecuteNonQuery();}
    private static Cell[][] Query(NativeConnection db,string sql)
    {
        using var command=db.CreateCommand();command.CommandText=sql;using var reader=command.ExecuteReader();var rows=new List<Cell[]>();
        while(reader.Read())rows.Add(Enumerable.Range(0,reader.FieldCount).Select(i=>Cell.From(reader.GetValue(i))).ToArray());
        return rows.ToArray();
    }
}
