extern alias Native;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using PumaDB.SqliteParity;
using ReferenceConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;

namespace PumaDB.SqliteParityTests;

internal static class SqlLogic
{
    internal const int MaximumBytes = 1_000_000, MaximumRecords = 2000, MaximumValues = 10000;
    internal static LogicRecord[] Parse(string text) => SqlLogicGrammar.Parse(text, MaximumBytes, MaximumRecords, MaximumValues);
    internal static (int Count, string Digest)? HashLine(string line) => SqlLogicGrammar.HashLine(line);
    internal static string Hash(IEnumerable<string> values) => SqlLogicGrammar.Hash(values);
    internal static string[] Sort(string[][] rows, string mode) => SqlLogicGrammar.Sort(rows, mode);
    internal static void CheckValues(LogicRecord record, string[] values)
    {
        try { SqlLogicGrammar.CheckValues(record, values, MaximumValues); }
        catch (InvalidDataException error) { Assert.Fail(error.Message); }
    }
}

// Reproduce slt_sqlite.c's lossy rendering, including sqlite3_column_int's
// 32-bit conversion and SQLite's %.3f formatter. The pinned reference formats
// actual cells only: original SLT goldens remain independent, and Compare.Runs
// separately checks every native/Puma storage class, row boundary and duplicate.
internal sealed class LogicRenderer : IDisposable
{
    private readonly ReferenceConnection _connection = new("Data Source=:memory:;Pooling=False");
    internal LogicRenderer() => _connection.Open();
    internal string Render(Cell cell, char type)
    {
        if (type is not ('I' or 'R' or 'T')) throw new InvalidDataException("SLT rendering type");
        if (cell.Type == "null") return "NULL";
        using var command = _connection.CreateCommand();
        command.Parameters.AddWithValue("@v", cell.ToValue());
        command.CommandText = type switch { 'I' => "SELECT CAST(@v AS INTEGER)", 'R' => "SELECT printf('%.3f',CAST(@v AS REAL))", _ => "SELECT CAST(CAST(@v AS TEXT) AS BLOB)" };
        object value = command.ExecuteScalar()!;
        if (type == 'I') return unchecked((int)(long)value).ToString(CultureInfo.InvariantCulture);
        if (type == 'R') return (string)value;
        byte[] bytes = (byte[])value; int length = Array.IndexOf(bytes, (byte)0); if (length < 0) length = bytes.Length;
        return length == 0 ? "(empty)" : new string(bytes.Take(length).Select(b => b is < 32 or > 126 ? '@' : (char)b).ToArray());
    }
    internal string[] Values(LogicRecord record, Observation observation)
    {
        Assert.That(observation.Results, Has.Length.EqualTo(1));
        var set = observation.Results[0]; Assert.That(set.Columns, Has.Length.EqualTo(record.Types.Length));
        Assert.That(set.Rows.All(r => r.Length == record.Types.Length), Is.True);
        return SqlLogic.Sort(set.Rows.Select(r => r.Select((c,i) => Render(c,record.Types[i])).ToArray()).ToArray(), record.Sort);
    }
    public void Dispose() => _connection.Dispose();
}
