using System.Text.Json;
using PumaDB.Api;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private void RegisterPrefixFixture(string database)
    {
        _callbacks[(database, "prefix_length", 2)] = _databases[database].RegisterScalar("prefix_length", 2, (context, args) =>
        {
            // Test-only ext/misc/prefixes.c scalar. The optional virtual table
            // is never invoked by this source and is not installed.
            var left = args[0].Cast(Affinity.Text).Bytes;
            var right = args[1].Cast(Affinity.Text).Bytes;
            int index = 0, count = 0;
            while (index < left.Length && index < right.Length && left[index] != 0 && left[index] == right[index])
            {
                if ((left[index] & 0xc0) != 0x80) count++;
                index++;
            }
            if (index < left.Length && (left[index] & 0xc0) == 0x80) count--;
            context.SetResult(count);
        });
        Send(new { kind = "result", code = 0 });
    }

    private static TextEncoding FixtureEncoding(string name) => name.ToUpperInvariant() switch
    {
        "UTF8" => TextEncoding.Utf8, "UTF16LE" => TextEncoding.Utf16LittleEndian,
        "UTF16BE" => TextEncoding.Utf16BigEndian, "UTF16" => NativeUtf16,
        _ => throw new InvalidDataException("No such encoding: " + name)
    };

    private void TranslateFixture(JsonElement request)
    {
        var from = FixtureEncoding(request.GetProperty("from").GetString()!);
        var to = FixtureEncoding(request.GetProperty("to").GetString()!);
        byte[] input = Convert.FromHexString(request.GetProperty("hex").GetString()!);
        int length = 0, unit = from == TextEncoding.Utf8 ? 1 : 2;
        while (length + unit <= input.Length && (input[length] != 0 || unit == 2 && input[length + 1] != 0)) length += unit;
        byte[] output = SqlValue.FromText(input.AsSpan(0, length), from).Reencode(to).Bytes.ToArray();
        Array.Resize(ref output, output.Length + (to == TextEncoding.Utf8 ? 1 : 2));
        Send(new { kind = "result", code = 0, value = Convert.ToHexString(output) });
    }

    private void UtfSelfTest()
    {
        // utf.c/sqlite3UtfSelfTest: preserve all 1,114,112 inputs, including
        // the intentionally invalid surrogate code points. The encoder is
        // independent fixture code; the decoder is the real public primitive.
        Span<byte> encoded = stackalloc byte[4];
        for (uint value = 0; value < 0x110000; value++)
        {
            int count = value < 0x80 ? 1 : value < 0x800 ? 2 : value < 0x10000 ? 3 : 4;
            uint bits = value;
            for (int n = count - 1; n > 0; n--) { encoded[n] = (byte)(0x80 | (bits & 63)); bits >>= 6; }
            encoded[0] = (byte)(bits | (count == 1 ? 0U : count == 2 ? 0xc0U : count == 3 ? 0xe0U : 0xf0U));
            int consumed = 0;
            uint actual = SqliteText.ReadUtf8(encoded[..count], ref consumed);
            uint expected = value is >= 0xd800 and <= 0xdfff ? 0xfffd : value;
            if (actual != expected || consumed != count) throw new InvalidDataException($"UTF self-test failed at {value:x}: {actual:x}/{consumed}");
        }
        Send(new { kind = "result", code = 0 });
    }

    private void RegisterIeeeFixture(string database)
    {
        var db = _databases[database];
        const FunctionFlags flags = FunctionFlags.Innocuous;
        _callbacks[(database,"ieee754_inc",2)] = db.RegisterScalar("ieee754_inc",2,
            (c,a) => c.SetResult(BitConverter.Int64BitsToDouble(unchecked(BitConverter.DoubleToInt64Bits(a[0].ToReal()) + a[1].ToInteger()))), flags);
        _callbacks[(database,"ieee754_from_int",1)] = db.RegisterScalar("ieee754_from_int",1,
            (c,a) => { if (a[0].Type == StorageClass.Integer) c.SetResult(BitConverter.Int64BitsToDouble(a[0].Integer)); }, flags);
        _callbacks[(database,"ieee754_to_int",1)] = db.RegisterScalar("ieee754_to_int",1,
            (c,a) => { if (a[0].Type == StorageClass.Real) c.SetResult(BitConverter.DoubleToInt64Bits(a[0].Real)); }, flags);
        Send(new { kind = "result", code = 0 });
    }

    private void RegisterEncodedCollation(string database, string encoding)
    {
        var requested = FixtureEncoding(encoding);
        string Text(ReadOnlySpan<byte> input) => SqlValue.FromText(SqliteText.Convert(input, TextEncoding.Utf8, requested), requested, stripBom:false).GetText();
        _collations[(database,"test_collate")] = _databases[database].RegisterCollation("test_collate", (left,right) =>
        {
            var answer = Callback(new { kind = "function", callback = "test_collate",
                args = new[] { Cell.From(encoding), Cell.From(Text(left)), Cell.From(Text(right)) } });
            if (answer.TryGetProperty("error", out var error)) throw new InvalidDataException(error.GetString());
            return int.Parse(TclValue(JsonSerializer.Deserialize<Cell>(answer.GetProperty("value"), _json)!).GetText(), System.Globalization.CultureInfo.InvariantCulture);
        });
        Send(new { kind = "result", code = 0 });
    }

    private void RegisterAlignmentCollations(string database)
    {
        foreach (string name in new[] { "utf16_aligned", "utf16_unaligned" })
            _collations[(database, name)] = _databases[database].RegisterCollation(name, (left, right) =>
            {
                // test1.c compares native-endian UTF-16 bytes. Managed spans
                // carry no native pointer-alignment promise or private counter.
                byte[] a = SqliteText.Convert(left, TextEncoding.Utf8, NativeUtf16);
                byte[] b = SqliteText.Convert(right, TextEncoding.Utf8, NativeUtf16);
                return a.AsSpan().SequenceCompareTo(b);
            });
        Send(new { kind = "result", code = 0 });
    }
}
