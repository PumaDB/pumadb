using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class M17Fts4TransferTests
{
    [TestCase("ASC")][TestCase("DESC")]
    public void UniqueSourceDoclistsKeepSignedRowsPositionsAndDeletionFiltering(string order)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-m17-transfer-"+Guid.NewGuid()+".db");
        try
        {
            using(var native=new NativeDatabase(path))
            {
                native.Execute($"PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts4(a,b,order={order},prefix='2,3');INSERT INTO f(f) VALUES('automerge=0');"+
                    "BEGIN;INSERT INTO f(docid,a,b) VALUES(-9223372036854775808,'oldonly shared','alpha'),(-90,'oldonly shared','beta'),(0,'oldonly shared','gamma');COMMIT;"+
                    "BEGIN;INSERT INTO f(docid,a,b) VALUES(1,'newonly shared','alpha'),(10,'newonly shared','beta'),(9223372036854775807,'newonly shared','gamma');COMMIT;"+
                    "BEGIN;UPDATE f SET a='replacement shared',b='beta alpha' WHERE docid=-90;DELETE FROM f WHERE docid=10;COMMIT;"+
                    "INSERT INTO f(docid,a,b) VALUES(100,replace(printf('%.*c',2000,'x'),'x','wide ')||'unique','shared');");
            }
            using var db=Database.Open(path);using var nativeReader=new NativeDatabase(path);
            string[] queries=["SELECT docid FROM f WHERE f MATCH 'shared' ORDER BY docid","SELECT docid FROM f WHERE f MATCH 'oldonly' ORDER BY docid DESC",
                "SELECT docid,offsets(f),snippet(f,'[',']','...',-1,8) FROM f WHERE f MATCH 'ne* OR replacement OR unique' ORDER BY docid"];
            var expected=queries.Select(q=>nativeReader.Query(q).Rows).ToArray();
            foreach(string command in new[]{"merge=1,2","optimize"})
            {
                db.Execute("INSERT INTO f(f) VALUES('"+command+"')");nativeReader.Execute("INSERT INTO f(f) VALUES('integrity-check')");
                for(int i=0;i<queries.Length;i++)
                {
                    var actual=db.Query(queries[i]);
                    BuiltinFunctionTests.AssertRows(expected[i],actual);
                    BuiltinFunctionTests.AssertRows(nativeReader.Query(queries[i]).Rows,actual);
                }
            }
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [TestCase("ASC")][TestCase("DESC")]
    public void UniqueSourceTransferValidatesTheLastPostingBeforePublication(string order)
    {
        using var db=Database.Open(":memory:");
        db.Execute($"CREATE VIRTUAL TABLE f USING fts4(a,order={order});INSERT INTO f(f) VALUES('automerge=0');"+
            "BEGIN;INSERT INTO f(docid,a) VALUES(1,'unique'),(2,'unique'),(3,'unique');COMMIT;"+
            "BEGIN;INSERT INTO f(docid,a) VALUES(4,'other'),(5,'other'),(6,'other');COMMIT;");
        byte[] root=db.Query("SELECT root FROM f_segdir WHERE level=0 AND idx=0")[0][0].Bytes.ToArray();
        Assert.That(root[^1],Is.Zero);root[^1]=0x80;
        db.Execute("UPDATE f_segdir SET root=x'"+Convert.ToHexString(root)+"' WHERE level=0 AND idx=0");
        var before=db.Query("SELECT level,idx,hex(root) FROM f_segdir ORDER BY level,idx");
        Assert.That(db.TryExecute("INSERT INTO f(f) VALUES('optimize')"),Is.EqualTo(ResultCode.CorruptVtab));
        var after=db.Query("SELECT level,idx,hex(root) FROM f_segdir ORDER BY level,idx");
        Assert.That(after.Select(r=>string.Join(',',r.Select(v=>v.GetText()))),Is.EqualTo(before.Select(r=>string.Join(',',r.Select(v=>v.GetText())))));
    }
}
