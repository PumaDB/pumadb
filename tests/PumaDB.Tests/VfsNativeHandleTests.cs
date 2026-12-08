using NUnit.Framework;
using PumaDB.Platform;

namespace PumaDB.Tests;

[TestFixture]
public sealed class VfsNativeHandleTests
{
    [TestCase(0, false)]
    [TestCase(-1, true)]
    public void PosixDescriptorZeroIsAValidOwnedHandle(int descriptor, bool invalid)
    {
        MacFileHandle handle = new(descriptor);
        try { Assert.That(handle.IsInvalid, Is.EqualTo(invalid)); }
        finally
        {
            // This tests classification only; never close the test runner's stdin.
            handle.SetHandleAsInvalid();
            handle.Dispose();
        }
        LinuxFileHandle linux = new(descriptor);
        try { Assert.That(linux.IsInvalid, Is.EqualTo(invalid)); }
        finally { linux.SetHandleAsInvalid(); linux.Dispose(); }
    }
}
