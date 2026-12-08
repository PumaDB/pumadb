using System.Globalization;
using System.Text.Json;

return SampleDirectory.Run(args, data =>
{
    using var database = data.Open();
    database.Execute("""
        CREATE TABLE IF NOT EXISTS ValuesDemo (
            Id INTEGER PRIMARY KEY,
            Number INTEGER,
            RealValue REAL,
            TextValue TEXT,
            Bytes BLOB,
            Optional TEXT,
            Timestamp TEXT,
            Identifier TEXT,
            Amount TEXT
        );
        DELETE FROM ValuesDemo;
        """);
    using (var insert = Sql.Prepare(database, "INSERT INTO ValuesDemo VALUES(1,?1,?2,?3,?4,?5,?6,?7,?8)"))
    {
        Sql.Require(insert.Bind(1, 9_000_000_000L), ResultCode.Ok, database);

        Sql.Require(insert.Bind(2, 1.25), ResultCode.Ok, database);

        Sql.Require(insert.BindText(3, "café"), ResultCode.Ok, database);

        Sql.Require(insert.BindBlob(4, new byte[] { 0, 128, 255 }), ResultCode.Ok, database);

        Sql.Require(insert.BindNull(5), ResultCode.Ok, database);

        // These application types have explicit TEXT representations, not implicit provider conversions.
        Sql.Require(
            insert.BindText(
                6,
                new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc)
                    .ToString("O", CultureInfo.InvariantCulture)),
            ResultCode.Ok,
            database);

        Sql.Require(
            insert.BindText(7, Guid.Parse("00112233-4455-6677-8899-aabbccddeeff").ToString("D")),
            ResultCode.Ok,
            database);

        Sql.Require(insert.BindText(8, 123.45m.ToString(CultureInfo.InvariantCulture)), ResultCode.Ok, database);

        Sql.Require(insert.Step(), ResultCode.Done, database);

    }

    using var query = Sql.Prepare(database, "SELECT * FROM ValuesDemo WHERE Id=1");
    Sql.Require(query.Step(), ResultCode.Row, database);

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        integer = query.GetInt64(1),
        real = query.GetDouble(2),
        text = query.GetText(3),
        bytes = Convert.ToHexString(query.GetBlob(4)),
        isNull = query.GetColumnType(5) == ColumnType.Null,
        date = DateTime.Parse(query.GetText(6), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
            .ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
        guid = Guid.Parse(query.GetText(7)).ToString(),
        amount = decimal.Parse(query.GetText(8), CultureInfo.InvariantCulture)
            .ToString(CultureInfo.InvariantCulture)
    }));
});
