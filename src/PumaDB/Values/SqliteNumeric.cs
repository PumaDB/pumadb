using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace PumaDB.Values;

/// <summary>Culture-independent numeric primitives from SQLite 3.54.0 util.c.</summary>
public static partial class SqliteNumeric
{
    private const ulong MantissaLimit = (ulong.MaxValue - 9) / 10;
    private static bool Digit(byte b) => (uint)(b - '0') < 10;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Space(byte b) => (uint)(b - 9) <= 4 || b == 32;

    /// <summary>sqlite3AtoF status bits: 1 valid prefix, 2 decimal/exponent, 4 exact zero,
    /// 8 truncated mantissa; a negative status denotes trailing syntax. NUL terminates parsing.</summary>
    public static int ParseReal(ReadOnlySpan<byte> input, out double result)
    {
        int i = 0, state = 0, exponent = 0;
        ulong mantissa = 0;
        // util.c sqlite3AtoF admits an ordinary leading digit before testing
        // whitespace/signs. Keep each bounded digit load and its subtraction
        // together, and mark a decimal run once instead of once per digit.
        uint digit = input.IsEmpty ? 10U : (uint)(input[0] - '0');
        bool negative = false;
        if (digit >= 10)
        {
            while ((uint)i < (uint)input.Length && Space(input[i])) i++;
            negative = (uint)i < (uint)input.Length && input[i] == '-';
            if ((uint)i < (uint)input.Length && input[i] is (byte)'+' or (byte)'-') i++;
            digit = (uint)i < (uint)input.Length ? (uint)(input[i] - '0') : 10U;
        }
        if (digit < 10)
        {
            state = 1;
            mantissa = digit; i++;
            // Any 18-digit integer is below MantissaLimit. Bound this first
            // run once instead of materializing/testing the 64-bit threshold
            // after every ordinary digit. Longer inputs retain truncation rules.
            ReadOnlySpan<byte> shortDigits = input.Slice(i, Math.Min(17, input.Length - i));
            int n = 0;
            while (n < shortDigits.Length && (digit = (uint)(shortDigits[n] - '0')) < 10)
            { mantissa = mantissa * 10 + digit; n++; }
            i += n;
            if (n == 17)
            {
                while ((uint)i < (uint)input.Length && (digit = (uint)(input[i] - '0')) < 10)
                {
                    mantissa = mantissa * 10 + digit; i++;
                    if (mantissa >= MantissaLimit)
                    {
                        state = 9;
                        while ((uint)i < (uint)input.Length && Digit(input[i])) { i++; exponent++; }
                        break;
                    }
                }
            }
        }
        if ((uint)i < (uint)input.Length && input[i] == '.')
        {
            i++;
            if ((uint)i < (uint)input.Length && (digit = (uint)(input[i] - '0')) < 10)
            {
                state |= 1;
                do
                {
                    if (mantissa < MantissaLimit) { mantissa = mantissa * 10 + digit; exponent--; }
                    else state = 11;
                    i++;
                } while ((uint)i < (uint)input.Length && (digit = (uint)(input[i] - '0')) < 10);
            }
            else if (state == 0) { result = 0; return 0; }
            state |= 2;
        }
        else if (state == 0) { result = 0; return 0; }

        if ((uint)i < (uint)input.Length && input[i] is (byte)'e' or (byte)'E')
        {
            i++;
            bool negExponent = (uint)i < (uint)input.Length && input[i] == '-';
            if ((uint)i < (uint)input.Length && input[i] is (byte)'+' or (byte)'-') i++;
            if ((uint)i < (uint)input.Length && (digit = (uint)(input[i] - '0')) < 10)
            {
                int exp = (int)digit; i++;
                state |= 2;
                while ((uint)i < (uint)input.Length && (digit = (uint)(input[i] - '0')) < 10)
                { exp = Math.Min(10000, exp * 10 + (int)digit); i++; }
                exponent += negExponent ? -exp : exp;
            }
            else i--;
        }
        if (mantissa == 0) { result = 0; state |= 4; }
        else result = DecimalToBinary(mantissa, exponent);
        if (negative) result = -result;
        while ((uint)i < (uint)input.Length && Space(input[i])) i++;
        // Like sqlite3AtoF, parsing stops at a NUL without a preliminary scan
        // across the input. Every digit/space loop already stops on that byte.
        return i == input.Length || input[i] == 0 ? state : (-16 | state);
    }

    /// <summary>Integer prefix conversion. Saturates on overflow; ignores exponent/hex notation.</summary>
    public static long ParseInteger(ReadOnlySpan<byte> text, out bool fullMatch, out bool overflow)
    {
        int i = 0;
        while (i < text.Length && Space(text[i])) i++;
        bool negative = i < text.Length && text[i] == '-';
        if (i < text.Length && text[i] is (byte)'+' or (byte)'-') i++;
        int start = i;
        ulong n = 0, limit = negative ? 0x8000000000000000UL : long.MaxValue;
        overflow = false;
        while (i < text.Length && Digit(text[i]))
        {
            uint d = (uint)(text[i++] - '0');
            if (n > (limit - d) / 10) { overflow = true; n = limit; }
            else if (!overflow) n = n * 10 + d;
        }
        bool digits = i != start;
        while (i < text.Length && Space(text[i])) i++;
        fullMatch = digits && !overflow && i == text.Length;
        return negative ? unchecked(-(long)n) : (long)n;
    }

    // Ports of powerOfTen, sqlite3Multiply128/160, sqlite3Fp10Convert2, sqlite3Fp2Convert10.
    private static int Power10To2(int p) => (p * 108853) >> 15;
    private static int Power2To10(int p) => (p * 78913) >> 18;
    private static ulong Multiply(ulong a, ulong b, out ulong low)
    {
        UInt128 r = (UInt128)a * b;
        low = (ulong)r;
        return (ulong)(r >> 64);
    }
    private static ulong PowerOfTen(int p, out uint low)
    {
        if (p == -1) { low = ScaleLow[13]; return ScalePowers[13]; }
        if (p is >= 0 and < 27) { low = 0; return BasePowers[p]; }
        int group = Math.DivRem(p, 27, out int n);
        if (n < 0) { group--; n += 27; }
        ulong s = ScalePowers[group + 13];
        low = ScaleLow[group + 13];
        if (n == 0) return s;
        UInt128 r = (UInt128)s * BasePowers[n] + (((UInt128)low * BasePowers[n]) >> 32);
        ulong x = (ulong)(r >> 64);
        low = (uint)(r >> 32);
        if ((x & (1UL << 63)) == 0) { x = (x << 1) | (low >> 31); low = (low << 1) | 1; }
        return x;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static double DecimalToBinary(ulong d, int p)
    {
        // Both operands are exact binary64 integers in this range. One IEEE
        // multiplication/division therefore gives the correctly rounded value,
        // avoiding the general 128-bit power/rounding path for ordinary numbers.
        // Powers through 10^22 are exact (their odd part fits in 53 bits).
        if (p == 0) return d;
        if (d <= 9007199254740992UL && p is >= -22 and <= 22)
        {
            ReadOnlySpan<double> powers = [1, 10, 100, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11,
                1e12, 1e13, 1e14, 1e15, 1e16, 1e17, 1e18, 1e19, 1e20, 1e21, 1e22];
            return p < 0 ? d / powers[-p] : d * powers[p];
        }
        return DecimalToBinarySlow(d, p);
    }

    private static double DecimalToBinarySlow(ulong d, int p)
    {
        if (d == 0 || p < -348) return 0;
        if (p > 347) return double.PositiveInfinity;
        int b = 64 - BitOperations.LeadingZeroCount(d), lp = Power10To2(p), e = 53 - b - lp;
        if (e > 1074) { if (e >= 1130) return 0; e = 1074; }
        int s = -(e - (64 - b) + lp + 3);
        ulong highPower = PowerOfTen(p, out uint lowPower);
        if (lowPower != 0) { highPower++; lowPower = ~lowPower; }
        ulong x = d << (64 - b), hi = Multiply(x, highPower, out ulong lo), sticky = 1;
        uint mid1 = (uint)(lo >> 32);
        if ((hi & ((1UL << s) - 1)) == 0)
        {
            uint mid2 = (uint)(Multiply(x, (ulong)lowPower << 32, out _) >> 32);
            sticky = unchecked(mid1 - mid2) > 1 ? 1UL : 0;
            hi -= mid1 < mid2 ? 1UL : 0;
        }
        ulong u = (hi >> s) | sticky;
        if (u >= (1UL << 55) - 2) { u = (u >> 1) | (u & 1); e--; }
        ulong m = (u + 1 + ((u >> 2) & 1)) >> 2;
        if (e <= -972) return double.PositiveInfinity;
        if ((m & (1UL << 52)) != 0) m = (m & ~(1UL << 52)) | ((ulong)(1075 - e) << 52);
        return BitConverter.UInt64BitsToDouble(m);
    }

    /// <summary>round(X,Y), using the pinned printf decimal conversion and half-away decimal rounding.</summary>
    public static double Round(double value, int digits)
    {
        digits = Math.Clamp(digits, 0, 30);
        if (!double.IsFinite(value) || Math.Abs(value) > 4503599627370496d) return value;
        if (digits == 0) return (long)(value + (value < 0 ? -0.5 : 0.5));
        if (value == 0) return value;
        bool negative = value < 0;
        ulong mantissa = BitConverter.DoubleToUInt64Bits(Math.Abs(value));
        int exponent = (int)((mantissa >> 52) & 0x7ff);
        mantissa &= 0x000fffffffffffff;
        if (exponent == 0) { int n = BitOperations.LeadingZeroCount(mantissa); mantissa <<= n; exponent = -1074 - n; }
        else { mantissa = (mantissa << 11) | (1UL << 63); exponent -= 1086; }
        int power = 17 - Power2To10(exponent + 63);
        ulong high = Multiply(mantissa, PowerOfTen(power, out _), out _);
        high >>= -(exponent + Power10To2(power) + 2);
        ulong decimalMantissa = (high + ((high << 1) & 2)) >> 1;
        int discard = power - digits;
        if (discard <= 0) return value;
        if (discard >= 20) return negative ? -0.0 : 0.0;
        ulong divisor = 1;
        for (int i = 0; i < discard; i++) divisor *= 10;
        ulong rounded = decimalMantissa / divisor;
        if (decimalMantissa % divisor >= divisor / 2) rounded++;
        double result = DecimalToBinary(rounded, -digits);
        return negative ? -result : result;
    }

    /// <summary>SQLite's default %!.17g rendering, including its deliberate rounding and reduction rules.</summary>
    public static string FormatReal(double value)
    {
        if (value == 0) return "0.0";
        if (double.IsPositiveInfinity(value)) return "Inf";
        if (double.IsNegativeInfinity(value)) return "-Inf";
        if (double.IsNaN(value)) return "NaN";
        bool negative = value < 0;
        double r = Math.Abs(value);
        ulong v = BitConverter.DoubleToUInt64Bits(r);
        int e = (int)((v >> 52) & 0x7ff);
        v &= 0x000fffffffffffff;
        if (e == 0) { int n = BitOperations.LeadingZeroCount(v); v <<= n; e = -1074 - n; }
        else { v = (v << 11) | (1UL << 63); e -= 1086; }
        int p = 17 - Power2To10(e + 63);
        ulong h = Multiply(v, PowerOfTen(p, out _), out _);
        h >>= -(e + Power10To2(p) + 2);
        v = (h + ((h << 1) & 2)) >> 1;
        Span<char> digits = stackalloc char[24];
        v.TryFormat(digits[1..], out int length, provider: CultureInfo.InvariantCulture);
        int start = 1, dp = length - p, round = 17;
        if (length > round)
        {
            if (digits[start + 15] == '9' && digits[start + 14] == '9')
            {
                int j = 14;
                while (j > 0 && digits[start + j - 1] == '9') j--;
                ulong reduced = 0;
                for (int k = 0; k < j; k++) reduced = reduced * 10 + (uint)(digits[start + k] - '0');
                reduced++;
                if (r == DecimalToBinary(reduced, -p + length - j)) round = j + 1;
            }
            else if (dp >= length || (digits[start + 15] == '0' && digits[start + 14] == '0' && digits[start + 13] == '0'))
            {
                int j = 13;
                while (j > 1 && digits[start + j - 1] == '0') j--;
                ulong reduced = 0;
                for (int k = 0; k < j; k++) reduced = reduced * 10 + (uint)(digits[start + k] - '0');
                if (r == DecimalToBinary(reduced, -p + length - j)) round = j + 1;
            }
            length = round;
            if (digits[start + round] >= '5')
            {
                int j = round - 1;
                while (j >= 0 && digits[start + j] == '9') { digits[start + j] = '0'; j--; }
                if (j < 0) { digits[--start] = '1'; length++; dp++; }
                else digits[start + j]++;
            }
        }
        while (length > 1 && digits[start + length - 1] == '0') length--;
        string significant = new(digits.Slice(start, length));
        string rendered;
        int exponent = dp - 1;
        if (exponent < -4 || exponent > 16)
            rendered = significant[0] + "." + (length == 1 ? "0" : significant[1..])
                + "e" + (exponent < 0 ? "-" : "+") + Math.Abs(exponent).ToString("D2", CultureInfo.InvariantCulture);
        else if (dp <= 0) rendered = "0." + new string('0', -dp) + significant;
        else if (dp >= length) rendered = significant + new string('0', dp - length) + ".0";
        else rendered = significant.Insert(dp, ".");
        return negative ? "-" + rendered : rendered;
    }
}
