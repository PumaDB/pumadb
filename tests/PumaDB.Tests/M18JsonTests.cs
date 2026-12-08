using System.Text;
using System.Runtime.InteropServices;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M18JsonTests
{
    [TestCase("set", "'$.a',7"), TestCase("insert", "'$.b',7")]
    [TestCase("replace", "'$.a',7"), TestCase("remove", "'$.a'")]
    [TestCase("array_insert", "'$.a[0]',7")]
    public void EditedAndUnchangedBinaryResultsKeepNativeSubtype(string operation, string arguments)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        foreach (string input in new[] { "'{\"a\":[1,2]}'", "jsonb('{\"a\":[1,2]}')" })
        {
            string binary = $"jsonb_{operation}({input},{arguments})";
            string unchanged = $"jsonb_{operation}({input},'$.a[999]'" +
                (operation == "remove" ? ")" : ",7)");
            string text = $"json_{operation}({input},{arguments})";
            string sql = $"SELECT subtype({binary}),subtype({unchanged}),subtype({text})," +
                $"typeof({binary}),hex({binary}),json_array({binary}),json_array({text})";
            var expected = native.Query(sql);
            Assert.That(expected.ResultCode, Is.Zero, sql);
            SqlEngineTests.AssertRows(expected.Rows, db.Query(sql));
        }
    }

    [TestCase("set"), TestCase("insert"), TestCase("replace"), TestCase("array_insert")]
    public void SequentialEditsMatchNativeIncludingBinaryHeaders(string operation)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        string[] documents = ["{}", "[]", "null", "{a:[1,2,3],b:{x:'é😀'},a:0}",
            "{\"\\u0061\":{\"x\":1},\"a\":2,\"a.b\":3}"];
        string[] paths = ["$", "$.a", "$.a[0]", "$.a[#]", "$.a[#-1]", "$.b.x", "$.c[0].z",
            "$[0]", "$[#]", "$.\"a.b\"", "$.\"\\u0061\"", "$.a[bad]", "bad"];
        var random = new Random(1804);
        for (int i = 0; i < 160; i++)
        {
            string document = documents[i % documents.Length];
            string a = paths[random.Next(paths.Length)], b = paths[random.Next(paths.Length)];
            string sql = $"SELECT json_{operation}(?1,?2,json('[9,null]'),?3,'longer é😀 value',?2,7)," +
                $"hex(jsonb_{operation}(?1,?2,json('[9,null]'),?3,'longer é😀 value',?2,7))";
            Compare(db, native, sql, document, a, b);
        }
    }

    [TestCase(11), TestCase(12), TestCase(255), TestCase(256), TestCase(65535), TestCase(65536)]
    public void EditBufferCrossesHeadersAndRetainsIndependentResults(int length)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        string document = "{\"a\":{\"b\":\"" + new string('x', length) + "\"},\"c\":[1,2,3]}";
        const string sql = "SELECT json_set(?1,'$.a.b','z','$.c[#]',json('[4]'),'$.a.d',?2)," +
            "hex(jsonb_remove(jsonb_set(?1,'$.c[0]',?2,'$.a.b',''), '$.c[1]','$.a.b'))";
        byte[] input = Encoding.UTF8.GetBytes(document);
        var result = db.Query(sql, SqlValue.BorrowText(input), SqlValue.FromText(new string('y', length + 5)));
        input.AsSpan().Fill((byte)' ');
        db.Query(sql, SqlValue.FromText("{}"), SqlValue.FromText("next"));
        SqlEngineTests.AssertRows(native.Query(sql, NativeValue.From(document), NativeValue.From(new string('y', length + 5))).Rows, result);
    }

    [Test]
    public void MultiEditsKeepNativeNonminimalHeadersAndMalformedTailBehavior()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        foreach (string input in new[] { "x'cc071761c303313233'", "x'cc0817614b13311900'", "x'3b1331ff'",
            "jsonb('{a:0x12,b:.5,c:\"x\"}')", "jsonb('{\"a\":1,\"a\":2}')" })
        foreach (string edits in new[] { "'$.a',4,'$.b',json('[1,2]'),'$.a',99", "'$[0]',0,'$[#]',7", "'$.missing',NULL,'$.a',1" })
        {
            string sql = $"SELECT hex(jsonb_set({input},{edits})),json_set({input},{edits})";
            var expected = native.Query(sql);
            if (expected.ResultCode == 0) SqlEngineTests.AssertRows(expected.Rows, db.Query(sql));
            else Assert.That((int)Assert.Throws<EngineException>(() => db.Query(sql))!.Code, Is.EqualTo(expected.ResultCode), sql);
        }
        foreach (string input in new[] { "{\"a\":1} trailing", "{\"a\":1,\"unused\":\"\\q\"}" })
            Compare(db, native, "SELECT json_set(?1,?2,1,?3,2)", input, "$.a", "$.b");
    }

    [Test]
    public void PublishedBinaryEditIsIndependentOfResetAndBorrowedInput()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string sql="SELECT jsonb_set(?1,'$.a[0]','é😀','$.a[#]',7)";
        byte[] input="{\"a\":[1,2]}"u8.ToArray();
        using var statement=db.Prepare(sql).Statement!;
        statement.BindValue(1,SqlValue.BorrowText(input));
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));var retained=statement.CopyValue(0);
        statement.Reset();input.AsSpan().Fill((byte)' ');
        statement.BindText(1,"{\"a\":[]}");Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
        SqlEngineTests.AssertRows(native.Query(sql,NativeValue.From("{\"a\":[1,2]}")).Rows,new[]{new[]{retained}});
    }

    [TestCase(false), TestCase(true)]
    public void SmallPublishedBinaryDoesNotRetainLargeEditScratch(bool growFirst)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string input=growFirst?"{\"a\":0}":"{\"a\":\""+new string('x',65536)+"\"}";
        string sql=growFirst?"SELECT jsonb_set(?1,'$.a',?2,'$.a',json('[]'))":"SELECT jsonb_remove(?1,'$.a')";
        var arguments=growFirst?new[]{SqlValue.FromText(input),SqlValue.FromText(new string('y',65536))}:new[]{SqlValue.FromText(input)};
        var retained=db.Query(sql,arguments)[0][0];
        var expected=growFirst?native.Query(sql,NativeValue.From(input),NativeValue.From(new string('y',65536))):native.Query(sql,NativeValue.From(input));
        SqlEngineTests.AssertRows(expected.Rows,new[]{new[]{retained}});
        Assert.That(MemoryMarshal.TryGetArray(retained.ByteMemory,out var owner),Is.True);
        // Owned result retention is charged to the complete backing allocation.
        Assert.That(owner.Array!.Length,Is.LessThanOrEqualTo(Math.Max(retained.ByteLength*2,retained.ByteLength+128)));
    }

    private static void Compare(Database db, NativeDatabase native, string sql, params string[] values)
    {
        var expected = native.Query(sql, values.Select(NativeValue.From).ToArray());
        var arguments = values.Select(SqlValue.FromText).ToArray();
        if (expected.ResultCode == 0) SqlEngineTests.AssertRows(expected.Rows, db.Query(sql, arguments));
        else Assert.That((int)Assert.Throws<EngineException>(() => db.Query(sql, arguments))!.Code, Is.EqualTo(expected.ResultCode), sql + string.Join(" | ", values));
    }
}
