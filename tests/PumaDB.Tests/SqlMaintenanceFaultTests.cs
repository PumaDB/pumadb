using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable, Category("Fault")]
public sealed class SqlMaintenanceFaultTests
{
    private static DatabaseOptions Options(MemoryVfs vfs, Durability durability, int pageSize=512) => new()
    {
        Vfs = vfs, Storage = new() { PageSize = pageSize, Durability = durability, AutoCheckpointPages = 0,
            CheckpointOnClose = false, CachePages = 2, UndoMemoryBytes = 1024 }
    };

    private static (MemoryVfs Vfs, Database Database) Fixture(string path, Durability durability, bool replacement = false, int pageSize=512)
    {
        var vfs = new MemoryVfs(); var database = Database.Open(path, Options(vfs, durability,pageSize));
        database.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT UNIQUE,b BLOB); CREATE TABLE w(a INT,b TEXT,PRIMARY KEY(b DESC,a)) WITHOUT ROWID; BEGIN");
        using (Statement insert = database.Prepare("INSERT INTO t VALUES(?1,?2,zeroblob(?3))").Statement!)
        {
            for (int i = 1; i <= 14; i++)
            {
                insert.Bind(1, i); insert.BindText(2, (replacement ? "after-" : "before-") + i); insert.Bind(3, replacement ? 600 + i : 250 + i);
                Assert.That(insert.Step(), Is.EqualTo(ResultCode.Done)); insert.Reset();
            }
        }
        database.Execute("INSERT INTO w VALUES(1,'key'),(2,'other'); COMMIT; DELETE FROM t WHERE id%2=0; PRAGMA user_version=" + (replacement ? "2" : "1"));
        Assert.That(database.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
        return (vfs, database);
    }

    private static bool Mutation(VfsOperation operation) => operation.Kind is VfsOperationKind.Write or VfsOperationKind.Sync or VfsOperationKind.Truncate or VfsOperationKind.DirectorySync;
    private static void Inject(MemoryVfs vfs, IReadOnlyList<VfsOperation> trace, int index, bool after)
    {
        VfsOperation point = trace[index]; bool temporary = point.Path.Contains("puma-undo-", StringComparison.Ordinal) || point.Path.Contains("pumadb-temp-", StringComparison.Ordinal);
        int skip = trace.Take(index).Count(o => o.Kind == point.Kind && (temporary || o.Path == point.Path));
        vfs.EnqueueFault(new(point.Kind, Skip: skip, After: after, Path: temporary ? null : point.Path));
    }
    private static void Crash(MemoryVfs vfs, Database database)
    { vfs.ClearFaults(); vfs.Crash(); try { database.Dispose(); } catch (IOException) { } }
    private static void NativeIntegrity(Database database, string path)
    {
        Assert.That(database.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        File.WriteAllBytes(path, database.Serialize());
        using (var native = new NativeDatabase(path))
        {
            Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
            SqlEngineTests.AssertRows(native.Query("SELECT id,v,length(b) FROM t ORDER BY id").Rows, database.Query("SELECT id,v,length(b) FROM t ORDER BY id"));
            SqlEngineTests.AssertRows(native.Query("SELECT a,b FROM w ORDER BY a").Rows, database.Query("SELECT a,b FROM w ORDER BY a"));
        }
        foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix);
    }

    [TestCase(Durability.Normal, 0), TestCase(Durability.Full, 0)]
    [TestCase(Durability.Normal, 16), TestCase(Durability.Full, 16)]
    public void VacuumAndCheckpointRetainLogicalContentAtEveryMutationBoundary(Durability durability, int reserve)
    {
        (MemoryVfs traceFs, Database traceDb) = Fixture("/vacuum", durability); VfsOperation[] trace;
        using (traceDb)
        {
            traceDb.ControlFile(FileControl.ReservedBytes, reserve);
            traceFs.ClearOperations(); traceDb.Execute("VACUUM"); traceDb.Checkpoint(CheckpointMode.Truncate);
            trace = traceFs.Operations.Where(Mutation).ToArray();
        }
        string directory = StorageTests.NewDirectory();
        try
        {
            foreach (bool after in new[] { false, true })
            for (int i = 0; i < trace.Length; i++)
            {
                (MemoryVfs fs, Database database) = Fixture("/vacuum", durability);
                database.ControlFile(FileControl.ReservedBytes, reserve);
                fs.ClearOperations(); Inject(fs, trace, i, after);
                bool faulted = false;
                try { database.Execute("VACUUM"); database.Checkpoint(CheckpointMode.Truncate); }
                catch (Exception e) when (e is EngineException or VfsException) { faulted = true; }
                Assert.That(faulted, Is.True, $"Missed VACUUM fault {i}: {trace[i].Kind}, after={after}");
                Crash(fs, database);
                using Database recovered = Database.Open("/vacuum", Options(fs, durability));
                Assert.That(recovered.Serialize()[20], Is.AnyOf((byte)0, (byte)reserve));
                Assert.That(recovered.Query("PRAGMA user_version")[0][0].Integer, Is.EqualTo(1));
                Assert.That(recovered.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(7));
                Assert.That(recovered.Query("SELECT v FROM t WHERE id=1")[0][0].GetText(), Is.EqualTo("before-1"));
                NativeIntegrity(recovered, Path.Combine(directory, "vacuum.db"));
            }
            TestContext.WriteLine($"{durability}: {trace.Length * 2} VACUUM/checkpoint fault histories with managed/native integrity checks.");
        }
        finally { Directory.Delete(directory, true); }
    }

    [TestCase(Durability.Normal,512), TestCase(Durability.Full,512)]
    [TestCase(Durability.Normal,4096), TestCase(Durability.Full,4096)]
    public void BackupDestinationFaultsPublishAnEntireOldOrNewDatabase(Durability durability,int sourceSize)
    {
        (_, Database source) = Fixture("/source", durability, replacement: true,pageSize:sourceSize); using (source)
        {
            (MemoryVfs traceFs, Database traceDb) = Fixture("/destination", durability); VfsOperation[] trace;
            using (traceDb)
            {
                traceFs.ClearOperations(); source.BackupTo(traceDb); traceDb.Checkpoint(CheckpointMode.Truncate);
                trace = traceFs.Operations.Where(Mutation).ToArray();
            }
            string directory = StorageTests.NewDirectory();
            try
            {
                foreach (bool after in new[] { false, true })
                for (int i = 0; i < trace.Length; i++)
                {
                    (MemoryVfs fs, Database destination) = Fixture("/destination", durability); fs.ClearOperations(); Inject(fs, trace, i, after);
                    bool acknowledged = false, faulted = false;
                    try { source.BackupTo(destination); acknowledged = true; destination.Checkpoint(CheckpointMode.Truncate); }
                    catch (Exception e) when (e is EngineException or VfsException) { faulted = true; }
                    Assert.That(fs.PendingFaultCount, Is.Zero, $"Missed backup injection {i}: {trace[i].Kind} {trace[i].Path}, after={after}");
                    var point = trace[i];
                    bool stagingClose = point.Kind == VfsOperationKind.Truncate && point.Offset == 0 &&
                        Path.GetFileName(point.Path).StartsWith("pumadb-temp-", StringComparison.Ordinal) &&
                        point.Path.EndsWith("-wal", StringComparison.Ordinal) &&
                        !trace.Skip(i + 1).Any(next => next.Path == point.Path);
                    // PagerClose ignores only the final staging WAL cleanup
                    // failure. The injection still occurs, and successful
                    // backup must already have published the complete image.
                    if (stagingClose) Assert.That(acknowledged && !faulted, Is.True);
                    else Assert.That(faulted, Is.True, $"Unreported backup fault {i}: {point.Kind} {point.Path}, after={after}");
                    Crash(fs, destination);
                    using Database recovered = Database.Open("/destination", Options(fs, durability));
                    bool replacement = recovered.Query("PRAGMA user_version")[0][0].Integer == 2;
                    Assert.That(recovered.Query("SELECT id FROM t ORDER BY id").Select(row => row[0].Integer), Is.EqualTo(new long[] { 1, 3, 5, 7, 9, 11, 13 }));
                    Assert.That(recovered.Query("SELECT v,length(b) FROM t WHERE id=1")[0][0].GetText(), Is.EqualTo(replacement ? "after-1" : "before-1"));
                    Assert.That(recovered.Query("SELECT length(b) FROM t WHERE id=1")[0][0].Integer, Is.EqualTo(replacement ? 601 : 251));
                    if (durability == Durability.Full && acknowledged) Assert.That(replacement, Is.True);
                    NativeIntegrity(recovered, Path.Combine(directory, "backup.db"));
                }
                TestContext.WriteLine($"{durability}: {trace.Length * 2} backup/checkpoint fault histories with atomic old/new images and native integrity checks.");
            }
            finally { Directory.Delete(directory, true); }
        }
    }

    [TestCase(Durability.Normal),TestCase(Durability.Full)]
    public void VacuumIntoFaultsKeepSourceUnchangedAndOutputEmptyOrComplete(Durability durability)
    {
        var (traceFs,traceDb)=Fixture("/source",durability);VfsOperation[] trace;
        using(traceDb){traceFs.ClearOperations();traceDb.Execute("VACUUM INTO '/output'");trace=traceFs.Operations.Where(Mutation).ToArray();}
        string directory=StorageTests.NewDirectory();
        try
        {
            foreach(bool after in new[]{false,true})for(int i=0;i<trace.Length;i++)
            {
                var (fs,source)=Fixture("/source",durability);fs.ClearOperations();Inject(fs,trace,i,after);
                bool faulted=false;try{source.Execute("VACUUM INTO '/output'");}catch(Exception e)when(e is EngineException or VfsException){faulted=true;}
                Assert.That(faulted,Is.True,$"Missed VACUUM INTO fault {i}: {trace[i].Kind} {trace[i].Path}, after={after}");
                Crash(fs,source);
                using var recovered=Database.Open("/source",Options(fs,durability));
                Assert.That(recovered.Query("SELECT count(*) FROM t")[0][0].Integer,Is.EqualTo(7));
                Assert.That(recovered.Query("SELECT v FROM t WHERE id=1")[0][0].GetText(),Is.EqualTo("before-1"));
                NativeIntegrity(recovered,Path.Combine(directory,"source.db"));
                if(!fs.Exists("/output"))continue;
                using var output=Database.Open("/output",Options(fs,durability));
                Assert.That(output.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
                if(output.Query("SELECT count(*) FROM sqlite_schema WHERE name='t'")[0][0].Integer!=0)
                {
                    Assert.That(output.Query("SELECT count(*) FROM t")[0][0].Integer,Is.EqualTo(7));
                    NativeIntegrity(output,Path.Combine(directory,"output.db"));
                }
            }
            TestContext.WriteLine($"{durability}: {trace.Length*2} VACUUM INTO failure histories.");
        }
        finally{Directory.Delete(directory,true);}
    }
}
