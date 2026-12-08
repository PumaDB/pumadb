using System.Text;
using System.Runtime.CompilerServices;

namespace PumaDB.Sql;

/// <summary>Port of tokenize.c over managed text, retaining UTF-8 token offsets and the pinned keyword inventory.</summary>
public static class SqlTokenizer
{
    public static IReadOnlyList<SqlToken> Tokenize(string sql, bool includeTrivia = false)
    {
        var observer = new IgnoreTokens();
        return TokenizeCore(sql, includeTrivia, false, out _, false, ref observer);
    }
    internal static IReadOnlyList<SqlToken> TokenizeSource(string sql)
    {
        var observer = new IgnoreTokens();
        return TokenizeCore(sql, false, false, out _, true, ref observer);
    }
    internal static SqlTokenList TokenizeStatement(string sql, out int tailOffset, bool normalized = false)
    {
        var observer = new IgnoreTokens();
        return TokenizeCore(sql, false, true, out tailOffset, normalized, ref observer);
    }
    internal static SqlTokenList TokenizeStatement<T>(string sql, out int tailOffset, bool normalized, scoped ref T observer)
        where T : ISqlTokenObserver<T>, allows ref struct
        => TokenizeCore(sql, false, true, out tailOffset, normalized, ref observer);

    private readonly struct IgnoreTokens : ISqlTokenObserver<IgnoreTokens>
    {
        public static void Observe(scoped ref IgnoreTokens self, ref SqlToken token, int index) { }
        public static void Complete(scoped ref IgnoreTokens self, SqlTokenList tokens) { }
    }
    private static SqlTokenList TokenizeCore<T>(string sql, bool includeTrivia, bool firstStatement,
        out int tailOffset, bool normalized, scoped ref T observer) where T : ISqlTokenObserver<T>, allows ref struct
    {
        ArgumentNullException.ThrowIfNull(sql);
        if (!normalized) sql = NormalizeSqlText(sql);
        ReadOnlySpan<char> input = sql;
        var tokens = new SqlTokenList(InitialTokenCapacity(input));
        int i = 0, state = 0, byteOffset = 0;
        bool contextKeywords = false;
        string? identifier = null, otherIdentifier = null;
        tailOffset = -1;
        while (i < input.Length && input[i] != 0)
        {
            // sqlite3RunParser discards TK_SPACE before grammar work. The
            // common ASCII space run also needs no token spelling or UTF-8
            // length calculation. A vertical tab is accepted only after the
            // legal leading space, preserving aiClass/Isspace's distinction.
            if (!includeTrivia && input[i] == ' ')
            {
                int begin = i++;
                while (i < input.Length && Space(input[i])) i++;
                byteOffset += i - begin;
                continue;
            }
            int start = i;
            SqlTokenKind kind = Next(input, ref i, out bool keywordCandidate);
            ReadOnlySpan<char> spelling = input[start..i];
            int byteLength = keywordCandidate || spelling.Length == 1 && spelling[0] < 128 ||
                kind is SqlTokenKind.INTEGER or SqlTokenKind.FLOAT or SqlTokenKind.QNUMBER || Ascii.IsValid(spelling)
                ? spelling.Length : SqlUtf8.GetByteCount(spelling);
            int byteStart = byteOffset; byteOffset += byteLength;
            if (includeTrivia || kind is not (SqlTokenKind.SPACE or SqlTokenKind.COMMENT))
            {
                if (firstStatement && tokens.Count == 0 && kind == SqlTokenKind.SEMI) continue;
                string? text = null;
                int keyword = keywordCandidate ? FindKeyword(spelling) : 0;
                if (keyword != 0)
                {
                    // Keep exact spelling for identifiers, diagnostics and column
                    // metadata. Common spellings can share immutable text.
                    kind = SqlGrammar.KeywordCodes[keyword];
                    string upper = SqlGrammar.KeywordWords[keyword], lower = SqlGrammar.KeywordLowerWords[keyword];
                    if (spelling.SequenceEqual(upper)) text = upper;
                    else if (spelling.SequenceEqual(lower)) text = lower;
                }
                else if (keywordCandidate) kind = SqlTokenKind.ID;
                // Native Token values reuse the original SQL bytes. Retained
                // managed tokens need strings; share repeated identifier text
                // within this statement without a global intern table. Two
                // recent spellings cover column/alias and qualified-name runs.
                if (kind == SqlTokenKind.ID && text is null)
                {
                    if (spelling.SequenceEqual(identifier)) text = identifier;
                    else
                    {
                        text = spelling.SequenceEqual(otherIdentifier) ? otherIdentifier : spelling.ToString();
                        otherIdentifier = identifier; identifier = text;
                    }
                }
                if (kind == SqlTokenKind.VARIABLE && spelling[0] == '?' && spelling.Length is 2 or 3)
                {
                    int number = spelling[1] - '0';
                    if (spelling.Length == 3) number = number * 10 + spelling[2] - '0';
                    // Preserve leading zeroes and every parameter's exact name.
                    if (number > 0 && number < NumberedParameters.Length && (spelling.Length == 2 || spelling[1] != '0'))
                        text = NumberedParameters[number];
                }
                text ??= spelling.Length == 1 && spelling[0] < 128 ? SingleCharacters[spelling[0]] : spelling.ToString();
                var token = new SqlToken(kind, text, byteStart, byteLength);
                T.Observe(ref observer, ref token, tokens.Count);
                tokens.Append(in token);
                contextKeywords |= kind is SqlTokenKind.WINDOW or SqlTokenKind.OVER or SqlTokenKind.FILTER;
                // In complete.c's ordinary statement state, every token except
                // a semicolon is a self-loop. Trigger/EXPLAIN prefixes still
                // use the full state machine, including semicolons in bodies.
                if (firstStatement && (state != 2 || kind == SqlTokenKind.SEMI) &&
                    (state = SqlCompleteness.Advance(state, token)) == 1)
                { tailOffset = token.End; break; }
            }
        }
        if (tailOffset < 0) tailOffset = byteOffset;
        if (!includeTrivia && contextKeywords) ApplyContextKeywords(tokens);
        T.Complete(ref observer, tokens);
        return tokens;
    }

    private static int InitialTokenCapacity(ReadOnlySpan<char> input)
    {
        if (input.Length <= 64) return 16;
        // Native Token values refer to SQL text; our retained token vector
        // should not repeatedly copy its whole prefix while growing. Estimate
        // from at most 768 characters, stopping at the first possible statement
        // boundary. Quotes/comments may make this an underestimate, which is
        // harmless. An unused SQL tail must not enlarge the initial vector.
        ReadOnlySpan<char> prefix = input[..Math.Min(input.Length, 768)];
        int end = prefix.IndexOfAny(';', '\0');
        if (end >= 0) prefix = prefix[..end];
        return Math.Max(16, (prefix.Length + 2) / 3);
    }

    private static readonly string[] SingleCharacters = Enumerable.Range(0, 128).Select(c => ((char)c).ToString()).ToArray();
    private static readonly string[] NumberedParameters = Enumerable.Range(0, 33)
        .Select(i => "?" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();
    private static int FindKeyword(ReadOnlySpan<char> word)
    {
        // tokenize.c / generated keywordhash.h. Next only sends ASCII keyword
        // candidates here, preserving SQLite's ASCII-only identifier folding.
        if (word.Length < 2) return 0;
        static int Lower(char value) => value is >= 'A' and <= 'Z' ? value + 32 : value;
        int bucket = ((Lower(word[0]) * 4) ^ (Lower(word[^1]) * 3) ^ word.Length) % 127;
        for (int id = SqlGrammar.aKWHash[bucket]; id != 0; id = SqlGrammar.aKWNext[id])
        {
            string candidate = SqlGrammar.KeywordWords[id];
            if (word.Length != candidate.Length) continue;
            int at = 0;
            while (at < word.Length && (word[at] & ~0x20) == candidate[at]) at++;
            if (at == word.Length) return id;
        }
        return 0;
    }

    internal static string NormalizeSqlText(string sql)
    {
        // UTF-8 replacement is observable for ill-formed managed strings. Valid
        // text needs neither an encoded copy nor a second per-token decode.
        int first = sql.AsSpan().IndexOfAnyInRange('\ud800', '\udfff');
        if (first < 0) return sql;
        for (int i = first; i < sql.Length; i++)
        {
            if (!char.IsSurrogate(sql[i])) continue;
            if (char.IsHighSurrogate(sql[i]) && i + 1 < sql.Length && char.IsLowSurrogate(sql[i + 1])) { i++; continue; }
            return Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(sql));
        }
        return sql;
    }

    private static char At(ReadOnlySpan<char> s, int i) => (uint)i < (uint)s.Length ? s[i] : '\0';
    // sqlite3Isspace includes vertical tab inside a whitespace run or a named
    // parameter suffix, although aiClass rejects it as the first token byte.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Space(char c) => (uint)(c - '\t') <= 4 || c == ' ';
    private static bool Digit(char c) => (uint)(c - '0') < 10;
    private static bool Hex(char c) => Digit(c) || c is >= 'a' and <= 'f' or >= 'A' and <= 'F';
    // tokenize.c IdChar/ctype lookup: one ASCII classification during the scan,
    // with all non-ASCII UTF-16 code units retained as identifier characters.
    private static ReadOnlySpan<byte> IdentifierCharacters =>
    [
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0,
        0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 1,
        0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0,
    ];
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Id(char c) => c >= 128 || IdentifierCharacters[c] != 0;
    // ASCII half of tokenize.c aiClass; dense small classes avoid a sparse
    // switch over character values. UTF-16 non-ASCII IDs/BOM are classified below.
    private static ReadOnlySpan<byte> CharacterClasses =>
    [
        29, 28, 28, 28, 28, 28, 28, 28, 28, 7, 7, 28, 7, 7, 28, 28,
        28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28,
        7, 15, 8, 5, 4, 22, 24, 8, 17, 18, 21, 20, 23, 11, 26, 16,
        3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 5, 19, 12, 14, 13, 6,
        5, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 0, 2, 2, 9, 28, 28, 28, 2,
        8, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 0, 2, 2, 28, 10, 28, 25, 28,
    ];
    private static SqlTokenKind Next(ReadOnlySpan<char> s, ref int i, out bool keywordCandidate)
    {
        keywordCandidate = false;
        int start = i; char c = s[i++];
        int category = c < 128 ? CharacterClasses[c] : c == '\ufeff' ? 30 : 27;
        switch (category)
        {
            case 0: if (At(s, i) == '\'') goto Blob; goto Identifier;
            case 1: case 2: case 27: goto Identifier;
            case 3: goto Number;
            case 7: while (Space(At(s, i))) i++; return SqlTokenKind.SPACE;
            case 30: return SqlTokenKind.SPACE;
            case 26: if (Digit(At(s, i))) goto Number; return SqlTokenKind.DOT;
            default: return SqlTokenKind.ILLEGAL;
            case 11: // '-'
                if (At(s,i) == '-') { i++; while (At(s,i) is not ('\0' or '\n')) i++; return SqlTokenKind.COMMENT; }
                if (At(s,i) == '>') { i++; if (At(s,i) == '>') i++; return SqlTokenKind.PTR; }
                return SqlTokenKind.MINUS;
            case 16: // '/'
                if (At(s,i) == '*' && At(s,i+1) != 0)
                { i++; while (At(s,i) != 0 && !(At(s,i) == '*' && At(s,i+1) == '/')) i++; if (At(s,i) != 0) i += 2; return SqlTokenKind.COMMENT; }
                return SqlTokenKind.SLASH;
            case 17: return SqlTokenKind.LP;
            case 18: return SqlTokenKind.RP;
            case 19: return SqlTokenKind.SEMI;
            case 20: return SqlTokenKind.PLUS;
            case 21: return SqlTokenKind.STAR;
            case 22: return SqlTokenKind.REM;
            case 23: return SqlTokenKind.COMMA;
            case 24: return SqlTokenKind.BITAND;
            case 25: return SqlTokenKind.BITNOT;
            case 14: if (At(s,i) == '=') i++; return SqlTokenKind.EQ;
            case 15: if (At(s,i) == '=') { i++; return SqlTokenKind.NE; } return SqlTokenKind.ILLEGAL;
            case 12:
                if (At(s,i) == '=') { i++; return SqlTokenKind.LE; }
                if (At(s,i) == '>') { i++; return SqlTokenKind.NE; }
                if (At(s,i) == '<') { i++; return SqlTokenKind.LSHIFT; }
                return SqlTokenKind.LT;
            case 13:
                if (At(s,i) == '=') { i++; return SqlTokenKind.GE; }
                if (At(s,i) == '>') { i++; return SqlTokenKind.RSHIFT; }
                return SqlTokenKind.GT;
            case 10: if (At(s,i) == '|') { i++; return SqlTokenKind.CONCAT; } return SqlTokenKind.BITOR;
            case 8: // Quoted string or identifier.
                while (At(s,i) != 0)
                {
                    if (s[i++] != c) continue;
                    if (At(s,i) == c) { i++; continue; }
                    return c == '\'' ? SqlTokenKind.STRING : SqlTokenKind.ID;
                }
                return SqlTokenKind.ILLEGAL;
            case 9:
                while (At(s,i) is not ('\0' or ']')) i++;
                if (At(s,i) == ']') { i++; return SqlTokenKind.ID; }
                return SqlTokenKind.ILLEGAL;
            case 6: while (Digit(At(s,i))) i++; return SqlTokenKind.VARIABLE;
            case 4: case 5: // Named variable.
                int count = 0;
                while (At(s,i) != 0)
                {
                    if (Id(s[i])) { count++; i++; }
                    else if (s[i] == ':' && At(s,i+1) == ':') i += 2;
                    else if (s[i] == '(' && count > 0)
                    {
                        i++; while (At(s,i) != 0 && !Space(s[i]) && s[i] != ')') i++;
                        if (At(s,i) != ')') return SqlTokenKind.ILLEGAL;
                        i++; break;
                    }
                    else break;
                }
                return count == 0 ? SqlTokenKind.ILLEGAL : SqlTokenKind.VARIABLE;
        }
    Blob:
        {
            i++; int digits = i; while (Hex(At(s,i))) i++;
            bool valid = At(s,i) == '\'' && (i - digits) % 2 == 0;
            while (At(s,i) is not ('\0' or '\'')) i++;
            if (At(s,i) == '\'') i++;
            return valid ? SqlTokenKind.BLOB : SqlTokenKind.ILLEGAL;
        }
    Number:
        {
            SqlTokenKind kind = SqlTokenKind.INTEGER;
            i = start;
            if (c == '0' && At(s,i+1) is 'x' or 'X' && Hex(At(s,i+2)))
            { i += 2; while (Hex(At(s,i)) || At(s,i) == '_') { if (s[i] == '_') kind = SqlTokenKind.QNUMBER; i++; } }
            else
            {
                while (Digit(At(s,i)) || At(s,i) == '_') { if (s[i] == '_') kind = SqlTokenKind.QNUMBER; i++; }
                if (At(s,i) == '.')
                {
                    if (kind == SqlTokenKind.INTEGER) kind = SqlTokenKind.FLOAT;
                    i++; while (Digit(At(s,i)) || At(s,i) == '_') { if (s[i] == '_') kind = SqlTokenKind.QNUMBER; i++; }
                }
                if (At(s,i) is 'e' or 'E' && (Digit(At(s,i+1)) || (At(s,i+1) is '+' or '-' && Digit(At(s,i+2)))))
                {
                    if (kind == SqlTokenKind.INTEGER) kind = SqlTokenKind.FLOAT;
                    i++; if (At(s,i) is '+' or '-') i++;
                    while (Digit(At(s,i)) || At(s,i) == '_') { if (s[i] == '_') kind = SqlTokenKind.QNUMBER; i++; }
                }
            }
            while (Id(At(s,i))) { kind = SqlTokenKind.ILLEGAL; i++; }
            return kind;
        }
    Identifier:
        {
            int characters = c; char next;
            while (Id(next = At(s, i))) { characters |= next; i++; }
            // Track the non-ASCII bit during the scan instead of scanning the
            // identifier again. SQLite never folds Unicode into keywords.
            keywordCandidate = characters < 128;
            return SqlTokenKind.ID;
        }
    }
    private static void ApplyContextKeywords(SqlTokenList tokens)
    {
        SqlTokenKind previous = SqlTokenKind.End;
        for (int i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i]; var kind = token.Kind;
            if (kind is SqlTokenKind.WINDOW or SqlTokenKind.OVER or SqlTokenKind.FILTER)
            {
                SqlTokenKind next = i+1 < tokens.Count ? AsLookAhead(tokens[i+1].Kind) : SqlTokenKind.End;
                if (kind == SqlTokenKind.WINDOW && !(next == SqlTokenKind.ID && i+2 < tokens.Count && tokens[i+2].Kind == SqlTokenKind.AS)) kind = SqlTokenKind.ID;
                if (kind == SqlTokenKind.OVER && !(previous == SqlTokenKind.RP && next is SqlTokenKind.LP or SqlTokenKind.ID)) kind = SqlTokenKind.ID;
                if (kind == SqlTokenKind.FILTER && !(previous == SqlTokenKind.RP && next == SqlTokenKind.LP)) kind = SqlTokenKind.ID;
                if (kind != token.Kind) tokens.MutableSpan[i] = token with { Kind = kind };
            }
            previous = kind;
        }
    }
    private static SqlTokenKind AsLookAhead(SqlTokenKind kind) => kind is SqlTokenKind.ID or SqlTokenKind.STRING or SqlTokenKind.JOIN_KW or SqlTokenKind.WINDOW or SqlTokenKind.OVER || ((int)kind < SqlGrammar.yyFallback.Length && SqlGrammar.yyFallback[(int)kind] == (int)SqlTokenKind.ID) ? SqlTokenKind.ID : kind;
}

// A statically selected observer keeps standalone tokenization free of parser
// work and lets execution share token validation with its grammar feed.
internal interface ISqlTokenObserver<T> where T : ISqlTokenObserver<T>, allows ref struct
{
    static abstract void Observe(scoped ref T self, ref SqlToken token, int index);
    static abstract void Complete(scoped ref T self, SqlTokenList tokens);
}
