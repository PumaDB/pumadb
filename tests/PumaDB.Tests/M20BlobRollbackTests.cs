using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M20BlobRollbackTests
{
    [TestCase(false, false), TestCase(true, false), TestCase(false, true), TestCase(true, true)]
    public void RollbackRetainsExtendedAbortUntilFailedReopen(bool writable, bool expireFirst)
    {
        const string setup = "CREATE TABLE t(b);INSERT INTO t VALUES(zeroblob(8))";
        using var native = new NativeDatabase(); native.Execute(setup);
        int[] expected = native.BlobAcrossRollback(writable, expireFirst);
        TestContext.Out.WriteLine("SQLite: " + string.Join(",", expected));
        using var database = Database.Open(":memory:"); database.Execute(setup + ";BEGIN");
        using var blob = database.OpenBlob("t", "b", 1, writable);
        byte[] buffer = new byte[1];
        if (expireFirst)
        {
            database.Execute("UPDATE t SET b=zeroblob(8)");
            blob.TryRead(0, buffer);
        }
        database.Execute("ROLLBACK");
        int first = (int)blob.TryRead(0, buffer), second = (int)blob.TryRead(0, buffer), length = blob.Length;
        int reopen = (int)blob.TryReopen(1);
        Assert.That(new[] { first, second, length, reopen, (int)blob.TryRead(0, buffer), blob.Length }, Is.EqualTo(expected));
    }
}
