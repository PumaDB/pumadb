using System.Text.Json;

return SampleDirectory.Run(args, data =>
{
    using var database = data.Open();
    database.Execute("""
        CREATE TABLE IF NOT EXISTS Events(Id INTEGER PRIMARY KEY,Name TEXT UNIQUE);
        DELETE FROM Events
        """);
    var changes = new List<string>();
    int profiles = 0, rollbacks = 0, commits = 0;
    database.SetUpdateHook(change => changes.Add(change.Operation.ToString()));
    database.SetTrace(TraceEvents.Profile, trace =>
    {
        if (trace.Statement is not null)
        {
            profiles++;
        }
    });
    database.SetRollbackHook(() => rollbacks++);
    database.SetWalHook((_, _, frames) =>
    {
        if (frames > 0)
        {
            commits++;
        }

        return ResultCode.Ok;
    });
    database.Execute("INSERT INTO Events VALUES(1,'kept')");
    database.SetCommitHook(() => true); // veto, unlike the post-publication WAL hook
    bool veto = false;
    try
    {
        database.Execute("INSERT INTO Events VALUES(2,'vetoed')");
    }
    catch (EngineException error) when (error.Code == ResultCode.ConstraintCommitHook)
    {
        veto = true;
    }

    database.SetCommitHook(null);
    using (var statement = Sql.Prepare(database, "INSERT INTO Events VALUES(3,'kept')"))
    {
        Sql.Require(statement.Step(), ResultCode.ConstraintUnique, database);

    }

    // ErrorInfo is an owned snapshot; later successful calls can clear Database.LastError.
    ErrorInfo? saved = database.LastError;
    _ = Sql.Scalar(database, "SELECT 1");
    database.SetUpdateHook(null);
    database.SetTrace(TraceEvents.None, null);
    database.SetRollbackHook(null);
    database.SetAutoCheckpoint(1000); // replaces the WAL hook
    var checkpoint = database.TryCheckpoint(CheckpointMode.Truncate);

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        veto,
        rollbackObserved = rollbacks > 0,
        commitObserved = commits > 0,
        updateObserved = changes.Contains("Insert"),
        traceObserved = profiles > 0,
        savedCode = saved?.Code.ToString(),
        diagnosticOwned = saved?.Code == ResultCode.ConstraintUnique && database.LastError is null,
        checkpoint = checkpoint.Code.ToString(),
        rows = Sql.Rows(
            database,
            "SELECT Id,Name FROM Events ORDER BY Id")
    }));
});
