extern alias Native;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19")]
internal sealed class M19SortStorageTests
{
    private static readonly Lazy<JsonElement> Source = new(() =>
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        return ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19SortStorageTests.cs", StringComparison.Ordinal)).Clone();
    });
    private static readonly Lazy<JsonElement[]> Original = new(() =>
    {
        string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/sort5.test"));
        Assert.That(Hash(original), Is.EqualTo(Source.Value.GetProperty("sourceSha256").GetString()));
        return M19TclAdapterTests.Run(original, "native", sourceFileName: "sort5.test", timeoutSeconds: 120)
            .Where(e => e.GetProperty("kind").GetString() == "assertion-end").ToArray();
    });
    private readonly HashSet<Durability> _completed = [];
    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (var item in Source.Value.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }
    [TestCaseSource(nameof(Cases))]
    public void OriginalSortWorkloadRetainsRealSpillAndCompleteRows(JsonElement item, Durability mode)
    {
        Assert.That(Original.Value, Has.Length.EqualTo(15));
        var assertion = Original.Value.Single(e => e.GetProperty("id").GetString() == item.GetProperty("id").GetString());
        Assert.That(assertion.GetProperty("status").GetString(), Is.EqualTo("passed"));
        using var detail = JsonDocument.Parse(assertion.GetProperty("detail").GetString()!);
        Assert.That(Hash(detail.RootElement.GetProperty("command").GetString()!), Is.EqualTo(item.GetProperty("commandSha256").GetString()));
        Assert.That(detail.RootElement.GetProperty("expected").GetString(), Is.EqualTo(item.GetProperty("originalExpected").GetString()));
        if (_completed.Contains(mode)) return;
        RunWork(mode);
        _completed.Add(mode);
    }
    private static void RunWork(Durability mode)
    {
        WithFixture(mode, 1024, 10 * 1024, (db, native, vfs) =>
        {
            // The old version-1 ABI cannot provide WAL shared memory. Retain
            // its no-database-mapping behavior with the supported VFS contract.
            Both("PRAGMA mmap_size=0;PRAGMA cache_size=10;CREATE TABLE t1(a,b);BEGIN");
            using var insert = db.Prepare("INSERT INTO t1 VALUES(?1,randomblob(2000))").Statement!;
            using var command = native.CreateCommand(); command.CommandText = "INSERT INTO t1 VALUES($i,randomblob(2000))";
            var parameter = command.Parameters.AddWithValue("$i", 0);
            for (int i = 0; i < 2000; i++)
            {
                parameter.Value=i; command.ExecuteNonQuery();
                insert.Bind(1, i); Assert.That(insert.Step(), Is.EqualTo(ResultCode.Done)); insert.Reset();
            }
            Both("COMMIT;CREATE INDEX i1 ON t1(b)");
            Compare.Rows(Query(native,"SELECT a,length(b) FROM t1 ORDER BY a"), M19DeleteLegacyTests.All(db,"SELECT a,length(b) FROM t1 ORDER BY a"),"ordered");
            Compare.Rows(Query(native,"SELECT a FROM t1 WHERE b=(SELECT b FROM t1 WHERE a=777)"), M19DeleteLegacyTests.All(db,"SELECT a FROM t1 WHERE b=(SELECT b FROM t1 WHERE a=777)"),"ordered");
            Assert.That(vfs.ReadOnlyMappings, Is.Zero);
            CheckIntegrity(db,native);
            void Both(string sql) {Execute(native,sql);db.Execute(sql);}
        });
        foreach (var (page,cache,spill) in new[] {(4096,1000,false),(1024,1000,true),(4096,-1000,true),(1024,-1000,true),(4096,-9000,false),(1024,-9000,false)})
        {
            long budget=Math.Max(250L*page,cache>0?(long)cache*page:-(long)cache*1024);
            WithFixture(mode,page,budget,(db,native,vfs)=>
            {
                // WAL geometry is selected before opening its first transaction;
                // a fresh identical empty table preserves each original fixture.
                string setup=$"CREATE TABLE t1(x);PRAGMA temp_store=1;PRAGMA page_size={page};VACUUM;PRAGMA cache_size={cache}";
                Execute(native,setup);db.Execute(setup);
                Compare.Rows(Query(native,"PRAGMA page_size"),M19DeleteLegacyTests.All(db,"PRAGMA page_size"),"ordered");
                var nativeRandom=new Random(42);var managedRandom=new Random(42);
                native.CreateFunction("randomblob",(long size)=>{var b=new byte[checked((int)size)];nativeRandom.NextBytes(b);return b;});
                using var random=db.RegisterScalar("randomblob",1,(context,args)=>
                {var b=new byte[checked((int)args[0].ToInteger())];managedRandom.NextBytes(b);context.SetResult(SqlValue.FromBlob(b));});
                const string sql="WITH x(i,j) AS (SELECT 1,randomblob(100) UNION ALL SELECT i+1,randomblob(100) FROM x WHERE i<10000) SELECT * FROM x ORDER BY j";
                var expected=Query(native,sql);Assert.That(expected,Has.Length.EqualTo(10000));
                vfs.TemporaryBytes=0;
                using var statement=db.Prepare(sql).Statement!;
                var actual=new List<Cell[]>();ResultCode result;
                while((result=statement.Step())==ResultCode.Row)
                    actual.Add([Cell.From(statement.GetInt64(0)),Cell.From(statement.GetBlob(1).ToArray())]);
                Assert.That(result,Is.EqualTo(ResultCode.Done));
                Compare.Rows(expected,actual.ToArray(),"ordered");
                Assert.That(vfs.TemporaryBytes>0,Is.EqualTo(spill),$"Actual temporary writes: page={page},cache={cache},budget={budget}");
                Assert.That(statement.GetStatus(StatementStatus.SpillBytes)>0,Is.EqualTo(spill));
                CheckIntegrity(db,native);
            });
        }
    }
    private static void CheckIntegrity(Database db,NativeConnection native) =>
        Compare.Rows(Query(native,"PRAGMA integrity_check"),M19DeleteLegacyTests.All(db,"PRAGMA integrity_check"),"ordered");
    private static void WithFixture(Durability mode,int page,long budget,Action<Database,NativeConnection,ObservedVfs> work)
    {
        string root=Path.Combine(Oracle.Root,"artifacts/m19-implementation/sort-storage",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        try
        {
            string path=Path.Combine(root,"managed.db");var vfs=new ObservedVfs(path);
            using var native=new NativeConnection($"Data Source={Path.Combine(root,"native.db")};Pooling=False");native.Open();
            Execute(native,$"PRAGMA page_size={page};PRAGMA journal_mode=WAL;PRAGMA synchronous={mode.ToString().ToUpperInvariant()}");
            using var db=Database.Open(path,new DatabaseOptions{Vfs=vfs,QueryMemoryBytes=budget,
                Storage=new DatabaseOptions().Storage with{PageSize=page,Durability=mode,DatabaseMmapBytes=0}});
            work(db,native,vfs);
        }
        finally {Directory.Delete(root,true);}
    }
    private sealed class ObservedVfs(string database):IVfs
    {
        internal long TemporaryBytes,ReadOnlyMappings;
        public VfsCapabilities Capabilities=>PlatformVfs.Default.Capabilities&~VfsCapabilities.MemoryMapping;
        public DateTimeOffset UtcNow=>PlatformVfs.Default.UtcNow;
        public IVfsFile Open(string path,bool readOnly=false,bool create=true)
        {
            string full=Path.GetFullPath(path);
            bool temporary=full!=database&&full!=database+"-wal"&&full!=database+"-shm";
            return new File(this,PlatformVfs.Default.Open(path,readOnly,create),temporary);
        }
        public bool Exists(string path)=>PlatformVfs.Default.Exists(path);
        public void Delete(string path)=>PlatformVfs.Default.Delete(path);
        public void SyncDirectory(string path)=>PlatformVfs.Default.SyncDirectory(path);
        public void FillRandom(Span<byte> bytes)=>PlatformVfs.Default.FillRandom(bytes);
        private sealed class File(ObservedVfs owner,IVfsFile inner,bool temporary):IVfsFile
        {
            public string Path=>inner.Path;public bool HasMoved=>inner.HasMoved;public long Length=>inner.Length;
            public int Read(long offset,Span<byte> value)=>inner.Read(offset,value);
            public void Write(long offset,ReadOnlySpan<byte> value){inner.Write(offset,value);if(temporary)Interlocked.Add(ref owner.TemporaryBytes,value.Length);}
            public void WriteGathered(long offset,ReadOnlySpan<byte> a,ReadOnlySpan<byte> b){inner.WriteGathered(offset,a,b);if(temporary)Interlocked.Add(ref owner.TemporaryBytes,a.Length+b.Length);}
            public void Truncate(long length)=>inner.Truncate(length);public void ResetSharedMemory()=>inner.ResetSharedMemory();
            public void Sync(bool fullSync=false)=>inner.Sync(fullSync);
            public bool TryLock(long offset,long length,bool exclusive)=>inner.TryLock(offset,length,exclusive);
            public bool TryLockDatabaseShared()=>inner.TryLockDatabaseShared();
            public VfsLockKind QueryLock(long offset,long length)=>inner.QueryLock(offset,length);
            public void Unlock(long offset,long length)=>inner.Unlock(offset,length);
            public IVfsMapping Map(long offset,int length,bool writable){if(!writable)Interlocked.Increment(ref owner.ReadOnlyMappings);return inner.Map(offset,length,writable);}
            public void Dispose()=>inner.Dispose();
        }
    }
    private static string Hash(string text)=>Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}
