using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Values;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("M19Storage")]
internal sealed class M19FormattingResourceTests
{
    [TestCase(0), TestCase(1), TestCase(359), TestCase(360), TestCase(361), TestCase(362),
     TestCase(4095), TestCase(4096), TestCase(5000), TestCase(5361), TestCase(5362), TestCase(5363)]
    public void OriginalLongFormatPreservesCapacityFailureResetAndOwnership(int capacity)
    {
        const string path = "test/printf.test";
        string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", path));
        using var selection = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-selection.json")));
        Assert.That(M19OriginalSchedule.Hash(original), Is.EqualTo(selection.RootElement.GetProperty("files")
            .EnumerateArray().Single(row => row.GetProperty("path").GetString() == path).GetProperty("sourceSha256").GetString()));
        Assert.That(original, Does.Contain("set str1 \"[string repeat A 360]%d%d%s\"")
            .And.Contain("set str2 [string repeat B 5000]"));
        string format = new string('A', 360) + "%d%d%s";
        string expected = new string('A', 360) + "11" + new string('B', 5000);
        SqlValue[] arguments = [SqlValue.FromInteger(1), SqlValue.FromInteger(1), SqlValue.FromText(new string('B', 5000))];
        Assert.That(SqliteUtilities.Format(format, arguments), Is.EqualTo(expected));

        // This is the public bounded-buffer contract. It reports TooBig;
        // native malloc injection and NULL C pointers are separate controls.
        using var builder = new SqlTextBuilder(capacity);
        builder.AppendFormat(format, arguments);
        bool fits = capacity >= expected.Length;
        Assert.That(builder.ErrorCode, Is.EqualTo(fits ? ResultCode.Ok : ResultCode.TooBig));
        Assert.That(builder.Length, Is.EqualTo(fits ? expected.Length : 0));
        if (fits)
        {
            string owned = builder.Finish()!;
            Assert.That(owned, Is.EqualTo(expected));
            Assert.Throws<ObjectDisposedException>(() => builder.Append("x"));
            Assert.That(owned, Is.EqualTo(expected));
        }
        else
        {
            builder.AppendFormat("%s", SqlValue.FromText("x"));
            Assert.That(builder.ErrorCode, Is.EqualTo(ResultCode.TooBig));
            Assert.That(builder.Length, Is.Zero);
            var error = Assert.Throws<EngineException>(() => builder.Finish())!;
            Assert.That(error.Code, Is.EqualTo(ResultCode.TooBig));
            Assert.That(error.Message, Is.EqualTo("string or blob too big"));
            Assert.Throws<ObjectDisposedException>(() => builder.Append("x"));
        }
        using var reusable = new SqlTextBuilder(expected.Length);
        reusable.Append("prefix");
        reusable.AppendFormat(format, arguments);
        Assert.That(reusable.ErrorCode, Is.EqualTo(ResultCode.TooBig));
        reusable.Reset();
        reusable.AppendFormat(format, arguments);
        Assert.That(reusable.Finish(), Is.EqualTo(expected));

        byte[] destination = Enumerable.Repeat((byte)0xA5, capacity + 8).ToArray();
        int written = SqliteUtilities.Format(destination.AsSpan(0, capacity), format, arguments);
        Assert.That(written, Is.EqualTo(Math.Min(expected.Length, Math.Max(0, capacity - 1))));
        Assert.That(Encoding.UTF8.GetString(destination, 0, written), Is.EqualTo(expected[..written]));
        if (capacity > 0) Assert.That(destination[written], Is.Zero);
        Assert.That(destination.AsSpan(capacity).ToArray(), Is.All.EqualTo(0xA5));
    }
}
