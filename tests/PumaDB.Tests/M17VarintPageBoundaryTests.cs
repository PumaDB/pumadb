using System.Runtime.InteropServices;
using NUnit.Framework;
using PumaDB.Core;

namespace PumaDB.Tests;

[TestFixture]
public sealed partial class M17VarintPageBoundaryTests
{
    [Test]
    public unsafe void ExactAndTruncatedSpansEndAtAnInaccessiblePage()
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsWindows() && !OperatingSystem.IsLinux()) Assert.Ignore("Native guard-page fixture.");
        int page = Environment.SystemPageSize;
        nint mapping = OperatingSystem.IsWindows() ? VirtualAlloc(0, (nuint)(page * 2), 0x3000, 4)
            : OperatingSystem.IsLinux() ? LinuxMap(0, (nuint)(page * 2), 3, 0x22, -1, 0)
            : Map(0, (nuint)(page * 2), 3, 0x1002, -1, 0); // READ|WRITE, PRIVATE|ANON
        Assert.That(mapping, Is.Not.EqualTo((nint)(-1)).And.Not.EqualTo(nint.Zero));
        try
        {
            if (OperatingSystem.IsWindows()) Assert.That(VirtualProtect(mapping + page, (nuint)page, 1, out _), Is.True);
            else if (OperatingSystem.IsLinux()) Assert.That(LinuxProtect(mapping + page, (nuint)page, 0), Is.Zero);
            else Assert.That(Protect(mapping + page, (nuint)page, 0), Is.Zero);
            Span<byte> encoded = stackalloc byte[9];
            for (int width = 1; width <= 9; width++)
            {
                ulong expected = width == 9 ? ulong.MaxValue : (1UL << (width * 7)) - 1;
                Assert.That(SqliteVarint.Write(encoded, expected), Is.EqualTo(width));
                for (int available = 0; available <= width; available++)
                {
                    byte* pointer = (byte*)mapping + page - available;
                    var span = new Span<byte>(pointer, available);
                    encoded[..available].CopyTo(span);
                    bool complete = available == width;
                    Assert.That(SqliteVarint.TryRead(span, out ulong actual, out int consumed), Is.EqualTo(complete));
                    Assert.That(actual, Is.EqualTo(complete ? expected : 0));
                    Assert.That(consumed, Is.EqualTo(complete ? width : 0));
                    if (complete)
                    {
                        Assert.That(SqliteVarint.Read(span, out consumed), Is.EqualTo(expected));
                        Assert.That(consumed, Is.EqualTo(width));
                    }
                    else
                    {
                        int capturedLength = available;
                        nint capturedPointer = (nint)pointer;
                        var error = Assert.Throws<EngineException>(() =>
                            SqliteVarint.Read(new ReadOnlySpan<byte>((void*)capturedPointer, capturedLength), out _));
                        Assert.That(error!.Code, Is.EqualTo(ResultCode.Corrupt));
                    }
                }
            }
            // SQLite accepts noncanonical zero encodings, including a ninth
            // byte whose high bit is data instead of a continuation flag.
            for (int width = 2; width <= 9; width++)
            {
                var span = new Span<byte>((byte*)mapping + page - width, width);
                span.Fill(0x80);
                span[^1] = width == 9 ? (byte)0xff : (byte)0;
                Assert.That(SqliteVarint.Read(span, out int consumed), Is.EqualTo(width == 9 ? 255UL : 0UL));
                Assert.That(consumed, Is.EqualTo(width));
            }
        }
        finally
        {
            if (OperatingSystem.IsWindows()) Assert.That(VirtualFree(mapping, 0, 0x8000), Is.True);
            else if (OperatingSystem.IsLinux()) Assert.That(LinuxUnmap(mapping, (nuint)(page * 2)), Is.Zero);
            else Assert.That(Unmap(mapping, (nuint)(page * 2)), Is.Zero);
        }
    }

    [LibraryImport("/usr/lib/libSystem.B.dylib", EntryPoint = "mmap", SetLastError = true)]
    private static partial nint Map(nint address, nuint length, int protection, int flags, int descriptor, long offset);
    [LibraryImport("/usr/lib/libSystem.B.dylib", EntryPoint = "mprotect", SetLastError = true)]
    private static partial int Protect(nint address, nuint length, int protection);
    [LibraryImport("/usr/lib/libSystem.B.dylib", EntryPoint = "munmap", SetLastError = true)]
    private static partial int Unmap(nint address, nuint length);
    [LibraryImport("libc", EntryPoint = "mmap", SetLastError = true)]
    private static partial nint LinuxMap(nint address, nuint length, int protection, int flags, int descriptor, long offset);
    [LibraryImport("libc", EntryPoint = "mprotect", SetLastError = true)]
    private static partial int LinuxProtect(nint address, nuint length, int protection);
    [LibraryImport("libc", EntryPoint = "munmap", SetLastError = true)]
    private static partial int LinuxUnmap(nint address, nuint length);
    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint VirtualAlloc(nint address, nuint length, uint allocation, uint protection);
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static partial bool VirtualProtect(nint address, nuint length, uint protection, out uint previous);
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static partial bool VirtualFree(nint address, nuint length, uint freeType);
}
