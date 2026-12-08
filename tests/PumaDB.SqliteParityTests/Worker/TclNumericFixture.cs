using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    // These are independent test oracles, not product decimal functions.
    // SQLite's ext/misc/decimal.c supplies the native side of the same tests.
    private void RegisterDecimalFixture(string database)
    {
        void Register(string name, int arity, ScalarFunction callback) =>
            _callbacks[(database, name, arity)] = _databases[database].RegisterScalar(
                name, arity, callback, FunctionFlags.Deterministic | FunctionFlags.Innocuous);
        Register("decimal_sub", 2, (context, args) =>
        {
            if (args[0].Type == StorageClass.Null || args[1].Type == StorageClass.Null) return;
            var a = ExactDecimal.Parse(args[0].GetText());
            var b = ExactDecimal.Parse(args[1].GetText());
            int scale = Math.Max(a.Scale, b.Scale);
            context.SetText(new ExactDecimal(a.Coefficient * BigInteger.Pow(10, scale - a.Scale) -
                b.Coefficient * BigInteger.Pow(10, scale - b.Scale), scale).Plain());
        });
        foreach (string name in new[] { "decimal", "decimal_exp" })
        foreach (int arity in new[] { 1, 2 })
            Register(name, arity, (context, args) =>
            {
                if (args[0].Type == StorageClass.Null) return;
                ExactDecimal value = args[0].Type == StorageClass.Real ?
                    ExactDecimal.FromDouble(args[0].ToReal()) : ExactDecimal.Parse(args[0].GetText());
                int digits = args.Length == 2 ? Math.Max(0, checked((int)args[1].ToInteger())) : 0;
                if (digits > 0) value = value.Round(digits);
                context.SetText(name == "decimal" ? value.Plain() : value.Scientific(digits));
            });
        Send(new { kind = "result", code = 0 });
    }

    private void RegisterFloatingReference(string database)
    {
        _callbacks[(database, "strtod", 1)] = _databases[database].RegisterScalar("strtod", 1,
            (context, args) =>
            {
                if (args[0].Type != StorageClass.Null) context.SetResult(CRuntimeStrtod.Value(args[0].GetText(), 0));
            });
        foreach (int arity in new[] { 1, 2 })
            _callbacks[(database, "dtostr", arity)] = _databases[database].RegisterScalar("dtostr", arity,
                (context, args) =>
                {
                    int precision = args.Length == 2 ? Math.Clamp(unchecked((int)args[1].ToInteger()), 1, 350) : 26;
                    double number = args[0].ToReal();
                    string text = number.ToString("e" + precision, CultureInfo.InvariantCulture);
                    int exponent = text.IndexOf('e');
                    if (exponent >= 0)
                    {
                        int power = int.Parse(text.AsSpan(exponent + 1), CultureInfo.InvariantCulture);
                        text = text[..exponent] + "e" + (power < 0 ? "-" : "+") + Math.Abs(power).ToString("D2", CultureInfo.InvariantCulture);
                    }
                    if (BitConverter.DoubleToInt64Bits(number) >= 0) text = "+" + text;
                    context.SetText(text);
                }, FunctionFlags.Deterministic | FunctionFlags.Innocuous);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate double Strtod([MarshalAs(UnmanagedType.LPUTF8Str)] string text, nint end);
    private static readonly Lazy<Strtod> CRuntimeStrtod = new(() =>
    {
        // Same independent C runtime oracle as test1.c/shell.c. This test-only
        // callback never calls the product's own numeric conversion routines.
        nint library = NativeLibrary.Load(OperatingSystem.IsWindows() ? "ucrtbase.dll" :
            OperatingSystem.IsMacOS() ? "/usr/lib/libSystem.B.dylib" : "libc.so.6");
        return Marshal.GetDelegateForFunctionPointer<Strtod>(NativeLibrary.GetExport(library, "strtod"));
    });

    private readonly record struct ExactDecimal(BigInteger Coefficient, int Scale)
    {
        internal static ExactDecimal Parse(string text)
        {
            text = text.Trim();
            int exponentAt = text.IndexOfAny(['e', 'E']);
            int exponent = exponentAt < 0 ? 0 : int.Parse(text.AsSpan(exponentAt + 1), CultureInfo.InvariantCulture);
            if (exponentAt >= 0) text = text[..exponentAt];
            int point = text.IndexOf('.');
            int scale = (point < 0 ? 0 : text.Length - point - 1) - exponent;
            BigInteger coefficient = BigInteger.Parse(text.Replace(".", "", StringComparison.Ordinal), CultureInfo.InvariantCulture);
            if (scale < 0) return new(coefficient * BigInteger.Pow(10, -scale), 0);
            return new(coefficient, scale);
        }

        internal static ExactDecimal FromDouble(double number)
        {
            ulong bits = BitConverter.DoubleToUInt64Bits(number);
            int exponent = (int)((bits >> 52) & 2047);
            if (exponent == 2047) throw new InvalidDataException("Non-finite decimal oracle input");
            BigInteger significand = bits & 0x000fffffffffffffUL;
            if (exponent != 0) significand += BigInteger.One << 52;
            exponent = exponent == 0 ? -1074 : exponent - 1075;
            if ((bits >> 63) != 0) significand = -significand;
            return exponent >= 0 ? new(significand << exponent, 0) :
                new(significand * BigInteger.Pow(5, -exponent), -exponent);
        }

        internal ExactDecimal Round(int digits)
        {
            int remove = BigInteger.Abs(Coefficient).ToString(CultureInfo.InvariantCulture).Length - digits;
            if (remove <= 0) return this;
            BigInteger divisor = BigInteger.Pow(10, remove);
            BigInteger rounded = BigInteger.DivRem(BigInteger.Abs(Coefficient), divisor, out var remainder);
            if (remainder * 2 >= divisor) rounded++;
            return new(rounded * divisor * Coefficient.Sign, Scale);
        }

        internal string Plain()
        {
            string digits = BigInteger.Abs(Coefficient).ToString(CultureInfo.InvariantCulture).PadLeft(Scale + 1, '0');
            if (Scale > 0) digits = digits.Insert(digits.Length - Scale, ".");
            return Coefficient.Sign < 0 ? "-" + digits : digits;
        }

        internal string Scientific(int minimumDigits)
        {
            string digits = BigInteger.Abs(Coefficient).ToString(CultureInfo.InvariantCulture);
            int exponent = Coefficient.IsZero ? 0 : digits.Length - Scale - 1;
            int length = digits.Length;
            while (length > Math.Max(1, minimumDigits) && digits[length - 1] == '0') length--;
            digits = digits[..length];
            return (Coefficient.Sign < 0 ? "-" : "+") + digits[0] + "." +
                (digits.Length == 1 ? "0" : digits[1..]) + "e" + (exponent < 0 ? "-" : "+") +
                Math.Abs(exponent).ToString("D2", CultureInfo.InvariantCulture);
        }
    }

    private void RegisterNumericRandom(string database, ulong seed)
    {
        if (seed == 0) throw new InvalidDataException("xorshift64* requires a nonzero seed");
        ulong state = seed, count = 0, digest = 14695981039346656037UL;
        _callbacks[(database, "_m19_random", 0)] = _databases[database].RegisterScalar("_m19_random", 0, (context, _) =>
        {
            state ^= state >> 12; state ^= state << 25; state ^= state >> 27;
            ulong raw = unchecked(state * 2685821657736338717UL);
            long result = (long)(raw & long.MaxValue);
            if ((raw >> 63) != 0) result = -result;
            ulong bytes = unchecked((ulong)result);
            for (int i = 0; i < 8; i++) { digest = unchecked((digest ^ (byte)bytes) * 1099511628211UL); bytes >>= 8; }
            count++;
            context.SetResult(result);
        });
        _callbacks[(database, "_m19_random_state", 0)] = _databases[database].RegisterScalar("_m19_random_state", 0,
            (context, _) => context.SetText(count.ToString(CultureInfo.InvariantCulture) + ":" + digest.ToString("x16", CultureInfo.InvariantCulture)));
        Send(new { kind = "result", code = 0 });
    }
}
