using PumaDB.Extensions;
using PumaDB.Values;
namespace PumaDB.Api;
public sealed partial class Database
{
    private byte[]? _ftsLocaleHeader;
    internal SqlValue FtsLocale(SqlValue locale,SqlValue text)
    {
        var loc=locale.Cast(Affinity.Text);text=text.Cast(Affinity.Text);
        if(loc.ByteLength==0 || loc.Bytes[0]==0)return text;
        if(_ftsLocaleHeader is null){_ftsLocaleHeader=new byte[16];Random.Shared.NextBytes(_ftsLocaleHeader);}
        return SqlValue.FromOwnedBytes(StorageClass.Blob,[.._ftsLocaleHeader,..loc.Bytes,0,..text.Bytes]);
    }
    internal bool DecodeFtsLocale(SqlValue value,out SqlValue text,out string? locale)
    {
        text=value;locale=null;if(_ftsLocaleHeader is null || value.Type!=StorageClass.Blob || !value.Bytes.StartsWith(_ftsLocaleHeader))return false;
        var bytes=value.Bytes[16..];int at=bytes.IndexOf((byte)0);if(at<0)throw FtsConfig.Error("malformed fts5_locale value");locale=System.Text.Encoding.UTF8.GetString(bytes[..at]);text=SqlValue.FromText(bytes[(at+1)..]);return true;
    }
}
