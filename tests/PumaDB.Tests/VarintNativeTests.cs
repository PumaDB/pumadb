using System.Buffers.Binary;
using System.Runtime.InteropServices;
using NUnit.Framework;
using PumaDB.Core;

namespace PumaDB.Tests;

[TestFixture]
public sealed unsafe class VarintNativeTests
{
    private nint _library;
    private delegate* unmanaged<byte*, ulong, int> _put;
    private delegate* unmanaged<byte*, ulong*, int> _get;

    [OneTimeSetUp]
    public void LoadPinnedNativeCodec()
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "vendor/sqlite/upstream.json"))) root = root.Parent;
        Assert.That(root, Is.Not.Null);
        _library = NativeLibrary.Load(Path.Combine(root!.FullName, "artifacts/native/codec", OperatingSystem.IsWindows() ? "sqlite3-codec.dll" : OperatingSystem.IsLinux() ? "libsqlite3-codec.so" : "libsqlite3-codec.dylib"));
        _put = (delegate* unmanaged<byte*, ulong, int>)NativeLibrary.GetExport(_library, "pumadb_put_varint");
        _get = (delegate* unmanaged<byte*, ulong*, int>)NativeLibrary.GetExport(_library, "pumadb_get_varint");
    }

    [OneTimeTearDown]
    public void UnloadNativeCodec() { if (_library != 0) NativeLibrary.Free(_library); }

    [Test]
    public void EveryWidthBoundaryAndRandomValueMatchesNativeInExactAndPaddedSpans()
    {
        List<ulong> values = [0, 1, 126, 127, 128, ulong.MaxValue];
        for (int bit = 1; bit < 64; bit++)
        {
            ulong boundary = 1UL << bit;
            values.Add(boundary - 1); values.Add(boundary); values.Add(boundary + 1);
        }
        Random random = new(0x540);
        Span<byte> randomBytes = stackalloc byte[8];
        for (int i = 0; i < 20_000; i++)
        {
            random.NextBytes(randomBytes);
            values.Add(BinaryPrimitives.ReadUInt64LittleEndian(randomBytes));
        }
        byte[] native = new byte[9], output = new byte[11];
        foreach (ulong value in values)
        {
            int length;
            fixed (byte* p = native) length = _put(p, value);
            Assert.That(SqliteVarint.Length(value), Is.EqualTo(length));
            foreach (int available in new[] { length, 9 })
            {
                output.AsSpan().Fill(0x5a);
                Assert.That(SqliteVarint.Write(output.AsSpan(1, available), value), Is.EqualTo(length));
                Assert.That(output.AsSpan(1, length).SequenceEqual(native.AsSpan(0, length)), Is.True);
                Assert.That(output[0], Is.EqualTo(0x5a));
                Assert.That(output.AsSpan(length + 1).IndexOfAnyExcept((byte)0x5a), Is.EqualTo(-1));
                Assert.That(SqliteVarint.Read(output.AsSpan(1, available), out int consumed), Is.EqualTo(value));
                Assert.That(consumed, Is.EqualTo(length));
                Assert.That(SqliteVarint.TryRead(output.AsSpan(1, available), out ulong parsed, out consumed), Is.True);
                Assert.That(parsed, Is.EqualTo(value));
                Assert.That(consumed, Is.EqualTo(length));
            }
            for (int available = 0; available < length; available++)
            {
                Assert.That(SqliteVarint.TryRead(native.AsSpan(0, available), out ulong parsed, out int consumed), Is.False);
                Assert.That(parsed, Is.Zero);
                Assert.That(consumed, Is.Zero);
            }
        }
    }

    [Test]
    public void NoncanonicalAndRandomBytesMatchNativeWithoutReadingBeyondSpan()
    {
        byte[] bytes = new byte[9];
        Random random = new(0x543);
        for (int i = 0; i < 20_000; i++)
        {
            random.NextBytes(bytes);
            if (i < 9)
            {
                // Overlong encodings of zero are accepted by SQLite as well.
                bytes.AsSpan().Fill(0x80);
                bytes[i] = 0;
            }
            ulong expected;
            int length;
            fixed (byte* p = bytes) length = _get(p, &expected);
            for (int available = 0; available <= 9; available++)
            {
                bool success = SqliteVarint.TryRead(bytes.AsSpan(0, available), out ulong value, out int consumed);
                Assert.That(success, Is.EqualTo(available >= length));
                Assert.That(value, Is.EqualTo(success ? expected : 0));
                Assert.That(consumed, Is.EqualTo(success ? length : 0));
                if (success)
                {
                    Assert.That(SqliteVarint.Read(bytes.AsSpan(0, available), out consumed), Is.EqualTo(expected));
                    Assert.That(consumed, Is.EqualTo(length));
                }
            }
        }
    }

    [Test]
    public void TruncatedReadsPreserveFailureOutputsAndRejectFollowingTerminator()
    {
        byte[] bytes = new byte[10];
        bytes.AsSpan(0, 9).Fill(0x80);
        for (int available = 0; available < 9; available++)
        {
            int length = available, consumed = -1;
            EngineException error = Assert.Throws<EngineException>(() => SqliteVarint.Read(bytes.AsSpan(0, length), out consumed))!;
            Assert.That(error.Code, Is.EqualTo(ResultCode.Corrupt));
            Assert.That(consumed, Is.Zero);
        }
        Assert.That(SqliteVarint.Read(bytes.AsSpan(0, 9), out int count), Is.EqualTo(128));
        Assert.That(count, Is.EqualTo(9));
    }

    [Test]
    public void ShortDestinationsAreUnmodifiedForEveryEncodedWidth()
    {
        byte[] bytes = new byte[12];
        for (int width = 1; width <= 9; width++)
        {
            ulong value = width == 1 ? 0 : width == 9 ? ulong.MaxValue : 1UL << ((width - 1) * 7);
            for (int available = 0; available < width; available++)
            {
                bytes.AsSpan().Fill(0x5a);
                int length = available;
                ArgumentException error = Assert.Throws<ArgumentException>(() => SqliteVarint.Write(bytes.AsSpan(1, length), value))!;
                Assert.That(error.ParamName, Is.EqualTo("destination"));
                Assert.That(bytes.AsSpan().IndexOfAnyExcept((byte)0x5a), Is.EqualTo(-1));
            }
        }
    }
}
