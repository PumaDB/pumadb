using PumaDB.Api;
using PumaDB.Async;
using PumaDB.Storage;

if (args.Length != 3) throw new ArgumentException("Expected path, durability, crash boundary.");
string boundary = args[2];
var options = new DatabaseOptions
{
    Storage = new()
    {
        Durability = Enum.Parse<Durability>(args[1]), AutoCheckpointPages = 0, CheckpointOnClose = false,
        Observer = point =>
        {
            if (point != boundary) return;
            Console.WriteLine("READY " + point);
            Console.Out.Flush();
            Thread.Sleep(Timeout.Infinite);
        }
    }
};
await using var db = await AsyncDatabase.OpenAsync(args[0], options);
await db.ExecuteAsync("INSERT INTO t VALUES(2,zeroblob(32768))");
(await db.CheckpointAsync()).ThrowIfFailed();
throw new InvalidOperationException("Requested crash boundary was not reached.");
