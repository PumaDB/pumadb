using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

return SampleDirectory.Run(args, data =>
{
    using var database = data.Open();
    database.Execute("""
        CREATE TABLE IF NOT EXISTS Names(Value TEXT);
        DELETE FROM Names;
        INSERT INTO Names VALUES('beta'),('ALPHA'),(NULL)
        """);

    // Keep registration handles alive while queries use their callbacks.
    using var twice = database.RegisterScalar(
        "twice",
        1,
        (context, values) => context.SetResult(checked(values[0].ToInteger() * 2)),
        FunctionFlags.Deterministic);

    // The factory creates separate aggregate state for each group.
    using var aggregate = database.RegisterAggregate("sum_managed", 1, () => new ManagedSum());
    using var collation = database.RegisterCollation(
        "APP_NOCASE",
        (a, b) => StringComparer.OrdinalIgnoreCase.Compare(
            Encoding.UTF8.GetString(a),
            Encoding.UTF8.GetString(b)));
    using var regexp = database.RegisterScalar("regexp", 2, (context, values) =>
    {
        if (values[0].Type == StorageClass.Null || values[1].Type == StorageClass.Null)
        {
            context.SetNull();
            return;
        }

        context.SetResult(Regex.IsMatch(
            values[1].GetText(),
            values[0].GetText(),
            RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(100)) ? 1L : 0L);
    }, FunctionFlags.Deterministic);
    using var prepared = Sql.Prepare(database, "SELECT twice(21)");
    Sql.Require(prepared.Step(), ResultCode.Row, database);

    long before = prepared.GetInt64(0);
    Sql.Require(prepared.Reset(), ResultCode.Ok, database);

    // Reset releases the active execution before replacing the function.
    using var replacement = database.RegisterScalar(
        "twice",
        1,
        (context, values) => context.SetResult(checked(values[0].ToInteger() * 3)),
        FunctionFlags.Deterministic);
    Sql.Require(prepared.Step(), ResultCode.Row, database);

    long after = prepared.GetInt64(0);
    Sql.Require(prepared.Reset(), ResultCode.Ok, database);

    bool callbackFailed = false;
    using var failure = database.RegisterScalar(
        "fail_example",
        0,
        (_, _) => throw new InvalidOperationException("Example callback failure"));
    try
    {
        Sql.Scalar(database, "SELECT fail_example()");
    }
    catch (EngineException error) when (Sql.IsPrimary(error, ResultCode.Error))
    {
        callbackFailed = true;
    }

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        before,
        after,
        callbackFailed,
        names = Sql.Rows(
            database,
            "SELECT Value FROM Names WHERE Value IS NOT NULL ORDER BY Value COLLATE APP_NOCASE"),
        matches = Sql.Rows(
            database,
            "SELECT Value FROM Names WHERE Value REGEXP $pattern ORDER BY Value",
            null,
            ("$pattern", "^[A-Z]+$")),
        sum = Sql.Scalar(database, "SELECT sum_managed(length(Value)) FROM Names WHERE Value IS NOT NULL")
    }));
});

sealed class ManagedSum : AggregateFunction
{
    private long sum;

    public override void Step(FunctionContext context, ReadOnlySpan<SqlValue> arguments)
    {
        if (arguments[0].Type != StorageClass.Null)
        {
            sum = checked(sum + arguments[0].ToInteger());
        }
    }

    public override void Finish(FunctionContext context) => context.SetResult(sum);
}
