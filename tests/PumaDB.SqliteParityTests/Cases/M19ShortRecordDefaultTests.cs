extern alias Native;

using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ShortRecordDefaultTests
{
    [Test]
    public void MissingStoredFieldsUseColumnAffinityBeforeIndexesGeneratedValuesAndTriggers(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values(false, true)] bool withoutRowid,
        [Values(false, true)] bool strict)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            string options = (withoutRowid, strict) switch
            {
                (true, true) => " WITHOUT ROWID, STRICT", (true, false) => " WITHOUT ROWID",
                (false, true) => " STRICT", _ => ""
            };
            Both("CREATE TABLE t(id INTEGER PRIMARY KEY,a INT)" + options + ";INSERT INTO t VALUES(1,1),(2,2),(3,3)");
            using var held = db.Prepare("SELECT * FROM t ORDER BY id").Statement!;
            Compare.Rows(Query(native, "SELECT * FROM t ORDER BY id"), Read(held), "ordered");
            Assert.That(held.Reset(), Is.EqualTo(ResultCode.Ok));
            Both("ALTER TABLE t ADD n INTEGER DEFAULT '123';ALTER TABLE t ADD v TEXT DEFAULT 5;" +
                "ALTER TABLE t ADD r REAL DEFAULT '123';ALTER TABLE t ADD b BLOB DEFAULT X'ABCD';" +
                "ALTER TABLE t ADD z ANY DEFAULT '00123';" +
                "ALTER TABLE t ADD g TEXT AS(typeof(n)||':'||typeof(v)||':'||typeof(z))");
            string sql = "SELECT id,n,typeof(n),v,typeof(v),r,typeof(r),hex(b),z,typeof(z),g FROM t ORDER BY id";
            Check(sql);
            var row = db.Query(sql)[0];
            Assert.That(row[2].GetText(), Is.EqualTo("integer"));
            Assert.That(row[4].GetText(), Is.EqualTo("text"));
            Assert.That(row[6].GetText(), Is.EqualTo("real"));
            Assert.That(row[9].GetText(), Is.EqualTo(strict ? "text" : "integer"));
            Compare.Rows(Query(native, "SELECT * FROM t ORDER BY id"), Read(held), "ordered", "Reprepared wildcard retains newly added defaults");
            Assert.That(held.Reset(), Is.EqualTo(ResultCode.Ok));

            Both("CREATE INDEX ix ON t(n,v,z);CREATE TABLE log(op TEXT,n INT,nt TEXT,v TEXT,vt TEXT,z ANY,zt TEXT);" +
                "CREATE TRIGGER u BEFORE UPDATE ON t BEGIN INSERT INTO log VALUES('u',old.n,typeof(old.n),old.v,typeof(old.v),old.z,typeof(old.z));END;" +
                "CREATE TRIGGER d BEFORE DELETE ON t BEGIN INSERT INTO log VALUES('d',old.n,typeof(old.n),old.v,typeof(old.v),old.z,typeof(old.z));END");
            Check("SELECT n,typeof(n),v,typeof(v),z,typeof(z) FROM t INDEXED BY ix WHERE n=123 AND v='5' ORDER BY id");
            Check("SELECT g,n,typeof(n),v,typeof(v) FROM t WHERE id=2");
            Both("SAVEPOINT defaults;UPDATE t SET a=9 WHERE id=1;DELETE FROM t WHERE id=2");
            Check("SELECT * FROM log ORDER BY rowid");
            Check(sql);
            Check("PRAGMA integrity_check");
            Both("ROLLBACK TO defaults;RELEASE defaults");
            Check(sql);
            Check("SELECT * FROM log ORDER BY rowid");
            Check("PRAGMA integrity_check");
            Check("SELECT changes(),total_changes(),last_insert_rowid()");

            void Both(string text) { Execute(native, text); db.Execute(text); }
            void Check(string text) => Compare.Rows(Query(native, text), db.Query(text).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered", text);
        });
    }
}
