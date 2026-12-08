extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using System.Diagnostics;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using SQLitePCL;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("M19Reconciliation"), Category("M19slow")]
internal sealed class M19KeyValueWorkloadTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        foreach(var mode in new[]{Durability.Normal,Durability.Full})
        foreach(string order in new[]{"asc","desc","random"})
        foreach(bool blob in new[]{false,true})
        foreach(bool write in new[]{false,true})
            yield return new TestCaseData(mode,order,blob,write).SetName($"M19Kvtest[{mode},{order},blob={blob},write={write}]");
    }

    [TestCaseSource(nameof(Cases))]
    public void FullDefaultPopulationRetainsSqlAndIncrementalBlobIo(Durability mode,string order,bool blob,bool write)
    {
        string original=File.ReadAllText(Path.Combine(Oracle.Root,"vendor/sqlite/source/test/kvtest.c"));
        Assert.That(original,Does.Contain("int nCount = 1000;").And.Contain("int sz = 10000;"));
        string folder=M19HostDatabase.DirectoryFor("kvtest");
        string nativePath=Path.Combine(folder,"native.db"),managedPath=Path.Combine(folder,"puma.db");
        try
        {
            // kvtest init's complete default 1000 x 10000-byte fixture. Copy
            // actual native random bytes so both engines read identical data.
            using(var seed=new NativeConnection("Data Source="+nativePath+";Pooling=False"))
            {
                seed.Open();Execute(seed,"PRAGMA page_size=4096;CREATE TABLE kv(k INTEGER PRIMARY KEY,v BLOB);"+
                    "WITH RECURSIVE c(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<1000) INSERT INTO kv SELECT x,randomblob(10000) FROM c;PRAGMA journal_mode=WAL");
            }
            File.Copy(nativePath,managedPath);
            using var native=new NativeConnection("Data Source="+nativePath+";Pooling=False");native.Open();
            Execute(native,"PRAGMA journal_mode=WAL;PRAGMA synchronous="+(int)mode+";PRAGMA cache_size=-1000;BEGIN");
            using var managed=Database.Open(managedPath,new(){Storage=new(){Durability=mode}});
            managed.Execute("PRAGMA cache_size=-1000;BEGIN");
            long nativeTicks=0,managedTicks=0,totalBytes=0;int key=1;
            uint x=0x333a13cd,y=0xecb2adea;
            byte[] expected=new byte[10000],actual=new byte[10000];
            string sql=write?"UPDATE kv SET v=?2 WHERE k=?1":"SELECT v FROM kv WHERE k=?1";
            using var query=blob?null:managed.Prepare(sql).Statement;
            sqlite3_stmt? reference=null;sqlite3_blob? referenceBlob=null;
            BlobHandle? handle=null;
            try
            {
                if(!blob)Assert.That(raw.sqlite3_prepare_v2(native.Handle,sql,out reference),Is.Zero);
                for(int i=0;i<1000;i++)
                {
                    if(write)for(int j=0;j<expected.Length;j++)expected[j]=unchecked((byte)(i*17+j*31));
                    long start=Stopwatch.GetTimestamp();
                    if(blob)
                    {
                        int code=referenceBlob is null?raw.sqlite3_blob_open(native.Handle,"main","kv","v",key,write?1:0,out referenceBlob):raw.sqlite3_blob_reopen(referenceBlob,key);
                        if(code!=0)throw new InvalidDataException("Native BLOB open/reopen: "+code);
                        code=write?raw.sqlite3_blob_write(referenceBlob,expected,0):raw.sqlite3_blob_read(referenceBlob,expected,0);
                        if(code!=0)throw new InvalidDataException("Native BLOB I/O: "+code);
                    }
                    else
                    {
                        raw.sqlite3_bind_int(reference,1,key);if(write)raw.sqlite3_bind_blob(reference,2,expected);
                        int code=raw.sqlite3_step(reference);
                        if(code!=(write?raw.SQLITE_DONE:raw.SQLITE_ROW))throw new InvalidDataException("Native SQL step: "+code);
                        if(!write)raw.sqlite3_column_blob(reference,0).CopyTo(expected);
                        raw.sqlite3_reset(reference);
                    }
                    nativeTicks+=Stopwatch.GetTimestamp()-start;start=Stopwatch.GetTimestamp();
                    if(blob)
                    {
                        if(handle is null)handle=managed.OpenBlob("kv","v",key,writable:write);else handle.Reopen(key);
                        if(write)handle.Write(0,expected);else handle.Read(0,actual);
                    }
                    else
                    {
                        query!.Bind(1,(long)key);if(write)query.BindBlob(2,expected);
                        var code=query.Step();
                        if(code!=(write?ResultCode.Done:ResultCode.Row))throw new InvalidDataException("Managed SQL step: "+code);
                        if(!write)query.GetBlob(0).CopyTo(actual);query.Reset();
                    }
                    managedTicks+=Stopwatch.GetTimestamp()-start;
                    if(write && blob)handle!.Read(0,actual);
                    if(!write || blob)Assert.That(actual,Is.EqualTo(expected),$"iteration={i}, key={key}");
                    totalBytes+=10000;
                    if(order=="asc"){if(++key>1000)key=1;}
                    else if(order=="desc"){if(--key<=0)key=1000;}
                    else unchecked {x=(x>>1)^((1+~(x&1))&0xd0000001);y=y*1103515245+12345;key=(int)((x^y)%1000)+1;}
                }
            }
            finally{handle?.Dispose();referenceBlob?.Dispose();reference?.Dispose();}
            managed.Execute("COMMIT");Execute(native,"COMMIT");
            Assert.That(totalBytes,Is.EqualTo(10_000_000));
            using(var check=managed.Prepare("SELECT k,hex(v) FROM kv ORDER BY k").Statement!)
                Compare.Rows(Query(native,"SELECT k,hex(v) FROM kv ORDER BY k"),Read(check),"ordered");
            Assert.That(managed.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
            Assert.That(Query(native,"PRAGMA integrity_check")[0][0],Is.EqualTo(Cell.From("ok")));
            TestContext.Out.WriteLine(JsonSerializer.Serialize(new{mode,order,blob,write,operations=1000,totalBytes,nativeTicks,managedTicks,
                diagnosticSlowdown=(double)managedTicks/nativeTicks,
                boundary="Paired operation timing excludes write readback; independent established benchmarks own performance gates."}));
        }
        finally{Directory.Delete(folder,true);}
    }
}
