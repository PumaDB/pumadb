using System.Text;
using PumaDB.Api;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private void RegisterRandomJson(string database)
    {
        for (int mode = 0; mode < 2; mode++)
        {
            int kind = mode;
            string name = mode == 0 ? "random_json" : "random_json5";
            _callbacks[(database, name, 1)] = _databases[database].RegisterScalar(name, 1,
                (context, args) => context.SetText(RandomJson(unchecked((uint)args[0].ToInteger()), kind)),
                FunctionFlags.Deterministic | FunctionFlags.Innocuous);
        }
        Send(new { kind = "result", code = 0 });
    }

    // Test-only port of ext/misc/randomjson.c, including its two uint32 PRNG
    // registers, expansion order, substitution digits and 10,000-byte bound.
    // Source SHA-256: 3ec3b5424c3cd86a7b2fcd9454a4cbc873614e152396ff388f1f4ac8a8af94ea
    private static string RandomJson(uint seed, int kind)
    {
        uint x = seed | 1, y = seed;
        uint Next()
        {
            x = (x >> 1) ^ (unchecked(0U - (x & 1)) & 0xd0000001U);
            y = unchecked(y * 1103515245U + 12345U);
            return x ^ y;
        }
        string Expand(string input, uint growth)
        {
            if (input.Length >= 1000) growth = 0;
            var result = new StringBuilder();
            foreach (char character in input)
            {
                if (character != '%') { if (result.Length < 10000) result.Append(character); continue; }
                string[] choices = growth == 0 || growth < 1000 && Next() % 1000 <= growth ? JsonAtoms : JsonTemplates;
                string replacement = choices[checked((int)(Next() % (choices.Length / 2))) * 2 + kind];
                bool hex = replacement.Contains("XX", StringComparison.Ordinal);
                if (hex || replacement.Contains("DD", StringComparison.Ordinal))
                {
                    uint digits = Next();
                    if (hex)
                    {
                        if ((digits & 255) == ((digits >> 8) & 255)) digits += 256;
                        while ((digits & 255) == ((digits >> 16) & 255) || ((digits >> 8) & 255) == ((digits >> 16) & 255)) digits += 65536;
                    }
                    char[] chars = replacement.ToCharArray();
                    string marker = hex ? "XX" : "DD";
                    uint radix = hex ? 16U : 10U;
                    for (int i = 0; i + 1 < chars.Length; i++)
                    {
                        if (chars[i] != marker[0] || chars[i + 1] != marker[1]) continue;
                        chars[i] = "0123456789abcdef"[(int)(digits % radix)]; digits /= radix;
                        chars[++i] = "0123456789abcdef"[(int)(digits % radix)]; digits /= radix;
                    }
                    replacement = new string(chars);
                }
                if (result.Length + replacement.Length < 10000) result.Append(replacement);
            }
            if (result.Length >= 10000) result.Length = 9999;
            return result.ToString();
        }
        return Expand(Expand(Expand(Expand("%", 1000), 1000), 100), 0);
    }

    private static readonly string[] JsonAtoms =
    [
        "0",
        "0",
        "1",
        "1",
        "-1",
        "-1",
        "2",
        "+2",
        "3DDDD",
        "3DDDD",
        "2.5DD",
        "2.5DD",
        "0.75",
        ".75",
        "-4.0e2",
        "-4.e2",
        "5.0e-3",
        "+5e-3",
        "6.DDe+0DD",
        "6.DDe+0DD",
        "0",
        "0x0",
        "512",
        "0x200",
        "256",
        "+0x100",
        "-2748",
        "-0xabc",
        "true",
        "true",
        "false",
        "false",
        "null",
        "null",
        "9.0e999",
        "Infinity",
        "-9.0e999",
        "-Infinity",
        "9.0e999",
        "+Infinity",
        "null",
        "NaN",
        "-0.0005DD",
        "-0.0005DD",
        "4.35e-3",
        "+4.35e-3",
        "\"gem\\\"hay\"",
        "\"gem\\\"hay\"",
        "\"icy'joy\"",
        "'icy\\'joy'",
        "\"keylog\"",
        "\"key\\\nlog\"",
        "\"mix\\\\\\tnet\"",
        "\"mix\\\\\\tnet\"",
        "\"oat\\r\\n\"",
        "\"oat\\r\\n\"",
        "\"\\fpan\\b\"",
        "\"\\fpan\\b\"",
        "{}",
        "{}",
        "[]",
        "[]",
        "[]",
        "[/*empty*/]",
        "{}",
        "{//empty\n}",
        "\"ask\"",
        "\"ask\"",
        "\"bag\"",
        "\"bag\"",
        "\"can\"",
        "\"can\"",
        "\"day\"",
        "\"day\"",
        "\"end\"",
        "'end'",
        "\"fly\"",
        "\"fly\"",
        "\"\\u00XX\\u00XX\"",
        "\"\\xXX\\xXX\"",
        "\"y\\uXXXXz\"",
        "\"y\\uXXXXz\"",
        "\"\"",
        "\"\"",
    ];

    private static readonly string[] JsonTemplates =
    [
        "{\"a\":%,\"b\":%,\"cDD\":%}",
        "{a:%,b:%,cDD:%}",
        "{\"a\":%,\"b\":%,\"c\":%,\"d\":%,\"e\":%}",
        "{a:%,b:%,c:%,d:%,e:%}",
        "{\"a\":%,\"b\":%,\"c\":%,\"d\":%,\"\":%}",
        "{a:%,b:%,c:%,d:%,'':%}",
        "{\"d\":%}",
        "{d:%}",
        "{\"eeee\":%, \"ffff\":%}",
        "{eeee:% /*and*/, ffff:%}",
        "{\"$g\":%,\"_h_\":%,\"a b c d\":%}",
        "{$g:%,_h_:%,\"a b c d\":%}",
        "{\"x\":%,\n  \"y\":%}",
        "{\"x\":%,\n  \"y\":%}",
        "{\"\\u00XX\":%,\"\\uXXXX\":%}",
        "{\"\\xXX\":%,\"\\uXXXX\":%}",
        "{\"Z\":%}",
        "{Z:%,}",
        "[%]",
        "[%,]",
        "[%,%]",
        "[%,%]",
        "[%,%,%]",
        "[%,%,%,]",
        "[%,%,%,%]",
        "[%,%,%,%]",
        "[%,%,%,%,%]",
        "[%,%,%,%,%]",
    ];
}
