using System.Buffers;
using System.Text;

namespace PumaDB.Sql;

// SQL text is byte-oriented in tokenize.c. Keep malformed input bytes in an
// internal surrogate-escape spelling instead of losing them to U+FFFD before
// literals, offsets and persisted expressions are compiled. Public string
// entry points still normalize unpaired UTF-16 surrogates before parsing.
internal static class SqlUtf8
{
    internal static string Display(string text) => NextEscape(text, 0) < 0 ? text : Encoding.UTF8.GetString(GetBytes(text));
    internal static string GetString(ReadOnlySpan<byte> bytes) => GetString(bytes, out _);
    internal static string GetString(ReadOnlySpan<byte> bytes, out bool invalid)
    {
        invalid = false;
        string text = Encoding.UTF8.GetString(bytes);
        if (!text.Contains('\ufffd')) return text;
        var result = new StringBuilder(text.Length);
        while (!bytes.IsEmpty)
        {
            if (Rune.DecodeFromUtf8(bytes, out var rune, out int consumed) == OperationStatus.Done)
            {
                if (rune.IsBmp) result.Append((char)rune.Value);
                else
                {
                    int scalar = rune.Value - 0x10000;
                    result.Append((char)(0xd800 + (scalar >> 10)));
                    result.Append((char)(0xdc00 + (scalar & 1023)));
                }
                bytes = bytes[consumed..];
            }
            else
            {
                invalid = true;
                result.Append((char)(0xdc00 + bytes[0]));
                bytes = bytes[1..];
            }
        }
        return invalid ? result.ToString() : text;
    }

    internal static int GetByteCount(ReadOnlySpan<char> text)
    {
        int count = Encoding.UTF8.GetByteCount(text);
        for (int at = NextEscape(text, 0); at >= 0; at = NextEscape(text, at + 1)) count -= 2;
        return count;
    }

    internal static byte[] GetBytes(string text)
    {
        int first = NextEscape(text, 0);
        if (first < 0) return Encoding.UTF8.GetBytes(text);
        byte[] result = new byte[GetByteCount(text)];
        int begin = 0, written = 0;
        for (int at = first; at >= 0; at = NextEscape(text, begin))
        {
            written += Encoding.UTF8.GetBytes(text.AsSpan(begin, at - begin), result.AsSpan(written));
            result[written++] = (byte)(text[at] - 0xdc00);
            begin = at + 1;
        }
        Encoding.UTF8.GetBytes(text.AsSpan(begin), result.AsSpan(written));
        return result;
    }

    private static int NextEscape(ReadOnlySpan<char> text, int begin)
    {
        while (begin < text.Length)
        {
            int found = text[begin..].IndexOfAnyInRange('\udc80', '\udcff');
            if (found < 0) return -1;
            int at = begin + found;
            if (at == 0 || !char.IsHighSurrogate(text[at - 1])) return at;
            begin = at + 1;
        }
        return -1;
    }
}
