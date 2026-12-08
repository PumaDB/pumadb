using System.Text;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class FtsOriginalRegressionTests
{
    [Test]
    public void Fts5LaterDescendingPageDamageKeepsTheNativeGenericDiagnostic()
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-fts-next-error-" + Guid.NewGuid() + ".db");
        try
        {
            using (var writer = new NativeDatabase(path))
            {
                writer.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE ft USING fts5(abc,def);" +
                    "WITH a(i) AS (SELECT 1 UNION ALL SELECT i+1 FROM a WHERE i<1000) " +
                    "INSERT INTO ft SELECT 'abc abc abc abc abc abc abc abc abc abc'," +
                    "'def def def def def def def def def def' FROM a");
                Assert.That(writer.Query("SELECT count(*) FROM ft('def')").Rows[0][0].Integer, Is.EqualTo(1000));
                // The original fts5corrupt6 boundary damages a middle leaf.
                // Descending Filter succeeds; a later Next reaches the damage.
                writer.Execute("UPDATE ft_data SET block=CAST(x'4e20'||substr(block,3) AS BLOB) " +
                    "WHERE id=(SELECT id FROM ft_data ORDER BY id LIMIT 1 OFFSET 5)");
            }
            using var native = new NativeDatabase(path);
            using var db = Database.Open(path);
            const string first = "SELECT rowid FROM ft('def') ORDER BY rowid DESC LIMIT 1";
            var expectedFirst = native.Query(first);
            Assert.That(expectedFirst.ResultCode, Is.Zero, expectedFirst.Error);
            BuiltinFunctionTests.AssertRows(expectedFirst.Rows, db.Query(first));
            const string later = "SELECT rowid FROM ft('def') ORDER BY rowid DESC LIMIT 1 OFFSET 9999";
            var expected = native.Query(later);
            Assert.That(expected.ExtendedCode, Is.EqualTo((int)ResultCode.CorruptVtab));
            Assert.That(expected.Error, Is.EqualTo("database disk image is malformed"));
            Assert.That(db.TryExecute(later), Is.EqualTo(ResultCode.CorruptVtab));
            Assert.That(db.LastError?.Message, Is.EqualTo(expected.Error));
        }
        finally
        {
            foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix);
        }
    }

    [Test]
    public void Fts5ShadowConstraintKeepsTheNativeCodeAndRollsBackTheUserWrite()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts5(x);INSERT INTO f VALUES('first');"+
            "INSERT INTO f_idx VALUES(2,x'',2)";
        db.Execute(setup);native.Execute(setup);
        const string insert="INSERT INTO f VALUES('second')";
        var expected=native.Query(insert);Assert.That(expected.ExtendedCode,Is.EqualTo((int)ResultCode.ConstraintPrimaryKey));
        Assert.That((int)db.TryExecute(insert),Is.EqualTo(expected.ExtendedCode));
        Assert.That(db.LastError?.Message,Is.EqualTo(expected.Error));
        BuiltinFunctionTests.AssertRows(native.Query("SELECT rowid,x FROM f").Rows,db.Query("SELECT rowid,x FROM f"));
    }

    [Test]
    public void Fts5DataReadsUsePhysicalRowidsWhenTheIdAliasIsDamaged()
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-fts-data-rowid-"+Guid.NewGuid()+".db");
        try
        {
            using(var native=new NativeDatabase(path))native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(x);"+
                "INSERT INTO f VALUES('one two'),('three four');PRAGMA writable_schema=ON;"+
                "UPDATE sqlite_schema SET sql=replace(sql,'INTEGER PRIMARY KEY','INTEGER PRIMARX KEY') WHERE name='f_data'");
            using var expected=new NativeDatabase(path);using var db=Database.Open(path);
            Assert.That(db.Query("SELECT count(*) FROM f_data WHERE id IS NULL")[0][0].Integer,Is.GreaterThan(0));
            foreach(string query in new[]{"SELECT rowid,x FROM f('one')","SELECT rowid,bm25(f) FROM f('t*') ORDER BY rowid"})
            {
                var rows=expected.Query(query);Assert.That(rows.ResultCode,Is.Zero,rows.Error);
                BuiltinFunctionTests.AssertRows(rows.Rows,db.Query(query));
            }
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [Test]
    public void Fts5PrefixExpansionRejectsATermWhoseFirstRowIsBeyondTheSegmentEnd()
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-fts-truncated-bound-"+Guid.NewGuid()+".db");
        string copy=path+".copy";
        try
        {
            using(var writer=new NativeDatabase(path))
            {
                writer.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(x);INSERT INTO f(f,rank) VALUES('pgsz',32)");
                for(int i=0;i<32;i++)writer.Execute("INSERT INTO f VALUES('x"+string.Concat(Enumerable.Repeat(i.ToString(),20))+"')");
                writer.Execute("INSERT INTO f(f) VALUES('optimize')");
            }
            File.Copy(path,copy);
            byte[] structure;
            using(var original=Database.Open(copy))structure=original.Query("SELECT block FROM f_data WHERE id=10").Single()[0].Bytes.ToArray();
            int last=structure[^1],rejected=0;
            Assert.That(last,Is.InRange(2,127));
            for(int end=1;end<last;end++)
            {
                // Match the original schedule's cold connection boundary;
                // a reused native structure cookie can hide later mutations.
                using var native=new NativeDatabase(path);using var db=Database.Open(copy);
                structure[^1]=(byte)end;
                string sql="BEGIN;UPDATE f_data SET block=x'"+Convert.ToHexString(structure)+"' WHERE id=10";
                native.Execute(sql);db.Execute(sql);
                const string query="SELECT rowid FROM f WHERE f MATCH 'x*'";
                var expected=native.Query(query);var actual=db.TryExecute(query);
                if(expected.ExtendedCode==(int)ResultCode.CorruptVtab)
                {Assert.That(actual,Is.EqualTo(ResultCode.CorruptVtab),"truncated end="+end);rejected++;}
                else Assert.That(expected.ResultCode,Is.Zero,expected.Error);
                native.Execute("ROLLBACK");db.Execute("ROLLBACK");
            }
            Assert.That(rejected,Is.GreaterThan(10));
        }
        finally{foreach(string file in new[]{path,copy})foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(file+suffix);}
    }

    [TestCase("8100"),TestCase("8000")]
    public void Fts4OverlongPositionVarintsAreNotLiteralColumnOrEndMarkers(string encoded)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE VIRTUAL TABLE f USING fts4(a,b);INSERT INTO f(rowid,a,b) VALUES(25,'z x',''),(26,'x','x');"+
            "UPDATE f_segdir SET root=x'0001780919030001"+encoded+"010300'";
        db.Execute(setup);native.Execute(setup);
        const string query="SELECT snippet(f) FROM f WHERE a MATCH 'x'";
        var expected=native.Query(query);
        Assert.That(expected.ExtendedCode,Is.EqualTo((int)ResultCode.CorruptVtab));
        Assert.That((int)db.TryExecute(query),Is.EqualTo(expected.ExtendedCode));
    }

    [TestCase("61626364"),TestCase("FFFFFFFFFFFFFFFFFF")]
    public void Fts5AveragesIgnoreUnusedTrailingBytesAndRewriteTheCanonicalRecord(string tail)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE VIRTUAL TABLE f USING fts5(x);INSERT INTO f VALUES('one two'),('three four');"+
            "UPDATE f_data SET block=block||x'"+tail+"' WHERE id=1";
        db.Execute(setup);native.Execute(setup);
        const string insert="INSERT INTO f VALUES('five six')";
        native.Execute(insert);Assert.That(db.TryExecute(insert),Is.EqualTo(ResultCode.Ok));
        const string query="SELECT hex(block) FROM f_data WHERE id=1;SELECT rowid,bm25(f) FROM f('one')";
        BuiltinFunctionTests.AssertRows(native.Query(query).Rows,db.Query(query));
        Assert.That(db.Query("SELECT hex(block) FROM f_data WHERE id=1").Single()[0].GetText(),Is.EqualTo("0306"));
        db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
    }

    [Test]
    public void Fts4AuxRejectsAnOversizedColumnEvenWithoutFollowingPositions()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        const string setup = "CREATE VIRTUAL TABLE t1 USING fts4(content);" +
            "INSERT INTO t1_segdir VALUES(0,0,0,0,0,x'000568656C6C6F08010201FFFFFF7F00');" +
            "CREATE VIRTUAL TABLE terms USING fts4aux(t1)";
        db.Execute(setup);
        native.Execute(setup);
        var expected = native.Query("SELECT * FROM terms");
        Assert.That(expected.ExtendedCode, Is.EqualTo((int)ResultCode.CorruptVtab));
        Assert.That((int)db.TryExecute("SELECT * FROM terms"), Is.EqualTo(expected.ExtendedCode));
        Assert.That(db.LastError?.Message, Is.EqualTo(expected.Error));
    }

    [TestCase("fts4"),TestCase("fts5")]
    public void DuplicateRowidUsesOnlyTheLastAliasBeforeTypeValidation(string module)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string create=$"CREATE VIRTUAL TABLE f USING {module}(x)";db.Execute(create);native.Execute(create);
        foreach(string sql in new[]{"INSERT INTO f(rowid,x,_rowid_) VALUES(x'44023b','first',3)",
            "REPLACE INTO f(rowid,x,rowid) VALUES('not an integer','updated',3)",
            "INSERT INTO f(rowid,x,oid) VALUES(x'44','automatic',NULL)"})
        {native.Execute(sql);Assert.That(db.TryExecute(sql),Is.EqualTo(ResultCode.Ok));}
        var expected=native.Query("SELECT rowid,x FROM f ORDER BY rowid");var actual=db.Query("SELECT rowid,x FROM f ORDER BY rowid");
        Assert.That(actual.Count,Is.EqualTo(expected.Rows.Length));
        for(int i=0;i<actual.Count;i++)
        {
            Assert.That(actual[i][0].Integer,Is.EqualTo(expected.Rows[i][0].Integer));
            Assert.That(actual[i][1].GetText(),Is.EqualTo(expected.Rows[i][1].Text));
        }
        const string invalid="INSERT INTO f(rowid,x,rowid) VALUES(7,'rejected',x'44')";
        Assert.That((int)db.TryExecute(invalid),Is.EqualTo(native.Query(invalid).ExtendedCode));
        db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
    }

    [Test]
    public void Fts5IntegrityNamesTheLeafWithAnInvalidFirstRowOffset()
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-fts-leaf-" + Guid.NewGuid() + ".db");
        try
        {
            using var native = new NativeDatabase(path);
            native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(x);" +
                "INSERT INTO f(f,rank) VALUES('pgsz',32);" +
                "WITH s(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM s WHERE i<1000) " +
                "INSERT INTO f SELECT 'A B C D E F G H I J '||CASE WHEN i%50=0 THEN 'X' ELSE 'Y' END FROM s;" +
                "UPDATE f_data SET block=x'4445'||substr(block,3) WHERE id=(1<<37)+1100;");
            const string query = "INSERT INTO f(f) VALUES('integrity-check')";
            var expected = native.Query(query);
            using var db = Database.Open(path);
            Assert.That(db.TryExecute(query), Is.EqualTo(ResultCode.CorruptVtab));
            Assert.That(expected.ExtendedCode, Is.EqualTo((int)ResultCode.CorruptVtab));
            Assert.That(expected.Error, Is.EqualTo("fts5: corruption on page 1100, segment 1, table \"f\""));
            Assert.That(db.LastError?.Message, Is.EqualTo(expected.Error));
        }
        finally
        {
            foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix);
        }
    }

    [TestCase(-1L,4294967297L),TestCase(-1L,-4294967297L)]
    [TestCase(-4294967293L,5L),TestCase(4294967299L,5L)]
    [TestCase(long.MinValue,long.MinValue),TestCase(long.MaxValue,long.MaxValue)]
    public void Fts4SnippetBoundsWideArgumentsBeforeNarrowing(long column,long tokens)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string text=string.Join(' ',Enumerable.Range(0,100).Select(i=>i==50?"needle":"word"+i));
        string setup="CREATE VIRTUAL TABLE f USING fts4(a,b,c,d);INSERT INTO f VALUES('"+text+
            " A','"+text+" B','"+text+" C','"+text+" D')";
        db.Execute(setup);native.Execute(setup);
        string query=$"SELECT snippet(f,'[',']','...', {column}, {tokens}) FROM f WHERE f MATCH 'needle'";
        var expected=native.Query(query);Assert.That(expected.ResultCode,Is.Zero);
        BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(query));
    }

    [TestCase("snippet(f,1,2,3,4,5,6)")]
    [TestCase("offsets(f,1)")]
    [TestCase("matchinfo(f,'x','x')")]
    [TestCase("optimize(f,1)")]
    public void Fts4AuxiliaryArityErrorsIdentifyTheFunction(string expression)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        const string setup = "CREATE VIRTUAL TABLE f USING fts4(x);INSERT INTO f VALUES('token')";
        db.Execute(setup);
        native.Execute(setup);
        string query = "SELECT " + expression + " FROM f WHERE f MATCH 'token'";
        var expected = native.Query(query);
        Assert.That(expected.ResultCode, Is.Not.Zero);
        Assert.That((int)db.TryExecute(query), Is.EqualTo(expected.ExtendedCode));
        Assert.That(db.LastError?.Message, Is.EqualTo(expected.Error));
    }

    [TestCase("00036F6E650901", "b:one")]
    [TestCase("00036F6E6509010201010201FFFFFF", "c:one")]
    [TestCase("00036F6E6501", "b:one")]
    [TestCase("00036F6E650101", "b:one")]
    [TestCase("00036F6E650100", "b:one")]
    [TestCase("00036F6E6500", "b:one")]
    public void Fts4ColumnFilterDistinguishesEmptyRowZeroFromTruncatedPostings(string root, string match)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        string setup = "CREATE VIRTUAL TABLE f USING fts4(a,b,c);" +
            "INSERT INTO f VALUES('one','one','one');UPDATE f_segdir SET root=x'" + root + "'";
        db.Execute(setup);
        native.Execute(setup);
        string query = "SELECT * FROM f WHERE f MATCH '" + match + "'";
        var expected = native.Query(query);
        Assert.That((int)db.TryExecute(query), Is.EqualTo(expected.ExtendedCode));
        if (expected.ResultCode == 0) BuiltinFunctionTests.AssertRows(expected.Rows, db.Query(query));
        else Assert.That(db.LastError?.Message, Is.EqualTo(expected.Error));
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void UnicodeCharacterExceptionsPreserveTheModuleSpecificOverrideRules(bool five, bool reverse)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        string[] options = reverse
            ? ["separators", "aÄ", "tokenchars", "aÄ", "separators", ".=", "tokenchars", ".="]
            : ["tokenchars", ".=", "separators", ".=", "separators", "aÄ", "tokenchars", "aÄ"];
        string tokenizer = five
            ? "'unicode61 " + string.Join(' ', options.Select(s => "''" + s + "''")) + "'"
            : "unicode61 " + string.Join(' ', options.Chunk(2).Select(pair => "'" + pair[0] + "=" + pair[1] + "'"));
        string setup = "CREATE VIRTUAL TABLE f USING " + (five ? "fts5" : "fts4") + "(x,tokenize=" + tokenizer + ");" +
            "INSERT INTO f VALUES('oneatwoÄthree a.single=word');" +
            "CREATE VIRTUAL TABLE v USING " + (five ? "fts5vocab(f,row)" : "fts4aux(f)");
        db.Execute(setup);
        native.Execute(setup);
        const string query = "SELECT DISTINCT term FROM v ORDER BY term";
        BuiltinFunctionTests.AssertRows(native.Query(query).Rows, db.Query(query));
    }

    [Test]
    public void Fts5SparseSeekReportsTheIndexWhenTheLeafRowidOffsetIsInvalid()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        const string setup = "CREATE VIRTUAL TABLE f USING fts5(x);" +
            "INSERT INTO f(f,rank) VALUES('pgsz',32);" +
            "WITH s(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM s WHERE i<1000) " +
            "INSERT INTO f SELECT 'a b c d '||CASE WHEN i%50=0 THEN 'x' ELSE 'y' END FROM s;" +
            "UPDATE f_data SET block=x'4445'||substr(block,3) WHERE id>10 AND (id&(1<<36))=0;";
        db.Execute(setup);
        native.Execute(setup);
        const string query = "SELECT rowid FROM f WHERE f MATCH 'x AND a'";
        var expected = native.Query(query);
        Assert.That(expected.ExtendedCode, Is.EqualTo((int)ResultCode.CorruptVtab));
        Assert.That(db.TryExecute(query), Is.EqualTo(ResultCode.CorruptVtab));
        Assert.That(db.LastError?.Message, Is.EqualTo(expected.Error));
    }

    [TestCase("00000000")]
    [TestCase("FFFFFFFF")]
    [TestCase("4445")]
    public void Fts5IntegrityValidatesSparseRowidIndexNodes(string header)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        const string setup = "CREATE VIRTUAL TABLE f USING fts5(x);" +
            "INSERT INTO f(f,rank) VALUES('pgsz',32);" +
            "WITH s(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM s WHERE i<1000) " +
            "INSERT INTO f SELECT 'a b c d e f g h i j' FROM s;";
        db.Execute(setup);
        native.Execute(setup);
        const string check = "INSERT INTO f(f) VALUES('integrity-check')";
        db.Execute(check);
        native.Execute(check);
        string damage = "UPDATE f_data SET block=x'" + header + "'||substr(block," +
            (header.Length / 2 + 1) + ") WHERE id=" +
            "(SELECT min(id) FROM f_data WHERE (id&(1<<36))!=0)";
        db.Execute(damage);
        native.Execute(damage);
        var expected = native.Query(check);
        Assert.That(expected.ExtendedCode, Is.EqualTo((int)ResultCode.CorruptVtab));
        Assert.That(db.TryExecute(check), Is.EqualTo(ResultCode.CorruptVtab));
        Assert.That(db.LastError?.Message, Does.StartWith("fts5: corruption"));
        Assert.That(expected.Error, Does.StartWith("fts5: corruption"));
    }

    [TestCase("x'0000'")]
    [TestCase("x'00000000'")]
    [TestCase("x'0000FFFF'")]
    public void Fts5MalformedLeafExtentsIdentifyTheBlobForPrefixAndIntegrityReads(string replacement)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        string setup = "CREATE VIRTUAL TABLE f USING fts5(x);" +
            "INSERT INTO f VALUES('alpha beta');" +
            "UPDATE f_data SET block=" + replacement + " WHERE id>10;";
        db.Execute(setup);
        native.Execute(setup);
        foreach (string sql in new[] { "SELECT rowid FROM f WHERE f MATCH 'a*'",
            "INSERT INTO f(f) VALUES('integrity-check')" })
        {
            var expected = native.Query(sql);
            Assert.That(expected.ExtendedCode, Is.EqualTo((int)ResultCode.CorruptVtab), sql);
            Assert.That(db.TryExecute(sql), Is.EqualTo(ResultCode.CorruptVtab), sql);
            Assert.That(db.LastError?.Message, Is.EqualTo(expected.Error), sql);
            Assert.That(expected.Error, Does.Contain("137438953473"), sql);
        }
    }

    [TestCase("full")] [TestCase("column")] [TestCase("none")]
    public void IntegrityKeepsExactDocumentTermsAndMetadataErrorPrecedence(string detail)
    {
        using var db=Database.Open(":memory:");
        using var native=new NativeDatabase();
        string setup=$"CREATE VIRTUAL TABLE f USING fts5(a,b,prefix='2',detail={detail});"+
            "INSERT INTO f VALUES('alpha beta','gamma'),('alpha beta','gamma'),('',NULL);"+
            "INSERT INTO f(f) VALUES('optimize');";
        db.Execute(setup);native.Execute(setup);
        foreach(string damage in new[]
        {
            "UPDATE f_content SET c0='beta alpha' WHERE id=2;",
            "UPDATE f_content SET c0='alpha delta' WHERE id=2;",
            "UPDATE f_content SET c1='alpha' WHERE id=2;",
            // When both statistics and an index leaf are damaged, the native
            // metadata error precedes the leaf-specific corruption diagnostic.
            "UPDATE f_data SET block=x'00' WHERE id=1;DELETE FROM f_data WHERE id=(SELECT min(id) FROM f_data WHERE id>10);"
        })
        {
            db.Execute("SAVEPOINT s;"+damage);native.Execute("SAVEPOINT s;"+damage);
            var expected=native.Query("INSERT INTO f(f) VALUES('integrity-check')");
            var actual=db.TryExecute("INSERT INTO f(f) VALUES('integrity-check')");
            Assert.That((int)actual&255,Is.EqualTo(expected.ResultCode&255),damage);
            if(actual!=ResultCode.Ok)Assert.That(db.LastError?.Message,Is.EqualTo(expected.Error),damage);
            db.Execute("ROLLBACK TO s;RELEASE s;INSERT INTO f(f) VALUES('integrity-check')");
            native.Execute("ROLLBACK TO s;RELEASE s;INSERT INTO f(f) VALUES('integrity-check')");
        }
    }

    [TestCase("fts4", false), TestCase("fts4", true)]
    [TestCase("fts5", false), TestCase("fts5", true)]
    public void DroppedOrRenamedVirtualNamesCanBeReusedBeforeTransactionEnd(string module, bool rename)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        string setup = $"CREATE VIRTUAL TABLE f USING {module}(x);INSERT INTO f VALUES('original');";
        db.Execute(setup);
        native.Execute(setup);
        foreach (string finish in new[] { "ROLLBACK TO s;RELEASE s;COMMIT", "ROLLBACK", "COMMIT" })
        {
            string change = "BEGIN;SAVEPOINT s;" + (rename ? "ALTER TABLE f RENAME TO old_f;" : "DROP TABLE f;") +
                $"CREATE VIRTUAL TABLE f USING {module}(x);INSERT INTO f VALUES('replacement');";
            db.Execute(change);
            native.Execute(change);
            db.Execute("INSERT INTO f(f) VALUES('optimize')");
            native.Execute("INSERT INTO f(f) VALUES('optimize')");
            BuiltinFunctionTests.AssertRows(native.Query("SELECT x FROM f WHERE f MATCH 'replacement'").Rows,
                db.Query("SELECT x FROM f WHERE f MATCH 'replacement'"));
            db.Execute(finish);
            native.Execute(finish);
            foreach (string sql in new[] { "SELECT rowid,x FROM f", "SELECT rowid FROM f WHERE f MATCH 'original'",
                "SELECT name FROM sqlite_schema WHERE type='table' ORDER BY name" })
                BuiltinFunctionTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
        }
    }

    [TestCase("fts4"), TestCase("fts5")]
    public void RowidExtremaUseOrderedVirtualAccessAndKeepResidualsAndBareColumns(string module)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        string setup = $"CREATE VIRTUAL TABLE f USING {module}(x);" +
            "WITH s(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM s WHERE i<1000) " +
            "INSERT INTO f(rowid,x) SELECT i,CASE WHEN i%2=0 THEN 'even' ELSE 'odd' END FROM s;";
        db.Execute(setup);
        native.Execute(setup);
        foreach (string sql in new[]
        {
            "SELECT min(rowid) FROM f", "SELECT max(rowid) FROM f",
            "SELECT x,max(rowid)+1 FROM f", "SELECT x,min(rowid)+1 FROM f",
            "SELECT max(rowid) FROM f WHERE x='odd'", "SELECT min(rowid) FROM f WHERE x='even'",
            "SELECT max(rowid) FROM f WHERE f MATCH 'odd'", "SELECT min(rowid) FROM f WHERE f MATCH 'even'",
            "SELECT max(rowid) FROM f WHERE rowid<10", "SELECT min(rowid) FROM f WHERE rowid>990",
            "SELECT max(rowid) FROM f WHERE f MATCH 'missing'"
        })
        {
            BuiltinFunctionTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row), sql);
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done), sql);
            Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.LessThanOrEqualTo(2), sql);
            Assert.That(statement.GetStatus(StatementStatus.Sorts), Is.Zero, sql);
        }
        foreach (string sql in new[]
        {
            "SELECT min(rowid),max(rowid) FROM f", "SELECT x,max(rowid) FROM f GROUP BY x ORDER BY x",
            "SELECT max(rowid) FILTER(WHERE x='odd') FROM f", "SELECT max(length(x)) FROM f"
        })
            BuiltinFunctionTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
    }

    [TestCase(0, false), TestCase(5, false), TestCase(5, true)]
    public void Fts5OverflowPositionsReportTheActualMalformedContinuation(int emptyPages, bool validEmpty)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        string setup = "CREATE VIRTUAL TABLE t USING fts5(x);" +
            "INSERT INTO t(t,rank) VALUES('pgsz',32);" +
            "INSERT INTO t VALUES('" + string.Concat(Enumerable.Repeat("a ", 200)) + "');";
        db.Execute(setup);
        native.Execute(setup);
        const string marker = "SELECT count(*) FROM t_data WHERE instr(block,x'023061018310')>0";
        Assert.That(db.Query(marker)[0][0].ToInteger(), Is.EqualTo(1));
        Assert.That(native.Query(marker).Rows[0][0].Integer, Is.EqualTo(1));

        long last = db.Query("SELECT max(id) FROM t_data")[0][0].ToInteger();
        Assert.That(native.Query("SELECT max(id) FROM t_data").Rows[0][0].Integer, Is.EqualTo(last));
        for (int i = 1; i <= emptyPages + 1; i++)
        {
            // A four-byte empty leaf must still declare its valid boundary.
            // The final blob declares a boundary past its actual end.
            string blob = i <= emptyPages ? validEmpty ? "x'00000004'" : "x'00000000'" : "x'00000080CCCC'";
            string append = $"INSERT INTO t_data VALUES({last + i},{blob})";
            db.Execute(append);
            native.Execute(append);
        }
        const string damage = "UPDATE t_data SET block=" +
            "substr(block,1,instr(block,x'023061018310')+3)||x'8370'||" +
            "substr(block,instr(block,x'023061018310')+6) " +
            "WHERE instr(block,x'023061018310')>0";
        db.Execute(damage);
        native.Execute(damage);
        const string query = "SELECT rowid FROM t WHERE t MATCH 'a'";
        var expected = native.Query(query);
        Assert.That(expected.ExtendedCode, Is.EqualTo((int)ResultCode.CorruptVtab));
        Assert.That(db.TryExecute(query), Is.EqualTo(ResultCode.CorruptVtab));
        Assert.That(db.LastError!.Value.Message, Is.EqualTo(expected.Error));
        Assert.That(expected.Error, Does.Contain((last + (validEmpty ? emptyPages : 0) + 1).ToString()));
    }

    [TestCase("fts4","simple"),TestCase("fts4","unicode61"),TestCase("fts4","porter")]
    [TestCase("fts5","unicode61"),TestCase("fts5","ascii")]
    public void EmbeddedNulKeepsTheNativeIndexAndAuxiliaryTextBoundaries(string module,string tokenizer)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE VIRTUAL TABLE f USING "+module+"(x,tokenize="+tokenizer+");"+
            "INSERT INTO f VALUES(CAST(x'616C706861200062657461' AS TEXT)),(CAST(x'0062657461' AS TEXT))";
        db.Execute(setup);native.Execute(setup);
        foreach(string mutation in new[]{"","INSERT INTO f(f) VALUES('rebuild')","UPDATE f SET x=CAST(x'626574612000616C706861' AS TEXT) WHERE rowid=1","DELETE FROM f WHERE rowid=2"})
        {
            if(mutation.Length>0){db.Execute(mutation);native.Execute(mutation);}
            foreach(string term in new[]{"alpha","beta"})
            {
                string auxiliary=module=="fts4"?"offsets(f),hex(snippet(f))":"hex(highlight(f,0,'[',']'))";
                string query="SELECT rowid,"+auxiliary+" FROM f WHERE f MATCH '"+term+"' ORDER BY rowid";
                BuiltinFunctionTests.AssertRows(native.Query(query).Rows,db.Query(query));
            }
            const string integrity="INSERT INTO f(f) VALUES('integrity-check')";
            native.Execute(integrity);db.Execute(integrity);
        }
    }

    [TestCase("fts4"), TestCase("fts5")]
    public void MatchRetainsInvalidUtf8BytesAndUnicodeColumnNames(string module)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE VIRTUAL TABLE f USING "+module+"(\"é\",tokenize="+(module=="fts4"?"simple":"ascii")+");"+
            "INSERT INTO f(rowid,\"é\") VALUES(1,x'61FF62'),(2,x'61EFBFBD62'),(3,x'61C08062');";
        db.Execute(setup);native.Execute(setup);
        foreach(string expression in new[]{"x'61FF62'","x'61EFBFBD62'","x'61C08062'","x'2261FF6222'","x'2261C0806222'","x'22C3A9223A61FF62'"})
        {
            string query="SELECT rowid FROM f WHERE f MATCH "+expression+" ORDER BY rowid";
            BuiltinFunctionTests.AssertRows(native.Query(query).Rows,db.Query(query));
        }
    }

    [TestCase("a.b"),TestCase("a.b OR c"),TestCase("a.OR.b"),TestCase("a\vOR c"),TestCase("a.b*"),TestCase("-a.b")]
    [TestCase(". a"),TestCase("a ."),TestCase("a . OR c"),TestCase("a OR . c"),TestCase("a . b"),TestCase("a NEAR . b")]
    [TestCase("a \u0002\u0010\u0001\u0008\u001e"),TestCase(". ."),TestCase("a \".\"")]
    public void Fts4UnquotedTokenizerSplitsRemainSeparatePhrases(string expression)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts4(x);INSERT INTO f VALUES('a x b'),('a c'),('c'),('b'),('a or b'),('a beginning')";
        db.Execute(setup);native.Execute(setup);
        string query="SELECT rowid,offsets(f) FROM f WHERE f MATCH '"+expression+"' ORDER BY rowid";
        BuiltinFunctionTests.AssertRows(native.Query(query).Rows,db.Query(query));
    }

    [TestCase(31), TestCase(32)]
    public void Fts5DoclistRootCorruptionIsDetectedBeforePublishingAnyRow(int height)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE VIRTUAL TABLE t1 USING fts5(x);INSERT INTO t1(t1,rank) VALUES('pgsz',32);"+
            "WITH RECURSIVE c(i) AS (SELECT 1 UNION ALL SELECT i+1 FROM c WHERE i<200) "+
            "INSERT INTO t1(rowid,x) SELECT i,CASE WHEN i%10=0 OR i=1 THEN 'a b c x' ELSE 'a b c' END FROM c;"+
            "UPDATE t1_data SET block=x'01'||substr(block,2) WHERE id=206158430209;"+
            "WITH RECURSIVE r(i) AS (SELECT 1 UNION ALL SELECT i+1 FROM r WHERE i<"+height+
            ") INSERT INTO t1_data SELECT 206158430209+i*2147483648,if(i="+height+",x'000101',x'010101') FROM r;";
        db.Execute(setup);native.Execute(setup);
        const string query="SELECT rowid FROM t1 WHERE t1 MATCH 'a AND x'";
        var expected=native.Query(query);
        if(height==31)BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(query));
        else
        {
            using var statement=db.Prepare(query).Statement!;
            Assert.That(expected.Rows,Is.Empty);
            Assert.That(statement.Step(),Is.EqualTo(ResultCode.CorruptVtab));
        }
    }

    [TestCase("fts4"), TestCase("fts5")]
    public void FtsMaximumRowidUsesVfsEntropyAndNativeCollisionBounds(string module)
    {
        var vfs=new RowidVfs();
        using var db=Database.Open(":memory:",new DatabaseOptions{Vfs=vfs});
        db.Execute("CREATE VIRTUAL TABLE f USING "+module+"(x);INSERT INTO f(rowid,x) VALUES(9223372036854775807,'max')");
        vfs.Byte=255;
        db.Execute("INSERT INTO f(x) VALUES('random')");
        Assert.That(db.LastInsertRowId,Is.EqualTo(1L<<62));
        vfs.Calls=0;
        Assert.That(db.TryExecute("INSERT INTO f(x) VALUES('collision')"),Is.EqualTo(ResultCode.Full));
        Assert.That(vfs.Calls,Is.EqualTo(100));
        Assert.That(db.Query("SELECT count(*) FROM f")[0][0].ToInteger(),Is.EqualTo(2));
        vfs.Byte=0;
        db.Execute("INSERT INTO f(x) VALUES('recovered')");
        Assert.That(db.LastInsertRowId,Is.EqualTo(1));
        Assert.That(db.Query("SELECT rowid FROM f WHERE f MATCH 'recovered'")[0][0].ToInteger(),Is.EqualTo(1));
    }

    private sealed class RowidVfs : IVfs
    {
        internal byte Byte;
        internal int Calls;
        public void FillRandom(Span<byte> destination){Calls++;destination.Fill(Byte);}
        public IVfsFile Open(string path,bool readOnly=false,bool create=true)=>PlatformVfs.Default.Open(path,readOnly,create);
        public bool Exists(string path)=>PlatformVfs.Default.Exists(path);
        public void Delete(string path)=>PlatformVfs.Default.Delete(path);
        public void SyncDirectory(string path)=>PlatformVfs.Default.SyncDirectory(path);
        public DateTimeOffset UtcNow=>PlatformVfs.Default.UtcNow;
        public VfsCapabilities Capabilities=>PlatformVfs.Default.Capabilities;
    }

    [TestCase("CREATE TABLE other(x)")]
    [TestCase("ALTER TABLE f RENAME TO renamed")]
    [TestCase("ALTER TABLE f RENAME TO occupied")]
    [TestCase("ALTER TABLE f RENAME TO collision")]
    public void Fts4DdlSavepointsFlushPendingTermsBeforeExecutingTheSchemaChange(string ddl)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-fts-ddl-"+Guid.NewGuid()+".db");
        try
        {
            using var db=Database.Open(path);using var native=new NativeDatabase();
            const string setup="CREATE VIRTUAL TABLE f USING fts4(x);CREATE TABLE occupied(x);CREATE TABLE collision_segdir(x);BEGIN;INSERT INTO f(rowid,x) VALUES(13,'pending terms')";
            db.Execute(setup);native.Execute(setup);
            var expected=native.Query(ddl);
            Assert.That((int)db.TryExecute(ddl),Is.EqualTo(expected.ExtendedCode));
            BuiltinFunctionTests.AssertRows(native.Query("SELECT last_insert_rowid()").Rows,db.Query("SELECT last_insert_rowid()"));
            db.Execute("COMMIT");native.Execute("COMMIT");
            string table=ddl.EndsWith("renamed",StringComparison.Ordinal)?"renamed":"f";
            string query="SELECT rowid,x FROM "+table+" WHERE "+table+" MATCH 'pending'";
            BuiltinFunctionTests.AssertRows(native.Query(query).Rows,db.Query(query));
            db.Dispose();
            using var reopened=Database.Open(path);
            BuiltinFunctionTests.AssertRows(native.Query(query).Rows,reopened.Query(query));
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [Test]
    public void Fts4CommitAfterAnAbortedBatchKeepsTheApplicationChangeCount()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts4(x);INSERT INTO f(rowid,x) VALUES(1,'one');BEGIN;INSERT INTO f(rowid,x) VALUES(3,'three')";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{"INSERT OR ABORT INTO f(rowid,x) VALUES(4,'four'),(1,'duplicate')","COMMIT","SELECT rowid,x FROM f ORDER BY rowid"})
        {
            var expected=native.Query(sql);
            if(expected.ResultCode==0)BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(sql));
            else Assert.That((int)db.TryExecute(sql)&255,Is.EqualTo(expected.ResultCode&255),sql);
            Assert.That(db.Changes,Is.EqualTo(expected.Changes),sql);
        }
    }

    [Test]
    public void RecursiveExternalContentReportsLocked()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string sql="CREATE VIRTUAL TABLE f USING fts4(content=f)";
        var expected=native.Query(sql);
        Assert.That((int)db.TryExecute(sql),Is.EqualTo(expected.ExtendedCode));
        Assert.That(db.LastError!.Value.Message,Is.EqualTo(expected.Error));
    }

    [TestCase(12),TestCase(13)]
    public void Fts5ColumnQueriesReadOnlyTheRequestedPostingFromDamagedLeaves(int image)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE VIRTUAL TABLE f USING fts5(a,b);INSERT INTO f VALUES('hello world','foo bar');"+
            "DELETE FROM f_data WHERE id>10;";
        if(image==12)
            setup+="INSERT INTO f_data VALUES(137438953473,x'0000005404306161610181020202020202020202020202020202020202020202020202020202020202020202020202020202020202020202020202020202020202020202020202020202020202036A6A6A01020204080808080808080808');";
        else
            setup+="UPDATE f_data SET block=x'000000000101010001010102' WHERE id=10;"+
                "INSERT INTO f_data VALUES(137438953473,x'000B000E063068656C6C6F01040404'),"+
                "(137438953474,x'000003E8"+string.Concat(Enumerable.Repeat("80",996))+"');";
        db.Execute(setup);native.Execute(setup);
        string sql="SELECT rowid FROM f('a:"+(image==12?"aaa":"hello")+"')";
        for(int repeat=0;repeat<2;repeat++)
        {
            var expected=native.Query(sql);
            Assert.That(expected.ResultCode,Is.Zero);
            Assert.That(expected.Rows,Has.Length.EqualTo(1));
            BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(sql));
        }
    }

    [TestCase(""),TestCase("a b c")]
    public void Fts4DeferredMetadataDoesNotReplaceThePublicCommitChangeCount(string content)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string sql="CREATE VIRTUAL TABLE f USING fts4(x);BEGIN;INSERT INTO f VALUES('"+content+"'),('"+content+"'),('"+content+"')";
        db.Execute(sql);native.Execute(sql);
        foreach(string command in new[]{"SELECT changes()","COMMIT","SELECT changes()"})
        {
            var expected=native.Query(command);var actual=db.Query(command);
            BuiltinFunctionTests.AssertRows(expected.Rows,actual);
            Assert.That(db.Changes,Is.EqualTo(expected.Changes),command);
        }
    }

    [TestCase("fts4"),TestCase("fts5")]
    public void ExplicitFtsSavepointsRetainNativeRowidAndPostingState(string module)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE VIRTUAL TABLE f USING "+module+"(x);INSERT INTO f VALUES('a b c')";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{"BEGIN","INSERT INTO f VALUES('d e f')","SAVEPOINT one",
            "INSERT INTO f VALUES('g h i')","DROP TABLE f","ROLLBACK TO one","COMMIT"})
        {
            db.Execute(sql);native.Execute(sql);
            Assert.That(db.Query("SELECT last_insert_rowid()")[0][0].Integer,
                Is.EqualTo(native.Query("SELECT last_insert_rowid()").Rows[0][0].Integer),sql);
        }
        BuiltinFunctionTests.AssertRows(native.Query("SELECT rowid,x FROM f ORDER BY rowid").Rows,db.Query("SELECT rowid,x FROM f ORDER BY rowid"));
    }

    [TestCase("simple\"\""),TestCase("unicode61\"\""),TestCase("unicode61 'remove_diacritics=2'")]
    [TestCase("unicode61 remove_diacritics=2"),TestCase("simple '' 'xyz '")]
    public void Fts4TokenizerDeclarationRetainsNativeTokenBoundaries(string specification)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string sql="CREATE VIRTUAL TABLE f USING fts4(x,tokenize="+specification+")";
        var expected=native.Query(sql);
        Assert.That((int)db.TryExecute(sql),Is.EqualTo(expected.ExtendedCode));
        if(expected.ResultCode!=0){Assert.That(db.LastError!.Value.Message,Is.EqualTo(expected.Error));return;}
        const string insert="INSERT INTO f VALUES('1x2x3x Café')";db.Execute(insert);native.Execute(insert);
        foreach(string query in new[]{"SELECT rowid FROM f WHERE f MATCH '1'","SELECT rowid FROM f WHERE f MATCH 'cafe'"})
            BuiltinFunctionTests.AssertRows(native.Query(query).Rows,db.Query(query));
    }

    [TestCase(""),TestCase(",matchinfo=fts3"),TestCase(",content=c")]
    public void Fts4MutationsExposeTheMetadataRowidBeforeDeferredFlush(string options)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE TABLE c(x);INSERT INTO c(rowid,x) VALUES(3,'three'),(7,'seven');CREATE VIRTUAL TABLE f USING fts4(x"+options+");BEGIN";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{"INSERT INTO f(docid,x) VALUES(3,'three'),(7,'seven')","UPDATE f SET x='updated' WHERE docid=3",
            "DELETE FROM f WHERE docid=7","INSERT INTO f(docid,x) VALUES(11,'eleven')","COMMIT","DELETE FROM f WHERE docid=3"})
        {
            db.Execute(sql);native.Execute(sql);
            BuiltinFunctionTests.AssertRows(native.Query("SELECT last_insert_rowid()").Rows,db.Query("SELECT last_insert_rowid()"));
        }
    }

    [TestCase("2147483647,2147483648,2147483649"),TestCase("2147483648,2"),TestCase("2,2147483648,3")]
    [TestCase("0,1,0,2"),TestCase("10000001,2"),TestCase("1 2"),TestCase("1, 2"),TestCase("1,"),TestCase("-1")]
    public void Fts4PrefixConfigurationRetainsNativeOversizeAndSeparatorRules(string prefix)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string sql="CREATE VIRTUAL TABLE f USING fts4(x,prefix='"+prefix+"')";
        var expected=native.Query(sql);
        Assert.That((int)db.TryExecute(sql),Is.EqualTo(expected.ExtendedCode));
        if(expected.ResultCode!=0){Assert.That(db.LastError!.Value.Message,Is.EqualTo(expected.Error));return;}
        const string insert="INSERT INTO f VALUES('first second third')";db.Execute(insert);native.Execute(insert);
        foreach(string query in new[]{"SELECT level,hex(root) FROM f_segdir ORDER BY level","SELECT rowid FROM f WHERE f MATCH 'fi*'"})
            BuiltinFunctionTests.AssertRows(native.Query(query).Rows,db.Query(query));
    }

    [TestCase("x"),TestCase("snippet(f,'[',']','..',-1,6)"),TestCase("offsets(f)")]
    public void Fts4ExternalContentMayBeMissingOrShorterThanItsPostings(string projection)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE c(x);INSERT INTO c VALUES('a b c d e f'),('a b c d e f');"+
            "CREATE VIRTUAL TABLE f USING fts4(x,content=c);INSERT INTO f(f) VALUES('rebuild');"+
            "DELETE FROM c WHERE rowid=1;UPDATE c SET x='a b' WHERE rowid=2";
        db.Execute(setup);native.Execute(setup);
        string sql="SELECT rowid,"+projection+" FROM f WHERE f MATCH 'e' ORDER BY rowid";
        BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
    }

    [TestCase("fts4","") ,TestCase("fts4",",content=c"),TestCase("fts5",",content=c")]
    public void MissingContentRetainsOwnedAndFts5CorruptionChecks(string module,string options)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE TABLE c(x);INSERT INTO c VALUES('one');CREATE VIRTUAL TABLE f USING "+module+"(x"+options+");"+
            "INSERT INTO f(rowid,x) VALUES(1,'one');DELETE FROM "+(options.Length==0?"f_content":"c");
        db.Execute(setup);native.Execute(setup);
        const string sql="SELECT x FROM f WHERE f MATCH 'one'";
        var expected=native.Query(sql);
        if(expected.ResultCode==0)BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(sql));
        else Assert.That((int)db.TryExecute(sql),Is.EqualTo(expected.ExtendedCode));
    }

    [Test]
    public void Fts4ExternalSchemaChangesReportPreparationErrorsWithoutLeakingBackingSql()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE c(x,y);INSERT INTO c VALUES('one','two');CREATE VIRTUAL TABLE f USING fts4(content=c);"+
            "INSERT INTO f(f) VALUES('rebuild')";
        db.Execute(setup);native.Execute(setup);
        BuiltinFunctionTests.AssertRows(native.Query("SELECT * FROM f").Rows,db.Query("SELECT * FROM f"));
        db.Execute("DROP TABLE c;CREATE TABLE c(x)");native.Execute("DROP TABLE c;CREATE TABLE c(x)");
        foreach(string sql in new[]{"SELECT * FROM f", "SELECT * FROM f WHERE f MATCH 'one'"})
        {
            var expected=native.Query(sql);
            Assert.That((int)db.TryExecute(sql),Is.EqualTo(expected.ExtendedCode),sql);
            Assert.That(db.LastError!.Value.Message,Is.EqualTo(expected.Error));
        }
    }

    [TestCase("term='term0500'",1),TestCase("+term='term0500'",1000)]
    [TestCase("term>='term0998'",2),TestCase("term<'term0002'",3)]
    public void Fts4AuxiliaryBoundsAndColumnProjectionLimitCallbackWork(string predicate,int expectedVisits)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts4(x);CREATE VIRTUAL TABLE v USING fts4aux(f);"+
            "CREATE VIEW words AS SELECT term,documents,occurrences FROM v WHERE col='*';"+
            "WITH n(x) AS (VALUES(0) UNION ALL SELECT x+1 FROM n WHERE x<999) INSERT INTO f SELECT printf('term%04d',x) FROM n";
        db.Execute(setup);native.Execute(setup);
        int visits=0;
        using var callback=db.RegisterScalar("visit",1,(context,_)=>{visits++;context.SetResult(SqlValue.FromInteger(1));});
        var rows=db.Query("SELECT * FROM words WHERE visit(term) AND "+predicate);
        BuiltinFunctionTests.AssertRows(native.Query("SELECT * FROM words WHERE "+predicate).Rows,rows);
        Assert.That(visits,Is.EqualTo(expectedVisits));
    }

    [TestCase("NULL"),TestCase("''"),TestCase("'-1'"),TestCase("'1'"),TestCase("9223372036854775807"),TestCase("-9223372036854775808")]
    public void Fts4AuxiliaryLanguageConstraintsRetainSqlResidualTypes(string value)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts4(x,languageid=l);INSERT INTO f(x,l) VALUES('zero',0),('one',1);CREATE VIRTUAL TABLE v USING fts4aux(f)";
        db.Execute(setup);native.Execute(setup);
        string sql="SELECT * FROM v WHERE languageid="+value;
        BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
    }

    [TestCase("'zero'"),TestCase("'12.0'"),TestCase("12.0"),TestCase("12.5"),TestCase("X'3132'")]
    public void Fts4OwnedDocidUsesIntegerPrimaryKeyAffinityAndPreservesFailedReplace(string value)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts4(x);BEGIN;INSERT INTO f(docid,x) VALUES(0,'original'),(1,'other')";
        db.Execute(setup);native.Execute(setup);
        string sql="REPLACE INTO f(docid,x) VALUES("+value+",'replacement')";
        var expected=native.Query(sql);
        Assert.That((int)db.TryExecute(sql),Is.EqualTo(expected.ExtendedCode));
        const string contents="SELECT docid,x FROM f ORDER BY docid";
        BuiltinFunctionTests.AssertRows(native.Query(contents).Rows,db.Query(contents));
        db.Execute("INSERT INTO f(f) VALUES('integrity-check');COMMIT");
    }

    [TestCase(""),TestCase("0000"),TestCase("00"),TestCase("80"),TestCase("0080")]
    [TestCase("3b3b3b3b3b3b3b28ffffffffffffffffff1807f9073481f1d43bc93b3b3b3b3b3b3b3b3b3b18073b3b3b3b3b3b3b9b003b")]
    public void Fts4MergeValidatesNativeContinuationHintsEvenWithoutSiblingSegments(string hint)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE VIRTUAL TABLE f USING fts4(x);INSERT INTO f_stat VALUES(1,X'"+hint+"')";
        db.Execute(setup);native.Execute(setup);
        const string sql="INSERT INTO f(f) VALUES('merge=69,59')";
        var expected=native.Query(sql);
        Assert.That((int)db.TryExecute(sql),Is.EqualTo(expected.ExtendedCode));
        if(expected.ResultCode!=0)Assert.That(db.LastError!.Value.Message,Is.EqualTo(expected.Error));
    }

    [TestCase("rowid",2,false),TestCase("randomblob(3000)",2,false)]
    [TestCase("rowid",10000,true),TestCase("randomblob(3000)",100,true)]
    public void InsertFromVocabularyAbortsOnlyWhenPendingWritesPublishAnIndex(string expression,int documents,bool aborts)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE VIRTUAL TABLE f USING fts5(x);CREATE VIRTUAL TABLE v USING fts5vocab(f,instance);"+
            $"WITH s(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM s WHERE i<{documents}) "+
            "INSERT INTO f SELECT 'State Emergency Service (SES), Rural Fire Service (RFS) and Volunteers' FROM s";
        db.Execute(setup);native.Execute(setup);
        string sql="INSERT INTO f SELECT "+expression+" FROM v";
        var expected=aborts?ResultCode.Abort:ResultCode.Ok;
        Assert.That(native.Query(sql).ResultCode,Is.EqualTo((int)expected));
        Assert.That(db.TryExecute(sql),Is.EqualTo(expected));
        if(aborts)Assert.That(db.LastError!.Value.Message,Is.EqualTo("query aborted"));
        // Random bytes intentionally differ; the input cardinality, value
        // types, lengths and atomic rollback contract must still agree.
        const string contents="SELECT typeof(x),count(*),sum(length(x)) FROM f GROUP BY typeof(x) ORDER BY typeof(x)";
        BuiltinFunctionTests.AssertRows(native.Query(contents).Rows,db.Query(contents));
        if(documents==2)
        {
            const string self="INSERT INTO f SELECT x FROM f";db.Execute(self);native.Execute(self);
            BuiltinFunctionTests.AssertRows(native.Query(contents).Rows,db.Query(contents));
        }
        db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
    }

    [Test]
    public void Fts4AutomaticMergesPromoteSegmentsAndOptimizeReusesHighestLevelAtIndexZero()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts4(x)";db.Execute(setup);native.Execute(setup);
        for(int i=0;i<18;i++)
        {
            string sql="INSERT INTO f VALUES('term "+i+"')";db.Execute(sql);native.Execute(sql);
        }
        const string geometry="SELECT level,idx FROM f_segdir ORDER BY level,idx";
        BuiltinFunctionTests.AssertRows(native.Query(geometry).Rows,db.Query(geometry));
        const string optimize="SELECT optimize(f) FROM f LIMIT 1";
        BuiltinFunctionTests.AssertRows(native.Query(optimize).Rows,db.Query(optimize));
        BuiltinFunctionTests.AssertRows(native.Query(geometry).Rows,db.Query(geometry));
        BuiltinFunctionTests.AssertRows(native.Query(optimize).Rows,db.Query(optimize));
        const string check="INSERT INTO f(f) VALUES('integrity-check')";db.Execute(check);native.Execute(check);
    }

    [TestCase("\"^K H\""),TestCase("\"K ^H\""),TestCase("\"^K H*\""),TestCase("\"K H\"")]
    public void QuotedFts4InitialMarkersApplyToIndividualTokens(string match)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts4(x);INSERT INTO f VALUES('K H'),('A K H'),('K Hello')";
        db.Execute(setup);native.Execute(setup);
        const string sql="SELECT rowid,offsets(f),hex(matchinfo(f,'pcx')) FROM f WHERE f MATCH ?1";
        BuiltinFunctionTests.AssertRows(native.Query(sql,NativeValue.From(match)).Rows,db.Query(sql,SqlValue.FromText(match)));
    }

    [Test]
    public void SpecialReadCounterDoesNotOpenAnIndexReadOfItsOwn()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts5(x)";db.Execute(setup);native.Execute(setup);
        const string sql="SELECT f FROM f('*reads')";
        for(int i=0;i<3;i++)BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
    }

    [TestCase("b MATCH '1'"),TestCase("(b MATCH '1') AND CASE WHEN a THEN CAST(b AS INTEGER) ELSE 1 END")]
    public void Fts5MatchOnPreservedOuterJoinSideIsRejectedBeforeEmptyInnerScan(string condition)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts5(a,b);INSERT INTO f VALUES(1,0);CREATE TABLE t(x)";
        db.Execute(setup);native.Execute(setup);
        string sql="SELECT * FROM f LEFT JOIN t ON "+condition;
        Assert.That(native.Query(sql).ResultCode,Is.EqualTo((int)ResultCode.Error));
        Assert.That(db.Prepare(sql).Code,Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError!.Value.Message,Is.EqualTo("no query solution"));
        const string suppressed="SELECT * FROM f LEFT JOIN t ON +b MATCH '1'";
        BuiltinFunctionTests.AssertRows(native.Query(suppressed).Rows,db.Query(suppressed));
    }

    [TestCase("", ""),TestCase("", " ORDER BY docid"),TestCase("", " ORDER BY rowid DESC")]
    [TestCase(" WHERE f MATCH 'abc'", ""),TestCase(" WHERE f MATCH 'abc'", " ORDER BY docid")]
    [TestCase(" WHERE f MATCH 'abc'", " ORDER BY rowid DESC")]
    public void DescendingFts4IndexUsesItsDefaultOrderForScansAndMatches(string predicate,string order)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts4(x,order=desc);INSERT INTO f(docid,x) VALUES(5,'abc'),(6,'abc')";
        db.Execute(setup);native.Execute(setup);
        string sql="SELECT docid FROM f"+predicate+order;
        BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
    }

    [Test]
    public void Fts4ScalarOptimizePublishesItsLastShadowInsertRowid()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts4(x);CREATE TABLE unrelated(x)";
        db.Execute(setup);native.Execute(setup);
        for(int i=0;i<18;i++)
        {
            string insert="INSERT INTO f VALUES('alpha "+i+"')";
            db.Execute(insert);native.Execute(insert);
        }
        const string sentinel="INSERT INTO unrelated(rowid) VALUES(1000000000)";
        db.Execute(sentinel);native.Execute(sentinel);
        const string optimize="SELECT optimize(f) FROM f LIMIT 1";
        BuiltinFunctionTests.AssertRows(native.Query(optimize).Rows,db.Query(optimize));
        // Segment rowid identities depend on physical merge geometry. The
        // callback must publish its real shadow insertion, not the sentinel.
        const string rowid="SELECT last_insert_rowid() IN (SELECT rowid FROM f_segdir)";
        Assert.That(db.Query(rowid)[0][0].ToInteger(),Is.EqualTo(1));
        BuiltinFunctionTests.AssertRows(native.Query(rowid).Rows,db.Query(rowid));
    }

    [TestCase(14,15),TestCase(14,14)]
    public void Fts4RejectsTwoExplicitRowidAliases(long rowid,long docid)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts4(x)";db.Execute(setup);native.Execute(setup);
        string sql=$"INSERT INTO f(rowid,docid,x) VALUES({rowid},{docid},'alpha')";
        Assert.That(native.Query(sql).ResultCode,Is.EqualTo((int)ResultCode.Error));
        Assert.That(db.TryExecute(sql),Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError!.Value.Message,Is.EqualTo("SQL logic error"));
        Assert.That(db.Query("SELECT * FROM f"),Is.Empty);
    }

    [TestCase("V ^-E"),TestCase("V -^E"),TestCase("^-E V"),TestCase("-^E V")]
    public void Fts4InitialTokenAndExclusionMarkersComposeInEitherOrder(string match)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts4(x);INSERT INTO f VALUES('V E'),('E V'),('V')";
        db.Execute(setup);native.Execute(setup);
        const string sql="SELECT rowid FROM f WHERE f MATCH ?1";
        BuiltinFunctionTests.AssertRows(native.Query(sql,NativeValue.From(match)).Rows,db.Query(sql,SqlValue.FromText(match)));
    }

    [TestCase("NEaR (a b)","fts5: syntax error near \"NEaR\"")]
    [TestCase("a AND \"abc","unterminated string")]
    [TestCase("NEAR(a b, xyz)","expected integer, got \"xyz\"")]
    [TestCase("NEAR(a b, \"xyz\")","expected integer, got \"\"xyz\"\"")]
    public void Fts5NearAndQuotedSyntaxErrorsRetainTheOriginalDiagnostic(string match,string error)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts5(x);INSERT INTO f VALUES('a b')";
        db.Execute(setup);native.Execute(setup);
        const string sql="SELECT * FROM f(?1)";
        Assert.That(native.Query(sql,NativeValue.From(match)).ResultCode,Is.EqualTo((int)ResultCode.Error));
        using var statement=db.Prepare(sql).Statement!;statement.BindText(1,match);
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Error));Assert.That(db.LastError!.Value.Message,Is.EqualTo(error));
    }

    [Test]
    public void Fts5NearCanPrecedeAnImplicitColumnRestrictedPhrase()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts5(c1,c2);INSERT INTO f VALUES('hello world','one two'),('other','one two')";
        db.Execute(setup);native.Execute(setup);
        const string sql="SELECT rowid FROM f('c2:NEAR(one two) c1:\"hello world\"')";
        BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
    }

    [Test]
    public void TrigramHighlightIncludesFoldedTrailingCombiningMarks()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts5(x,tokenize='trigram remove_diacritics 1');INSERT INTO f VALUES('abc̃def'),('ãb̃c̃def'),('̃abc̃')";
        db.Execute(setup);native.Execute(setup);
        const string sql="SELECT highlight(f,0,'(',')') FROM f('abc')";
        BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
    }

    [Test]
    public void VocabularyCursorAbortsAfterItsSourceIsMutated()
    {
        using var db=Database.Open(":memory:");
        db.Execute("CREATE VIRTUAL TABLE f USING fts5(x);INSERT INTO f VALUES('alpha'),('beta');CREATE VIRTUAL TABLE v USING fts5vocab(f,instance)");
        using var statement=db.Prepare("SELECT * FROM v").Statement!;
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
        db.Execute("INSERT INTO f VALUES('gamma')");
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Abort));
        Assert.That(db.LastError!.Value.Message,Is.EqualTo("query aborted"));
        Assert.That(db.Query("SELECT count(*) FROM f")[0][0].ToInteger(),Is.EqualTo(3));
    }

    [TestCase(0),TestCase(1)]
    public void LocaleColumnBoundsUseRangeEvenWhenLocaleIsDisabled(int locale)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE VIRTUAL TABLE f USING fts5(x,locale="+locale+");INSERT INTO f VALUES('alpha')";
        db.Execute(setup);native.Execute(setup);
        foreach(int column in new[]{-1,1,int.MaxValue})
        {
            string sql="SELECT fts5_get_locale(f,"+column+") FROM f('alpha')";
            Assert.That(native.Query(sql).ResultCode,Is.EqualTo((int)ResultCode.Range));
            using var statement=db.Prepare(sql).Statement!;
            Assert.That(statement.Step(),Is.EqualTo(ResultCode.Range));
            Assert.That(db.LastError!.Value.Message,Is.EqualTo("column index out of range"));
        }
    }

    [Test]
    public void MissingTotalsRemainCorruptUntilRebuildAndDoNotBecomeCachedZeros()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts5(x);INSERT INTO f VALUES('alpha beta');DELETE FROM f_data";
        db.Defensive=false;db.Execute(setup);native.Execute(setup);
        const string check="INSERT INTO f(f) VALUES('integrity-check')";
        for(int i=0;i<2;i++)
        {
            Assert.That(native.Query(check).ResultCode&255,Is.EqualTo((int)ResultCode.Corrupt));
            Assert.That(db.TryExecute(check),Is.EqualTo(ResultCode.CorruptVtab));
            Assert.That(db.LastError!.Value.Message,Is.EqualTo("fts5: corruption found reading blob 1 from table \"f\""));
        }
        const string repair="INSERT INTO f(f) VALUES('rebuild');INSERT INTO f(f) VALUES('integrity-check')";
        db.Execute(repair);native.Execute(repair);
        BuiltinFunctionTests.AssertRows(native.Query("SELECT rowid,bm25(f) FROM f('alpha')").Rows,
            db.Query("SELECT rowid,bm25(f) FROM f('alpha')"));
    }

    [TestCase(7),TestCase(10)]
    public void IntegrityCheckDoesNotTurnResourceFailuresIntoSuccessfulDiagnosticRows(int code)
    {
        var fs=new MemoryVfs();
        using var db=Database.Open("/fts-integrity-fault",new DatabaseOptions{Vfs=fs});
        db.Execute("CREATE VIRTUAL TABLE f USING fts5(x);INSERT INTO f VALUES('alpha beta')");
        using var statement=db.Prepare("PRAGMA integrity_check").Statement!;
        db.ReleaseMemory();fs.EnqueueFault(new(VfsOperationKind.Read,ResultCode:code));
        Assert.That((int)statement.Step()&255,Is.EqualTo(code));
        statement.Reset();fs.ClearFaults();
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
    }

    [TestCase("fts4"),TestCase("fts5")]
    public void AutomaticFtsRowidRemainsAnEndSeekWithProgressEnabled(string module)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE VIRTUAL TABLE f USING "+module+"(x);WITH RECURSIVE s(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM s WHERE i<10000) INSERT INTO f(rowid,x) SELECT i,NULL FROM s";
        db.Execute(setup);native.Execute(setup);
        int work=0;db.SetProgressHandler(1,()=>{work++;return false;});
        db.Execute("INSERT INTO f VALUES(NULL)");native.Execute("INSERT INTO f VALUES(NULL)");
        db.SetProgressHandler(0,null);
        Assert.That(work,Is.LessThan(200),"Rowid allocation must not visit the 10000 earlier content rows");
        Assert.That(db.LastInsertRowId,Is.EqualTo(native.Query("SELECT last_insert_rowid()").Rows[0][0].Integer));
        db.Execute("SAVEPOINT s;INSERT INTO f VALUES('alpha');ROLLBACK TO s;RELEASE s;INSERT INTO f VALUES('beta')");
        Assert.That(db.LastInsertRowId,Is.EqualTo(10002));
        db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
    }

    [TestCase("lo *"),TestCase("*"),TestCase("lo*"),TestCase("lo**"),TestCase("\"lo*\"")]
    public void BasicFts4PrefixMarkerMustFollowAToken(string match)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts4(x);INSERT INTO f VALUES('lorem'),('lovely')";
        db.Execute(setup);native.Execute(setup);
        const string sql="SELECT rowid FROM f WHERE f MATCH ?1";
        BuiltinFunctionTests.AssertRows(native.Query(sql,NativeValue.From(match)).Rows,db.Query(sql,SqlValue.FromText(match)));
    }

    [TestCase("-this -something")]
    [TestCase("-this test")]
    [TestCase("test -this")]
    [TestCase("-this test OR something")]
    [TestCase("test OR something -this")]
    [TestCase("test - this")]
    [TestCase("-\"this test\"")]
    [TestCase("test --this")]
    public void BasicFts4ExclusionsApplyToTheWholePositiveExpression(string match)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts4(x);INSERT INTO f VALUES('this test'),('also test'),('this something'),('something')";
        db.Execute(setup);native.Execute(setup);
        const string sql="SELECT rowid FROM f WHERE f MATCH ?1 ORDER BY rowid";
        var expected=native.Query(sql,NativeValue.From(match));
        using var statement=db.Prepare(sql).Statement!;statement.BindText(1,match);
        if(expected.ResultCode!=(int)ResultCode.Ok)
        {
            Assert.That((int)statement.Step(),Is.EqualTo(expected.ResultCode));
            Assert.That(db.LastError!.Value.Message,Is.EqualTo("malformed MATCH expression: ["+match+"]"));
        }
        else BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(sql,SqlValue.FromText(match)));
    }

    [Test]
    public void PorterWrapperPreservesTokenizerResourceFailureAndConstructionRollback()
    {
        using var db=Database.Open(":memory:");
        using(var registration=db.RegisterFtsTokenizer("unicode61",_=>throw new EngineException(ResultCode.NoMemory,"out of memory")))
        {
            Assert.That(db.TryExecute("CREATE VIRTUAL TABLE f USING fts5(x,tokenize='porter')"),Is.EqualTo(ResultCode.NoMemory));
            Assert.That(db.LastError!.Value.Message,Is.EqualTo("out of memory"));
            Assert.That(db.Query("SELECT name FROM sqlite_schema WHERE name GLOB 'f*'"),Is.Empty);
        }
        db.Execute("CREATE VIRTUAL TABLE f USING fts5(x,tokenize='porter');INSERT INTO f VALUES('running');INSERT INTO f(f) VALUES('integrity-check')");
        Assert.That(db.Query("SELECT rowid FROM f('run')")[0][0].ToInteger(),Is.EqualTo(1));
    }

    [TestCase("full")]
    [TestCase("column")]
    [TestCase("none")]
    public void OrdinaryFts5InsertsOmitDeleteMarkersAndReplacementsRemainNativeReadable(string detail)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-fts-insert-"+Guid.NewGuid()+".db");
        try
        {
            using(var db=Database.Open(path))
            {
                db.Execute("CREATE VIRTUAL TABLE f USING fts5(x,detail="+detail+");"+
                    "INSERT INTO f(f,rank) VALUES('pgsz',32);"+
                    "INSERT INTO f(f,rank) VALUES('automerge',0);"+
                    "BEGIN;WITH RECURSIVE s(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM s WHERE i<100) "+
                    "INSERT INTO f(rowid,x) SELECT i,'alpha beta gamma' FROM s;COMMIT");
                if(detail=="none")
                    Assert.That(db.Query("SELECT sum(length(block)) FROM f_data WHERE id>10")[0][0].ToInteger(),Is.LessThan(450),
                        "Pure inserts must store rowid deltas without two deletion bytes per posting");
                db.Execute("BEGIN;UPDATE f SET x='alpha delta' WHERE rowid=1;SAVEPOINT probe;"+
                    "UPDATE f SET x='discarded' WHERE rowid=2;ROLLBACK TO probe;RELEASE probe;"+
                    "DELETE FROM f WHERE rowid=3;INSERT INTO f(rowid,x) VALUES(3,'replacement');COMMIT");
                db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
            }
            using var native=new NativeDatabase(path);
            Assert.That(native.Query("SELECT rowid FROM f('delta')").Rows[0][0].Integer,Is.EqualTo(1));
            Assert.That(native.Query("SELECT rowid FROM f('discarded')").Rows,Is.Empty);
            Assert.That(native.Query("SELECT count(*) FROM f('beta')").Rows[0][0].Integer,Is.EqualTo(98));
            Assert.That(native.Query("SELECT rowid FROM f('replacement')").Rows[0][0].Integer,Is.EqualTo(3));
            native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
        }
        finally {foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [Test]
    public void CorruptFts5TotalsRejectDeletionAndKeepTheDocument()
    {
        using var db=Database.Open(":memory:");
        using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts5(x);INSERT INTO f VALUES('one two three'),('four five six');";
        db.Execute(setup);native.Execute(setup);db.Defensive=false;
        const string corrupt="UPDATE f_data SET block=X'0201' WHERE id=1";
        db.Execute(corrupt);native.Execute(corrupt);
        using var statement=db.Prepare("DELETE FROM f WHERE rowid=1").Statement!;
        Assert.That((int)statement.Step()&255,Is.EqualTo(native.Query("DELETE FROM f WHERE rowid=1").ResultCode&255));
        Assert.That((int)db.LastError!.Value.Code&255,Is.EqualTo((int)ResultCode.Corrupt));
        BuiltinFunctionTests.AssertRows(native.Query("SELECT rowid,x FROM f").Rows,db.Query("SELECT rowid,x FROM f"));
    }

    [Test]
    public void LastFts4DocumentClearsSegmentsAndRollbackRestoresThem()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        const string setup = "CREATE VIRTUAL TABLE f USING fts4(x,languageid=lid,prefix='2,3');" +
            "INSERT INTO f(x,lid) VALUES('alpha beta',0);INSERT INTO f(x,lid) VALUES('gamma delta',7);SAVEPOINT before_delete";
        db.Execute(setup); native.Execute(setup);
        db.Execute("DELETE FROM f"); native.Execute("DELETE FROM f");
        const string geometry = "SELECT (SELECT count(*) FROM f_segdir),(SELECT count(*) FROM f_segments),(SELECT count(*) FROM f_docsize)";
        BuiltinFunctionTests.AssertRows(native.Query(geometry).Rows, db.Query(geometry));
        Assert.That(db.Query(geometry)[0].Select(v => v.ToInteger()), Is.EqualTo(new long[] {0,0,0}));
        db.Execute("ROLLBACK TO before_delete;RELEASE before_delete");
        native.Execute("ROLLBACK TO before_delete;RELEASE before_delete");
        foreach(string query in new[] {"SELECT rowid,x FROM f WHERE f MATCH 'alpha'", "SELECT rowid,x FROM f WHERE f MATCH 'gam*' AND lid=7"})
            BuiltinFunctionTests.AssertRows(native.Query(query).Rows, db.Query(query));
        db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
    }

    [TestCase("SELECT * FROM f")]
    [TestCase("SELECT * FROM f WHERE rowid=1")]
    [TestCase("SELECT * FROM f('alpha')")]
    public void ValidatedFts5SnapshotDoesNotHideLaterShadowCorruption(string query)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-fts-corrupt-reference-" + Guid.NewGuid() + ".db");
        try
        {
            using var db = Database.Open(":memory:");
            const string setup = "CREATE VIRTUAL TABLE f USING fts5(x);INSERT INTO f VALUES('alpha beta')";
            const string corrupt = "UPDATE f_data SET block='hello world' WHERE id=10";
            db.Execute(setup);
            using (var native = new NativeDatabase(path))
            {
                native.Execute(setup);
                BuiltinFunctionTests.AssertRows(native.Query(query).Rows, db.Query(query));
                native.Execute(corrupt);
            }
            db.Defensive = false;
            db.Execute(corrupt);
            // Use the invalid structure from upstream fts5corrupt8-1.1.
            // The fresh native handle checks the persisted corruption, while
            // the warm managed cursor must notice its changed snapshot.
            using var reference = new NativeDatabase(path);
            using var statement = db.Prepare(query).Statement!;
            int nativeCode = reference.Query(query).ResultCode & 255;
            Assert.That(nativeCode, Is.EqualTo((int)ResultCode.Corrupt));
            Assert.That((int)statement.Step() & 255, Is.EqualTo(nativeCode));
            Assert.That((int)db.LastError!.Value.Code & 255, Is.EqualTo((int)ResultCode.Corrupt));
        }
        finally
        {
            foreach (string suffix in new[] {"", "-wal", "-shm"}) File.Delete(path + suffix);
        }
    }

    [TestCase("\0ignored")]
    [TestCase("alpha\0 OR beta")]
    public void MatchUsesNativeNulTermination(string match)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        const string setup = "CREATE VIRTUAL TABLE f USING fts5(x);INSERT INTO f VALUES('alpha'),('beta')";
        db.Execute(setup); native.Execute(setup);
        const string sql = "SELECT rowid FROM f(?1)";
        var expected = native.Query(sql, NativeValue.From(match));
        using var statement = db.Prepare(sql).Statement!;
        statement.BindText(1, match);
        if (match[0] == '\0')
        {
            Assert.That(expected.ResultCode, Is.EqualTo((int)ResultCode.Error));
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Error));
            Assert.That(db.LastError!.Value.Message, Is.EqualTo("fts5: syntax error near \"\""));
        }
        else BuiltinFunctionTests.AssertRows(expected.Rows, db.Query(sql, SqlValue.FromText(match)));
    }

    [Test]
    public void ContentlessUnindexedUpdatePreservesPostingsAndStatistics()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        const string sql = "CREATE VIRTUAL TABLE f USING fts5(a,b UNINDEXED,c,content='',contentless_unindexed=1);" +
            "INSERT INTO f(rowid,a,b,c) VALUES(7,'alpha beta','old','gamma');" +
            "UPDATE f SET b='new' WHERE rowid=7;" +
            "INSERT INTO f(f) VALUES('integrity-check');";
        db.Execute(sql); native.Execute(sql);
        foreach (string query in new[] { "SELECT rowid,a,b,c FROM f('alpha AND gamma')", "SELECT hex(sz) FROM f_docsize", "PRAGMA integrity_check" })
            BuiltinFunctionTests.AssertRows(native.Query(query).Rows, db.Query(query));
    }

    [TestCase("full", "0,2")]
    [TestCase("column", "0,2")]
    [TestCase("none", "")]
    public void ContentlessPhraseColumnsUseStoredColumnInformation(string detail, string expected)
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE VIRTUAL TABLE f USING fts5(a,b,c,content='',detail=" + detail + ");" +
            "INSERT INTO f VALUES('alpha','beta','alpha')");
        FtsFunctionContext? escaped = null;
        using var registration = db.RegisterFtsFunction("columns", (context, args) =>
        {
            escaped = context;
            Assert.Throws<ArgumentOutOfRangeException>(() => context.PhraseColumns(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => context.PhraseColumns(context.PhraseCount));
            return SqlValue.FromText(string.Join(',', context.PhraseColumns(0)));
        });
        Assert.That(db.Query("SELECT columns(f) FROM f('alpha')")[0][0].GetText(), Is.EqualTo(expected));
        Assert.Throws<InvalidOperationException>(() => escaped!.PhraseColumns(0));
    }

    [Test]
    public void VocabularyConstraintsKeepNonBinaryCollationsAsResidualPredicates()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        const string setup = "CREATE VIRTUAL TABLE f USING fts5(x);INSERT INTO f VALUES('abc'),('ABC');" +
            "CREATE VIRTUAL TABLE v USING fts5vocab(f,instance)";
        db.Execute(setup); native.Execute(setup);
        const string sql = "SELECT count(*) FROM v,f WHERE f.x=v.term AND v.term COLLATE NOCASE='ABC'";
        BuiltinFunctionTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void UnicodeTokenizerPreservesNativePermissiveByteSequences(int continuations)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        const string setup = "CREATE VIRTUAL TABLE f USING fts5(x);CREATE VIRTUAL TABLE v USING fts5vocab(f,row)";
        db.Execute(setup); native.Execute(setup);
        byte[] bytes = [0x61,0xf7,0xbf,0xbf,0xbf,..Enumerable.Repeat((byte)0xbf,continuations),0x62];
        using var insert = db.Prepare("INSERT INTO f VALUES(?1)").Statement!;
        insert.BindBlob(1,bytes); Assert.That(insert.Step(), Is.EqualTo(ResultCode.Done));
        native.Query("INSERT INTO f VALUES(?1)",NativeValue.From(bytes));
        BuiltinFunctionTests.AssertRows(native.Query("SELECT hex(term),doc,cnt FROM v").Rows, db.Query("SELECT hex(term),doc,cnt FROM v"));
    }

    [Test]
    public void OversizedUtf8BindingsRejectBeforeCopyAndClearTheOldValue()
    {
        using var db = Database.Open(":memory:");
        using var statement = db.Prepare("SELECT ?1 IS NULL").Statement!;
        db.Limits.Set(LimitCategory.Length, 64);
        byte[] bytes = new byte[2 * 1024 * 1024];
        statement.BindText(1, "old");
        long before = GC.GetAllocatedBytesForCurrentThread();
        var code = statement.BindText(1,bytes);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(code, Is.EqualTo(ResultCode.TooBig));
        Assert.That(allocated, Is.LessThan(4096));
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(statement.GetInt64(0), Is.EqualTo(1));
    }

    [TestCase("content=")]
    [TestCase("content='',contentless_unindexed=1")]
    public void EmptyContentOptionPreservesUnindexedValues(string options)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        string setup = "CREATE VIRTUAL TABLE f USING fts5(a,b UNINDEXED," + options + ");" +
            "INSERT INTO f(rowid,a,b) VALUES(11,'alpha beta','owned');";
        db.Execute(setup);
        native.Execute(setup);
        const string sql = "SELECT rowid,a,b FROM f WHERE f MATCH 'beta'";
        BuiltinFunctionTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
    }

    [TestCase("full")]
    [TestCase("column")]
    [TestCase("none")]
    public void QueryTokensUseTheSameLengthBoundaryAsDocumentTokens(string detail)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        string setup = "CREATE VIRTUAL TABLE f USING fts5(a,detail=" + detail + ");";
        db.Execute(setup);
        native.Execute(setup);
        string doc = "a b " + new string('x', 100000);
        db.Query("INSERT INTO f VALUES(?1)", SqlValue.FromText(doc));
        native.Query("INSERT INTO f VALUES(?1)", NativeValue.From(doc));
        foreach (string match in new[] { doc, new string('x', 32768), new string('x', 32769) })
            BuiltinFunctionTests.AssertRows(native.Query("SELECT rowid FROM f(?1)", NativeValue.From(match)).Rows,
                db.Query("SELECT rowid FROM f(?1)", SqlValue.FromText(match)));
    }

    [Test]
    public void HighlightAndSnippetClampColumnNumbersWithoutWrapping()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        const string setup = "CREATE VIRTUAL TABLE f USING fts5(a,b);INSERT INTO f VALUES('one two','three four')";
        db.Execute(setup);
        native.Execute(setup);
        foreach (long column in new[] { long.MinValue, -4294967296L, -1, 0, 1, 2, 4294967296L, long.MaxValue })
        {
            const string highlight = "SELECT highlight(f,?1,'[',']') FROM f('one OR four')";
            BuiltinFunctionTests.AssertRows(native.Query(highlight, NativeValue.From(column)).Rows,
                db.Query(highlight, SqlValue.FromInteger(column)));
            const string snippet = "SELECT snippet(f,?1,'[',']','...',5) FROM f('four')";
            if (column < 2)
                BuiltinFunctionTests.AssertRows(native.Query(snippet, NativeValue.From(column)).Rows,
                    db.Query(snippet, SqlValue.FromInteger(column)));
            else
            {
                Assert.That(native.Query(snippet, NativeValue.From(column)).ResultCode, Is.EqualTo((int)ResultCode.Range));
                using var statement = db.Prepare(snippet).Statement!;
                statement.Bind(1, column);
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.Range));
                Assert.That(db.LastError!.Value.Message, Is.EqualTo("column index out of range"));
            }
        }
    }

    [TestCase("a \"\" b")]
    [TestCase("\"\" a b")]
    [TestCase("a AND \"\"")]
    [TestCase("a OR \"\"")]
    public void ImplicitEmptyPhrasesKeepTheirOriginalBooleanMeaning(string match)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        const string setup = "CREATE VIRTUAL TABLE f USING fts5(a);INSERT INTO f VALUES('a b'),('a'),('b')";
        db.Execute(setup);
        native.Execute(setup);
        BuiltinFunctionTests.AssertRows(native.Query("SELECT rowid FROM f(?1)", NativeValue.From(match)).Rows,
            db.Query("SELECT rowid FROM f(?1)", SqlValue.FromText(match)));
    }

    [Test]
    public void RepeatedPorterNamesUseOneWrapperWithBoundedAllocation()
    {
        using var db = Database.Open(":memory:");
        string[] arguments = Enumerable.Repeat("Porter", 32768).Append("ascii").ToArray();
        long before = GC.GetAllocatedBytesForCurrentThread();
        using var tokenizer = db.CreateFtsTokenizer("porter", arguments);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(allocated, Is.LessThan(100_000), "Repeated names must not create or copy nested tokenizers.");
        var tokens = new List<string>();
        tokenizer.Tokenize("databases embedding"u8, new(FtsTokenizeFlags.Document),
            (token, _, _, _) => tokens.Add(Encoding.UTF8.GetString(token)));
        Assert.That(tokens, Is.EqualTo(new[] { "databas", "embed" }));
    }

    [Test]
    public void Fts4OversizedDocidVarintUsesNativeTenByteBoundary()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts4(a);INSERT INTO f VALUES('one');"+
            "UPDATE f_segdir SET root=X'00036F6E650EFFFFFFFFFFFFFFFFFFFFFFFF0200'";
        db.Execute(setup);native.Execute(setup);
        const string sql="SELECT rowid FROM f WHERE f MATCH 'one'";
        BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        Assert.That(db.Query(sql)[0][0].Integer,Is.EqualTo(-1));
        db.Execute("UPDATE f_segdir SET root=X'00036F6E6502FFFF'");
        Assert.That(db.TryExecute(sql),Is.EqualTo(ResultCode.CorruptVtab));
    }

    [Test]
    public void Fts4IncrementalResumeRejectsAnEmptyOutputRoot()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts4(a,b);"+
            "INSERT INTO f_segdir VALUES(2000,0,0,0,'16','');"+
            "INSERT INTO f_segdir VALUES(1999,0,0,0,'0 18',X'000131030102000103323334050101010200');"+
            "INSERT INTO f_segments(blockid) VALUES(16);INSERT INTO f_segments VALUES(0,X'');"+
            "INSERT INTO f_stat VALUES(1,X'CF0F01')";
        db.Execute(setup);native.Execute(setup);
        const string sql="INSERT INTO f(f) VALUES('merge=1')";
        Assert.That(native.Query(sql).ResultCode,Is.EqualTo((int)ResultCode.Corrupt));
        Assert.That(db.TryExecute(sql),Is.EqualTo(ResultCode.CorruptVtab));
        Assert.That(db.AutoCommit,Is.True);
    }

    [TestCase("SELECT a||':'||b FROM t7 JOIN t8 USING(docid)")]
    [TestCase("SELECT * FROM t7 NATURAL JOIN t8 ORDER BY a,b")]
    [TestCase("SELECT * FROM t7 WHERE a MATCH 'number' AND a MATCH 'four'")]
    [TestCase("SELECT * FROM t7,t8 WHERE b MATCH 'letter' AND b MATCH 'd'")]
    [TestCase("SELECT * FROM t7 WHERE a MATCH 'absent' AND a MATCH 'four'")]
    [TestCase("SELECT snippet() FROM t7 WHERE a MATCH 'number'")]
    public void Fts4HiddenJoinAndResidualFunctionContracts(string sql)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE t7 USING fts4(a);CREATE VIRTUAL TABLE t8 USING fts4(b);"+
            "INSERT INTO t7(docid,a) VALUES(4,'number four'),(5,'number five');"+
            "INSERT INTO t8(docid,b) VALUES(4,'letter D'),(5,'letter E')";
        db.Execute(setup);native.Execute(setup);var expected=native.Query(sql);
        if(expected.ResultCode==(int)ResultCode.Ok)BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(sql));
        else
        {
            Assert.That(db.TryExecute(sql),Is.EqualTo((ResultCode)expected.ResultCode));
            Assert.That(db.LastError!.Value.Message,Is.EqualTo(expected.Error));
        }
    }

    [TestCase("fts4", "title:linux driver")]
    [TestCase("fts4", "title:linux OR driver")]
    [TestCase("fts4", "title:linux -driver")]
    [TestCase("fts4", "\"linux driver\"")]
    [TestCase("fts5", "title:linux driver")]
    public void MatchColumnDefaultsPreserveEachModuleContract(string module,string match)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        string setup = $"CREATE VIRTUAL TABLE docs USING {module}(title,body);" +
            "INSERT INTO docs VALUES('linux driver','a device'),('driver','linguistic trick')," +
            "('linux driver','a device driver problem'),('other','linux driver')";
        db.Execute(setup);
        native.Execute(setup);
        const string sql = "SELECT rowid FROM docs WHERE body MATCH ?1 ORDER BY rowid";
        BuiltinFunctionTests.AssertRows(native.Query(sql, NativeValue.From(match)).Rows,
            db.Query(sql, SqlValue.FromText(match)));
    }

    [Test]
    public void QueryPhraseVisitsBorrowedSinglePhraseContextsAndStopsEarly()
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE VIRTUAL TABLE f USING fts5(a,b);" +
            "INSERT INTO f(rowid,a,b) VALUES(1,'alpha beta','x'),(2,'beta','alpha'),(3,'alpha','beta')");
        FtsFunctionContext? escaped = null;
        int destroyed = 0;
        using var registration = db.RegisterFtsFunction("inspect", (context, arguments) =>
        {
            context.SetAuxData(new object());
            var rows = new List<long>();
            context.QueryPhrase(1, nested =>
            {
                escaped = nested;
                Assert.That(nested.PhraseCount, Is.EqualTo(1));
                Assert.That(nested.QueryToken(0, 0), Is.EqualTo("beta"u8.ToArray()));
                Assert.That(nested.GetAuxData<object>(), Is.Null);
                nested.SetAuxData(new object(), _ => destroyed++);
                Assert.That(nested.Instances.All(i => i.Phrase == 0), Is.True);
                Assert.That(nested.ColumnValue(0).GetText(), Is.EqualTo("alpha beta"));
                rows.Add(nested.RowId);
                return false;
            });
            Assert.That(rows, Is.EqualTo(new long[] { 1 }));
            Assert.That(context.RowId, Is.EqualTo(3));
            Assert.That(context.GetAuxData<object>(), Is.Not.Null);
            Assert.Throws<InvalidOperationException>(() => _ = escaped!.RowId);
            return SqlValue.FromInteger(context.RowId);
        });
        Assert.That(db.Query("SELECT inspect(f) FROM f('alpha OR beta') WHERE rowid=3")[0][0].Integer, Is.EqualTo(3));
        Assert.That(destroyed, Is.EqualTo(1));
    }
}
