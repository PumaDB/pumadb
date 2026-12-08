using System.Text;
using System.Runtime.InteropServices;
using PumaDB.Core;

namespace PumaDB.Sql;

// A single owned token vector serves the lexer, parameter assignment and
// semantic parser. Only internal construction can mutate it; public list views
// are read-only and never expose spare capacity or pooled storage.
internal sealed class SqlTokenList(int capacity) : IReadOnlyList<SqlToken>, IList<SqlToken>
{
    private SqlToken[] _tokens = new SqlToken[capacity];
    public int Count { get; private set; }
    public SqlToken this[int index] => (uint)index < (uint)Count ? _tokens[index] : throw new ArgumentOutOfRangeException(nameof(index));
    internal Span<SqlToken> MutableSpan => _tokens.AsSpan(0, Count);
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Append(in SqlToken token)
    {
        int count = Count;
        if (count == _tokens.Length) Grow();
        _tokens[count] = token; Count = count + 1;
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private void Grow() => Array.Resize(ref _tokens, checked(Math.Max(4, _tokens.Length * 2)));
    internal static ReadOnlySpan<SqlToken> AsSpan(IReadOnlyList<SqlToken> tokens) => tokens switch
    {
        SqlTokenList owned => owned.MutableSpan,
        List<SqlToken> list => CollectionsMarshal.AsSpan(list),
        SqlToken[] array => array,
        _ => tokens.ToArray()
    };
    public Enumerator GetEnumerator() => new(this);
    IEnumerator<SqlToken> IEnumerable<SqlToken>.GetEnumerator() => GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    internal struct Enumerator(SqlTokenList tokens) : IEnumerator<SqlToken>
    {
        private int _index = -1;
        public readonly SqlToken Current => (uint)_index < (uint)tokens.Count ? tokens[_index] : throw new InvalidOperationException();
        readonly object System.Collections.IEnumerator.Current => Current;
        public bool MoveNext()
        {
            int next = _index + 1;
            if ((uint)next < (uint)tokens.Count) { _index = next; return true; }
            _index = tokens.Count; return false;
        }
        public void Reset() => _index = -1;
        public readonly void Dispose() { }
    }
    bool ICollection<SqlToken>.IsReadOnly => true;
    SqlToken IList<SqlToken>.this[int index] { get => this[index]; set => throw new NotSupportedException(); }
    void ICollection<SqlToken>.Add(SqlToken item) => throw new NotSupportedException();
    void ICollection<SqlToken>.Clear() => throw new NotSupportedException();
    bool ICollection<SqlToken>.Remove(SqlToken item) => throw new NotSupportedException();
    void IList<SqlToken>.Insert(int index, SqlToken item) => throw new NotSupportedException();
    void IList<SqlToken>.RemoveAt(int index) => throw new NotSupportedException();
    int IList<SqlToken>.IndexOf(SqlToken item) => MutableSpan.IndexOf(item);
    bool ICollection<SqlToken>.Contains(SqlToken item) => MutableSpan.Contains(item);
    void ICollection<SqlToken>.CopyTo(SqlToken[] array, int arrayIndex)
    {
        ArgumentNullException.ThrowIfNull(array);
        MutableSpan.CopyTo(array.AsSpan(arrayIndex));
    }
}

/// <summary>A token range in UTF-8 bytes, matching sqlite3_error_offset and prepare tails.</summary>
public readonly record struct SqlToken(SqlTokenKind Kind, string Text, int Start, int Length, int ParameterIndex = 0)
{
    public int End => Start + Length;
    public bool Is(string text) => Text.Equals(text, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Lossless grammar reduction. Production is -1 for a terminal.</summary>
public sealed record SqlSyntaxNode(string Symbol, int Production, IReadOnlyList<SqlSyntaxNode> Children, SqlToken? Token = null)
{
    public string? ProductionText => Production < 0 ? null : SqlGrammar.yyRuleName[Production];
}

public sealed class ParsedSqlStatement
{
    internal ParsedSqlStatement(string sql, IReadOnlyList<SqlToken> tokens, SqlSyntaxNode? syntax, int tail,
        int parameterCount, IReadOnlyDictionary<string, int> parameters)
    { Sql = sql; Tokens = tokens; Syntax = syntax; TailOffset = tail; ParameterCount = parameterCount; Parameters = parameters; }
    public string Sql { get; }
    public IReadOnlyList<SqlToken> Tokens { get; }
    public SqlSyntaxNode? Syntax { get; }
    public int TailOffset { get; }
    public int ParameterCount { get; }
    public IReadOnlyDictionary<string, int> Parameters { get; }
    public bool IsEmpty => Tokens.Count == 0;
}

public sealed class SqlParseException : Exception
{
    public SqlParseException(string message, int offset, ResultCode code = ResultCode.Error) : base(message)
    { ErrorOffset = offset; Code = code; }
    public int ErrorOffset { get; }
    public ResultCode Code { get; }
    internal int TailOffset { get; init; } = -1;
}

public static class SqlText
{
    public static string UnquoteIdentifier(string text)
    {
        if (text.Length < 2) return text;
        char first = text[0], last = text[^1];
        if (first == '[' && last == ']') return text[1..^1];
        if ((first is '\'' or '"' or '`') && first == last)
            return first switch
            {
                '\'' => text[1..^1].Replace("''", "'", StringComparison.Ordinal),
                '"' => text[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal),
                _ => text[1..^1].Replace("``", "`", StringComparison.Ordinal)
            };
        return text;
    }
    public static string UnquoteString(string text) => UnquoteIdentifier(text);
    public static string SliceUtf8(string sql, int start, int length)
    {
        ArgumentNullException.ThrowIfNull(sql);
        if ((uint)start <= (uint)sql.Length && (uint)length <= (uint)(sql.Length - start) &&
            Ascii.IsValid(sql.AsSpan(0, start + length))) return sql.Substring(start, length);
        return SqlUtf8.GetString(SqlUtf8.GetBytes(sql).AsSpan(start, length));
    }
    internal static string ExpressionSpanUtf8(string sql, int start, int end)
    {
        int limit = end < 0 ? sql.Length : end;
        if ((uint)limit <= (uint)sql.Length && Ascii.IsValid(sql.AsSpan(0, limit)))
        {
            while (limit > start && IsSpace(sql[limit - 1])) limit--;
            return sql.Substring(start, limit - start);
        }
        byte[] utf8 = SqlUtf8.GetBytes(sql);
        limit = end < 0 ? utf8.Length : end;
        while (limit > start && IsSpace((char)utf8[limit - 1])) limit--;
        return SqlUtf8.GetString(utf8.AsSpan(start, limit - start));

        static bool IsSpace(char c) => c is ' ' or '\t' or '\n' or '\r' or '\f' or '\v';
    }
}
