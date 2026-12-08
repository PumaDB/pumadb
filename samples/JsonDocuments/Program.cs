using System.Text.Json;

return SampleDirectory.Run(args, data =>
{
    using var connection = data.Open();
    Sql.Execute(connection, """
        CREATE TABLE IF NOT EXISTS Events (
            Id INTEGER PRIMARY KEY,
            Body TEXT CHECK(json_valid(Body)),
            Binary BLOB
        );
        CREATE INDEX IF NOT EXISTS EventType ON Events(json_extract(Body,'$.type'));
        DELETE FROM Events;
        """);
    Sql.Execute(connection, "INSERT INTO Events VALUES(1,$body,jsonb($body))", null,
        ("$body", "{\"type\":\"order\",\"amount\":1250,\"note\":null,\"tags\":[\"new\",\"paid\"]}"));
    Sql.Execute(
        connection,
        "UPDATE Events SET Body=json_set(Body,'$.amount',1500), Binary=jsonb_set(Binary,'$.amount',1500)");
    bool malformed = false;
    try
    {
        Sql.Execute(connection, "INSERT INTO Events VALUES(2,'{',NULL)");
    }
    catch (EngineException error) when (Sql.IsPrimary(error, ResultCode.Constraint))
    {
        malformed = true;
    }

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        values = Sql.Rows(
            connection,
            """
            SELECT json_extract(Body,'$.type'),json_extract(Binary,'$.amount'),
                json_type(Body,'$.note'),json_type(Body,'$.missing')
            FROM Events
            """),
        tags = Sql.Rows(connection, "SELECT value FROM Events,json_each(Body,'$.tags') ORDER BY key"),
        leaves = Sql.Scalar(
            connection,
            "SELECT count(*) FROM Events,json_tree(Body) WHERE type NOT IN ('object','array')"),
        roundtrip = Sql.Scalar(connection, "SELECT json(Body)=json(Binary) FROM Events"),
        malformed
    }));
});
