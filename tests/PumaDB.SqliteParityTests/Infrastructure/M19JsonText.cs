using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PumaDB.SqliteParityTests;

// Tcl 8.5 can produce lone UTF-16 surrogates. Keep those code units in
// original assertion evidence instead of normalizing them to U+FFFD.
internal static class M19JsonText
{
    internal static string Get(JsonElement value)
    {
        if(value.ValueKind!=JsonValueKind.String)return value.ToString();
        string raw=value.GetRawText();
        var text=new StringBuilder(raw.Length-2);
        for(int i=1;i<raw.Length-1;i++)
        {
            char c=raw[i];
            if(c!='\\'){text.Append(c);continue;}
            c=raw[++i];
            if(c=='u'){text.Append((char)Convert.ToInt32(raw.Substring(i+1,4),16));i+=4;}
            else text.Append(c switch{'"'=>'"','\\'=>'\\','/'=>'/','b'=>'\b','f'=>'\f','n'=>'\n','r'=>'\r','t'=>'\t',_=>throw new InvalidDataException("Invalid JSON escape")});
        }
        return text.ToString();
    }

    internal static string Hash(string text)
    {
        // Equivalent to Python's UTF-8 surrogatepass: scalar pairs encode as
        // four bytes; an unpaired code unit has its distinct three-byte form.
        using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> buffer=stackalloc byte[1024];int used=0;
        for(int i=0;i<text.Length;i++)
        {
            uint c=text[i];
            if(char.IsHighSurrogate((char)c) && i+1<text.Length && char.IsLowSurrogate(text[i+1]))
                c=(uint)char.ConvertToUtf32((char)c,text[++i]);
            if(used>buffer.Length-4){digest.AppendData(buffer[..used]);used=0;}
            if(c<0x80)buffer[used++]=(byte)c;
            else if(c<0x800){buffer[used++]=(byte)(0xc0|(c>>6));buffer[used++]=(byte)(0x80|(c&63));}
            else if(c<0x10000){buffer[used++]=(byte)(0xe0|(c>>12));buffer[used++]=(byte)(0x80|((c>>6)&63));buffer[used++]=(byte)(0x80|(c&63));}
            else{buffer[used++]=(byte)(0xf0|(c>>18));buffer[used++]=(byte)(0x80|((c>>12)&63));buffer[used++]=(byte)(0x80|((c>>6)&63));buffer[used++]=(byte)(0x80|(c&63));}
        }
        digest.AppendData(buffer[..used]);
        return Convert.ToHexStringLower(digest.GetHashAndReset());
    }
}
