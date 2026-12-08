using System.Text.Json;

return SampleDirectory.Run(args, data =>
{
    using var database = data.Open();
    database.Execute("""
        CREATE TABLE IF NOT EXISTS Readings(Id INTEGER PRIMARY KEY,Value INTEGER);
        DELETE FROM Readings;
        INSERT INTO Readings VALUES(1,10),(2,20),(3,40),(4,80)
        """);
    using var window = database.RegisterWindow("moving_sum", 1, () => new MovingSum());

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        moving = Sql.Rows(
            database,
            """
            SELECT Id,moving_sum(Value) OVER(ORDER BY Id ROWS BETWEEN 1 PRECEDING AND CURRENT ROW)
            FROM Readings
            ORDER BY Id
            """),
        statistics = Sql.Rows(
            database,
            "SELECT median(Value),percentile_cont(Value,0.75),percentile_disc(Value,0.75) FROM Readings"),
        filtered = Sql.Scalar(database, "SELECT sum(Value) FILTER(WHERE Value>=40) FROM Readings"),
        json = Sql.Scalar(database, "SELECT json_group_array(Value ORDER BY Id DESC) FROM Readings")
    }));
});

sealed class MovingSum : WindowFunction
{
    private long sum;

    public override void Step(FunctionContext context, ReadOnlySpan<SqlValue> arguments) =>
        sum += arguments[0].ToInteger();

    // Remove the outgoing row as the ROWS window frame advances.
    public override void Inverse(FunctionContext context, ReadOnlySpan<SqlValue> arguments) =>
        sum -= arguments[0].ToInteger();

    public override void Value(FunctionContext context) => context.SetResult(sum);

    public override void Finish(FunctionContext context) => context.SetResult(sum);
}
