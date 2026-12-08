using System.Globalization;
using System.Text.Json;

return SampleDirectory.Run(args, data =>
{
    using var database = data.Open();
    database.Execute("""
        CREATE TABLE IF NOT EXISTS Readings(Id INTEGER PRIMARY KEY,Value INTEGER CHECK(Value>=0));
        DELETE FROM Readings
        """);

    // This small fixture omits quoting/escaping; use a CSV parser for external input.
    string[] csv = ["1,10", "2,20", "invalid", "3,30", "4,40"];
    int rejected = 0;
    using (var import = SampleTransaction.Begin(database))
    using (var insert = Sql.Prepare(database, "INSERT INTO Readings VALUES(?1,?2)"))
    {
        foreach (string line in csv)
        {
            string[] cells = line.Split(',');
            if (cells.Length != 2 ||
                !long.TryParse(cells[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long id) ||
                !long.TryParse(cells[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long value) ||
                value < 0)
            {
                rejected++;
                continue;
            }

            Sql.Require(insert.Bind(1, id), ResultCode.Ok, database);

            Sql.Require(insert.Bind(2, value), ResultCode.Ok, database);

            Sql.Require(insert.Step(), ResultCode.Done, database);

            Sql.Require(insert.Reset(), ResultCode.Ok, database); // retains bindings for subsequent rebinding

        }

        import.Commit();
    }

    // Resume after the last key instead of repeatedly scanning an increasing OFFSET.
    var pages = new List<long>();
    using (var query = Sql.Prepare(database, "SELECT Id FROM Readings WHERE Id>?1 ORDER BY Id LIMIT 2"))
    {
        long after = 0;
        while (true)
        {
            Sql.Require(query.Bind(1, after), ResultCode.Ok, database);

            bool any = false;
            ResultCode code;
            while ((code = query.Step()) == ResultCode.Row)
            {
                any = true;
                after = query.GetInt64(0);
                pages.Add(after);
            }

            Sql.Require(code, ResultCode.Done, database);

            Sql.Require(query.Reset(), ResultCode.Ok, database);

            if (!any)
            {
                break;
            }
        }
    }

    long first;
    using (var query = Sql.Prepare(database, "SELECT Value FROM Readings ORDER BY Id"))
    {
        Sql.Require(query.Step(), ResultCode.Row, database);

        first = query.GetInt64(0);
        Console.Error.WriteLine($"Rows available: {Sql.Scalar(database, "SELECT count(*) FROM Readings")}");

        // Disposing an unfinished read releases its snapshot; this is synchronous row streaming.
    }

    bool rolledBack = false;
    using (var import = SampleTransaction.Begin(database))
    {
        try
        {
            database.Execute("INSERT INTO Readings VALUES(5,50); INSERT INTO Readings VALUES(6,-1)");
        }
        catch (EngineException error) when (Sql.IsPrimary(error, ResultCode.Constraint))
        {
            import.Rollback();
            rolledBack = true;
        }
    }

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        pages,
        first,
        rejected,
        rolledBack,
        sum = Sql.Scalar(database, "SELECT sum(Value) FROM Readings")
    }));
});
