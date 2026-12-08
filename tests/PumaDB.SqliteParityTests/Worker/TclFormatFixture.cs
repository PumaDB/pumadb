using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PumaDB.Api;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    // C varargs use separate integer, floating-point and pointer argument
    // classes. Translate that test-fixture ABI into ordered SQL-value arguments
    // while invoking the real public formatter for all formatting work.
    private void FormatFixture(JsonElement request)
    {
        string method = request.GetProperty("method").GetString()!;
        string[] args = request.GetProperty("args").EnumerateArray().Select(x => x.GetString()!).ToArray();
        if (method == "sqlite3_mprintf_n_test")
        {
            using var builder = new SqlTextBuilder();
            builder.AppendFormat("%s", SqlValue.FromText(args[0]));
            Send(new { kind = "result", code = 0, value = builder.Length.ToString(CultureInfo.InvariantCulture) });
            return;
        }
        if (method == "sqlite3_mprintf_z_test")
        {
            using var builder = new SqlTextBuilder();
            foreach (string text in args.Skip(1)) builder.AppendFormat("%s%s", SqlValue.FromText(args[0]), SqlValue.FromText(text));
            Send(new { kind = "result", code = 0, value = Encoding.UTF8.GetString(builder.Value) });
            return;
        }
        int size = method.StartsWith("sqlite3_snprintf_", StringComparison.Ordinal) ? int.Parse(args[0], CultureInfo.InvariantCulture) : -1;
        int start = size < 0 ? 0 : 1;
        string format = args[start];
        string flavor = method[(method.LastIndexOf('_') + 1)..];
        var integers = new Queue<long>();
        var reals = new Queue<double>();
        var strings = new Queue<SqlValue>();
        static long Integer(string text) => text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? unchecked((long)ulong.Parse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture))
            : long.Parse(text, CultureInfo.InvariantCulture);
        string[] values = args[(start + 1)..];
        switch (flavor)
        {
            case "int": case "int64": case "long":
                foreach (string text in values) integers.Enqueue(flavor == "int64" ? Integer(text) : unchecked((int)Integer(text)));
                break;
            case "str": case "double":
                integers.Enqueue(unchecked((int)Integer(values[0])));
                integers.Enqueue(unchecked((int)Integer(values[1])));
                if (flavor == "str") strings.Enqueue(values.Length == 2 ? SqlValue.Null : SqlValue.FromText(values[2]));
                else reals.Enqueue(TestDouble(values[2]));
                break;
            case "stronly": strings.Enqueue(SqlValue.FromText(values[0])); break;
            case "scaled": reals.Enqueue(TestDouble(values[0]) * TestDouble(values[1])); break;
            case "hexdouble": reals.Enqueue(BitConverter.UInt64BitsToDouble(ulong.Parse(values[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture))); break;
            default: throw new InvalidDataException("Unmapped C formatting helper: " + method);
        }
        var ordered = new List<SqlValue>();
        foreach (Match conversion in Regex.Matches(format, @"%[-+ #0!,]*(\*|[0-9]*)(?:\.(\*|[0-9]*))?(ll|l)?(.)", RegexOptions.CultureInvariant))
        {
            char type = conversion.Groups[4].Value[0];
            if (type == '%') continue;
            if (conversion.Groups[1].Value == "*") ordered.Add(SqlValue.FromInteger(integers.Dequeue()));
            if (conversion.Groups[2].Value == "*") ordered.Add(SqlValue.FromInteger(integers.Dequeue()));
            if ("diuoxXpcr".Contains(type))
            {
                long value = integers.Dequeue();
                if (type == 'c') ordered.Add(SqlValue.FromText(new string((char)(byte)value, 1)));
                else ordered.Add(SqlValue.FromInteger(flavor == "long" || flavor != "int64" && "uoxXp".Contains(type) ? unchecked((uint)value) : value));
            }
            else if ("fFeEgG".Contains(type))
            {
                double value = reals.Dequeue();
                if (double.IsNaN(value)) throw new InvalidDataException("C NaN formatting requires the explicit SQL-NULL dual contract");
                ordered.Add(SqlValue.FromReal(value));
            }
            else if ("szqQwjJ".Contains(type)) ordered.Add(strings.Dequeue());
            else break; // SQLite stops on an unknown conversion.
        }
        string result;
        if (size >= 0)
        {
            byte[] destination = Encoding.ASCII.GetBytes("abcdefghijklmnopqrstuvwxyz\0" + new string('\0', Math.Max(0, size - 26)));
            SqliteUtilities.Format(destination.AsSpan(0, size), format, ordered.ToArray());
            int nul = Array.IndexOf(destination, (byte)0);
            result = Encoding.UTF8.GetString(destination.AsSpan(0, nul < 0 ? destination.Length : nul));
        }
        else result = SqliteUtilities.Format(format, ordered.ToArray());
        Send(new { kind = "result", code = 0, value = result });
    }
}
