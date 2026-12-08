using System.Globalization;
using System.Text.Json;

return SampleDirectory.Run(args, data =>
{
    // A small query-memory budget makes this fixture spill its sort to temporary storage.
    using var database = Database.Open(data.DatabasePath, data.Options with
    {
        QueryMemoryBytes = 4096
    });
    database.Limits.Set(LimitCategory.SqlLength, 10000);
    database.Limits.Set(LimitCategory.ParserDepth, 64);
    database.Limits.Set(LimitCategory.Length, 4096);
    database.Execute("""
        CREATE TABLE IF NOT EXISTS Documents(Id INTEGER PRIMARY KEY,Body TEXT);
        DELETE FROM Documents
        """);
    using (var transaction = SampleTransaction.Begin(database))
    using (var insert = Sql.Prepare(database, "INSERT INTO Documents VALUES(?1,?2)"))
    {
        for (int i = 1; i <= 2000; i++)
        {
            Sql.Require(insert.Bind(1, (long)i), ResultCode.Ok, database);

            Sql.Require(
                insert.BindText(2, i.ToString("D5", CultureInfo.InvariantCulture) + new string('x', 256)),
                ResultCode.Ok,
                database);

            Sql.Require(insert.Step(), ResultCode.Done, database);

            Sql.Require(insert.Reset(), ResultCode.Ok, database);

        }

        transaction.Commit();
    }

    long count = 0;
    bool spilled;
    using (var sort = Sql.Prepare(database, "SELECT Id,Body FROM Documents ORDER BY Body DESC"))
    {
        ResultCode code;
        while ((code = sort.Step()) == ResultCode.Row)
        {
            count++;
        }

        Sql.Require(code, ResultCode.Done, database);

        spilled = sort.GetStatus(StatementStatus.SpillBytes) > 0;
    }

    bool rejected = false;
    try
    {
        Sql.Execute(database, "INSERT INTO Documents VALUES(3000,$body)", null, ("$body", new string('x', 4097)));
    }
    catch (EngineException error) when (Sql.IsPrimary(error, ResultCode.TooBig))
    {
        rejected = true;
    }

    using var stop = database.RegisterScalar("stop_after", 1, (context, values) =>
    {
        if (values[0].ToInteger() == 10)
        {
            context.Database.Interrupt();
        }

        context.SetResult(values[0]);
    });
    bool cancelled = false;
    try
    {
        Sql.Rows(database, "SELECT stop_after(Id) FROM Documents ORDER BY Id");
    }
    catch (EngineException error) when (error.Code == ResultCode.Interrupt)
    {
        cancelled = true;
    }

    using var larger = Database.Open(":memory:");
    object? largerLength = Sql.Scalar(larger, "SELECT length($bytes)", null, ("$bytes", new byte[128 * 1024]));

    // VdbeOperations is a compiled-program size limit, NOT a run-time instruction quota.
    // Use the progress callback to impose an application execution budget instead.
    using var limited = Database.Open(":memory:");
    int progressCalls = 0;
    limited.SetProgressHandler(10, () => ++progressCalls >= 10);
    bool progressInterrupted = false;
    try
    {
        Sql.Scalar(
            limited,
            "WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<10000) SELECT sum(x) FROM n");
    }
    catch (EngineException error) when (error.Code == ResultCode.Interrupt)
    {
        progressInterrupted = true;
    }

    limited.SetProgressHandler(0, null);

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        count,
        spilled,
        rejected,
        cancelled,
        progressInterrupted,
        largerLength,
        reusable = Sql.Scalar(database, "SELECT count(*) FROM Documents")
    }));
});
