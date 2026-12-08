using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture]
public sealed class TriggerProgramTests
{
    [TestCase(4), TestCase(1000)]
    public void RecursiveTriggerErrorsUnwindTheStatementAndPermitReuse(int limit)
    {
        using var db = Database.Open(":memory:");
        db.Limits.Set(LimitCategory.TriggerDepth, limit);
        db.Execute("PRAGMA recursive_triggers=ON;CREATE TABLE t(a PRIMARY KEY,b);INSERT INTO t VALUES(1,2);" +
            "CREATE TRIGGER tr AFTER UPDATE ON t BEGIN UPDATE OR IGNORE t SET a=new.a,b=10;END;BEGIN");
        using var update = db.Prepare("UPDATE OR REPLACE t SET a=4 WHERE a=1").Statement!;
        Assert.That(update.Step(), Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError?.Message, Is.EqualTo("triggers nested too deep"));
        Assert.That(update.Reset(), Is.EqualTo(ResultCode.Error));
        Assert.That(db.AutoCommit, Is.False);
        Assert.That(db.Query("SELECT a,b FROM t").Single().Select(v => v.Integer), Is.EqualTo(new long[] { 1, 2 }));
        db.Execute("DROP TRIGGER tr");
        Assert.That(update.Step(), Is.EqualTo(ResultCode.Done));
        update.Reset();
        db.Execute("COMMIT");
        Assert.That(db.Query("SELECT a,b FROM t").Single().Select(v => v.Integer), Is.EqualTo(new long[] { 4, 2 }));
    }

    [Test]
    public void DeepTriggerGuardReturnsAnErrorOnAConstrainedThreadStack()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { RecursiveTriggerErrorsUnwindTheStatementAndPermitReuse(1000); }
            catch (Exception ex) { failure = ex; }
        }, 512 * 1024);
        thread.Start();
        Assert.That(thread.Join(TimeSpan.FromSeconds(30)), Is.True);
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [TestCase(32), TestCase(64)]
    public void BoundedRecursiveTriggersStillMatchNativeAfterStackProbes(int depth)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        string sql = "PRAGMA recursive_triggers=ON;CREATE TABLE t(a INTEGER PRIMARY KEY);" +
            $"CREATE TRIGGER tr AFTER INSERT ON t WHEN new.a<{depth} BEGIN INSERT INTO t VALUES(new.a+1);END;" +
            "INSERT INTO t VALUES(1);SELECT a FROM t ORDER BY a";
        db.Execute(sql); native.Execute(sql);
        SqlEngineTests.AssertRows(native.Query("SELECT a FROM t ORDER BY a").Rows, db.Query("SELECT a FROM t ORDER BY a"));
        Assert.That(db.Query("SELECT count(*) FROM t").Single()[0].Integer, Is.EqualTo(depth));
    }

    [TestCase(false),TestCase(true)]
    public void DeferredFramesUseTheFiringTablesOldAndNewLayout(bool delete)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE TABLE source(id INTEGER PRIMARY KEY,n INT);"+
            "CREATE TABLE middle(id INTEGER PRIMARY KEY,extra TEXT,n INT);CREATE TABLE audit(id,n);"+
            "CREATE TRIGGER source_ai AFTER INSERT ON source BEGIN INSERT INTO middle VALUES(new.id,'tag',new.n+1);END;"+
            $"CREATE TRIGGER middle_change AFTER {(delete?"DELETE":"INSERT")} ON middle BEGIN "+
            $"INSERT INTO audit VALUES({(delete?"old":"new")}.id,{(delete?"old":"new")}.n+10);END;";
        db.Execute(setup);native.Execute(setup);
        for(int i=1;i<=12;i++)
        {
            // Recompile while retaining the statements' trigger definitions.
            if(i==7){db.Execute("CREATE INDEX middle_n ON middle(n)");native.Execute("CREATE INDEX middle_n ON middle(n)");}
            string sql=$"INSERT INTO source VALUES({i},{i*100});"+(delete?$"DELETE FROM middle WHERE id={i}":"");
            db.Execute(sql);native.Execute(sql);
        }
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM audit ORDER BY id").Rows,db.Query("SELECT * FROM audit ORDER BY id"));
        Assert.That(db.Query("SELECT n FROM audit ORDER BY id").Select(row=>row[0].Integer),Is.EqualTo(Enumerable.Range(1,12).Select(i=>(long)i*100+11)));
    }

    [Test]
    public void DeferredFramesPreserveValidationBeforeAnyTriggerSideEffect()
    {
        using var db=Database.Open(":memory:");int calls=0;
        using var callback=db.RegisterScalar("side_effect",0,(context,_)=>{calls++;context.SetResult(0);});
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY);CREATE TABLE audit(id);"+
            "CREATE TRIGGER first BEFORE INSERT ON t BEGIN SELECT side_effect();END;"+
            "CREATE TRIGGER invalid AFTER INSERT ON t BEGIN INSERT INTO missing VALUES(new.id);END");
        using var insert=db.Prepare("INSERT INTO t VALUES(?1)").Statement!;insert.Bind(1,1);
        Assert.That(insert.Step(),Is.EqualTo(ResultCode.Error));insert.Reset();
        Assert.That(calls,Is.Zero);Assert.That(db.Query("SELECT * FROM t"),Is.Empty);
        db.Execute("DROP TRIGGER invalid;CREATE TRIGGER valid AFTER INSERT ON t BEGIN INSERT INTO audit VALUES(new.id);END");
        insert.Bind(1,2);Assert.That(insert.Step(),Is.EqualTo(ResultCode.Done),db.LastError?.Message);
        Assert.That(calls,Is.EqualTo(1));Assert.That(db.Query("SELECT id FROM audit")[0][0].Integer,Is.EqualTo(2));
    }

    [TestCase(false), TestCase(true)]
    public void CachedFramesUnwindAfterNestedConstraintFailuresAndReuse(bool recursive)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        string setup = $"PRAGMA recursive_triggers={(recursive ? "ON" : "OFF")};" +
            "CREATE TABLE t(id INTEGER PRIMARY KEY,v INT); CREATE TABLE audit(id,v CHECK(v!=12));" +
            "CREATE TRIGGER tr AFTER INSERT ON t WHEN new.v%10<3 BEGIN " +
            "INSERT INTO t VALUES(new.id+1,new.v+1); INSERT INTO audit VALUES(new.id,new.v); END; BEGIN;";
        db.Execute(setup); native.Execute(setup);
        const string sql = "INSERT INTO t VALUES(?1,?2)";
        using var first = db.Prepare(sql).Statement!; using var second = db.Prepare(sql).Statement!;
        for (int i = 1; i <= 24; i++)
        {
            var statement = (i & 1) == 0 ? first : second;
            long value = i % 3 == 0 ? 11 : 1;
            statement.Bind(1, i * 10L); statement.Bind(2, value);
            int expected = native.Query(sql, NativeValue.From(i * 10L), NativeValue.From(value)).ExtendedCode;
            ResultCode actual = statement.Step();
            Assert.That((int)actual, Is.EqualTo(expected == 0 ? (int)ResultCode.Done : expected), db.LastError?.Message);
            Assert.That(statement.Reset(), Is.EqualTo(actual == ResultCode.Done ? ResultCode.Ok : actual));
        }
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM audit ORDER BY rowid").Rows, db.Query("SELECT * FROM audit ORDER BY rowid"));
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows, db.Query("SELECT * FROM t ORDER BY id"));
        db.Execute("ROLLBACK"); native.Execute("ROLLBACK");
    }

    [Test]
    public void ReusedPreparedFramesKeepOuterRowidsAfterNestedTriggerCalls()
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "PRAGMA recursive_triggers=ON; CREATE TABLE t(id INTEGER PRIMARY KEY,v INT); CREATE TABLE audit(id,v);" +
            "CREATE TRIGGER tr AFTER INSERT ON t WHEN new.v<4 BEGIN INSERT INTO t VALUES(new.id+1,new.v+1); INSERT INTO audit VALUES(new.rowid,new.v); END;";
        db.Execute(setup); native.Execute(setup);
        const string sql = "INSERT INTO t VALUES(?1,1)";
        using var first = db.Prepare(sql).Statement!; using var second = db.Prepare(sql).Statement!;
        for (int i = 1; i <= 20; i++)
        {
            var statement = i % 2 == 0 ? first : second;
            statement.Bind(1, i * 10L);
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done), db.LastError?.Message);
            statement.Reset(); native.Query(sql, NativeValue.From(i * 10L));
        }
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM audit ORDER BY rowid").Rows, db.Query("SELECT * FROM audit ORDER BY rowid"));
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows, db.Query("SELECT * FROM t ORDER BY id"));
    }

    [Test]
    public void BoundTriggerSetsFollowTempSchemaChangesAndRollbackDuringStatementReuse()
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY); CREATE TABLE audit(v); CREATE TRIGGER main_tr AFTER INSERT ON t BEGIN INSERT INTO audit VALUES(new.id+100); END";
        db.Execute(setup); native.Execute(setup);
        const string insertSql = "INSERT INTO t VALUES(?1)";
        using var insert = db.Prepare(insertSql).Statement!;
        Insert(1);
        Execute("CREATE TEMP TRIGGER temp_tr AFTER INSERT ON main.t BEGIN INSERT INTO audit VALUES(new.id+200); END");
        Insert(2);
        Execute("BEGIN; DROP TRIGGER temp_tr"); Insert(3); Execute("ROLLBACK");
        Insert(4);
        Execute("DROP TRIGGER temp_tr"); Insert(5);
        Execute("CREATE TEMP TRIGGER temp_tr AFTER INSERT ON main.t WHEN new.id=6 BEGIN INSERT INTO audit VALUES(new.id+300); END");
        Insert(6); Insert(7);
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM audit ORDER BY rowid").Rows, db.Query("SELECT * FROM audit ORDER BY rowid"));
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows, db.Query("SELECT * FROM t ORDER BY id"));

        void Execute(string sql) { db.Execute(sql); native.Execute(sql); }
        void Insert(int id)
        {
            Assert.That(insert.Bind(1, id), Is.EqualTo(ResultCode.Ok));
            Assert.That(insert.Step(), Is.EqualTo(ResultCode.Done), db.LastError?.Message);
            Assert.That(insert.Reset(), Is.EqualTo(ResultCode.Ok));
            Assert.That(native.Query(insertSql, NativeValue.From((long)id)).ResultCode, Is.Zero);
        }
    }

    [Test]
    public void ReusedProgramsFollowSchemaChangesRollbackAndCurrentPseudoRows()
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY); CREATE TABLE audit(v INT); CREATE TRIGGER tr AFTER INSERT ON t BEGIN INSERT INTO audit(v) VALUES(new.id+1); END; INSERT INTO t VALUES(1),(2);";
        db.Execute(setup); native.Execute(setup);
        const string actions = "BEGIN; DROP TABLE audit; CREATE TABLE audit(extra TEXT DEFAULT 'temporary',v INT); INSERT INTO t VALUES(3); ROLLBACK; INSERT INTO t VALUES(4); DROP TABLE audit; CREATE TABLE audit(extra TEXT DEFAULT 'new',v INT); INSERT INTO t VALUES(5),(6);";
        db.Execute(actions); native.Execute(actions);
        SqlEngineTests.AssertRows(native.Query("SELECT extra,v FROM audit ORDER BY v").Rows, db.Query("SELECT extra,v FROM audit ORDER BY v"));
        SqlEngineTests.AssertRows(native.Query("SELECT id FROM t ORDER BY id").Rows, db.Query("SELECT id FROM t ORDER BY id"));
    }

    [Test]
    public void ReusedProgramsRecheckChangedLimitsAndForeignKeyMode()
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY); CREATE TABLE audit(v INT); CREATE TRIGGER tr AFTER INSERT ON t BEGIN INSERT INTO audit VALUES(abs(new.id)); END; INSERT INTO t VALUES(1)");
        db.Limits.Set(LimitCategory.FunctionArguments, 0);
        using (var insert = db.Prepare("INSERT INTO t VALUES(2)").Statement!)
            Assert.That(insert.Step(), Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError?.Message, Does.Contain("too many arguments"));
        db.Limits.Set(LimitCategory.FunctionArguments, 1000);
        db.Execute("INSERT INTO t VALUES(3)");
        Assert.That(db.Query("SELECT v FROM audit ORDER BY rowid").Select(r => r[0].Integer), Is.EqualTo(new long[] { 1, 3 }));
        db.Execute("DROP TRIGGER tr; PRAGMA foreign_keys=OFF; CREATE TABLE child(v REFERENCES missing(id)); CREATE TRIGGER tr AFTER INSERT ON t BEGIN INSERT INTO child VALUES(new.id); END; INSERT INTO t VALUES(4); PRAGMA foreign_keys=ON");
        using (var insert = db.Prepare("INSERT INTO t VALUES(5)").Statement!)
            Assert.That(insert.Step(), Is.EqualTo(ResultCode.Error));
        Assert.That(db.Query("SELECT v FROM child").Single()[0].Integer, Is.EqualTo(4));
        db.Execute("PRAGMA foreign_keys=OFF; INSERT INTO t VALUES(6)");
        Assert.That(db.Query("SELECT v FROM child ORDER BY rowid").Select(r => r[0].Integer), Is.EqualTo(new long[] { 4, 6 }));
    }

    [Test]
    public void RecursiveProgramsKeepIndependentOldNewContexts()
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string sql = "PRAGMA recursive_triggers=ON; CREATE TABLE t(id INTEGER PRIMARY KEY,v INT); CREATE TABLE audit(v INT); CREATE TRIGGER tr AFTER INSERT ON t WHEN new.id<6 BEGIN INSERT INTO t VALUES(new.id+1,new.v+10); INSERT INTO audit VALUES(new.v); END; INSERT INTO t VALUES(1,10); INSERT INTO t VALUES(20,20);";
        db.Execute(sql); native.Execute(sql);
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM t ORDER BY id").Rows, db.Query("SELECT * FROM t ORDER BY id"));
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM audit ORDER BY rowid").Rows, db.Query("SELECT * FROM audit ORDER BY rowid"));
    }
}
