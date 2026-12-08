using System.Text;
using System.Text.Json;

return SampleDirectory.Run(args, _ =>
{
    using var database = Database.Open(":memory:");
    byte[] source = Encoding.UTF8.GetBytes("SELECT ?1 AS label; SELECT 42 AS answer;");
    string original = Encoding.UTF8.GetString(source);
    var first = database.Prepare(source);
    Sql.Require(first.Code, ResultCode.Ok, database);

    using var statement = first.Statement!;
    byte[] tail = source.AsSpan(first.ConsumedUtf8Bytes).ToArray();
    Array.Fill(source, (byte)'x'); // preparation owns the full SQL, including its tail
    byte[] input = Encoding.UTF8.GetBytes("café");
    Sql.Require(statement.BindText(1, input), ResultCode.Ok, database);

    Array.Fill(input, (byte)'x'); // binding owns its bytes too
    Sql.Require(statement.Step(), ResultCode.Row, database);

    SqlValue owned = statement.CopyValue(0);
    Sql.Require(statement.Reset(), ResultCode.Ok, database);

    var next = database.Prepare(tail);
    Sql.Require(next.Code, ResultCode.Ok, database);

    using var second = next.Statement!;
    Sql.Require(second.Step(), ResultCode.Row, database);

    long answer = second.GetInt64(0);
    Sql.Require(second.FinalizeStatement(), ResultCode.Ok, database);

    bool strictBusy = database.TryClose() == ResultCode.Busy;
    database.Dispose(); // deferred close: already-owned children can still finish
    Sql.Require(statement.Step(), ResultCode.Row, database);

    string retained = statement.GetText(0);
    Sql.Require(statement.FinalizeStatement(), ResultCode.Ok, database);

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        owned = owned.GetText(),
        retained,
        answer,
        strictBusy,
        sqlOwned = statement.Sql == original,
        closed = database.TryClose() == ResultCode.Ok
    }));
});
