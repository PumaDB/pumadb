using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class PrimitiveTests
{
    [Test]
    public void PinnedResultCodesAndLimits()
    {
        Assert.That((int)ResultCode.BusySnapshot, Is.EqualTo(517));
        Assert.That((int)ResultCode.IoErrorShortRead, Is.EqualTo(522));
        Assert.That((int)ResultCode.ConstraintDatatype, Is.EqualTo(3091));
        Assert.That(new EngineException(ResultCode.ReadOnlyRecovery, "x").PrimaryCode, Is.EqualTo(ResultCode.ReadOnly));
        EngineLimits limits = new();
        Assert.That(limits[LimitCategory.Schema], Is.EqualTo(10_000_000));
        Assert.That(limits[LimitCategory.TriggerSteps], Is.EqualTo(65_000));
        Assert.That(limits.Set(LimitCategory.Length, 1), Is.EqualTo(1_000_000_000));
        Assert.That(limits[LimitCategory.Length], Is.EqualTo(30));
        Assert.That(limits.Set(LimitCategory.Column, int.MaxValue), Is.EqualTo(2000));
        Assert.That(limits[LimitCategory.Column], Is.EqualTo(2000));
        Assert.That(limits.Set(LimitCategory.Schema, -1), Is.EqualTo(10_000_000));
        Assert.That(DatabaseConstants.IsPageSize(65536), Is.True);
        Assert.That(DatabaseConstants.IsPageSize(1023), Is.False);
    }

    [TestCase(0UL, "00")]
    [TestCase(127UL, "7F")]
    [TestCase(128UL, "8100")]
    [TestCase(16383UL, "FF7F")]
    [TestCase(16384UL, "818000")]
    [TestCase(0x00ffffffffffffffUL, "FFFFFFFFFFFFFF7F")]
    [TestCase(0x0100000000000000UL, "80C080808080808000")]
    [TestCase(ulong.MaxValue, "FFFFFFFFFFFFFFFFFF")]
    public void VarintBoundaryFixtures(ulong value, string expected)
    {
        Span<byte> bytes = stackalloc byte[9];
        int used = SqliteVarint.Write(bytes, value);
        Assert.That(Convert.ToHexString(bytes[..used]), Is.EqualTo(expected));
        Assert.That(SqliteVarint.Read(bytes[..used], out int consumed), Is.EqualTo(value));
        Assert.That(consumed, Is.EqualTo(used));
        for (int i = 0; i < used; i++) Assert.That(SqliteVarint.TryRead(bytes[..i], out _, out _), Is.False);
    }

    [Test]
    public void VarintsRoundTripSignedAndUnsignedRandomBitsWithoutAllocating()
    {
        Random random = new(540);
        Span<byte> source = stackalloc byte[8], encoded = stackalloc byte[9];
        for (int i = 0; i < 20000; i++)
        {
            random.NextBytes(source);
            ulong value = BinaryPrimitives.ReadUInt64LittleEndian(source);
            int length = SqliteVarint.Write(encoded, value);
            Assert.That(SqliteVarint.Read(encoded[..length], out int used), Is.EqualTo(value));
            Assert.That(used, Is.EqualTo(length));
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        ulong sum = 0;
        for (ulong i = 0; i < 10000; i++)
        {
            int n = SqliteVarint.Write(encoded, i * 2000000003UL);
            sum ^= SqliteVarint.Read(encoded[..n], out _);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(allocated, Is.Zero, $"Codec allocated {allocated} bytes; checksum {sum}.");
    }

    [Test]
    public void SignedEndianWidthsAndOverflow()
    {
        Span<byte> buffer = stackalloc byte[8];
        foreach (int width in new[] { 1, 2, 3, 4, 6, 8 })
        {
            long minimum = width == 8 ? long.MinValue : -(1L << (width * 8 - 1));
            long maximum = width == 8 ? long.MaxValue : (1L << (width * 8 - 1)) - 1;
            foreach (long value in new[] { minimum, -1, 0, 1, maximum })
            {
                BinaryCodec.WriteSigned(buffer, value, width);
                Assert.That(BinaryCodec.ReadSigned(buffer, width), Is.EqualTo(value));
            }
        }
        Assert.That(IntegerArithmetic.TryAdd(long.MaxValue, 1, out _), Is.False);
        Assert.That(IntegerArithmetic.TrySubtract(long.MinValue, 1, out _), Is.False);
        Assert.That(IntegerArithmetic.TryMultiply(long.MinValue, -1, out _), Is.False);
        Assert.That(IntegerArithmetic.TryMultiply(-10000, 10000, out long product), Is.True);
        Assert.That(product, Is.EqualTo(-100000000));
        Assert.That(IntegerArithmetic.RealToInteger(double.PositiveInfinity), Is.EqualTo(long.MaxValue));
        Assert.That(SqlValue.FromReal(double.NaN).Type, Is.EqualTo(StorageClass.Null));
        Assert.That(SqlValue.Add(SqlValue.FromInteger(long.MaxValue), SqlValue.FromInteger(1)).Type, Is.EqualTo(StorageClass.Real));
    }

    [Test]
    public void WalChecksumsHonorEndianAndIncrementalState()
    {
        byte[] data = new byte[32];
        for (int i = 0; i < 8; i++) BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(i * 4), (uint)(i + 1));
        Assert.That(WalChecksum.Update(data.AsSpan(0, 8), true), Is.EqualTo((1u, 3u)));
        var first = WalChecksum.Update(data.AsSpan(0, 16), true);
        Assert.That(WalChecksum.Update(data.AsSpan(16), true, first.S1, first.S2), Is.EqualTo(WalChecksum.Update(data, true)));
        Assert.That(WalChecksum.Update(data.AsSpan(0, 8), false), Is.EqualTo((0x01000000u, 0x03000000u)));
        Assert.Throws<ArgumentException>(() => WalChecksum.Update(data.AsSpan(0, 7), true));
    }
}
