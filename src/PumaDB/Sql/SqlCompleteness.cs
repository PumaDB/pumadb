namespace PumaDB.Sql;

/// <summary>SQLite 3.54 complete.c state machine, including sqlite3_incomplete's packed result.</summary>
public static class SqlCompleteness
{
    private static ReadOnlySpan<byte> Transitions =>
    [1,0,2,3,4,2,2,2, 1,1,2,3,4,2,2,2, 1,2,2,2,2,2,2,2, 1,3,3,2,4,2,2,2,
     1,4,2,2,2,4,5,2, 6,5,5,5,5,5,5,5, 6,6,5,5,5,5,5,7, 1,7,5,5,5,5,5,5];
    private static ReadOnlySpan<byte> StateMap => [0,0,1,1,1,3,2,1];
    internal static int Advance(int state, SqlToken token) => Transitions[state * 8 + Category(token)];
    private static int Category(SqlToken t) => t.Kind switch
    {
        SqlTokenKind.SEMI => 0, SqlTokenKind.SPACE or SqlTokenKind.COMMENT => 1,
        SqlTokenKind.EXPLAIN => 3, SqlTokenKind.CREATE => 4, SqlTokenKind.TEMP => 5,
        SqlTokenKind.TRIGGER => 6, SqlTokenKind.END => 7, _ => 2
    };
    public static bool IsComplete(string sql) => Incomplete(sql) == 0;
    public static long Incomplete(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        int state = 0, parens = 0, i = 0; char pending = '\0';
        while (i < sql.Length && sql[i] != '\0')
        {
            char c = sql[i++]; int token = 2;
            switch (c)
            {
                case ';': token = 0; break;
                case ' ': case '\r': case '\t': case '\n': case '\f': token = 1; break;
                case '/':
                    if (i < sql.Length && sql[i] == '*')
                    {
                        i++; while (i < sql.Length && sql[i] != '\0' && !(sql[i] == '*' && i+1 < sql.Length && sql[i+1] == '/')) i++;
                        if (i >= sql.Length || sql[i] == '\0') { pending = '/'; goto Finish; }
                        i += 2; token = 1;
                    }
                    break;
                case '-':
                    if (i < sql.Length && sql[i] == '-')
                    {
                        while (i < sql.Length && sql[i] is not ('\0' or '\n')) i++;
                        if (i >= sql.Length || sql[i] == '\0') { pending = '-'; goto Finish; }
                        token = 1;
                    }
                    break;
                case '[':
                    while (i < sql.Length && sql[i] is not ('\0' or ']')) i++;
                    if (i >= sql.Length || sql[i] == '\0') { pending = ']'; goto Finish; }
                    i++; break;
                case '`': case '"': case '\'':
                    while (i < sql.Length && sql[i] != '\0' && sql[i] != c) i++;
                    if (i >= sql.Length || sql[i] == '\0') { pending = c; goto Finish; }
                    i++; break;
                case '(': parens++; break;
                case ')': parens--; break;
                default:
                    if (Id(c))
                    {
                        int start = i-1;
                        while (i < sql.Length && Id(sql[i])) i++;
                        var word = sql.AsSpan(start, i-start);
                        if (word.Equals("EXPLAIN",StringComparison.OrdinalIgnoreCase)) token = 3;
                        else if (word.Equals("CREATE",StringComparison.OrdinalIgnoreCase)) token = 4;
                        else if (word.Equals("TEMP",StringComparison.OrdinalIgnoreCase) || word.Equals("TEMPORARY",StringComparison.OrdinalIgnoreCase)) token = 5;
                        else if (word.Equals("TRIGGER",StringComparison.OrdinalIgnoreCase)) token = 6;
                        else if (word.Equals("END",StringComparison.OrdinalIgnoreCase)) token = 7;
                    }
                    break;
            }
            state = Transitions[state*8+token];
        }
    Finish:
        if (state == 0 && pending == 0) return 16; // SQLITE_EMPTY, retained for incomplete's utility contract.
        if (state == 1) parens = 0;
        return ((long)parens << 32) | ((long)pending << 16) | ((long)StateMap[state] << 8) | (state > 1 || pending != 0 ? 1L : 0L);
    }
    private static bool Id(char c) => c >= 128 || c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '$';
}
