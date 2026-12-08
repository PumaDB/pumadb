using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;

namespace PumaDB.SqliteParity;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record Cell(string Type, string Value = "")
{
    public static Cell From(object? value) => value switch
    {
        null or DBNull => new("null"),
        long n => new("integer", n.ToString(CultureInfo.InvariantCulture)),
        double n => new("real", BitConverter.DoubleToInt64Bits(n).ToString("x16", CultureInfo.InvariantCulture)),
        string s => new("text", s),
        byte[] b => new("blob", Convert.ToHexString(b)),
        _ => throw new InvalidDataException("Unsupported storage value: " + value.GetType())
    };
    public object ToValue() => Type switch
    {
        "null" => DBNull.Value,
        "integer" => long.Parse(Value, CultureInfo.InvariantCulture),
        "real" => BitConverter.Int64BitsToDouble(unchecked((long)ulong.Parse(Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture))),
        "text" => Value,
        "blob" => Convert.FromHexString(Value),
        _ => throw new InvalidDataException("Unknown storage class: " + Type)
    };
    public long Bytes => Encoding.UTF8.GetByteCount(Value) + 16L;
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record Binding(string Name, Cell Value);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ApiOperation(string Operation, string Handle = "blob", string Schema = "main", string Table = "t1", string Column = "b", long RowId = 1, bool ReadOnly = false, long Offset = 0, int Count = 0, string Data = "", string Origin = "Begin", string FileName = ":memory:", string Destination = "other", string DestinationSchema = "main", bool ReopenOracle = false);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StatementOperation(string Operation, string Command = "command", string Reader = "reader", string Behavior = "Default");
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record Step(string Sql, string Kind = "query", Binding[]? Parameters = null,
    bool Prepare = false, string Order = "ordered", bool ColumnNames = true,
    string? Callback = null, bool ProbeTransaction = false, int[]? TieColumns = null, string Connection = "main", ApiOperation? Api = null, bool IgnoreAnalyzeRowId = false, int CommandTimeoutSeconds = 5, StatementOperation? Statement = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record Scenario(string Id, Step[] Steps, bool File = false, string Encoding = "UTF-8",
    int MaxRows = 10000, long MaxResultBytes = 8 * 1024 * 1024, long MaxMemoryBytes = 64 * 1024 * 1024,
    long MaxFileBytes = 64 * 1024 * 1024, int TimeoutMilliseconds = 10000, string Culture = "invariant",
    string ComparisonProfile = "exact", string Backend = "bcl", bool Temporary = false, bool LogicalSynchronization = false, bool MeasureResources = false);
public sealed record SqlError(string Phase, int Primary, int Extended, string Message);
public sealed record RowSet(string[] Columns, Cell[][] Rows);
public sealed record ReaderObservation(bool Closed, bool HasRows, int FieldCount, int RecordsAffected, bool? Advanced);
public sealed record Observation(RowSet[] Results, int Affected, SqlError? Error,
    Cell[] Counters, bool? InTransaction, string ConnectionState, string? ApiError = null,
    ReaderObservation? Reader = null, string? ApiErrorPhase = null);
public sealed record RunMeasurements(double ConnectionSetupMilliseconds, double[] StepMilliseconds, double CleanupMilliseconds);
public sealed record RunResult(Observation[] Observations, double Milliseconds, bool FilesCleaned, RunMeasurements? Measurements = null);
public sealed record Response(string Id, RunResult? Native, RunResult? Puma, string? Failure);
public sealed class ParityMismatch(string message) : Exception(message);

public static class Compare
{
    public static void Runs(Scenario scenario, RunResult expected, RunResult actual)
    {
        Require(expected.FilesCleaned && actual.FilesCleaned, "Fixture cleanup");
        Require(expected.Observations.Length == actual.Observations.Length, "Step count");
        for (int i = 0; i < expected.Observations.Length; i++)
        {
            var e = expected.Observations[i]; var a = actual.Observations[i]; var step = scenario.Steps[i];
            string at = scenario.Id + "/step-" + i;
            Require(e.ApiError == a.ApiError, at + " managed API error: " + e.ApiError + " != " + a.ApiError);
            Require(e.ApiErrorPhase == a.ApiErrorPhase, at + " managed API error phase");
            Require(e.Reader == a.Reader, at + " reader state: " + e.Reader + " != " + a.Reader);
            Require(e.Error?.Phase == a.Error?.Phase && e.Error?.Primary == a.Error?.Primary && e.Error?.Extended == a.Error?.Extended,
                at + " errors: " + e.Error + " != " + a.Error);
            // Module shadow-table writes depend on physical index organization.
            // Explicit SQL counter results still undergo exact typed comparison.
            if (scenario.ComparisonProfile != "module-logical")
                Require(e.Affected == a.Affected, at + $" affected rows: {e.Affected} != {a.Affected}");
            Require(e.InTransaction == a.InTransaction && e.ConnectionState == a.ConnectionState, at + " connection/transaction state");
            if (scenario.ComparisonProfile != "module-logical")
                Require((step.IgnoreAnalyzeRowId || scenario.ComparisonProfile == "stat1-logical" ? e.Counters.Take(2).SequenceEqual(a.Counters.Take(2)) : e.Counters.SequenceEqual(a.Counters)), at + " changes/total_changes/last_insert_rowid: " + string.Join(",",e.Counters.Select(c=>c.Value)) + " != " + string.Join(",",a.Counters.Select(c=>c.Value)));
            Require(e.Results.Length == a.Results.Length, at + " result-set count");
            for (int j = 0; j < e.Results.Length; j++)
            {
                Require(e.Results[j].Columns.Length == a.Results[j].Columns.Length, at + " column count");
                if (step.ColumnNames) Require(e.Results[j].Columns.SequenceEqual(a.Results[j].Columns), at + " column names");
                Rows(e.Results[j].Rows, a.Results[j].Rows, step.Order, at, step.TieColumns);
            }
        }
    }
    public static void Rows(Cell[][] expected, Cell[][] actual, string order, string at = "rows", int[]? tieColumns = null)
    {
        if (order is not ("ordered" or "multiset")) throw new InvalidDataException("Unknown row order: " + order);
        string Key(Cell[] row) => System.Text.Json.JsonSerializer.Serialize(row);
        IEnumerable<string> Ordered(Cell[][] rows)
        {
            if (tieColumns is null) return rows.Select(Key);
            if (tieColumns.Length == 0 || rows.Any(r => tieColumns.Any(i => i < 0 || i >= r.Length))) throw new InvalidDataException("Invalid ordering tie columns");
            var result = new List<string>();
            for (int start = 0; start < rows.Length;)
            {
                int end = start + 1;
                while (end < rows.Length && tieColumns.All(i => rows[start][i] == rows[end][i])) end++;
                result.AddRange(rows[start..end].Select(Key).Order(StringComparer.Ordinal)); start = end;
            }
            return result;
        }
        var e = Ordered(expected); var a = Ordered(actual);
        if (order == "multiset") { e = e.Order(StringComparer.Ordinal); a = a.Order(StringComparer.Ordinal); }
        Require(e.SequenceEqual(a), at + " typed rows: " + string.Join(";", e.Take(8)) + " != " + string.Join(";", a.Take(8)));
    }
    private static void Require(bool value, string message) { if (!value) throw new ParityMismatch(message); }
}
