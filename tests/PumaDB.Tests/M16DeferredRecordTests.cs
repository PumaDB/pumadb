using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M16DeferredRecordTests
{
    [TestCase("UTF-8"),TestCase("UTF-16le"),TestCase("UTF-16be")]
    public void MetadataReadsPreserveStorageClassesEncodingDefaultsAndOwnedResults(string encoding)
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){CachePages=1}});using var native=new NativeDatabase();
        string setup=$"PRAGMA encoding='{encoding}';CREATE TABLE t(id INTEGER PRIMARY KEY,p,s,v REAL);"+
            "INSERT INTO t VALUES(1,zeroblob(14000),'a😀é'||char(0)||'tail',3),(2,x'00ff',NULL,4.5),(3,7,17,NULL),(4,NULL,'text',0.0)";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{"SELECT id,length(p),octet_length(p),typeof(p) FROM t ORDER BY id",
            "SELECT id,length(s),octet_length(s),typeof(s),s FROM t ORDER BY id",
            "SELECT typeof(v),length(v),octet_length(v),v FROM t ORDER BY id",
            "SELECT length(id),typeof(rowid),octet_length(id),p FROM t WHERE id=1"})
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        const string alter="ALTER TABLE t ADD COLUMN extra TEXT DEFAULT 'added'";
        db.Execute(alter);native.Execute(alter);
        const string defaults="SELECT id,length(extra),extra FROM t ORDER BY id";
        SqlEngineTests.AssertRows(native.Query(defaults).Rows,db.Query(defaults));
        using var statement=db.Prepare("SELECT length(p),p FROM t WHERE id=?1").Statement!;
        statement.Bind(1,1);Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));var retained=statement.CopyValue(1);statement.Reset();
        statement.Bind(1,2);Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));statement.Reset();Assert.That(retained.ByteLength,Is.EqualTo(14000));
    }
    [Test]
    public void OverriddenFunctionsAndMalformedTrailingFieldsCannotUseMetadataShortcut()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,p);INSERT INTO t VALUES(1,x'0102')");
        using(var function=db.RegisterScalar("length",1,(context,args)=>context.SetResult(777L)))
            Assert.That(db.Query("SELECT length(p) FROM t")[0][0].Integer,Is.EqualTo(777));
        var fields=new RecordCodec.StoredField[1];
        foreach(byte[] malformed in new byte[][]{[3,0,10],[3,0,12,1],[3,0,14]})
            Assert.Throws<EngineException>(()=>RecordCodec.FieldLocations(malformed,fields,TextEncoding.Utf8));
        Assert.Throws<ArgumentOutOfRangeException>(()=>RecordCodec.FieldLocations([2,0],fields,(TextEncoding)99));
    }
}
