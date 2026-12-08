using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class M19SynchronizationTests
{
    [TestCase("on", "main"), TestCase("yes", "main"), TestCase("true", "main")]
    [TestCase("ON", "aux"), TestCase("YES", "aux"), TestCase("TRUE", "aux")]
    public void BooleanSynchronousAliasesSelectNormalForOnlyTheNamedSchema(string value, string schema)
    {
        using var native = new NativeDatabase();
        using var db = Database.Open("/sync", new() { Vfs = new MemoryVfs() });
        const string setup = "ATTACH ':memory:' AS aux; PRAGMA main.synchronous=FULL; PRAGMA aux.synchronous=FULL";
        native.Execute(setup);
        db.Execute(setup);
        string sql = $"PRAGMA {schema}.synchronous={value}";
        native.Execute(sql);
        db.Execute(sql);
        ComparePolicies();
        db.Execute("BEGIN");
        Assert.That(db.TryExecute($"PRAGMA {schema}.synchronous={value}"), Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError?.Message, Is.EqualTo("Safety level may not be changed inside a transaction"));
        db.Execute("ROLLBACK");
        foreach (string unsupported in new[] { "OFF", "false", "0", "EXTRA", "3" })
            Assert.That(db.TryExecute($"PRAGMA {schema}.synchronous={unsupported}"), Is.EqualTo(ResultCode.Error));
        ComparePolicies();

        void ComparePolicies()
        {
            foreach (string name in new[] { "main", "aux" })
                BuiltinFunctionTests.AssertRows(native.Query($"PRAGMA {name}.synchronous").Rows,
                    db.Query($"PRAGMA {name}.synchronous"));
        }
    }

    [TestCase(Durability.Normal, false), TestCase(Durability.Full, false)]
    [TestCase(Durability.Normal, true), TestCase(Durability.Full, true)]
    public void LargeCheckpointWritesAscendingPagesAndPreservesLatestFramesAndPinnedReaders(Durability durability, bool observe)
    {
        var fs = new MemoryVfs();
        var options = new PagerOptions
        {
            PageSize = 1024, Durability = durability, AutoCheckpointPages = 0,
            CheckpointOnClose = false, CachePages = 1,
            Observer = observe ? static _ => { } : null
        };
        using var writer = PagePager.Open("/order", options, fs);
        for (uint page = 2; page <= 180; page++) Put(page, 1);
        writer.Commit();
        AssertAscending(CheckpointMode.Truncate);
        for (uint page = 2; page <= 180; page++) Put(page, 2);
        writer.Commit();
        using var reader = PagePager.Open("/order", options, fs);
        Assert.That(Get(reader, 8), Is.EqualTo(2));
        // Descending, duplicate and noncontiguous frames must still select
        // each latest page once without overwriting a pinned older snapshot.
        for (int page = 179; page >= 2; page -= 3) Put((uint)page, 3);
        writer.Commit();
        var partial = AssertAscending(CheckpointMode.Passive);
        Assert.That(partial.CheckpointedFrames, Is.LessThan(partial.LogFrames));
        for (uint page = 2; page <= 180; page++) Assert.That(Get(reader, page), Is.EqualTo(2));
        reader.Rollback();
        AssertAscending(CheckpointMode.Truncate);
        for (uint page = 2; page <= 180; page++)
            Assert.That(Get(reader, page), Is.EqualTo(page % 3 == 2 ? 3 : 2));
        reader.Rollback();

        void Put(uint page, int version)
        {
            byte[] bytes = new byte[1024];
            BinaryPrimitives.WriteInt32BigEndian(bytes, version);
            writer.WritePage(page, bytes);
        }

        CheckpointResult AssertAscending(CheckpointMode mode)
        {
            fs.ClearOperations();
            var result = writer.Checkpoint(mode);
            var writes = fs.Operations.Where(o => o.Kind == VfsOperationKind.Write && o.Path == Path.GetFullPath("/order")).ToArray();
            Assert.That(writes.Length, Is.GreaterThan(32));
            Assert.That(writes.Select(o => o.Offset), Is.Ordered.Ascending.And.Unique);
            Assert.That(writes.All(o => o.Length == 1024), Is.True, "Preserve every page fault/observer boundary.");
            return result;
        }

        static int Get(PagePager pager, uint page)
        {
            using var lease = pager.ReadPage(page);
            return BinaryPrimitives.ReadInt32BigEndian(lease.Span);
        }
    }
}
