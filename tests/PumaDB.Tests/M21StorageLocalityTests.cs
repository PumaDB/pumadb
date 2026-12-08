using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M21StorageLocalityTests
{
    [TestCase(512, 8), TestCase(512, 1), TestCase(4096, 1), TestCase(65536, 1)]
    public void PayloadBookmarksSurviveDensePagesEvictionSplitsAndRollback(int pageSize, int cachePages)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = pageSize, CachePages = cachePages, UndoMemoryBytes = 0 });
        var tree = new BtreeDatabase(pager);
        uint root = tree.CreateTable();
        byte[] original = RecordCodec.Encode([SqlValue.FromBlob(new byte[37])]);
        for (int i = 1; i <= 300; i++) tree.UpsertTable(root, i, original);
        pager.Commit();
        var payload = tree.OpenTablePayload(root, 199);
        byte[] actual = new byte[original.Length];
        // An active public lease consumes one slot of the hard cache budget.
        using var held = cachePages > 1 ? pager.ReadPage(root) : null;
        byte[]? heldBytes = held?.Span.ToArray();
        pager.Savepoint("edit");
        for (int i = 301; i <= 600; i++) tree.UpsertTable(root, i, original);
        // Both a structural mutation and reads through a small cache
        // invalidate physical locations without invalidating the row bookmark.
        for (int i = 1; i <= 600; i += 17) Assert.That(tree.SeekTable(root, i), Is.Not.Null);
        payload.Read(0, actual);
        Assert.That(actual, Is.EqualTo(original));
        payload.Write(original.Length - 3, [4, 5, 6]);
        payload.Read(0, actual);
        Assert.That(actual[^3..], Is.EqualTo(new byte[] { 4, 5, 6 }));
        if (held is not null) Assert.That(held.Span.ToArray(), Is.EqualTo(heldBytes));
        pager.RollbackTo("edit");
        payload.Read(0, actual);
        Assert.That(actual, Is.EqualTo(original));
        pager.ReleaseSavepoint("edit");
        Assert.That(tree.IntegrityCheck([root]), Is.Empty);
    }

    [TestCase("fragments"), TestCase("order"), TestCase("freeblock")]
    public void PayloadRefreshRetainsFullPageValidationBeforeWriting(string damage)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512 });
        var tree = new BtreeDatabase(pager);
        uint root = tree.CreateTable();
        byte[] record = RecordCodec.Encode([SqlValue.FromBlob(new byte[20])]);
        tree.UpsertTable(root, 1, record);
        tree.UpsertTable(root, 2, record);
        var payload = tree.OpenTablePayload(root, 1);
        byte[] bytes;
        using (var lease = pager.ReadPage(root)) bytes = lease.Span.ToArray();
        int first = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(8));
        if (damage == "fragments") bytes[7] = 61;
        else if (damage == "freeblock") BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(1), (ushort)first);
        else
        {
            bytes.AsSpan(10, 2).CopyTo(bytes.AsSpan(8));
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(10), (ushort)first);
        }
        pager.WritePage(root, bytes);
        Assert.That(Assert.Throws<EngineException>(() => payload.Write(record.Length - 1, [99]))!.Code, Is.EqualTo(ResultCode.Corrupt));
        using var unchanged = pager.ReadPage(root);
        Assert.That(unchanged.Span.ToArray(), Is.EqualTo(bytes));
    }
}
