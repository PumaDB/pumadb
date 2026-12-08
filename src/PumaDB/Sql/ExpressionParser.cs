using System.Globalization;
using System.Runtime.CompilerServices;
using PumaDB.Values;

namespace PumaDB.Sql;

/// <summary>Explicit managed semantic actions for expression grammar. Precedence follows parse.y.</summary>
public static class ExpressionParser
{
    // alter.c records token identities only while rewriting a schema object.
    // Keep source tracking out of every persistent expression node.
    [ThreadStatic] private static Action<NameExpression,SqlToken>? _nameObserver;
    private static int _nameObserverThreads;
    internal static bool ObservingNames=>Volatile.Read(ref _nameObserverThreads)!=0;
    internal static Action<NameExpression,SqlToken>? NameObserver
    {
        get=>_nameObserver;
        set
        {
            bool wasActive=_nameObserver is not null;
            _nameObserver=value;
            if(!wasActive && value is not null)Interlocked.Increment(ref _nameObserverThreads);
            else if(wasActive && value is null)Interlocked.Decrement(ref _nameObserverThreads);
        }
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static NameExpression NameNode(in SqlToken token)
    {
        var name=token.Text[0] is '"' or '`' or '['
            ?NameExpression.FromQuoted(Name(token),token.Text[0]=='"'):NameExpression.FromSingle(Name(token));
        // Most parses never rewrite a schema. Avoid a thread-static lookup
        // for every identifier when no thread has enabled token collection.
        if(Volatile.Read(ref _nameObserverThreads)!=0)ObserveName(name,token);
        return name;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ObserveName(NameExpression name,in SqlToken token)=>_nameObserver?.Invoke(name,token);
    // These AST leaves contain no source location, bindings or execution state.
    // SQLite stores small integer tokens directly in Expr; immutable managed
    // leaves can also share their representation across prepared statements.
    private static readonly LiteralExpression[] Digits = Enumerable.Range(0, 10)
        .Select(value => new LiteralExpression(SqlValue.FromInteger(value))).ToArray();
    private static readonly LiteralExpression Null = new(SqlValue.Null);
    private static readonly ParameterExpression[] Parameters = Enumerable.Range(1, 32)
        .Select(index => new ParameterExpression(index)).ToArray();

    public static SqlExpression Parse(IReadOnlyList<SqlToken> tokens, ref int index) => ParseCore(SqlTokenList.AsSpan(tokens),ref index,0,0);
    internal static SqlExpression Parse(ReadOnlySpan<SqlToken> tokens, ref int index) => ParseCore(tokens,ref index,0,0);

    private static SqlExpression ParseCore(ReadOnlySpan<SqlToken> tokens,ref int index,int minimum,int depth)
    {
        if (depth > 1000) throw new SqlParseException("Expression tree is too large (maximum depth 1000)",index < tokens.Length ? tokens[index].Start : -1);
        SqlExpression left = Prefix(tokens,ref index,depth);
        while (index < tokens.Length)
        {
            // Recursive parsing moves the cursor but never changes the owned
            // tokens. Borrow them instead of copying every 24-byte token.
            ref readonly SqlToken token = ref tokens[index];
            bool negated = token.Kind == SqlTokenKind.NOT && index + 1 < tokens.Length &&
                tokens[index + 1].Kind is SqlTokenKind.IN or SqlTokenKind.BETWEEN or SqlTokenKind.LIKE_KW or SqlTokenKind.MATCH;
            ref readonly SqlToken operation = ref (negated ? ref tokens[index + 1] : ref token);
            int precedence = Precedence(operation.Kind);
            if (precedence < minimum || precedence == 0) break;
            index += negated ? 2 : 1;
            // parse.y's ordinary binary productions build one Expr directly.
            // Keep their recursive path separate from list/subquery and
            // postfix forms, without repeating string dispatch at every node.
            if (operation.Kind != SqlTokenKind.COLLATE &&
                (precedence != 4 || operation.Kind is SqlTokenKind.EQ or SqlTokenKind.NE))
            {
                SqlExpression right = ParseCore(tokens,ref index,precedence+1,depth+1);
                left = new BinaryExpression(Operator(operation),left,right);
            }
            else left = SpecialInfix(tokens,ref index,depth,precedence,token,operation,negated,left);
        }
        return left;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static SqlExpression SpecialInfix(ReadOnlySpan<SqlToken> tokens,ref int index,int depth,
        int precedence,in SqlToken token,in SqlToken operation,bool negated,SqlExpression left)
    {
        string effective = Operator(operation);
        if (effective == "COLLATE")
        {
            return new CollateExpression(left,Name(Take(tokens,ref index)));
        }
        if (effective is "ISNULL" or "NOTNULL") return new UnaryExpression(effective,left);
        if (effective == "NOT" && index < tokens.Length && tokens[index].Is("NULL"))
        { index++; return new UnaryExpression("NOTNULL",left); }
        if (effective == "BETWEEN")
        {
            // parse.y accepts an expression up to the separating AND. Equal
            // precedence comparisons belong to the lower bound, while the
            // upper bound retains BETWEEN's ordinary left associativity.
            var lower = ParseCore(tokens,ref index,3,depth+1);
            Expect(tokens,ref index,"AND");
            var upper = ParseCore(tokens,ref index,precedence+1,depth+1);
            return new BetweenExpression(left,lower,upper,negated);
        }
        if (effective == "IN")
        {
            if (Try(tokens,ref index,"("))
            {
                if (IsSelect(tokens,index))
                { return new InExpression(left,Array.Empty<SqlExpression>(),negated,ReadSubquery(tokens,ref index)); }
                var list = new List<SqlExpression>();
                if (!Try(tokens,ref index,")"))
                {
                    do { list.Add(ParseCore(tokens,ref index,0,depth+1)); } while (Try(tokens,ref index,","));
                    Expect(tokens,ref index,")");
                }
                // parse.y's IN exprlist rule unwraps a sole SELECT on
                // the RHS, including extra parentheses. It is a row set,
                // unlike a SELECT accompanied by another list expression.
                if (list.Count == 1 && list[0] is SubqueryExpression subquery)
                    return new InExpression(left, Array.Empty<SqlExpression>(), negated, subquery);
                return new InExpression(left,list,negated);
            }
            // IN table-name/table-function is syntactic sugar for a SELECT. Keep owned tokens.
            int begin = index;
            _ = Name(Take(tokens,ref index));
            if (Try(tokens,ref index,".")) _ = Name(Take(tokens,ref index));
            if (Try(tokens,ref index,"(")) { _ = ReadBalanced(tokens,ref index); }
            var query = new List<SqlToken> { new(SqlTokenKind.SELECT,"SELECT",token.Start,0),new(SqlTokenKind.STAR,"*",token.Start,0),new(SqlTokenKind.FROM,"FROM",token.Start,0) };
            for (int n=begin;n<index;n++) query.Add(tokens[n]);
            return new InExpression(left,Array.Empty<SqlExpression>(),negated,new(query));
        }
        if (effective == "IS")
        {
            bool not = Try(tokens,ref index,"NOT");
            bool distinct = Try(tokens,ref index,"DISTINCT");
            if (distinct) { Expect(tokens,ref index,"FROM"); not = !not; }
            effective = not ? "IS NOT" : "IS";
        }
        var right = ParseCore(tokens,ref index,precedence+1,depth+1);
        if (operation.Kind is SqlTokenKind.LIKE_KW or SqlTokenKind.MATCH)
        {
            SqlExpression? escape = null;
            if (Try(tokens,ref index,"ESCAPE")) escape = ParseCore(tokens,ref index,6,depth+1);
            return new LikeExpression(effective,left,right,escape,negated);
        }
        return new BinaryExpression(effective,left,right);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static SqlExpression Prefix(ReadOnlySpan<SqlToken> tokens,ref int index,int depth)
    {
        ref readonly SqlToken token = ref Take(tokens,ref index);
        if (token.Kind == SqlTokenKind.VARIABLE)
            return (uint)(token.ParameterIndex - 1) < (uint)Parameters.Length ? Parameters[token.ParameterIndex - 1] : new ParameterExpression(token.ParameterIndex);
        if (token.Kind == SqlTokenKind.ID && (index == tokens.Length || tokens[index].Kind is not (SqlTokenKind.LP or SqlTokenKind.DOT)))
            return NameNode(token);
        if (token.Kind == SqlTokenKind.INTEGER && token.Text.Length == 1 && (uint)(token.Text[0] - '0') < 10)
            return Digits[token.Text[0] - '0'];
        if (token.Kind == SqlTokenKind.NULL) return Null;
        return SpecialPrefix(tokens,ref index,depth,token);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static SqlExpression SpecialPrefix(ReadOnlySpan<SqlToken> tokens,ref int index,int depth,in SqlToken token)
    {
        string text = token.Text;
        if (token.Kind == SqlTokenKind.ID) goto Identifier;
        if (text is "+" or "-" or "~" || token.Kind == SqlTokenKind.NOT)
        {
            if (text == "-" && index < tokens.Length && tokens[index].Kind is SqlTokenKind.INTEGER or SqlTokenKind.QNUMBER)
            {
                string numeric = tokens[index].Text.Replace("_","",StringComparison.Ordinal);
                if(numeric.StartsWith("0x",StringComparison.OrdinalIgnoreCase) && ulong.TryParse(numeric.AsSpan(2),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out var hex) && hex==1UL<<63)throw new SqlParseException("hex literal too big: -"+numeric,token.Start);
                if (numeric.AsSpan().TrimStart('0').SequenceEqual("9223372036854775808")) { index++; return new LiteralExpression(SqlValue.FromInteger(long.MinValue)); }
            }
            bool isNot = token.Kind == SqlTokenKind.NOT;
            return new UnaryExpression(isNot ? "NOT" : text,ParseCore(tokens,ref index,isNot ? 3 : 12,depth+1));
        }
        if (token.Kind == SqlTokenKind.STRING)
        {
            // parse.y accepts STRING as nm on either side of a qualified name.
            // A standalone single-quoted token remains a string literal.
            if (index < tokens.Length && tokens[index].Is(".")) goto Identifier;
            return new LiteralExpression(SqlValue.FromOwnedBytes(StorageClass.Text, SqlUtf8.GetBytes(SqlText.UnquoteString(text))));
        }
        if (token.Kind == SqlTokenKind.BLOB) return new LiteralExpression(SqlValue.FromBlob(Convert.FromHexString(text.AsSpan(2,text.Length-3))));
        if (token.Kind is SqlTokenKind.INTEGER or SqlTokenKind.FLOAT or SqlTokenKind.QNUMBER) return Number(token);
        if (token.Kind == SqlTokenKind.CAST)
        {
            Expect(tokens,ref index,"(");
            var value = ParseCore(tokens,ref index,0,depth+1);
            Expect(tokens,ref index,"AS");
            var type = new List<string>(); int nesting=0;
            while (index < tokens.Length)
            {
                if (tokens[index].Is(")") && nesting==0) break;
                if (tokens[index].Is("(")) nesting++;
                if (tokens[index].Is(")")) nesting--;
                type.Add(tokens[index++].Text);
            }
            Expect(tokens,ref index,")");
            return new CastExpression(value,string.Join(' ',type));
        }
        if (token.Kind == SqlTokenKind.CASE)
        {
            SqlExpression? operand = index < tokens.Length && !tokens[index].Is("WHEN") ? ParseCore(tokens,ref index,0,depth+1) : null;
            var arms = new List<CaseArm>();
            while (Try(tokens,ref index,"WHEN"))
            {
                var when = ParseCore(tokens,ref index,0,depth+1); Expect(tokens,ref index,"THEN");
                arms.Add(new(when,ParseCore(tokens,ref index,0,depth+1)));
            }
            SqlExpression? otherwise = Try(tokens,ref index,"ELSE") ? ParseCore(tokens,ref index,0,depth+1) : null;
            Expect(tokens,ref index,"END"); return new CaseExpression(operand,arms,otherwise);
        }
        if (token.Kind == SqlTokenKind.EXISTS)
        { Expect(tokens,ref index,"("); return new ExistsExpression(ReadSubquery(tokens,ref index)); }
        if (token.Kind == SqlTokenKind.RAISE)
        {
            Expect(tokens,ref index,"("); string action = Take(tokens,ref index).Text.ToUpperInvariant();
            SqlExpression? message = Try(tokens,ref index,",") ? ParseCore(tokens,ref index,0,depth+1) : null;
            Expect(tokens,ref index,")"); return new RaiseExpression(action,message);
        }
        if (token.Kind == SqlTokenKind.LP)
        {
            if (IsSelect(tokens,index)) return ReadSubquery(tokens,ref index);
            var first = ParseCore(tokens,ref index,0,depth+1);
            if (Try(tokens,ref index,","))
            {
                var values = new List<SqlExpression> { first };
                do { values.Add(ParseCore(tokens,ref index,0,depth+1)); } while (Try(tokens,ref index,","));
                Expect(tokens,ref index,")"); return new RowExpression(values);
            }
            Expect(tokens,ref index,")"); return first;
        }
        if (token.Kind == SqlTokenKind.CTIME_KW) return new CallExpression(text,Array.Empty<SqlExpression>());
        if (!Identifier(token) && !token.Is("*")) throw Error(token);
    Identifier:
        string name = Name(token);
        if (Try(tokens,ref index,"("))
        {
            var args = new List<SqlExpression>();
            bool distinct = Try(tokens,ref index,"DISTINCT");
            if (!distinct) _ = Try(tokens,ref index,"ALL");
            if (Try(tokens,ref index,"*")) args.Add(NameExpression.FromSingle("*"));
            else if (index < tokens.Length && !tokens[index].Is(")") && !tokens[index].Is("ORDER"))
            { do { args.Add(ParseCore(tokens,ref index,0,depth+1)); } while (Try(tokens,ref index,",")); }
            IReadOnlyList<SqlToken> ordering = Array.Empty<SqlToken>();
            if (Try(tokens,ref index,"ORDER"))
            {
                Expect(tokens,ref index,"BY"); ordering = ReadBalanced(tokens,ref index);
            }
            else Expect(tokens,ref index,")");
            SqlExpression? filter = null;
            // tokenize.c leaves FILTER as an identifier unless a parenthesis
            // follows it. It can therefore be an ordinary result alias.
            if (index+1<tokens.Length && tokens[index].Is("FILTER") && tokens[index+1].Is("("))
            { index+=2; Expect(tokens,ref index,"WHERE"); filter=ParseCore(tokens,ref index,0,depth+1); Expect(tokens,ref index,")"); }
            IReadOnlyList<SqlToken> window = Array.Empty<SqlToken>();
            // parse.y lets OVER fall back to a result alias when it is not
            // followed by a window definition or a valid window name.
            bool isWindow = index+1<tokens.Length && tokens[index].Is("OVER") &&
                (tokens[index+1].Is("(") || Identifier(tokens[index+1]));
            if(isWindow)index++;
            bool directWindow=false;
            if (isWindow) {directWindow=!Try(tokens,ref index,"(");window=directWindow?[Take(tokens,ref index)]:ReadBalanced(tokens,ref index);}
            return new CallExpression(name,args,distinct) { OrderBy=ordering,Filter=filter,Window=window,IsWindow=isWindow,NamedWindowReference=directWindow };
        }
        if (index == tokens.Length || !tokens[index].Is(".")) return NameNode(token);
        var parts = new List<string> { name };
        while (Try(tokens,ref index,".")) parts.Add(Name(Take(tokens,ref index)));
        var qualified=new NameExpression(parts);
        if(Volatile.Read(ref _nameObserverThreads)!=0)ObserveName(qualified,tokens[index-1]);
        return qualified;
    }
    private static SqlExpression Number(SqlToken token)
    {
        if (token.Text.Length == 1 && (uint)(token.Text[0] - '0') < 10)
            return Digits[token.Text[0] - '0'];
        string text = token.Text.Replace("_","",StringComparison.Ordinal);
        if (text.StartsWith("0x",StringComparison.OrdinalIgnoreCase))
        {
            if (!ulong.TryParse(text.AsSpan(2),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out ulong hex))
                throw new SqlParseException("hex literal too big: "+token.Text,token.Start);
            return new LiteralExpression(SqlValue.FromInteger(unchecked((long)hex)));
        }
        if (long.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out long integer)) return new LiteralExpression(SqlValue.FromInteger(integer));
        if (double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out double real)) return new LiteralExpression(SqlValue.FromReal(real));
        throw Error(token);
    }
    private static int Precedence(SqlTokenKind kind) => kind switch
    {
        SqlTokenKind.OR => 1, SqlTokenKind.AND => 2,
        SqlTokenKind.NOT or SqlTokenKind.IS or SqlTokenKind.MATCH or SqlTokenKind.LIKE_KW or SqlTokenKind.BETWEEN or
            SqlTokenKind.IN or SqlTokenKind.ISNULL or SqlTokenKind.NOTNULL or SqlTokenKind.EQ or SqlTokenKind.NE => 4,
        SqlTokenKind.GT or SqlTokenKind.LE or SqlTokenKind.LT or SqlTokenKind.GE => 5,
        SqlTokenKind.BITAND or SqlTokenKind.BITOR or SqlTokenKind.LSHIFT or SqlTokenKind.RSHIFT => 7,
        SqlTokenKind.PLUS or SqlTokenKind.MINUS => 8,
        SqlTokenKind.STAR or SqlTokenKind.SLASH or SqlTokenKind.REM => 9,
        SqlTokenKind.CONCAT or SqlTokenKind.PTR => 10, SqlTokenKind.COLLATE => 11, _ => 0
    };
    // tokenize.c has already classified operators. Use that classification for
    // lookahead, as Lemon does, without casing every identifier/terminator again.
    private static string Operator(in SqlToken token) => token.Kind switch
    {
        SqlTokenKind.OR => "OR", SqlTokenKind.AND => "AND", SqlTokenKind.NOT => "NOT", SqlTokenKind.IS => "IS",
        SqlTokenKind.MATCH => "MATCH", SqlTokenKind.LIKE_KW => token.Text.ToUpperInvariant(),
        SqlTokenKind.BETWEEN => "BETWEEN", SqlTokenKind.IN => "IN", SqlTokenKind.ISNULL => "ISNULL", SqlTokenKind.NOTNULL => "NOTNULL",
        SqlTokenKind.COLLATE => "COLLATE", _ => token.Text
    };
    private static bool IsSelect(ReadOnlySpan<SqlToken> t,int i) => i<t.Length && (t[i].Is("SELECT") || t[i].Is("WITH") || t[i].Is("VALUES"));
    private static SubqueryExpression ReadSubquery(ReadOnlySpan<SqlToken> tokens,ref int index) => new(ReadBalanced(tokens,ref index));
    private static IReadOnlyList<SqlToken> ReadBalanced(ReadOnlySpan<SqlToken> tokens,ref int index)
    {
        var list = new List<SqlToken>(); int nesting=0;
        while (index < tokens.Length)
        {
            var token=tokens[index++];
            if (token.Is(")") && nesting==0) return list;
            if (token.Kind == SqlTokenKind.LP) nesting++; else if (token.Is(")")) nesting--;
            list.Add(token);
        }
        throw new SqlParseException("incomplete input",-1);
    }
    private static bool Identifier(SqlToken t) => t.Kind is SqlTokenKind.ID or SqlTokenKind.INDEXED or SqlTokenKind.JOIN_KW || ((int)t.Kind < SqlGrammar.yyFallback.Length && SqlGrammar.yyFallback[(int)t.Kind] == (int)SqlTokenKind.ID);
    private static string Name(in SqlToken token) => SqlText.UnquoteIdentifier(token.Text);
    private static bool Try(ReadOnlySpan<SqlToken> tokens,ref int index,string text)
    { if (index >= tokens.Length || !tokens[index].Is(text)) return false; index++; return true; }
    private static void Expect(ReadOnlySpan<SqlToken> tokens,ref int index,string text)
    { if (!Try(tokens,ref index,text)) throw index < tokens.Length ? Error(tokens[index]) : new SqlParseException("incomplete input",-1); }
    private static ref readonly SqlToken Take(ReadOnlySpan<SqlToken> tokens,ref int index)
    {
        if (index >= tokens.Length) throw new SqlParseException("incomplete input",-1);
        return ref tokens[index++];
    }
    private static SqlParseException Error(SqlToken token) => new($"near \"{token.Text}\": syntax error",token.Start);
}
