using System.Security.Cryptography;
using System.Text;
using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.Api;

/// <summary>Owned managed equivalents of SQLite's lexical, formatting and string utilities.</summary>
public static class SqliteUtilities
{
    public static IReadOnlyList<string> Keywords { get; } = Array.AsReadOnly(SqlGrammar.KeywordWords.Where(w=>w.Length!=0).Distinct(StringComparer.Ordinal).ToArray());
    public static bool IsKeyword(string word) => SqlGrammar.Keywords.ContainsKey(word);
    public static bool IsKeyword(ReadOnlySpan<byte> utf8) => IsKeyword(Encoding.UTF8.GetString(utf8));
    public static bool Complete(string sql) => SqlCompleteness.IsComplete(sql);
    public static bool Complete(ReadOnlySpan<byte> sqlUtf8) => Complete(Encoding.UTF8.GetString(sqlUtf8));
    public static long Incomplete(string sql) => SqlCompleteness.Incomplete(sql);
    public static long Incomplete(ReadOnlySpan<byte> sqlUtf8) => Incomplete(Encoding.UTF8.GetString(sqlUtf8));
    /// <summary>SQLite SQL-value printf semantics (%c takes text, %n is ignored; no native varargs/pointers).</summary>
    public static string Format(string format, params SqlValue[] arguments) => FormatUtf8(format, arguments).GetText();
    internal static SqlValue FormatUtf8(string format, ReadOnlySpan<SqlValue> arguments, int limit = 1_000_000_000)
    {
        int count=Encoding.UTF8.GetByteCount(format);
        Span<byte> utf8=count<=256?stackalloc byte[count]:new byte[count];
        Encoding.UTF8.GetBytes(format,utf8);
        return SqlitePrintf.Format(utf8,arguments,limit);
    }
    public static int Format(Span<byte> destination, string format, params SqlValue[] arguments)
    {
        var value = FormatUtf8(format, arguments); int count = Math.Min(value.ByteLength, Math.Max(0, destination.Length - 1));
        value.Bytes[..count].CopyTo(destination); if (!destination.IsEmpty) destination[count] = 0; return count;
    }
    public static int CompareIgnoreCase(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
    {
        int i = 0;
        while(i<left.Length && i<right.Length)
        {byte a=left[i],b=right[i];int c=SqliteText.FoldAscii(a)-SqliteText.FoldAscii(b);if(c!=0 || a==0 || b==0)return c;i++;}
        return (i<left.Length?SqliteText.FoldAscii(left[i]):0)-(i<right.Length?SqliteText.FoldAscii(right[i]):0);
    }
    public static bool Like(ReadOnlySpan<byte> pattern, ReadOnlySpan<byte> text, uint escape = uint.MaxValue)
        => PumaDB.Vm.ExpressionRuntime.MatchPattern(pattern, text, false, escape);
    public static bool Glob(ReadOnlySpan<byte> pattern, ReadOnlySpan<byte> text)
        => PumaDB.Vm.ExpressionRuntime.MatchPattern(pattern, text, true, uint.MaxValue);
    public static void Randomness(Span<byte> destination) => RandomNumberGenerator.Fill(destination);
    public static int Sleep(int milliseconds)
    { if(milliseconds<=0)return 0;var started=System.Diagnostics.Stopwatch.GetTimestamp();Thread.Sleep(milliseconds);return (int)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds; }
}

public enum StringResultMode { Copy, Transfer, Finish }

/// <summary>UTF-8 byte builder with sticky errors and SQLite COPY/XFER/FINISH ownership.</summary>
public sealed class SqlTextBuilder : IDisposable
{
    private byte[] _buffer = [];
    private int _length;
    private bool _disposed;
    public int MaximumBytes { get; }
    public ResultCode ErrorCode { get; private set; }
    public int Length { get { Check(); return _length; } }
    public ReadOnlySpan<byte> Value { get { Check(); return _buffer.AsSpan(0, _length); } }
    public SqlTextBuilder(int maximumBytes = 1_000_000_000) { ArgumentOutOfRangeException.ThrowIfNegative(maximumBytes); MaximumBytes = maximumBytes; }
    private void Check() => ObjectDisposedException.ThrowIf(_disposed, this);
    public void Append(ReadOnlySpan<byte> utf8)
    {
        Check(); if(ErrorCode!=ResultCode.Ok)return;
        if(utf8.Length>MaximumBytes-_length){Fail(ResultCode.TooBig);return;}
        try
        {
            if(_buffer.Length-_length<utf8.Length)Array.Resize(ref _buffer,(int)Math.Min(MaximumBytes,Math.Max((long)_length+utf8.Length,Math.Max(64L,(long)_buffer.Length*2))));
            utf8.CopyTo(_buffer.AsSpan(_length));_length+=utf8.Length;
        }
        catch(OutOfMemoryException){Fail(ResultCode.NoMemory);}
    }
    public void Append(string text) => Append(Encoding.UTF8.GetBytes(text));
    public void AppendFormat(string format, params SqlValue[] values)
    { Check();if(ErrorCode!=ResultCode.Ok)return;try{Append(SqliteUtilities.FormatUtf8(format,values,MaximumBytes-_length).Bytes);}catch(EngineException e){Fail(e.Code);} }
    public void Append(byte character, int count)
    { Check();ArgumentOutOfRangeException.ThrowIfNegative(count);if(ErrorCode!=ResultCode.Ok)return;if(count>MaximumBytes-_length){Fail(ResultCode.TooBig);return;}Span<byte> block=stackalloc byte[128];block.Fill(character);while(count>0){int n=Math.Min(count,block.Length);Append(block[..n]);count-=n;} }
    public void Truncate(int byteLength) { Check(); if(byteLength>=0 && byteLength<_length)_length=byteLength; }
    public void Reset() { Check();_length=0;ErrorCode=ResultCode.Ok; }
    private void Fail(ResultCode code) { ErrorCode=code;_length=0;_buffer=[]; }
    internal SqlValue Take(StringResultMode mode)
    {
        Check();if(mode is <StringResultMode.Copy or >StringResultMode.Finish)throw new ArgumentOutOfRangeException(nameof(mode));
        ResultCode error=ErrorCode;
        SqlValue result=_length==0?SqlValue.Null:mode==StringResultMode.Copy?SqlValue.FromText(Value):SqlValue.FromOwnedMemory(StorageClass.Text,_buffer.AsMemory(0,_length));
        if(mode!=StringResultMode.Copy){_buffer=[];Reset();if(mode==StringResultMode.Finish)Dispose();}
        if(error!=ResultCode.Ok)throw new EngineException(error,error==ResultCode.TooBig?"string or blob too big":"out of memory");
        return result;
    }
    public string? Finish() { var result=Take(StringResultMode.Finish);return result.Type==StorageClass.Null?null:result.GetText(); }
    public void Dispose(){_buffer=[];_length=0;_disposed=true;}
}
