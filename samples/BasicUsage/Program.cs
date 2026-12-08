using var database = Database.Open(":memory:");
var prepared = database.Prepare("SELECT $name AS name, 6 * 7 AS answer");
Sql.Require(prepared.Code, ResultCode.Ok, database);

// Parameters are 1-based; Step exposes each ROW before returning DONE.
using var statement = prepared.Statement!;
Sql.Require(statement.BindText(1, "PumaDB"), ResultCode.Ok, database);

Sql.Require(statement.Step(), ResultCode.Row, database);

Console.WriteLine($"{statement.GetText(0)}: {statement.GetInt64(1)}");
Sql.Require(statement.Step(), ResultCode.Done, database);

