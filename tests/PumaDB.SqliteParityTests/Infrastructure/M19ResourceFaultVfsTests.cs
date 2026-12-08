using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Extensions;
using PumaDB.Platform;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, Category("ParityHarness"), Category("SqliteFast")]
internal sealed class M19ResourceFaultVfsTests
{
    [Test]
    public void ExpressionTokenizerRetainsActiveFaultPointsAndRestoresTheBuiltinPath()
    {
        using var database = Database.Open(":memory:");
        var faults = new TclWorker.FtsFaultPoints();
        var inner = database.CreateFtsTokenizer("simple", [], fts5: false);
        using var tokenizer = new TclWorker.FaultTokenizer(inner, faults);
        Assert.That(tokenizer.ExpressionTokenizer, Is.SameAs(inner));
        var config = new FtsConfig(false, ["tokenize=simple"], expressionFixture: true) { Columns = ["col1"] };
        string deep = string.Join(' ', Enumerable.Repeat("a", 200_000));
        Assert.That(Assert.Throws<EngineException>(() =>
            FtsQuery.TestBasicExpression(deep, config, tokenizer.ExpressionTokenizer))!.Message,
            Is.EqualTo("Expression nested too deep"));
        Assert.That(faults.Visited, Is.Zero);

        foreach (bool persistent in new[] { false, true })
        {
            faults.Start("memory", 2, persistent);
            Assert.That(tokenizer.ExpressionTokenizer, Is.SameAs(tokenizer));
            Assert.That(Assert.Throws<EngineException>(() =>
                FtsQuery.TestBasicExpression("one two", config, tokenizer.ExpressionTokenizer))!.Code,
                Is.EqualTo(ResultCode.NoMemory));
            Assert.That(faults.Visited, Is.EqualTo(2));
            Assert.That(faults.Hits, Is.EqualTo(1));
            faults.Stop();
            Assert.That(tokenizer.ExpressionTokenizer, Is.SameAs(inner));
            Assert.That(FtsQuery.TestBasicExpression("one", config, tokenizer.ExpressionTokenizer),
                Is.EqualTo("PHRASE 1 0 one"));
            Assert.That(faults.Visited, Is.EqualTo(2));
        }
    }

    [Test]
    public void SharedMemoryFaultPreservesItsNativeErrorAndDoesNotFailOrdinaryFileLocks()
    {
        var vfs = new TclWorker.FtsFaultVfs(new MemoryVfs());
        using var ordinary = vfs.Open("/test.db");
        using var shared = vfs.Open("/test.db-shm");
        vfs.Faults.Start("shm", 1, false, 12);
        Assert.That(ordinary.TryLock(0, 1, true), Is.True);
        Assert.That(vfs.Faults.Visited, Is.Zero);
        var failure = Assert.Throws<VfsException>(() => shared.TryLock(120, 1, true))!;
        Assert.That(failure.ResultCode, Is.EqualTo(10));
        Assert.That(failure.NativeError, Is.EqualTo(12));
        Assert.That(shared.TryLock(120, 1, true), Is.True);
        Assert.That(vfs.Faults.Hits, Is.EqualTo(1));
        vfs.Faults.Stop();
        vfs.Faults.Start("shm", 1, false);
        Assert.That(Assert.Throws<VfsException>(() => shared.TryLock(121, 1, true))!.NativeError, Is.Zero);
        vfs.Faults.Stop();
    }

    [TestCase("temp-read"), TestCase("temp-write")]
    public void PrivateUndoFilesAreActualTemporaryResources(string family)
    {
        var vfs = new TclWorker.FtsFaultVfs(new MemoryVfs());
        using var ordinary = vfs.Open("test-puma-undo-user-data");
        using var undo = vfs.Open("test.db-puma-undo-0123456789abcdef0123456789abcdef");
        ordinary.Write(0, [1]); undo.Write(0, [2]);
        vfs.Faults.Start(family, 1, false);
        ordinary.Read(0, new byte[1]); ordinary.Write(0, [3]);
        Assert.That(vfs.Faults.Visited, Is.Zero);
        Assert.That(Assert.Throws<VfsException>(() =>
        {
            if (family == "temp-read") undo.Read(0, new byte[1]);
            else undo.Write(0, [4]);
        })!.ResultCode, Is.EqualTo(10));
        Assert.That(vfs.Faults.Visited, Is.EqualTo(1));
        Assert.That(vfs.Faults.Hits, Is.EqualTo(1));
        vfs.Faults.Stop();
    }

    [TestCase("temp-read", false), TestCase("temp-read", true)]
    [TestCase("temp-write", false), TestCase("temp-write", true)]
    public void TemporaryFaultsCountOnlyActualSelectedOperations(string family, bool persistent)
    {
        var vfs = new TclWorker.FtsFaultVfs(new MemoryVfs());
        using (var main = vfs.Open("pumadb-temp-directory/test.db"))
        using (var temporary = vfs.Open("pumadb-temp-0123456789abcdef0123456789abcdef"))
        using (var sorter = vfs.Open("pumadb-sort-0123456789abcdef0123456789abcdef"))
        {
            main.Write(0, [1]); temporary.Write(0, [2]); sorter.Write(0, [3]);
            vfs.Faults.Start(family, 2, persistent);
            for (int i = 0; i < 4; i++)
            {
                main.Read(0, new byte[1]); main.Write(0, [1]);
                if (family == "temp-read") temporary.Write(0, [2]);
                else temporary.Read(0, new byte[1]);
            }
            Assert.That(vfs.Faults.Visited, Is.Zero, "A directory name or the other operation cannot consume a position");
            Access(temporary);
            Assert.That(Assert.Throws<VfsException>(() => Access(sorter))!.ResultCode, Is.EqualTo(10));
            if (persistent) Assert.Throws<VfsException>(() => Access(temporary));
            else Access(temporary);
            Assert.That(vfs.Faults.Visited, Is.EqualTo(3));
            Assert.That(vfs.Faults.Hits, Is.EqualTo(persistent ? 2 : 1));
            vfs.Faults.Stop();
            Access(sorter);
            Assert.That(vfs.Faults.Visited, Is.EqualTo(3));
        }
        Assert.That(vfs.OpenFiles, Is.Zero);

        void Access(IVfsFile file)
        {
            if (family == "temp-read") file.Read(0, new byte[1]);
            else file.WriteGathered(0, [4], [5]);
        }
    }

    [Test]
    public void OpenIoFailuresOwnNoFileAndPreserveTheirIoResult()
    {
        var vfs = new TclWorker.FtsFaultVfs(new MemoryVfs());
        vfs.Faults.Start("open-io", 1, false);
        Assert.That(Assert.Throws<VfsException>(() => vfs.Open("test.db"))!.ResultCode, Is.EqualTo(10));
        Assert.That(vfs.OpenFiles, Is.Zero);
        using (var file = vfs.Open("test.db")) Assert.That(vfs.OpenFiles, Is.EqualTo(1));
        Assert.That(vfs.Faults.Hits, Is.EqualTo(1));
        Assert.That(vfs.Faults.Visited, Is.EqualTo(2));
        Assert.That(vfs.OpenFiles, Is.Zero);
    }

    [Test]
    public void TemporaryClassificationDoesNotRemoveGeneralMemoryAndIoFaults()
    {
        var vfs = new TclWorker.FtsFaultVfs(new MemoryVfs());
        using var file = vfs.Open("pumadb-temp-0123456789abcdef0123456789abcdef");
        file.Write(0, [1]);
        vfs.Faults.Start("memory", 1, false);
        Assert.That(Assert.Throws<EngineException>(() => file.Read(0, new byte[1]))!.Code, Is.EqualTo(ResultCode.NoMemory));
        vfs.Faults.Stop();
        vfs.Faults.Start("io", 1, false);
        Assert.That(Assert.Throws<VfsException>(() => file.Read(0, new byte[1]))!.ResultCode, Is.EqualTo(10));
        Assert.That(vfs.Faults.Hits, Is.EqualTo(1));
        Assert.That(vfs.Faults.Visited, Is.EqualTo(1));
        vfs.Faults.Stop();
    }
}
