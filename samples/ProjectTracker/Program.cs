using System.Text.Json;

return SampleDirectory.Run(args, data =>
{
    using var connection = data.Open();
    var store = new ProjectStore(connection);
    store.MigrateAndSeed();
    if (data.Command is "demo" or "complete")
    {
        store.Complete(2);
    }

    bool invalidTransition = false;
    if (data.Command == "demo")
    {
        try
        {
            store.Complete(1);
        }
        catch (InvalidOperationException)
        {
            invalidTransition = true;
        }
    }

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        tasks = store.Tasks(),
        search = store.Search("release"),
        progress = store.Progress(),
        invalidTransition,
        activity = Sql.Scalar(connection, "SELECT count(*) FROM Activity")
    }));
}, "report", "search", "complete");
