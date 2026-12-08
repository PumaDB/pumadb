extern alias Native;

using System.Text;
using System.Text.RegularExpressions;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.SqliteParity;
using PumaDB.Values;

namespace PumaDB.SqliteParityTests;

internal static class M19PlanAssertions
{
    internal static string NativeGraph(NativeConnection db, string sql, IReadOnlyDictionary<string, object>? parameters = null)
        => NativeGraph(Query(db, "EXPLAIN QUERY PLAN " + sql, parameters));

    internal static string NativeGraph(Cell[][] values)
    {
        var rows = values
            .Select(r => (Id: (long)r[0].ToValue()!, Parent: (long)r[1].ToValue()!, Detail: (string)r[3].ToValue()!)).ToArray();
        var output = new StringBuilder("\n  QUERY PLAN\n");
        void Append(long parent, string prefix)
        {
            var children = rows.Where(r => r.Parent == parent).ToArray();
            for (int i = 0; i < children.Length; i++)
            {
                bool last = i == children.Length - 1;
                output.Append(prefix).Append(last ? "`--" : "|--").Append(children[i].Detail).Append('\n');
                Append(children[i].Id, prefix + (last ? "   " : "|  "));
            }
        }
        Append(0, "  ");
        string graph = Regex.Replace(output.ToString(), @"SUBQUERY 0x[A-F0-9]+\b", "SUBQUERY xxxxxx");
        graph = Regex.Replace(graph, @"(MATERIALIZE|CO-ROUTINE|SUBQUERY) \d+\b", "$1 xxxxxx");
        return Regex.Replace(graph, @"\((join|subquery)-\d+\)", "($1-xxxxxx)");
    }

    internal static string Words(string text) => Regex.Replace(text.Trim(), @"\s+", " ");

    internal static void Execute(NativeConnection db, string sql)
    {
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    internal static Cell[][] Query(NativeConnection db, string sql, IReadOnlyDictionary<string, object>? parameters = null)
    {
        using var command = db.CreateCommand();
        command.CommandText = sql;
        if (parameters is not null)
            foreach (var parameter in parameters)
                command.Parameters.AddWithValue(parameter.Key, parameter.Value);
        using var reader = command.ExecuteReader();
        var result = new List<Cell[]>();
        while (reader.Read())
            result.Add(Enumerable.Range(0, reader.FieldCount).Select(i => Cell.From(reader.GetValue(i))).ToArray());
        return result.ToArray();
    }

    internal static Cell CellValue(SqlValue value) => value.Type switch
    {
        StorageClass.Null => Cell.From(null), StorageClass.Integer => Cell.From(value.Integer),
        StorageClass.Real => Cell.From(value.Real), StorageClass.Blob => Cell.From(value.Bytes.ToArray()),
        _ => Cell.From(value.GetText())
    };
}
