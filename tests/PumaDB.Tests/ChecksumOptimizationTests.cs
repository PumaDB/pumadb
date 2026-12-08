using System.Runtime.InteropServices;
using NUnit.Framework;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed unsafe class ChecksumOptimizationTests
{
    private nint _library;
    private delegate* unmanaged<byte*, int, int, uint, uint, uint*, void> _native;

    [OneTimeSetUp]
    public void LoadPinnedChecksum()
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "vendor/sqlite/upstream.json"))) root = root.Parent;
        Assert.That(root, Is.Not.Null);
        _library = NativeLibrary.Load(Path.Combine(root!.FullName, "artifacts/native/codec", OperatingSystem.IsWindows() ? "sqlite3-codec.dll" : OperatingSystem.IsLinux() ? "libsqlite3-codec.so" : "libsqlite3-codec.dylib"));
        _native = (delegate* unmanaged<byte*, int, int, uint, uint, uint*, void>)NativeLibrary.GetExport(_library, "pumadb_wal_checksum");
    }

    [OneTimeTearDown]
    public void UnloadPinnedChecksum() { if (_library != 0) NativeLibrary.Free(_library); }

    [TestCase(false)]
    [TestCase(true)]
    public void HeaderPageAndUnrollBoundariesMatchNativeAtEveryAlignment(bool bigEndian)
    {
        Random random = new(0x543c);
        int[] lengths = [0, 8, 16, 24, 32, 40, 48, 56, 64, 72, 120, 128, 136, 512, 4096, 65536, 65544];
        uint[] seeds = [0, 1, uint.MaxValue, 0x12345678];
        foreach (int length in lengths)
        {
            byte[] nativeInput = new byte[length];
            random.NextBytes(nativeInput);
            foreach (uint seed in seeds)
            {
                var expected = Native(nativeInput, bigEndian, seed, seed ^ 0xa5a5a5a5U);
                for (int alignment = 0; alignment < 8; alignment++)
                {
                    byte[] input = new byte[length + 16];
                    input.AsSpan().Fill(0x5a);
                    nativeInput.CopyTo(input.AsSpan(alignment));
                    var actual = WalFormat.Checksum(input.AsSpan(alignment, length), bigEndian, seed, seed ^ 0xa5a5a5a5U);
                    Assert.That(actual, Is.EqualTo(expected), $"length {length}, alignment {alignment}, seed {seed:X8}");
                    Assert.That(input.AsSpan(0, alignment).IndexOfAnyExcept((byte)0x5a), Is.EqualTo(-1));
                    Assert.That(input.AsSpan(alignment + length).IndexOfAnyExcept((byte)0x5a), Is.EqualTo(-1));
                }
            }
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void RandomInputsAndIncrementalSegmentsMatchNative(bool bigEndian)
    {
        Random random = new(0x543d);
        for (int repeat = 0; repeat < 300; repeat++)
        {
            byte[] bytes = new byte[random.Next(0, 8193) * 8];
            random.NextBytes(bytes);
            uint s1 = (uint)random.NextInt64(0, 1L << 32), s2 = (uint)random.NextInt64(0, 1L << 32);
            var expected = Native(bytes, bigEndian, s1, s2);
            Assert.That(WalFormat.Checksum(bytes, bigEndian, s1, s2), Is.EqualTo(expected));
            int split = random.Next(0, bytes.Length / 8 + 1) * 8;
            var prefix = WalFormat.Checksum(bytes.AsSpan(0, split), bigEndian, s1, s2);
            var whole = WalFormat.Checksum(bytes.AsSpan(split), bigEndian, prefix.Item1, prefix.Item2);
            Assert.That(whole, Is.EqualTo(expected));
        }
    }

    [Test]
    public void EmptyInputPreservesStateAndIncompleteWordPairsAreRejected()
    {
        foreach (bool bigEndian in new[] { false, true })
        {
            Assert.That(WalFormat.Checksum([], bigEndian, uint.MaxValue, 17), Is.EqualTo((uint.MaxValue, 17U)));
            for (int length = 1; length < 80; length++)
            {
                if ((length & 7) == 0) continue;
                byte[] bytes = new byte[length];
                Assert.Throws<ArgumentException>(() => WalFormat.Checksum(bytes, bigEndian));
            }
        }
    }

    [Test]
    public void PageChecksumUpdatesDoNotAllocate()
    {
        byte[] page = new byte[4096];
        new Random(0x543e).NextBytes(page);
        (uint, uint) state = default;
        for (int i = 0; i < 100; i++) state = WalFormat.Checksum(page, false, state.Item1, state.Item2);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) state = WalFormat.Checksum(page, false, state.Item1, state.Item2);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(allocated, Is.Zero);
        Assert.That(state, Is.Not.EqualTo(default((uint, uint))));
    }

    private (uint, uint) Native(byte[] bytes, bool bigEndian, uint s1, uint s2)
    {
        uint* output = stackalloc uint[2];
        fixed (byte* input = bytes) _native(input, bytes.Length, bigEndian ? 1 : 0, s1, s2, output);
        return (output[0], output[1]);
    }
}
