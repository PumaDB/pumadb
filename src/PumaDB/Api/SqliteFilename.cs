using System.Collections.ObjectModel;
using System.Globalization;
using PumaDB.Core;

namespace PumaDB.Api;

/// <summary>Owned URI/filename metadata. Does not expose an OS or SQLite file pointer.</summary>
public sealed class SqliteFilename
{
    public string Database { get; }
    public string Wal => Database+"-wal";
    public IReadOnlyDictionary<string,string> Parameters { get; }
    public SqliteFilename(string filename,bool uri=true)
    {
        Database = Parse(filename, uri, out var parameters);
        Parameters = new ReadOnlyDictionary<string,string>(parameters);
    }

    internal static string Parse(string filename, bool uri, out Dictionary<string,string> parameters)
    {
        ArgumentNullException.ThrowIfNull(filename);parameters=new(StringComparer.Ordinal);
        if(uri && filename.StartsWith("file:",StringComparison.Ordinal))
        {
            filename=filename[5..].Split('#',2)[0];int query=filename.IndexOf('?');
            if(query>=0)
            {
                foreach(string item in filename[(query+1)..].Split('&'))
                {
                    int equals=item.IndexOf('=');
                    string key=Decode(equals<0?item:item[..equals]);
                    if(key.Length!=0)parameters.TryAdd(key,Decode(equals<0?"":item[(equals+1)..]));
                }
                filename=filename[..query];
            }
            // main.c checks the literal authority before percent decoding.
            // An encoded localhost is not an accepted authority.
            if(filename.StartsWith("//",StringComparison.Ordinal))
            {
                int slash=filename.IndexOf('/',2);
                string authority=slash<0?filename[2..]:filename[2..slash];
                if(authority.Length!=0 && authority!="localhost")
                    throw new EngineException(ResultCode.Error,"invalid uri authority: "+authority);
                filename=slash<0?"":filename[slash..];
            }
            filename=Decode(filename);
        }
        return filename;
    }
    private static string Decode(string value)
    {
        value=Uri.UnescapeDataString(value);
        int zero=value.IndexOf('\0');
        return zero<0?value:value[..zero];
    }
    public string? Parameter(string name)=>Parameters.GetValueOrDefault(name);
    public bool Boolean(string name,bool defaultValue=false)
    {
        string? value=Parameter(name);if(value is null)return defaultValue;
        return ParseBoolean(value,defaultValue);
    }
    internal static bool ParseBoolean(string value,bool defaultValue)
    {
        if(value.Equals("yes",StringComparison.OrdinalIgnoreCase)||value.Equals("on",StringComparison.OrdinalIgnoreCase)||value.Equals("true",StringComparison.OrdinalIgnoreCase))return true;
        if(value.Equals("no",StringComparison.OrdinalIgnoreCase)||value.Equals("off",StringComparison.OrdinalIgnoreCase)||value.Equals("false",StringComparison.OrdinalIgnoreCase))return false;
        if(value.Length==0 || !char.IsAsciiDigit(value[0]))return defaultValue;
        // sqlite3GetBoolean calls sqlite3Atoi: accept a decimal/hex prefix,
        // but return false on 32-bit overflow instead of treating it as true.
        ReadOnlySpan<char> digits=value;
        bool hex=digits.StartsWith("0x",StringComparison.OrdinalIgnoreCase);
        if(hex)digits=digits[2..];
        int end=0;
        while(end<digits.Length && (hex?char.IsAsciiHexDigit(digits[end]):char.IsAsciiDigit(digits[end])))end++;
        return end!=0 && int.TryParse(digits[..end],hex?NumberStyles.AllowHexSpecifier:NumberStyles.None,
            CultureInfo.InvariantCulture,out int number) && number>0;
    }
    public long Int64(string name,long defaultValue=0)
    {
        string? value=Parameter(name);
        if(value is not null && value.StartsWith("0x",StringComparison.OrdinalIgnoreCase))
            return ulong.TryParse(value.AsSpan(2),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out ulong hex)?unchecked((long)hex):defaultValue;
        return long.TryParse(value,NumberStyles.Integer,CultureInfo.InvariantCulture,out long n)?n:defaultValue;
    }
}
