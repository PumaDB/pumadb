using System.Text.Json;
using PumaDB.Async;

// Connections share a bounded worker pool. Dispose them before their executor.
await using var executor = new AsyncExecutor(new() { WorkerCount = 2 });
await using var database = await AsyncDatabase.OpenAsync(":memory:", executor: executor);
await database.ExecuteAsync("CREATE TABLE Notes(Id INTEGER PRIMARY KEY, Body TEXT)");

await using (var transaction = await database.BeginTransactionAsync(TransactionMode.Immediate))
{
    await using var insert = (await transaction.PrepareAsync("INSERT INTO Notes VALUES(?1, ?2)"))
        .ThrowIfFailed()!.Statement!;

    // A batch amortizes scheduling; the explicit transaction owns atomicity.
    SqlValue[][] notes =
    [
        [SqlValue.FromInteger(1), SqlValue.FromText("Owned rows survive awaits")],
        [SqlValue.FromInteger(2), SqlValue.FromText("Cancellation reports commit outcomes")]
    ];
    (await insert.RunBatchAsync(notes)).ThrowIfFailed();
    await transaction.CommitAsync();
}

var messages = new List<string>();
await foreach (OwnedRow row in database.StreamAsync("SELECT Body FROM Notes ORDER BY Id"))
{
    messages.Add(row[0].GetText());
}

// Strict close reports BUSY while this prepared child is still owned.
await using var count = (await database.PrepareAsync("SELECT count(*) FROM Notes"))
    .ThrowIfFailed()!.Statement!;
long total = (await count.RunAsync()).ThrowIfFailed()![0][0].Integer;
bool busyWithChild = (await database.TryCloseAsync()).Code == ResultCode.Busy;

Console.WriteLine(JsonSerializer.Serialize(new { total, messages, busyWithChild }));
