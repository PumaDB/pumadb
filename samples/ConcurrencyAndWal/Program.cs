using System.Text.Json;

return SampleDirectory.Run(args, data =>
{
    using var database = data.Open();
    database.SetAutoCheckpoint(0);
    database.Execute("""
        CREATE TABLE IF NOT EXISTS Counter(Id INTEGER PRIMARY KEY,Value INTEGER);
        INSERT OR REPLACE INTO Counter VALUES(1,10),(2,20)
        """);
    using var writer = data.Open();
    writer.SetAutoCheckpoint(0);
    writer.SetBusyTimeout(20); // bounded demonstration; do not retry arbitrary writes automatically
    long oldValue, snapshotValue;

    // The first read pins a WAL snapshot; later commits become visible after this transaction ends.
    using (var snapshot = SampleTransaction.Begin(database, deferred: true))
    {
        oldValue = (long)Sql.Scalar(database, "SELECT Value FROM Counter WHERE Id=1", snapshot)!;
        writer.Execute("UPDATE Counter SET Value=11 WHERE Id=1");
        snapshotValue = (long)Sql.Scalar(database, "SELECT Value FROM Counter WHERE Id=1", snapshot)!;
        snapshot.Commit();
    }

    long current = (long)Sql.Scalar(database, "SELECT Value FROM Counter WHERE Id=1")!;
    var overlapping = new List<long>();
    using (var reader = Sql.Prepare(database, "SELECT Value FROM Counter ORDER BY Id"))
    {
        ResultCode code;
        while ((code = reader.Step()) == ResultCode.Row)
        {
            overlapping.Add(reader.GetInt64(0));
            _ = Sql.Scalar(database, "SELECT count(*) FROM Counter");
        }

        Sql.Require(code, ResultCode.Done, database);

    }

    bool busy;
    using (var held = SampleTransaction.Begin(database))
    {
        using var contender = Sql.Prepare(writer, "UPDATE Counter SET Value=12 WHERE Id=1");
        busy = contender.Step() == ResultCode.Busy;
        held.Rollback();
    }

    // Retry this idempotent assignment only after the known write owner has released its lock.
    writer.Execute("UPDATE Counter SET Value=12 WHERE Id=1");
    object?[][] status = Sql.Rows(database, "PRAGMA wal_checkpoint(NOOP)");
    object?[][] checkpoint = Sql.Rows(database, "PRAGMA wal_checkpoint(TRUNCATE)");

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        oldValue,
        snapshotValue,
        current,
        overlapping,
        busy,
        checkpoint,
        statusColumns = status[0].Length,
        synchronous = Sql.Scalar(database, "PRAGMA synchronous")
    }));
});
