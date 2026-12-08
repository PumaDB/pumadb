using System.Diagnostics;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

// An isolated, reproducible fuzz batch. The parent enforces a wall-clock deadline
// and a GC heap cap. These are qualification probes, never timing benchmarks.
if (args.Length != 4) { Console.Error.WriteLine("Usage: <sql|pages|wal|json|jsonb|extensions> <seed> <count> <evidence-directory>"); return 2; }
string domain = args[0], output = Path.GetFullPath(args[3]);
uint state = uint.Parse(args[1]); int count = int.Parse(args[2]);
Directory.CreateDirectory(output);
string temporary = Path.Combine(Path.GetTempPath(), "pumadb-fuzz-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temporary);
var clock = Stopwatch.StartNew();
long allocated = GC.GetTotalAllocatedBytes(true);
int successes = 0, rejections = 0;
byte[]? fixture = null, wal = null;
string? extension = null;
try
{
    if (domain is "pages" or "wal")
    {
        string path = Path.Combine(temporary, "fixture.db");
        using (var db = Database.Open(path, new() { Storage = new() { PageSize = 512, AutoCheckpointPages = 0, CheckpointOnClose = false } }))
        {
            db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT); INSERT INTO t VALUES(1,'alpha')");
            db.Checkpoint(CheckpointMode.Truncate);
            fixture = ReadShared(path);
            db.Execute("INSERT INTO t VALUES(2,'beta')");
            wal = ReadShared(path + "-wal");
        }
    }
    for (int iteration = 0; iteration < count; iteration++)
    {
        long startAllocation = GC.GetTotalAllocatedBytes(true);
        File.WriteAllText(Path.Combine(output, "last-case.json"), JsonSerializer.Serialize(new { domain, seed = args[1], iteration, generatorState = state }));
        if (domain == "sql")
        {
            string[] corpus = ["SELECT 1+2*3,typeof(NULL),hex(x'0011')", "SELECT abs(-7),coalesce(NULL,'alpha')", "SELECT substr('café λ',2,3),length('a b')", "WITH x(v) AS(VALUES(1),(2),(3)) SELECT sum(v),max(v) FROM x", "SELECT CASE WHEN 1<2 THEN 'yes' ELSE 'no' END"];
            string sql = corpus[iteration % corpus.Length];
            if (iteration % 4 != 0) sql = Encoding.UTF8.GetString(Mutate(Encoding.UTF8.GetBytes(sql), iteration));
            File.WriteAllText(Path.Combine(output, "input.sql"), sql);
            using var managed = Database.Open(":memory:"); using var native = new NativeDatabase();
            Bound(managed); NativeBounds(native);
            Compare(managed, native, sql, false);
        }
        else if (domain is "json" or "jsonb")
        {
            using var managed = Database.Open(":memory:"); using var native = new NativeDatabase();
            Bound(managed); NativeBounds(native);
            string text = iteration % 8 == 0 ? new string('[', 40) + "0" + new string(']', 40) : "{\"a\":[1,true,null,\"café\"],\"b\":-2.5}";
            byte[] bytes = domain == "jsonb" ? native.Query("SELECT jsonb(?1)", NativeValue.From(text)).Rows[0][0].Blob! : Encoding.UTF8.GetBytes(text);
            if (iteration % 4 != 0) bytes = Mutate(bytes, iteration);
            File.WriteAllBytes(Path.Combine(output, "input.bin"), bytes);
            string value = domain == "jsonb" ? "x'" + Convert.ToHexString(bytes) + "'" : "CAST(x'" + Convert.ToHexString(bytes) + "' AS TEXT)";
            // json_valid(...,8) checks the complete JSONB envelope; extraction
            // may legitimately reject malformed text/blob with an engine error.
            Compare(managed, native, $"SELECT json_valid({value},{(domain == "jsonb" ? 8 : 1)})", true);
            Probe(managed, $"SELECT json_extract({value},'$.a[0]'),json({value})");
        }
        else if (domain == "pages")
        {
            byte[] bytes = iteration % 4 == 0 ? fixture! : Mutate(fixture!, iteration);
            File.WriteAllBytes(Path.Combine(output, "input.bin"), bytes);
            try
            {
                using var db = Database.Deserialize(bytes, readOnly: true, maximumBytes: 1024 * 1024);
                Bound(db); Probe(db, "PRAGMA integrity_check"); Probe(db, "SELECT id,v FROM t ORDER BY id");
            }
            catch (Exception e) when (Expected(e)) { rejections++; }
        }
        else if (domain == "wal")
        {
            byte[] bytes = iteration % 4 == 0 ? wal! : Mutate(wal!, iteration);
            File.WriteAllBytes(Path.Combine(output, "input.bin"), bytes);
            string managedPath = Path.Combine(temporary, "managed.db"), nativePath = Path.Combine(temporary, "native.db");
            foreach (string path in new[] { managedPath, nativePath })
            {
                foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix);
                File.WriteAllBytes(path, fixture!); File.WriteAllBytes(path + "-wal", bytes);
            }
            // Separate copies: one engine's recovery cannot repair the oracle.
            using var db = Database.Open(managedPath);
            using var native = new NativeDatabase(nativePath);
            Bound(db); NativeBounds(native);
            Compare(db, native, "SELECT id,v FROM t ORDER BY id", true);
            Compare(db, native, "PRAGMA integrity_check", true);
        }
        else if (domain == "extensions")
        {
            using var db = Database.Open(":memory:"); Bound(db);
            extension = (iteration % 3) switch { 0 => "fts4", 1 => "fts5", _ => "rtree" };
            db.Execute(extension == "rtree" ? "CREATE VIRTUAL TABLE f USING rtree(id,x0,x1); INSERT INTO f VALUES(1,0,10),(2,5,20)" : $"CREATE VIRTUAL TABLE f USING {extension}(body); INSERT INTO f VALUES('alpha beta'),('alpha gamma')");
            string table = extension == "rtree" ? "f_node" : extension == "fts4" ? "f_segdir" : "f_data";
            string column = extension == "rtree" ? "data" : extension == "fts4" ? "root" : "block";
            string key = extension == "rtree" ? "nodeno" : "rowid";
            var row = db.Query($"SELECT {key},{column} FROM {table} ORDER BY length({column}) DESC LIMIT 1")[0];
            byte[] bytes = row[1].Bytes.ToArray();
            if (iteration % 4 != 0) bytes = Mutate(bytes, iteration);
            File.WriteAllBytes(Path.Combine(output, "input.bin"), bytes);
            db.Execute($"UPDATE {table} SET {column}=x'{Convert.ToHexString(bytes)}' WHERE {key}={row[0].Integer}");
            Probe(db, extension == "rtree" ? "SELECT * FROM f WHERE x0<=10 AND x1>=5" : "SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid");
            Probe(db, extension == "rtree" ? "SELECT rtreecheck('f')" : "INSERT INTO f(f) VALUES('integrity-check')");
        }
        else throw new ArgumentException("Unknown domain: " + domain);
        if (GC.GetTotalAllocatedBytes(true) - startAllocation > 128L * 1024 * 1024) throw new InvalidOperationException("Per-input allocation budget exceeded");
        if (clock.Elapsed > TimeSpan.FromSeconds(100)) throw new TimeoutException("Batch time budget exceeded");
        if ((iteration & 31) == 31) { GC.Collect(); GC.WaitForPendingFinalizers(); }
    }
    if (successes == 0) throw new InvalidOperationException("No valid controls executed");
    File.WriteAllText(Path.Combine(output, "result.json"), JsonSerializer.Serialize(new
    { domain, seed = args[1], cases = count, successes, rejections, elapsedMs = clock.Elapsed.TotalMilliseconds,
      allocatedBytes = GC.GetTotalAllocatedBytes(true) - allocated, nativeSourceId = NativeDatabase.SourceId,
      maximumInputBytes = 16384, maximumAllocationPerInputBytes = 128 * 1024 * 1024,
      progressSteps = 10000, expressionDepth = 32, parserDepth = 64, complete = true }, new JsonSerializerOptions { WriteIndented = true }));
    Console.WriteLine($"{domain}: {count} inputs, {successes} successful probes, {rejections} bounded rejections, seed={args[1]}");
    return 0;
}
catch (Exception error)
{
    File.WriteAllText(Path.Combine(output, "failure.txt"), $"{domain}/{extension}: {error}");
    Console.Error.WriteLine(error); return 1;
}
finally { Directory.Delete(temporary, true); }

uint Next() { state ^= state << 13; state ^= state >> 17; state ^= state << 5; return state; }
byte[] ReadShared(string path)
{
    // The fixture producer is idle at this boundary but still owns a writable
    // handle. Windows requires the reader to share that existing write access.
    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
    byte[] bytes = new byte[checked((int)stream.Length)]; stream.ReadExactly(bytes); return bytes;
}
byte[] Mutate(byte[] source, int iteration)
{
    byte[] bytes = source.ToArray();
    if (iteration % 7 == 0) return bytes[..(int)(Next() % (uint)(bytes.Length + 1))];
    for (int i = 0, n = 1 + (int)(Next() % 4); i < n && bytes.Length != 0; i++)
        bytes[Next() % bytes.Length] ^= (byte)(1 + Next() % 255);
    return bytes;
}
void Bound(Database db)
{
    db.Limits.Set(LimitCategory.Length, 65536); db.Limits.Set(LimitCategory.SqlLength, 16384);
    db.Limits.Set(LimitCategory.ExpressionDepth, 32); db.Limits.Set(LimitCategory.ParserDepth, 64);
    db.Limits.Set(LimitCategory.TriggerDepth, 16);
    int steps = 0; db.SetProgressHandler(100, () => ++steps >= 100);
}
void NativeBounds(NativeDatabase db) { db.Limit(0, 65536); db.Limit(1, 16384); db.Limit(3, 32); db.Limit(10, 16); }
bool Expected(Exception error) => error is EngineException or VfsException or InvalidDataException;
void Probe(Database db, string sql)
{
    try { db.Query(sql); successes++; }
    catch (Exception error) when (Expected(error)) { rejections++; }
}
void Compare(Database db, NativeDatabase native, string sql, bool requireEquivalent)
{
    NativeResult expected = native.Query(sql);
    IReadOnlyList<SqlValue[]>? actual = null; Exception? failure = null;
    try { actual = db.Query(sql); } catch (Exception error) when (Expected(error)) { failure = error; }
    if (failure != null || expected.ResultCode != 0)
    {
        if (requireEquivalent && (failure == null) != (expected.ResultCode == 0))
            throw new InvalidOperationException($"Rejection differs: {sql}; native={expected.Error}; managed={failure}");
        rejections++; return;
    }
    if (actual!.Count != expected.Rows.Length) throw new InvalidOperationException("Row count differs: " + sql);
    for (int r = 0; r < actual.Count; r++)
    {
        if (actual[r].Length != expected.Rows[r].Length) throw new InvalidOperationException("Column count differs");
        for (int c = 0; c < actual[r].Length; c++)
        {
            SqlValue value = actual[r][c];
            NativeValue cell = value.Type switch
            {
                StorageClass.Null => NativeValue.Null, StorageClass.Integer => NativeValue.From(value.Integer),
                StorageClass.Real => NativeValue.From(value.Real), StorageClass.Text => NativeValue.FromUtf8(value.Bytes.ToArray()),
                _ => NativeValue.From(value.Bytes.ToArray())
            };
            if (!cell.ContentEquals(expected.Rows[r][c])) throw new InvalidOperationException($"Value differs at {r}/{c}: {sql}");
        }
    }
    successes++;
}
