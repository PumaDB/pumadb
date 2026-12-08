using PumaDB.Sql;

namespace PumaDB.Vm;

internal static partial class SqlCompiler
{
    private static (string Join, bool Natural) JoinType(ref CommandTokens p)
    {
        bool natural = false, left = false, right = false, inner = false, cross = false, outer = false;
        int words = 0, start = p.Position;
        bool unknown = false;
        while (!p.End && !p.Is(SqlTokenKind.JOIN) && words++ < 3)
        {
            switch (p.Current.Text.ToUpperInvariant())
            {
                case "NATURAL": natural = true; break;
                case "LEFT": left = outer = true; break;
                case "RIGHT": right = outer = true; break;
                case "FULL": left = right = outer = true; break;
                case "INNER": inner = true; break;
                case "CROSS": cross = inner = true; break;
                case "OUTER": outer = true; break;
                default: unknown = true; break;
            }
            p.Position++;
        }
        if (unknown || inner && outer || outer && !left && !right)
        {
            int end = p.Position;
            p.Position = start;
            var names = new List<string>(3);
            while (p.Position < end) { names.Add(p.Current.Text); p.Position++; }
            throw p.Error("unknown join type: " + string.Join(' ', names));
        }
        p.Expect(SqlTokenKind.JOIN);
        return (left && right ? "FULL" : left ? "LEFT" : right ? "RIGHT" : cross ? "CROSS" : "INNER", natural);
    }
    private static CommonTable[] CommonTables(ref CommandTokens p, string? sourceSql)
    {
        p.Expect(SqlTokenKind.WITH); p.Take(SqlTokenKind.RECURSIVE);
        var tables = new List<CommonTable>();
        do
        {
            string name = p.Identifier();
            if (tables.Any(t => Schema.SchemaNames.Equal(t.Name, name))) throw p.Error("duplicate WITH table name: " + name);
            string[]? columns = p.Take(SqlTokenKind.LP) ? Identifiers(ref p) : null;
            p.Expect(SqlTokenKind.AS); bool? materialized = null;
            if (p.Take("MATERIALIZED")) materialized = true;
            else if (p.Take(SqlTokenKind.NOT)) { p.Expect("MATERIALIZED"); materialized = false; }
            p.Expect(SqlTokenKind.LP); SelectPlan query = Select(ref p, sourceSql); p.Expect(SqlTokenKind.RP);
            tables.Add(new(name, columns, query, materialized));
        } while (p.Take(SqlTokenKind.COMMA));
        return tables.ToArray();
    }

    internal static OrderTerm[] OrderBy(ref CommandTokens p)
    {
        p.Expect("BY"); var terms = new List<OrderTerm>();
        do
        {
            SqlExpression expression = p.Expression(); bool descending = p.Take("DESC"); if (!descending) p.Take("ASC");
            bool? first = null; if (p.Take(SqlTokenKind.NULLS)) { first = p.Take(SqlTokenKind.FIRST); if (!first.Value) p.Expect("LAST"); }
            terms.Add(new(expression, descending, first));
        } while (p.Take(SqlTokenKind.COMMA));
        return terms.ToArray();
    }
}
