using System.Buffers;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using PumaDB.Core;

namespace PumaDB.Sql;

/// <summary>Managed Lemon shift/reduce engine for all 412 pinned default grammar productions.</summary>
public static class SqlParser
{
    public const int ProductionCount = SqlGrammar.YYNRULE;
    public static ParsedSqlStatement Parse(string sql, EngineLimits? limits = null)
        => ParseCore(sql, limits, retainSyntax: true);

    // Execution consumes the owned tokens and semantic AST. Both entry points run the
    // identical Lemon transitions and depth checks; only the optional lossless tree differs.
    internal static ParsedSqlStatement ParseForExecution(string sql, EngineLimits? limits = null, int validatedUtf8Length = -1, bool normalized = true)
        => ParseCore(sql, limits, retainSyntax: false, validatedUtf8Length, normalized);

    private static ParsedSqlStatement ParseCore(string sql, EngineLimits? limits, bool retainSyntax, int validatedUtf8Length = -1, bool normalized = false)
    {
        ArgumentNullException.ThrowIfNull(sql);
        limits ??= new EngineLimits();
        if (validatedUtf8Length < 0)
        {
            int nul = sql.IndexOf('\0');
            int length = SqlUtf8.GetByteCount(nul < 0 ? sql.AsSpan() : sql.AsSpan(0,nul));
            if (length > limits[LimitCategory.SqlLength]) throw new SqlParseException("statement too long", -1, ResultCode.TooBig);
        }
        if (!retainSyntax) return ParseExecution(sql, limits, normalized);
        var tokens = SqlTokenizer.TokenizeStatement(sql, out int tail, normalized);
        var parameters = new ParameterState(limits[LimitCategory.VariableNumber]);
        foreach (ref SqlToken token in tokens.MutableSpan) parameters.Process(ref token);
        if (tokens.Count == 0) return new(sql, tokens, null, tail, 0, parameters.Names);
        var engine = new ParserEngine(limits[LimitCategory.ParserDepth]);
        foreach (var token in tokens) engine.Feed(token);
        if (tokens[^1].Kind != SqlTokenKind.SEMI) engine.Feed(new(SqlTokenKind.SEMI, "", tail, 0));
        engine.Feed(new(SqlTokenKind.End, "", tail, 0));
        return new(sql, tokens, engine.Root, tail, parameters.Count, parameters.Names);
    }

    [SkipLocalsInit] // StateParser initializes each stack entry before reading it.
    private static ParsedSqlStatement ParseExecution(string sql, EngineLimits limits, bool normalized)
    {
        Span<int> states = stackalloc int[128];
        var processor = new ExecutionTokens(states, limits[LimitCategory.ParserDepth], limits[LimitCategory.VariableNumber]);
        try
        {
            var tokens = SqlTokenizer.TokenizeStatement(sql, out int tail, normalized, ref processor);
            processor.End(tokens, tail);
            return new(sql, tokens, null, tail, processor.ParameterCount, processor.ParameterNames);
        }
        finally { processor.Dispose(); }
    }

    // Parameter validation is shared with the public lossless parser. Only the
    // execution path feeds Lemon directly from the tokenizer, like tokenize.c.
    private struct ParameterState(int variableLimit)
    {
        private SqlParameterMap? parameters;
        private HashSet<int>? namedIndices;
        private ulong namedLow, namedHigh;
        private int count;
        internal readonly int Count => count;
        internal readonly IReadOnlyDictionary<string, int> Names => parameters is null ? EmptyParameters : parameters;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Process(ref SqlToken token)
        {
            if (token.Kind == SqlTokenKind.ILLEGAL) throw new SqlParseException($"unrecognized token: \"{token.Text}\"", token.Start);
            if (token.Kind == SqlTokenKind.QNUMBER) ValidateNumber(token);
            if (token.Kind == SqlTokenKind.VARIABLE) Number(ref token);
        }
        private void Number(ref SqlToken token)
        {
            int index;
            if (token.Text == "?") index = ++count;
            else if (token.Text[0] == '?')
            {
                bool valid;
                if (token.Text.Length == 2) { index = token.Text[1] - '0'; valid = true; }
                else if (token.Text.Length == 3)
                { index = (token.Text[1] - '0') * 10 + token.Text[2] - '0'; valid = true; }
                else valid = int.TryParse(token.Text.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out index);
                if (!valid || index < 1 || index > variableLimit)
                    throw new SqlParseException($"variable number must be between ?1 and ?{variableLimit}", -1);
                bool newHighest = index > count;
                count = Math.Max(count,index);
                // Native VList uses a compact scan for parameter names.
                // Avoid a second hash table for the usual few parameters;
                // retain bounded lookup cost for very wide statements.
                // An index above the parameter high-water mark cannot
                // already have a name. Delay the reverse map until a wide
                // statement actually refers back to an earlier slot.
                if (!newHighest && index >= 128 && namedIndices is null && parameters is { Count: > 16 })
                    namedIndices = new(parameters.Values);
                bool fresh = newHighest || (index < 128 ? ((index < 64 ? namedLow : namedHigh) & (1UL << (index & 63))) == 0 :
                    namedIndices is not null ? namedIndices.Add(index) : parameters?.ContainsValue(index) != true);
                if (newHighest) namedIndices?.Add(index);
                if (fresh) (parameters ??= new()).AddKnownNew(token.Text,index);
            }
            else
            {
                if (token.Text[0] == '#') throw SyntaxError(token);
                parameters ??= new();
                if (!parameters.TryGetValue(token.Text,out index)) { index = ++count; parameters.AddKnownNew(token.Text,index); namedIndices?.Add(index); }
            }
            if (token.Text != "?" && index < 128)
            { if (index < 64) namedLow |= 1UL << index; else namedHigh |= 1UL << (index - 64); }
            if (count > variableLimit) throw new SqlParseException("too many SQL variables", -1);
            token = token with { ParameterIndex = index };
        }
    }

    private ref struct ExecutionTokens : ISqlTokenObserver<ExecutionTokens>
    {
        private ParameterState _parameters;
        private StateParser _grammar;
        private SqlParseException? _error;
        private int _deferred;
        internal ExecutionTokens(Span<int> states, int depth, int variables)
        { _parameters = new(variables); _grammar = new(states, depth); _error = null; _deferred = -1; }
        internal readonly int ParameterCount => _parameters.Count;
        internal readonly IReadOnlyDictionary<string, int> ParameterNames => _parameters.Names;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Observe(scoped ref ExecutionTokens self, ref SqlToken token, int index)
        {
            self._parameters.Process(ref token);
            // WINDOW/OVER/FILTER need tokenizer lookahead. Delay grammar input
            // from the first such token until their final kinds are known.
            if (self._deferred < 0 && token.Kind is SqlTokenKind.WINDOW or SqlTokenKind.OVER or SqlTokenKind.FILTER)
                self._deferred = index;
            if (self._deferred < 0 && self._error is null) self._error = self._grammar.Feed(in token);
        }
        public static void Complete(scoped ref ExecutionTokens self, SqlTokenList tokens)
        {
            if (self._deferred < 0 || self._error is not null) return;
            foreach (ref readonly SqlToken token in tokens.MutableSpan[self._deferred..])
                if ((self._error = self._grammar.Feed(in token)) is not null) break;
        }
        internal void End(SqlTokenList tokens, int tail)
        {
            // Token/parameter failures still precede an earlier grammar error.
            if (_error is not null) throw _error;
            if (tokens.Count == 0) return;
            if (tokens[^1].Kind != SqlTokenKind.SEMI) _error = _grammar.Feed(new(SqlTokenKind.SEMI, "", tail, 0));
            _error ??= _grammar.Feed(new(SqlTokenKind.End, "", tail, 0));
            if (_error is not null) throw _error;
        }
        internal void Dispose() => _grammar.Dispose();
    }

    private static readonly IReadOnlyDictionary<string, int> EmptyParameters =
        new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(StringComparer.Ordinal));

    private static void ValidateNumber(SqlToken token)
    {
        string text = token.Text;
        bool hex = text.StartsWith("0x",StringComparison.OrdinalIgnoreCase);
        for (int i = 0; i < text.Length; i++)
            if (text[i] == '_' && (i == 0 || i+1 == text.Length || !Digit(text[i-1],hex) || !Digit(text[i+1],hex)))
                throw new SqlParseException($"unrecognized token: \"{text}\"",-1);
        static bool Digit(char c,bool hex) => c is >= '0' and <= '9' || hex && c is >= 'a' and <= 'f' or >= 'A' and <= 'F';
    }
    private static SqlParseException SyntaxError(SqlToken token) => token.Length == 0
        ? new("incomplete input", -1) { TailOffset = token.End }
        : new($"near \"{token.Text}\": syntax error",token.Start) { TailOffset = token.End };

    private sealed class ParserEngine(int limit)
    {
        private readonly List<Entry> stack = [new(0,null)];
        public SqlSyntaxNode? Root { get; private set; }
        public void Feed(SqlToken token)
        {
            int major = (int)token.Kind;
            while (true)
            {
                int action = ShiftAction(major, stack[^1].State);
                if (action >= SqlGrammar.YY_MIN_REDUCE)
                {
                    int rule = action - SqlGrammar.YY_MIN_REDUCE;
                    int size = -SqlGrammar.yyRuleInfoNRhs[rule];
                    int lhs = SqlGrammar.yyRuleInfoLhs[rule];
                    int previous = stack[stack.Count-size-1].State;
                    var children = size == 0 ? Array.Empty<SqlSyntaxNode>() : new SqlSyntaxNode[size];
                    for (int n=0;n<size;n++) children[n] = stack[stack.Count-size+n].Node!;
                    var node = new SqlSyntaxNode(SqlGrammar.yyTokenName[lhs],rule,children);
                    if (size != 0) stack.RemoveRange(stack.Count-size,size);
                    int offset = SqlGrammar.yy_reduce_ofst[previous]+lhs;
                    int next = SqlGrammar.yy_action[offset];
                    if (next == SqlGrammar.YY_ACCEPT_ACTION) { Root = node; return; }
                    Push(new(next,node),token);
                    continue;
                }
                if (action <= SqlGrammar.YY_MAX_SHIFTREDUCE)
                {
                    if (action > SqlGrammar.YY_MAX_SHIFT) action += SqlGrammar.YY_MIN_REDUCE-SqlGrammar.YY_MIN_SHIFTREDUCE;
                    Push(new(action,new(SqlGrammar.yyTokenName[major],-1,Array.Empty<SqlSyntaxNode>(),token)),token);
                    return;
                }
                if (action == SqlGrammar.YY_ACCEPT_ACTION) { Root = stack[^1].Node; return; }
                throw SyntaxError(token);
            }
        }
        private void Push(Entry entry, SqlToken token)
        {
            if (limit != 0 && stack.Count >= limit) throw new SqlParseException("Recursion limit",token.Start);
            stack.Add(entry);
        }
        private readonly record struct Entry(int State, SqlSyntaxNode? Node);
    }

    private ref struct StateParser
    {
        private Span<int> _states;
        private int[]? _rented;
        private int _count;
        private readonly int _limit;
        internal StateParser(Span<int> states, int limit)
        { _states = states; _rented = null; _count = 1; _limit = limit; states[0] = 0; }
        internal SqlParseException? Feed(in SqlToken token)
        {
            int major = (int)token.Kind;
            int action = ShiftAction(major, _states[_count - 1]);
            while (true)
            {
                if (action >= SqlGrammar.YY_MIN_REDUCE)
                {
                    int rule = action - SqlGrammar.YY_MIN_REDUCE;
                    int size = -SqlGrammar.yyRuleInfoNRhs[rule];
                    int lhs = SqlGrammar.yyRuleInfoLhs[rule];
                    int previous = _states[_count - size - 1];
                    _count -= size;
                    int next = SqlGrammar.yy_action[SqlGrammar.yy_reduce_ofst[previous] + lhs];
                    if (next == SqlGrammar.YY_ACCEPT_ACTION) return null;
                    // lempar.c only needs stack growth for an empty reduction.
                    // A nonempty rule replaces an already initialized slot and
                    // cannot exceed either the allocated or configured depth.
                    if (size == 0)
                    { if (!Push(next)) return new SqlParseException("Recursion limit", token.Start); }
                    else _states[_count++] = next;
                    action = ShiftAction(major, next);
                    continue;
                }
                if (action <= SqlGrammar.YY_MAX_SHIFTREDUCE)
                {
                    if (action > SqlGrammar.YY_MAX_SHIFT) action += SqlGrammar.YY_MIN_REDUCE - SqlGrammar.YY_MIN_SHIFTREDUCE;
                    return Push(action) ? null : new SqlParseException("Recursion limit", token.Start);
                }
                if (action == SqlGrammar.YY_ACCEPT_ACTION) return null;
                return SyntaxError(token);
            }
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool Push(int state)
        {
            if (_limit != 0 && _count >= _limit) return false;
            if (_count == _states.Length) Grow();
            _states[_count++] = state; return true;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void Grow()
        {
            int[] next = ArrayPool<int>.Shared.Rent(checked(_states.Length * 2));
            _states.CopyTo(next);
            if (_rented is not null) ArrayPool<int>.Shared.Return(_rented);
            _rented = next; _states = next;
        }
        internal void Dispose() { if (_rented is not null) ArrayPool<int>.Shared.Return(_rented); }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ShiftAction(int major,int state)
        {
            if (state > SqlGrammar.YY_MAX_SHIFT) return state;
            while (true)
            {
                int offset = SqlGrammar.yy_shift_ofst[state]+major;
                if (SqlGrammar.yy_lookahead[offset] == major) return SqlGrammar.yy_action[offset];
                int fallback = SqlGrammar.yyFallback[major];
                if (fallback != 0) { major=fallback; continue; }
                int wildcard = SqlGrammar.yy_shift_ofst[state]+SqlGrammar.YYWILDCARD;
                if (major>0 && SqlGrammar.yy_lookahead[wildcard] == SqlGrammar.YYWILDCARD) return SqlGrammar.yy_action[wildcard];
                return SqlGrammar.yy_default[state];
            }
        }
}
