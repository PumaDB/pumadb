// Isolated M21.3 feasibility experiment. The build script copies this into an
// artifact engine; no production project includes this semantic-stack pilot.
using System.Buffers;
using System.Runtime.InteropServices;

namespace PumaDB.Sql;

public static partial class SqlParser
{
    private sealed class SemanticParser(int limit) : IDisposable
    {
        private Entry[] stack = ArrayPool<Entry>.Shared.Rent(128);
        private int count = 1, position;
        internal readonly Dictionary<int, PilotExpression> Expressions = [];

        internal SqlParseException? Feed(in SqlToken token)
        {
            int major = (int)token.Kind, action = ShiftAction(major, stack[count - 1].State);
            while (true)
            {
                if (action >= SqlGrammar.YY_MIN_REDUCE)
                {
                    int rule = action - SqlGrammar.YY_MIN_REDUCE;
                    SemanticPilotCounters.Reduce(rule);
                    int size = -SqlGrammar.yyRuleInfoNRhs[rule];
                    var children = stack.AsSpan(count - size, size);
                    int start = size == 0 ? position : children[0].Start;
                    int end = size == 0 ? position : children[^1].End;
                    object? value = null;
                    int depth = 0;
                    foreach (ref readonly var child in children) depth = Math.Max(depth, child.Depth);
                    // Unsupported forms and semantic errors use the original
                    // builder, preserving its error ordering and depth limit.
                    if (depth < 1000)
                        try { value = Reduce(rule, children); }
                        catch (SqlParseException) { }
                    string lhs = SqlGrammar.yyTokenName[SqlGrammar.yyRuleInfoLhs[rule]];
                    // Lemon elides the transparent expr ::= term reduction.
                    // A completed term must therefore be reusable directly.
                    if (lhs is "expr" or "term") Expressions[start] = new(end, value as SqlExpression);
                    var first = size == 0 ? default : children[0].Token;
                    int previous = stack[count - size - 1].State;
                    int next = SqlGrammar.yy_action[SqlGrammar.yy_reduce_ofst[previous] + SqlGrammar.yyRuleInfoLhs[rule]];
                    children.Clear(); count -= size;
                    if (next == SqlGrammar.YY_ACCEPT_ACTION) return null;
                    if (!Push(new(next, start, end, first, value, depth + 1)))
                        return new SqlParseException("Recursion limit", token.Start);
                    action = ShiftAction(major, next);
                    continue;
                }
                if (action <= SqlGrammar.YY_MAX_SHIFTREDUCE)
                {
                    if (action > SqlGrammar.YY_MAX_SHIFT)
                        action += SqlGrammar.YY_MIN_REDUCE - SqlGrammar.YY_MIN_SHIFTREDUCE;
                    return Push(new(action, position, ++position, token, null, 0))
                        ? null : new SqlParseException("Recursion limit", token.Start);
                }
                if (action == SqlGrammar.YY_ACCEPT_ACTION) return null;
                return SyntaxError(token);
            }
        }

        private bool Push(Entry entry)
        {
            if (limit != 0 && count >= limit) return false;
            if (count == stack.Length)
            {
                var next = ArrayPool<Entry>.Shared.Rent(checked(stack.Length * 2));
                stack.AsSpan(0, count).CopyTo(next);
                ArrayPool<Entry>.Shared.Return(stack, clearArray: true); stack = next;
            }
            stack[count++] = entry; return true;
        }

        public void Dispose() => ArrayPool<Entry>.Shared.Return(stack, clearArray: true);
        private readonly record struct Entry(int State, int Start, int End, SqlToken Token, object? Value, int Depth);

        // The build script substitutes pinned production IDs for these action
        // labels, emitting one direct integer switch in the LR automaton.
        private static object? Reduce(int rule, ReadOnlySpan<Entry> r)
        {
            switch (PilotRules.Kind(rule))
            {
                case "leaf":
                    var token = r[0].Token; int at = 0;
                    return ExpressionParser.Parse(MemoryMarshal.CreateReadOnlySpan(ref token, 1), ref at);
                case "qualified":
                    return new NameExpression([SqlText.UnquoteIdentifier(r[0].Token.Text), SqlText.UnquoteIdentifier(r[2].Token.Text)]);
                case "qualified3":
                    return new NameExpression([SqlText.UnquoteIdentifier(r[0].Token.Text), SqlText.UnquoteIdentifier(r[2].Token.Text), SqlText.UnquoteIdentifier(r[4].Token.Text)]);
                case "first": return r[0].Value;
                case "parentheses": return r[1].Value;
                case "binary" when r[0].Value is SqlExpression left && r[2].Value is SqlExpression right:
                    return new BinaryExpression(r[1].Token.Text.ToUpperInvariant(), left, right);
                case "unary" when r[1].Value is SqlExpression operand:
                    // Unary numeric boundary behavior is intentionally left
                    // to the shipping builder, including -0x8000000000000000.
                    if (r[1].Token.Kind is SqlTokenKind.INTEGER or SqlTokenKind.QNUMBER) return null;
                    return new UnaryExpression(r[0].Token.Text.ToUpperInvariant(), operand);
                case "collate" when r[0].Value is SqlExpression operand:
                    return new CollateExpression(operand, SqlText.UnquoteIdentifier(r[2].Token.Text));
                case "list-one" when r[0].Value is SqlExpression expression: return new List<SqlExpression> { expression };
                case "list-append" when r[0].Value is List<SqlExpression> list && r[2].Value is SqlExpression expression:
                    list.Add(expression); return list;
                case "empty-list": return new List<SqlExpression>();
                case "distinct": return true;
                case "function" when r[3].Value is List<SqlExpression> arguments:
                    return new CallExpression(SqlText.UnquoteIdentifier(r[0].Token.Text), arguments, r[2].Value is true);
                case "star-function": return new CallExpression(SqlText.UnquoteIdentifier(r[0].Token.Text), []);
                default: return null;
            }
        }
    }
}

internal readonly record struct PilotExpression(int End, SqlExpression? Expression);

internal static class SemanticPilotCounters
{
#if PUMADB_SEMANTIC_DIAGNOSTICS
    private static readonly long[] Rules = new long[412];
    private static long reused, fallback;
    static SemanticPilotCounters()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            if (Environment.GetEnvironmentVariable("PUMADB_SEMANTIC_DIAGNOSTICS") is { } path)
                File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new
                { rules = Rules, reused, fallback, caveat = "Separate semantic coverage build; never acceptance timing." }));
        };
    }
#endif
    [System.Diagnostics.Conditional("PUMADB_SEMANTIC_DIAGNOSTICS")]
    internal static void Reduce(int rule)
    {
#if PUMADB_SEMANTIC_DIAGNOSTICS
        Interlocked.Increment(ref Rules[rule]);
#endif
    }
    [System.Diagnostics.Conditional("PUMADB_SEMANTIC_DIAGNOSTICS")]
    internal static void Reuse()
    {
#if PUMADB_SEMANTIC_DIAGNOSTICS
        Interlocked.Increment(ref reused);
#endif
    }
    [System.Diagnostics.Conditional("PUMADB_SEMANTIC_DIAGNOSTICS")]
    internal static void Fallback()
    {
#if PUMADB_SEMANTIC_DIAGNOSTICS
        Interlocked.Increment(ref fallback);
#endif
    }
}
