using System.Text;

namespace PumaDB.Samples;

// Sample-only helpers over the public API. There is no ADO.NET provider here.
internal static class Sql
{
    public static void Require(ResultCode actual, ResultCode expected, Database database)
    {
        if (actual != expected)
        {
            throw new EngineException(
                actual,
                database.LastError?.Message ?? $"Expected {expected}, received {actual}.");
        }
    }

    // Extended result codes keep their primary category in the low byte.
    public static bool IsPrimary(EngineException error, ResultCode code) => ((int)error.Code & 255) == (int)code;

    public static Statement Prepare(Database database, string sql)
    {
        var prepared = database.Prepare(sql);
        Require(prepared.Code, ResultCode.Ok, database);
        return prepared.Statement ?? throw new ArgumentException("Expected a SQL statement.", nameof(sql));
    }

    private static void Bind(Statement statement, (string Name, object? Value)[] parameters)
    {
        for (int i = 1; i <= statement.ParameterCount; i++)
        {
            string name = statement.GetParameterName(i)
                ?? throw new ArgumentException("This sample helper uses named parameters.");
            var matches = parameters.Where(p => p.Name == name).ToArray();
            if (matches.Length != 1)
            {
                throw new ArgumentException($"Supply parameter {name} exactly once.");
            }

            var code = matches[0].Value switch
            {
                null => statement.BindNull(i),
                long value => statement.Bind(i, value),
                int value => statement.Bind(i, (long)value),
                double value => statement.Bind(i, value),
                string value => statement.BindText(i, value),
                byte[] value => statement.BindBlob(i, value),
                _ => throw new ArgumentException("Bind dates, GUIDs and decimals explicitly as text (see DataTypes).")
            };
            Require(code, ResultCode.Ok, statement.Database);
        }
    }

    public static int Execute(Database database, string sql, SampleTransaction? transaction = null,
        params (string Name, object? Value)[] parameters)
    {
        transaction?.Check(database);
        byte[] source = Encoding.UTF8.GetBytes(sql);
        int offset = 0;
        while (offset < source.Length)
        {
            // Prepare consumes one statement; its tail offset is in UTF-8 bytes, not characters.
            var prepared = database.Prepare(source.AsSpan(offset));
            Require(prepared.Code, ResultCode.Ok, database);
            using Statement? statement = prepared.Statement;
            if (statement is not null)
            {
                Bind(statement, parameters);
                ResultCode code;
                do
                {
                    code = statement.Step();
                } while (code == ResultCode.Row);
                Require(code, ResultCode.Done, database);
            }

            if (prepared.ConsumedUtf8Bytes <= 0)
            {
                break;
            }

            offset += prepared.ConsumedUtf8Bytes;
        }

        return checked((int)database.Changes);
    }

    public static object? Scalar(Database database, string sql, SampleTransaction? transaction = null,
        params (string Name, object? Value)[] parameters)
    {
        transaction?.Check(database);
        using var statement = Prepare(database, sql);
        Bind(statement, parameters);
        object? result = null;
        bool first = true;
        ResultCode code;
        while ((code = statement.Step()) == ResultCode.Row)
        {
            if (first)
            {
                result = Value(statement, 0);
                first = false;
            }
        }

        // Drain RETURNING to DONE before commit/reuse; errors are never hidden by disposal.
        Require(code, ResultCode.Done, database);
        return result;
    }

    public static object?[][] Rows(Database database, string sql, SampleTransaction? transaction = null,
        params (string Name, object? Value)[] parameters)
    {
        transaction?.Check(database);
        using var statement = Prepare(database, sql);
        Bind(statement, parameters);
        var rows = new List<object?[]>();
        ResultCode code;
        while ((code = statement.Step()) == ResultCode.Row)
        {
            var row = new object?[statement.ColumnCount];
            for (int i = 0; i < row.Length; i++)
            {
                row[i] = Value(statement, i);
            }

            rows.Add(row);
        }

        Require(code, ResultCode.Done, database);
        return rows.ToArray();
    }

    private static object? Value(Statement statement, int column) => statement.GetColumnType(column) switch
    {
        ColumnType.Null => null,
        ColumnType.Integer => statement.GetInt64(column),
        ColumnType.Real => statement.GetDouble(column),
        ColumnType.Text => statement.GetText(column),

        // GetBlob borrows the current row; copy before Step, Reset or disposal invalidates it.
        ColumnType.Blob => statement.GetBlob(column).ToArray(),
        _ => throw new InvalidOperationException("Unknown SQL storage class.")
    };
}
