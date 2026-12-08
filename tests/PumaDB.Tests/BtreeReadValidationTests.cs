using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Api;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class BtreeReadValidationTests
{
    [Test]
    public void CorruptRecordsKeepStorageDetailsAndExposeTheNativeSqlDiagnostic()
    {
        byte[] record=[0x7f,0x01,0x2a];
        Assert.That(Assert.Throws<EngineException>(()=>RecordCodec.Decode(record))!.Message,
            Is.EqualTo("Invalid record header length."));
        string path=Path.Combine(Path.GetTempPath(),"puma-corrupt-record-"+Guid.NewGuid()+".db");
        try
        {
            using(var writer=Database.Open(path))
            {
                writer.Execute("CREATE TABLE t(x);INSERT INTO t VALUES(42)");
                uint root=(uint)writer.Query("SELECT rootpage FROM sqlite_schema WHERE name='t'").Single()[0].Integer;
                writer.Main.Tree.UpsertTable(root,1,record);writer.Main.Pager.Commit();
            }
            using var native=new NativeDatabase(path);using var db=Database.Open(path);
            var expected=native.Query("SELECT x FROM t");
            Assert.That(expected.ExtendedCode,Is.EqualTo((int)ResultCode.Corrupt));
            Assert.That((int)db.TryExecute("SELECT x FROM t"),Is.EqualTo(expected.ExtendedCode));
            Assert.That(db.LastError?.Message,Is.EqualTo(expected.Error));
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [TestCase(0x01000001u),TestCase(0x80000000u),TestCase(0xffffff01u)]
    public void MainDatabaseEncodingIgnoresReservedHighBitsLikeNative(uint encoding)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-header-encoding-"+Guid.NewGuid()+".db");
        try
        {
            using(var native=new NativeDatabase(path))native.Execute("PRAGMA journal_mode=WAL;CREATE TABLE t(x);INSERT INTO t VALUES('café')");
            byte[] bytes=File.ReadAllBytes(path);BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(56),encoding);File.WriteAllBytes(path,bytes);
            using var expected=new NativeDatabase(path);using var db=Database.Open(path);
            BuiltinFunctionTests.AssertRows(expected.Query("SELECT x FROM t").Rows,db.Query("SELECT x FROM t"));
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [TestCase(1), TestCase(3)]
    public void ReadingAnUnusedDamagedFreeblockDoesNotAuthorizeMutation(int cachePages)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512, CachePages = cachePages });
        var tree = new BtreeDatabase(pager);
        uint root = tree.CreateTable();
        byte[] record = RecordCodec.Encode([SqlValue.FromText(new string('a', 40))]);
        for (int i = 1; i <= 3; i++) tree.UpsertTable(root, i, record);
        tree.DeleteTable(root, 2);
        pager.Commit();
        byte[] original;
        using (var page = pager.ReadPage(root)) original = page.Span.ToArray();
        int free = BinaryPrimitives.ReadUInt16BigEndian(original.AsSpan(1));
        Assert.That(free, Is.GreaterThan(0));
        byte[] damaged = (byte[])original.Clone();
        BinaryPrimitives.WriteUInt16BigEndian(damaged.AsSpan(free + 2), ushort.MaxValue);
        pager.WritePage(root, damaged);

        // btreeInitPage leaves free-space accounting for a mutation. An intact
        // payload remains readable, but its cached read proof is insufficient
        // for either a positioned overwrite or an allocating insert.
        Assert.That(tree.SeekTable(root, 1)!.Value.Record, Is.EqualTo(record));
        Assert.That(Assert.Throws<EngineException>(() => tree.UpsertTable(root, 1, record))!.Code,
            Is.EqualTo(ResultCode.Corrupt));
        Assert.That(tree.SeekTable(root, 3)!.Value.Record, Is.EqualTo(record));
        Assert.That(Assert.Throws<EngineException>(() => tree.UpsertTable(root, 4, record))!.Code,
            Is.EqualTo(ResultCode.Corrupt));
        Assert.That(tree.IntegrityCheck([root]), Is.Not.Empty);

        pager.Rollback();
        tree.UpsertTable(root, 4, record);
        Assert.That(tree.SeekTable(root, 4)!.Value.Record, Is.EqualTo(record));
        Assert.That(tree.IntegrityCheck([root]), Is.Empty);
    }

    [Test]
    public void AReadProofDoesNotSurviveCorruptingTheCellPointer()
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512 });
        var tree = new BtreeDatabase(pager);
        uint root = tree.CreateTable();
        byte[] record = RecordCodec.Encode([SqlValue.FromInteger(42)]);
        tree.UpsertTable(root, 1, record);
        pager.Commit();
        Assert.That(tree.SeekTable(root, 1)!.Value.Record, Is.EqualTo(record));
        byte[] bytes;
        using (var page = pager.ReadPage(root)) bytes = page.Span.ToArray();
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(8), 511);
        pager.WritePage(root, bytes);
        Assert.That(Assert.Throws<EngineException>(() => tree.SeekTable(root, 1))!.Code,
            Is.EqualTo(ResultCode.Corrupt));
        pager.Rollback();
        Assert.That(tree.SeekTable(root, 1)!.Value.Record, Is.EqualTo(record));
    }
}
