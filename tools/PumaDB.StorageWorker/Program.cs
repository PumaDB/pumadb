using System.Buffers.Binary;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Api;

// Deliberately killed by the parent: do not catch termination or run graceful cleanup.
if (args.Length != 4 || !Enum.TryParse<Durability>(args[1], out var durability) ||
    durability is not (Durability.Normal or Durability.Full) || args[2] is not ("spill" or "commit" or "checkpoint" or "extensions" or "fts-doclist" or "recover"))
{
    Console.Error.WriteLine("Usage: PumaDB.StorageWorker <path> <Normal|Full> <spill|commit|checkpoint|extensions|fts-doclist|recover> <pause-stage|allowed-versions>");
    return 2;
}

string requestedStage = args[3];
if (args[2] == "recover")
{
    using var db = Database.Open(args[0], new() { Storage = new() { Durability = durability, AutoCheckpointPages = 0 } });
    long version = db.Query("PRAGMA user_version")[0][0].Integer;
    string? integrity = db.Query("PRAGMA integrity_check")[0][0].GetText();
    if (!requestedStage.Split(',').Select(long.Parse).Contains(version) || integrity != "ok")
        throw new InvalidDataException($"Recovery mismatch: version={version}, integrity={integrity}");
    db.Execute("CREATE TABLE IF NOT EXISTS m12_recovery_probe(x); INSERT INTO m12_recovery_probe VALUES(42)");
    if (db.Checkpoint(CheckpointMode.Truncate).Code != ResultCode.Ok) throw new IOException("Recovery checkpoint failed.");
    Console.WriteLine($"RECOVERED {version} {integrity}");
    return 0;
}
bool observe = false;
static void Pause(string stage)
{
    Console.WriteLine("PAUSED " + stage);
    Console.Out.Flush();
    Thread.Sleep(Timeout.Infinite);
}

if(args[2]=="fts-doclist")
{
    using var db=Database.Open(args[0],new DatabaseOptions{Storage=new PagerOptions{Durability=durability,AutoCheckpointPages=0,CheckpointOnClose=false,Observer=stage=>{if(observe && stage==requestedStage)Pause(stage);}}});
    db.Execute("BEGIN;WITH RECURSIVE s(x) AS(VALUES(2) UNION ALL SELECT x+1 FROM s WHERE x<3001) INSERT INTO f(rowid,a) SELECT x,'common alpha token'||x FROM s");
    if(requestedStage=="uncommitted")Pause(requestedStage);observe=true;db.Execute("COMMIT");if(requestedStage=="acknowledged")Pause(requestedStage);
    Console.Error.WriteLine("Requested doclist observer stage was not reached: "+requestedStage);return 3;
}
if(args[2]=="extensions")
{
    using var db=Database.Open(args[0],new DatabaseOptions{Storage=new PagerOptions{Durability=durability,AutoCheckpointPages=0,CheckpointOnClose=false,Observer=stage=>{if(observe && stage==requestedStage)Pause(stage);}}});
    db.Execute("BEGIN;UPDATE f4 SET body='changed wal transaction' WHERE rowid=1;INSERT INTO f4(rowid,body) VALUES(2,'new wal');UPDATE f5 SET body='changed wal transaction' WHERE rowid=1;INSERT INTO f5(rowid,body) VALUES(2,'new wal');UPDATE f5c SET body='changed wal transaction' WHERE rowid=1;INSERT INTO f5c(rowid,body) VALUES(2,'new wal');UPDATE r SET x0=20,x1=30 WHERE id=1;INSERT INTO r VALUES(2,40,50)");
    if(requestedStage=="uncommitted")Pause(requestedStage);observe=true;db.Execute("COMMIT");if(requestedStage=="acknowledged")Pause(requestedStage);
    Console.Error.WriteLine("Requested extension observer stage was not reached: "+requestedStage);return 3;
}

using var pager = PagePager.Open(args[0], new PagerOptions
{
    Durability = durability,
    AutoCheckpointPages = 0,
    CheckpointOnClose = false,
    Observer = stage => { if (observe && stage == requestedStage) Pause(stage); },
});
pager.BeginWrite();
byte[] data;
using (var page = pager.ReadPage(1)) data = page.Span.ToArray();
BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(60), 202);
pager.WritePage(1, data);
observe = args[2] != "checkpoint";
switch (args[2])
{
    case "spill":
        pager.Spill();
        if (requestedStage == "spilled") Pause("spilled");
        break;
    case "commit":
        pager.Commit();
        if (requestedStage == "acknowledged") Pause("acknowledged");
        break;
    case "checkpoint":
        pager.Commit();
        observe = true;
        var checkpoint = pager.Checkpoint(CheckpointMode.Truncate);
        if (checkpoint.Code != ResultCode.Ok) throw new InvalidOperationException($"Checkpoint failed: {checkpoint.Code}");
        break;
}
Console.Error.WriteLine("Requested observer stage was not reached: " + requestedStage);
return 3;
