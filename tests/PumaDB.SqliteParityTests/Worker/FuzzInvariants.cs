using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;
using SQLitePCL;

namespace PumaDB.SqliteParity;

// Port of the pinned test/fuzzinvariants.c. The C generator remains available
// through a fixture so contract tests compare generated SQL, not a paraphrase.
internal static class FuzzInvariants
{
    internal static readonly HashSet<string> BadFunctions = new(StringComparer.OrdinalIgnoreCase)
    {
        "avg", "count", "cume_dist", "current_date", "current_time", "current_timestamp", "date", "datetime",
        "decimal_sum", "dense_rank", "first_value", "geopoly_group_bbox", "group_concat", "implies_nonnull_row",
        "json_group_array", "json_group_object", "julianday", "lag", "last_value", "lead", "max", "min", "nth_value",
        "ntile", "percent_rank", "random", "randomblob", "rank", "row_number", "sqlite_offset", "strftime", "sum", "time", "total", "unixepoch"
    };

    internal static string? Sql(Database db, Statement original, int ordinal)
    {
        int columns = original.ColumnCount, group = ordinal / 4;
        string input = original.Sql;
        if (ordinal < 0 || group > columns || input.Contains('?')) return null;
        string trimmed = input.TrimEnd(' ', '\t', '\r', '\n', '\v', '\f', ';');
        var result = new StringBuilder($"SELECT {((ordinal & 1) != 0 ? "DISTINCT " : "")}* FROM ({trimmed})");
        using var basis = db.Prepare(result.ToString()).Statement;
        Statement names = basis ?? original;
        string conjunction = "WHERE";
        bool grouped = input.Contains("GROUP BY", StringComparison.OrdinalIgnoreCase);
        for (int i = 0; i < columns; i++)
        {
            string name = names.GetColumnName(i);
            int colon = name.LastIndexOf(':');
            if (colon >= 0 && colon + 1 < name.Length && char.IsAsciiDigit(name[colon + 1]) &&
                (name[colon + 1] > '3' || colon + 2 < name.Length && char.IsAsciiDigit(name[colon + 2]))) continue;
            if (Enumerable.Range(0, i).Any(j => names.GetColumnName(j).Equals(name, StringComparison.OrdinalIgnoreCase))) continue;
            if (group == 0 || group > 1 && i + 2 != group) continue;
            string quoted = '"' + name.Replace("\"", "\"\"", StringComparison.Ordinal) + '"';
            if (original.GetColumnType(i) == ColumnType.Null) result.Append($" {conjunction} {(grouped ? "+" : "")}{quoted} ISNULL");
            else result.Append($" {conjunction} {quoted}=?{i + 1 + original.ParameterCount}");
            conjunction = "AND";
        }
        if ((ordinal & 2) != 0) result.Append($" ORDER BY {(group > 2 ? group - 1 : 1)}");
        return result.ToString();
    }

    internal static unsafe int Check(FuzzConnection connection, FuzzStatement original, int ordinal, int row, int rows, ref int corrupt, uint mask)
    {
        if (original.Native is not null)
        {
            fixed (int* flag = &corrupt)
                return ((delegate* unmanaged[Cdecl]<nint, nint, int, int, int, int*, uint, int>)FuzzConnection.Fixture("pumadb_fuzz_invariant"))(
                    connection.Native!.DangerousGetHandle(), original.Native.DangerousGetHandle(), ordinal, row, rows, flag, mask);
        }
        var db = connection.Managed!; var statement = original.Managed!;
        if (corrupt != 0 || statement.ParameterCount > 100) return raw.SQLITE_DONE;
        string? sql = Sql(db, statement, ordinal);
        if (sql is null) return raw.SQLITE_DONE;
        bool invert = ordinal % 3 == 0;
        FuzzStatement? test;
        int code;
        try
        {
            if (invert) connection.Optimize(~mask);
            test = connection.Prepare(Encoding.UTF8.GetBytes(sql), out code, out _);
        }
        finally { if (invert) connection.Optimize(mask); }
        using (test)
        {
            if (code != 0 || test is null) return code;
            test.BindDebug();
            for (int column = 0; column < statement.ColumnCount; column++) test.Managed!.BindValue(column + 1 + statement.ParameterCount, statement.CopyValue(column));
            while ((code = test.Step()) == raw.SQLITE_ROW)
                if (SameRow(statement, test.Managed!)) return raw.SQLITE_OK;
            if (code != raw.SQLITE_DONE) return raw.SQLITE_OK; // Original accepts evaluation errors.
            using var integrity = db.Prepare("PRAGMA integrity_check").Statement;
            if (integrity is null) return (int)(db.LastError?.Code ?? ResultCode.Error);
            if (integrity.Step() != ResultCode.Row || integrity.GetText(0) != "ok") { corrupt = 1; return raw.SQLITE_CORRUPT; }

            // Preserve the original ambiguity guard, including its comparison
            // with the exhausted variant (whose sqlite3_column values are
            // NULL). Do not silently strengthen this historical fuzz oracle.
            bool previous = db.Configure(DatabaseSetting.ReverseScanOrder);
            Statement? reverse;
            try { db.Configure(DatabaseSetting.ReverseScanOrder, !previous); reverse = db.Prepare(statement.GetSqlUtf8()).Statement; }
            finally { db.Configure(DatabaseSetting.ReverseScanOrder, previous); }
            using (reverse)
            {
                if (reverse is not null)
                {
                    using var binding = new FuzzStatement(reverse); binding.BindDebug();
                    while ((code = binding.Step()) == raw.SQLITE_ROW)
                        if (Enumerable.Range(0, statement.ColumnCount).All(i => statement.GetColumnType(i) == ColumnType.Null)) break;
                    if (code == raw.SQLITE_DONE) return raw.SQLITE_DONE;
                }
            }
            using var comparison = db.Prepare("SELECT ?1=?2 OR ?1=?2 COLLATE nocase OR ?1=?2 COLLATE rtrim").Statement;
            if (comparison is not null)
            {
                test.Managed!.Reset();
                while (test.Step() == raw.SQLITE_ROW)
                    if (SameRow(statement, test.Managed, comparison)) return raw.SQLITE_OK;
            }
            // Original's final guard queries the optional bytecode virtual
            // table. It is absent in this product's default profile. A prepare
            // error has the same non-fault outcome in the native implementation.
            return raw.SQLITE_OK;
        }
    }

    private static bool SameRow(Statement left, Statement right, Statement? comparison = null)
    {
        for (int i = 0; i < left.ColumnCount; i++)
        {
            var a = left.GetColumnType(i); var b = right.GetColumnType(i);
            if (a != b && !(a is ColumnType.Integer or ColumnType.Real && b is ColumnType.Integer or ColumnType.Real)) return false;
            if (a == ColumnType.Integer && left.GetInt64(i) != right.GetInt64(i) || a == ColumnType.Real && left.GetDouble(i) != right.GetDouble(i)) return false;
            if (a == ColumnType.Text && comparison is not null)
            {
                comparison.BindValue(1, left.CopyValue(i)); comparison.BindValue(2, right.CopyValue(i));
                bool equal = comparison.Step() == ResultCode.Row && comparison.GetInt64(0) != 0; comparison.Reset();
                if (!equal) return false;
            }
            else if (a == ColumnType.Text && !left.GetTextUtf8(i).SequenceEqual(right.GetTextUtf8(i)) ||
                     a == ColumnType.Blob && !left.GetBlob(i).SequenceEqual(right.GetBlob(i))) return false;
        }
        return true;
    }
}
