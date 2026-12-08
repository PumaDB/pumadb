using System.Buffers.Binary;

namespace PumaDB.SqliteParity;

public static class FuzzInput
{
    public static bool IsCombined(ReadOnlySpan<byte> input)
    {
        if (input.Length > 4 && input.StartsWith("\n--\n"u8)) return true;
        Span<byte> digits = stackalloc byte[8]; int count = 0;
        foreach (byte value in input)
        {
            if (Hex(value) >= 0) digits[count++] = value;
            if (count == 8) break;
        }
        return count == 8 && digits.SequenceEqual("53514c69"u8);
    }

    public sealed record Decoded(byte[] Image, byte[] Sql, int Offset, uint Flags, uint Optimizations);
    public static Decoded? Decode(ReadOnlySpan<byte> input)
    {
        if (input.Length < 4) return null;
        byte[] image = new byte[4096]; uint k = 0; int maximum = 0, high = 0, i = 0;
        for (; i < input.Length; i++)
        {
            int digit = Hex(input[i]);
            if (digit >= 0)
            {
                k = unchecked(k + 1);
                if ((k & 1) != 0) high = digit * 16;
                else
                {
                    uint j = unchecked(k / 2 - 1);
                    if (j >= 10_000_000) return null;
                    if (j >= image.Length) Array.Resize(ref image, Math.Min(10_000_000, Math.Max(image.Length * 2, ((int)j + 4096) & ~4095)));
                    maximum = Math.Max(maximum, Math.Min(10_000_000, ((int)j + 4095) & ~4095));
                    image[j] = (byte)(high + digit);
                }
            }
            else if (input[i] == '[' && i < input.Length - 3)
            {
                uint offset = 0; int end = i + 1;
                for (; end < input.Length && Hex(input[end]) is int h && h >= 0; end++) offset = unchecked(offset * 16 + (uint)h);
                if (end < input.Length && input[end] == ']') { k = unchecked(2 * offset); i = end; }
            }
            else if (input[i] == '\n' && i < input.Length - 4 && input[i..].StartsWith("\n--\n"u8))
            { i += 4; break; }
        }
        Array.Resize(ref image, maximum);
        return new(image, input[i..].ToArray(), i,
            maximum >= 76 ? BinaryPrimitives.ReadUInt32BigEndian(image.AsSpan(72)) : 0,
            maximum >= 80 ? BinaryPrimitives.ReadUInt32BigEndian(image.AsSpan(76)) : 0);
    }

    private static int Hex(byte value) => value switch
    { >= (byte)'0' and <= (byte)'9' => value - '0', >= (byte)'a' and <= (byte)'f' => value - 'a' + 10,
      >= (byte)'A' and <= (byte)'F' => value - 'A' + 10, _ => -1 };
}
