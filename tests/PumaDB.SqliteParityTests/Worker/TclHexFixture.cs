using System.Text;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private void RegisterTestStringHex(string database)
    {
        foreach (string name in new[] { "hex8", "hex16" })
        {
            var key = (database, name, 1);
            _callbacks.TryGetValue(key, out var previous);
            _callbacks[key] = _databases[database].RegisterScalar(name, 1, (context, arguments) =>
            {
                string value = arguments[0].GetText();
                int nul = value.IndexOf('\0');
                if (nul >= 0) value = value[..nul];
                string result;
                if (name == "hex8")
                {
                    byte[] utf8 = Encoding.UTF8.GetBytes(value);
                    result = Convert.ToHexStringLower(utf8.AsSpan(0, Math.Min(98, utf8.Length)));
                }
                else
                {
                    // test1.c deliberately prints only the low byte of each
                    // native-endian UTF-16 code unit, with four hex digits.
                    var text = new StringBuilder(Math.Min(96, value.Length) * 4);
                    for (int i = 0; i < Math.Min(96, value.Length); i++)
                        text.Append(((int)value[i] & 255).ToString("x4", System.Globalization.CultureInfo.InvariantCulture));
                    result = text.ToString();
                }
                context.SetResult(SqlValue.FromText(result));
            });
            previous?.Dispose();
        }
        Send(new { kind = "result", code = 0, value = (int)ResultCode.Ok });
    }
}
