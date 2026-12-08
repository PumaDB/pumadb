using System.Collections;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;

// Untimed diagnostics only. Reflection and full collections deliberately stay
// outside the frozen throughput harness and never contribute acceptance ratios.
if (args.Length > 0 && args[0] == "--m21-locality")
{
    M21MemoryProbe.Locality(args[1..]);
    return;
}
if (args.Length > 0 && args[0] == "--m21-fts")
{
    M21MemoryProbe.Fts(args[1..]);
    return;
}
if (args.Length > 0 && args[0] == "--m21-memory")
{
    M21MemoryProbe.Run(args[1..]);
    return;
}
if (args.Length > 0 && args[0] == "--m21-execution-json")
{
    M21MemoryProbe.ExecutionJson(args[1..]);
    return;
}
if (args.Length != 1 || File.Exists(args[0]))
    throw new ArgumentException("Supply a new output JSON path.");
List<object> measurements = [];
string directory = Path.Combine(Path.GetTempPath(), "pumadb-m17-ownership-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
try
{
    foreach (string module in new[] { "fts4", "fts5", "fts5-contentless" })
    foreach (string mode in new[] { "memory", "WAL/NORMAL", "WAL/FULL" })
    {
        string path = mode == "memory" ? ":memory:" : Path.Combine(directory, module + "-" + mode.Replace('/', '-') + ".db");
        using var db = Database.Open(path, new() { Storage = new() {
            Durability = mode == "WAL/NORMAL" ? Durability.Normal : Durability.Full,
            AutoCheckpointPages = 0, CheckpointOnClose = false } });
        string definition = module == "fts4" ? "fts4(body,prefix='2,3')" :
            module == "fts5" ? "fts5(body,prefix='2 3')" : "fts5(body,prefix='2 3',content='',contentless_delete=1)";
        db.Execute("CREATE VIRTUAL TABLE f USING " + definition);
        if (module != "fts4") db.Execute("INSERT INTO f(f,rank) VALUES('automerge',0)");
        List<object> states = [];
        void Write(int start, int count, string marker)
        {
            using var insert = db.Prepare("INSERT OR REPLACE INTO f(rowid,body) VALUES(?1,?2)").Statement!;
            for (int id = start; id < start + count; id++)
            {
                insert.Bind(1, id);
                insert.BindText(2, "common café database " + marker + " token" + id + " group" + (id % 47));
                if (insert.Step() != ResultCode.Done || insert.Reset() != ResultCode.Ok)
                    throw new Exception(db.LastError?.Message);
            }
        }
        void Sample(string stage)
        {
            long heap = GC.GetTotalMemory(true);
            var resolved = (IDictionary)Member(db, "_virtualTables")!;
            object table = resolved.Values.Cast<object>().Select(e => Member(Member(e, "Virtual"), "Table"))
                .Single(t => t?.GetType().Name == "FtsTable")!;
            var undo = (IEnumerable)Member(table, "_pendingUndo")!;
            var savepoints = (IDictionary)Member(table, "_savepoints")!;
            var lists = new HashSet<object>(ReferenceEqualityComparer.Instance);
            long undoPositionPayload = 0;
            foreach (object entry in undo)
                if (Member(entry, "Before") is ICollection positions && lists.Add(positions))
                    undoPositionPayload += positions.Count * 8L;
            long snapshotCharge = 0, checkpointDeletionRecords = 0;
            int snapshots = 0;
            foreach (object saved in savepoints.Values)
            {
                checkpointDeletionRecords += (int)Member(saved, "DeleteCount")!;
                if (Member(saved, "Snapshot") is { } snapshot) { snapshotCharge += Charge(snapshot); snapshots++; }
            }
            states.Add(new { stage, heapBytesAfterForcedGc = heap,
                pendingEstimatedBytes = Member(table, "_pendingBytes"),
                undoEntries = ((ICollection)undo).Count, undoRetainedPositionPayloadBytes = undoPositionPayload,
                savepoints = savepoints.Count, snapshots, sumSnapshotChargesBytes = snapshotCharge,
                pendingDeletionRecords = (Member(table, "_deletes5") as ICollection)?.Count, checkpointDeletionRecords,
                writeViewEstimatedBytes = Member(table, "_writeCacheBytes") is long charge && charge != long.MaxValue ? (long?)charge : null,
                writeViewUnbudgeted = Member(table, "_writeCacheBytes") is long sentinel && sentinel == long.MaxValue,
                writeDocuments = (Member(Member(table, "_index"), "Documents") as ICollection)?.Count,
                activeBorrowingTables = (Member(db, "_virtualReaders") as ICollection)?.Count });
        }
        db.Execute("BEGIN"); Write(1, 512, "original"); db.Execute("COMMIT"); Sample("committed-base");
        db.Execute("BEGIN"); Write(513, 256, "appended"); Sample("live-pending");
        db.Execute("SAVEPOINT outer"); Write(1, 128, "replacement"); Sample("outer-undo");
        db.Execute("SAVEPOINT inner"); Write(129, 128, "replacement"); Sample("nested-undo");
        db.Execute("INSERT INTO f(f) VALUES('optimize')"); Sample("flushed-with-savepoints");
        db.Execute("ROLLBACK TO inner"); Sample("inner-restored");
        db.Execute("RELEASE inner;ROLLBACK TO outer;RELEASE outer;COMMIT"); Sample("committed-restored");
        using (var statement = db.Prepare("SELECT rowid FROM f WHERE f MATCH 'common' ORDER BY rowid").Statement!)
        {
            if (statement.Step() != ResultCode.Row) throw new Exception("Missing active query row.");
            Sample("active-first-row"); statement.Reset(); Sample("after-reset");
        }
        long Scalar(string sql) => db.Query(sql).Single()[0].ToInteger();
        long checksum = Scalar("SELECT sum(rowid) FROM f WHERE f MATCH 'common'");
        if (checksum != 768L * 769 / 2 || Scalar("SELECT count(*) FROM f WHERE f MATCH 'replacement'") != 0
            || Scalar("SELECT count(*) FROM f WHERE f MATCH 'original'") != 512
            || Scalar("SELECT count(*) FROM f WHERE f MATCH 'appended'") != 256)
            throw new Exception("Ownership probe changed visible data.");
        db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
        measurements.Add(new { module, mode, checksum, states });
    }
}
finally { Directory.Delete(directory, true); }
File.WriteAllText(args[0], JsonSerializer.Serialize(new {
    kind = "m17-fts-live-ownership", engineSha256 = Hash(typeof(Database).Assembly.Location),
    harnessSha256 = Hash(Assembly.GetExecutingAssembly().Location),
    method = "Nine untimed memory/NORMAL/FULL histories. Forced-GC process heap includes the database, harness and previous report objects; it is not a per-table peak. Pending/write-view values are diagnostic charges. Undo position payload counts distinct referenced lists' used positions only (8 B each), excluding list capacity, keys and metadata. Snapshot charges sum checkpoint-local term/posting estimates and may double-count shared position lists; saved deletion records are counted separately, not included in snapshot charges. No native allocator comparison or timing acceptance. Queries and integrity are verified after nested flush rollback; fresh native differential correctness lives in M17FtsWriteTests.",
    measurements }, new JsonSerializerOptions { WriteIndented = true }) + "\n");
Console.WriteLine($"{measurements.Count} ownership histories verified.");

static object? Member(object? value, string name)
{
    if (value is null) return null;
    const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    return value.GetType().GetField(name, flags)?.GetValue(value)
        ?? value.GetType().GetProperty(name, flags)?.GetValue(value);
}
static long Charge(object index)
{
    long bytes = 0;
    foreach (DictionaryEntry term in (IDictionary)Member(index, "Terms")!)
    {
        bytes += ((string)Member(term.Key, "Term")!).Length + 64;
        foreach (DictionaryEntry doc in (IDictionary)term.Value!) bytes += 24 + ((ICollection)doc.Value!).Count * 8L;
    }
    return bytes;
}
static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
