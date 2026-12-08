using System.Data.Common;
using System.Text;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;
using Managed = PumaDB.Data.Sqlite;
using Reference = Microsoft.Data.Sqlite;

internal static class FeatureWorkloads
{
    internal static void Run(string engine, Database? database, DbConnection? connection, Action<string, int, Func<long>> measure)
    {
        bool direct = database is not null;
        void Execute(string sql)
        {
            if (direct) database!.Execute(sql);
            else { using var command = connection!.CreateCommand(); command.CommandText = sql; command.ExecuteNonQuery(); }
        }
        DbCommand Command(string sql)
        { var c = connection!.CreateCommand(); c.CommandText = sql; return c; }

        foreach (int size in new[] { 0, 1, 65536, 1048576, -1048576 })
        {
            bool truncated = size < 0, blob = Math.Abs(size) > 1;
            string name = size switch { 0 => "parameter-scalar-unchanged", 1 => "parameter-scalar-changing", < 0 => "parameter-blob-1m-truncated-256", _ => "parameter-mutable-blob-" + size };
            string sql = blob ? "SELECT length($v)" : "SELECT $v";
            byte[] buffer = new byte[blob ? Math.Abs(size) : 0];
            using var statement = direct ? database!.Prepare(sql).Statement : null;
            using var command = direct ? null : Command(sql);
            DbParameter? parameter = null;
            if (command is not null) { parameter = command.CreateParameter(); parameter.ParameterName = "$v"; parameter.Value = blob ? buffer : 42L; if (truncated) parameter.Size = 256; command.Parameters.Add(parameter); command.Prepare(); }
            long sequence = 0;
            measure(name, blob ? 50 : 1000, () =>
            {
                long value = size == 1 ? ++sequence : 42;
                if (blob) buffer[0]++;
                if (direct)
                {
                    if (blob) statement!.BindBlob(1, truncated ? buffer.AsSpan(0, 256) : buffer); else statement!.Bind(1, value);
                    if (statement.Step() != ResultCode.Row) throw new Exception("parameter result");
                    long result = statement.GetInt64(0); statement.Reset(); return result;
                }
                if (!blob) parameter!.Value = value;
                return (long)command!.ExecuteScalar()!;
            });
        }

        void Scan(string name, string sql, bool boxed = false, bool ordinal = false)
        {
            if (direct && (ordinal || boxed)) return; // No identical engine ordinal/boxed-value API.
            using var statement = direct ? database!.Prepare(sql).Statement : null;
            using var command = direct ? null : Command(sql); command?.Prepare();
            measure(name, 30, () =>
            {
                long sum = 0;
                if (direct)
                {
                    ResultCode code;
                    while ((code = statement!.Step()) == ResultCode.Row)
                    {
                        sum += statement.GetInt64(0);
                        if (statement.ColumnCount > 1) sum += statement.GetText(1).Length + statement.GetInt64(2);
                    }
                    if (code != ResultCode.Done) throw new Exception("scan failed"); statement.Reset();
                }
                else
                {
                    using var reader = command!.ExecuteReader();
                    while (reader.Read())
                    {
                        sum += boxed ? (long)reader.GetValue(0) : reader.GetInt64(0);
                        if (reader.FieldCount > 1)
                            sum += boxed ? ((string)reader.GetValue(1)).Length + (long)reader.GetValue(2)
                                : reader.GetString(ordinal ? reader.GetOrdinal("v") : 1).Length + reader.GetInt64(2);
                    }
                }
                return sum;
            });
        }
        Scan("reader-narrow-typed-1000", "SELECT id FROM t");
        Scan("reader-wide-typed-1000", "SELECT id,v,k FROM t");
        Scan("reader-wide-boxed-1000", "SELECT id,v,k FROM t", boxed: true);
        Scan("reader-repeated-ordinal-1000", "SELECT id,v,k FROM t", ordinal: true);
        if (!direct)
        {
            // Neither provider exposes an external SqliteDataReader constructor.
            // Exercise the supported derived-command/base-reader dispatch instead.
            using DbCommand command = engine == "reference" ? new ReferenceCommand() : new ManagedCommand();
            command.Connection = connection; command.CommandText = "SELECT id FROM t"; command.Prepare();
            measure("reader-derived-command-1000", 30, () =>
            {
                using DbDataReader reader = command.ExecuteReader(); long sum = 0;
                while (reader.Read()) sum += reader.GetInt64(0);
                return sum;
            });
        }
        if (!direct)
        {
            using var command = Command("SELECT id,v,k FROM t WHERE id=1"); command.Prepare();
            measure("reader-schema-table", 100, () => { using var reader = command.ExecuteReader(); return reader.GetSchemaTable()!.Rows.Count; });
        }

        foreach (string durability in new[] { "NORMAL", "FULL" })
        {
            Execute("PRAGMA synchronous=" + durability);
            using var statement = direct ? database!.Prepare("UPDATE t SET k=k+1 WHERE id=1").Statement : null;
            using var command = direct ? null : Command("UPDATE t SET k=k+1 WHERE id=1"); command?.Prepare();
            measure("write-autocommit-" + durability.ToLowerInvariant(), durability == "FULL" ? 5 : 20, () =>
            {
                if (!direct) return command!.ExecuteNonQuery();
                if (statement!.Step() != ResultCode.Done) throw new Exception("autocommit update");
                statement.Reset(); return database!.Changes;
            });
        }

        Execute("CREATE TABLE feature_blob(id INTEGER PRIMARY KEY,b BLOB,txt TEXT); INSERT INTO feature_blob VALUES(1,zeroblob(1048576),replace(hex(zeroblob(65536)),'0','a'))");
        if (!direct)
        {
            foreach (bool text in new[] { false, true })
            {
                using var command = Command(text ? "SELECT txt FROM feature_blob" : "SELECT b FROM feature_blob"); command.Prepare();
                byte[] bytes = new byte[4096]; char[] chars = new char[4096];
                measure(text ? "reader-getchars-4k-chunks" : "reader-getbytes-4k-chunks", 5, () =>
                {
                    using var reader = command.ExecuteReader(); reader.Read(); long position = 0, count;
                    while ((count = text ? reader.GetChars(0, position, chars, 0, chars.Length) : reader.GetBytes(0, position, bytes, 0, bytes.Length)) != 0) position += count;
                    if (position != (text ? 131072 : 1048576)) throw new Exception("chunk count"); return position;
                });
            }
        }

        var tokens = new List<IDisposable>();
        if (direct)
        {
            tokens.Add(database!.RegisterScalar("feature_twice", 1, (c, v) => c.SetResult(v[0].ToInteger() * 2)));
            tokens.Add(database.RegisterAggregate("feature_sum", 1, () => new Sum()));
            tokens.Add(database.RegisterCollation("feature_order", (a, b) => StringComparer.Ordinal.Compare(Encoding.UTF8.GetString(a), Encoding.UTF8.GetString(b))));
        }
        else if (connection is Managed.SqliteConnection managed)
        {
            managed.CreateFunction<long, long>("feature_twice", x => x * 2);
            managed.CreateAggregate<long, long>("feature_sum", 0, (a, x) => a + x);
            managed.CreateCollation("feature_order", StringComparer.Ordinal.Compare);
        }
        else
        {
            var native = (Reference.SqliteConnection)connection!;
            native.CreateFunction<long, long>("feature_twice", x => x * 2);
            native.CreateAggregate<long, long>("feature_sum", 0, (a, x) => a + x);
            native.CreateCollation("feature_order", StringComparer.Ordinal.Compare);
        }
        try
        {
            Scan("callback-scalar-1000", "SELECT feature_twice(id) FROM t");
            Scan("callback-aggregate-1000", "SELECT feature_sum(id) FROM t");
            Scan("callback-collation-1000", "SELECT id FROM t ORDER BY v COLLATE feature_order");
        }
        finally { foreach (var token in tokens) token.Dispose(); }

        foreach (int length in new[] { 65536, 1048576 })
        {
            Execute($"UPDATE feature_blob SET b=zeroblob({length}) WHERE id=1");
            using var transaction = direct ? null : connection!.BeginTransaction();
            if (direct) database!.Execute("BEGIN IMMEDIATE");
            using var nativeBlob = connection is Reference.SqliteConnection n ? new Reference.SqliteBlob(n, "feature_blob", "b", 1) : null;
            using var providerBlob = connection is Managed.SqliteConnection p ? new Managed.SqliteBlob(p, "feature_blob", "b", 1) : null;
            using var engineBlob = direct ? database!.OpenBlob("feature_blob", "b", 1, writable: true) : null;
            Stream? stream = (Stream?)nativeBlob ?? providerBlob;
            byte[] buffer = new byte[128]; long sequence = 0; int lastWrite = 0;
            // Steady tiering warmup can execute millions of operations. Keep
            // offset arithmetic wide, and sample enough calls for nanosecond I/O.
            measure("blob-random-write-128-of-" + length, 10000, () =>
            {
                int offset = lastWrite = (int)(++sequence * 313 % (length - buffer.Length)); buffer[0]++;
                if (direct) engineBlob!.Write(offset, buffer); else { stream!.Position = offset; stream.Write(buffer); }
                return buffer[0];
            });
            byte[] verify = new byte[buffer.Length];
            if (direct) engineBlob!.Read(lastWrite, verify); else { stream!.Position = lastWrite; stream.ReadExactly(verify); }
            if (!verify.AsSpan().SequenceEqual(buffer)) throw new Exception("incremental write contents");
            byte[] chunk = new byte[4096];
            measure("blob-read-4k-of-" + length, 10000, () =>
            {
                int offset = (int)(++sequence * 313 % (length - chunk.Length));
                if (direct) engineBlob!.Read(offset, chunk);
                else { stream!.Position = offset; if (stream.Read(chunk) != chunk.Length) throw new Exception("incremental read length"); }
                return chunk.Length + chunk[0];
            });
            // End each incremental handle before rollback/backup.
            engineBlob?.Dispose(); stream?.Dispose();
            if (direct) database!.Execute("ROLLBACK"); else transaction!.Rollback();
        }

        foreach (int pageSize in new[] { 512, 4096 })
        foreach (int bytes in new[] { 65536, 1048576 })
        {
            using var sourceEngine = direct ? Database.Open(":memory:") : null;
            using var targetEngine = direct ? Database.Open(":memory:") : null;
            using DbConnection? source = direct ? null : engine == "reference" ? new Reference.SqliteConnection("Data Source=:memory:") : new Managed.SqliteConnection("Data Source=:memory:");
            using DbConnection? target = direct ? null : engine == "reference" ? new Reference.SqliteConnection("Data Source=:memory:") : new Managed.SqliteConnection("Data Source=:memory:");
            string seed = $"PRAGMA page_size={pageSize};CREATE TABLE payload(b);INSERT INTO payload VALUES(zeroblob({bytes}))";
            if (direct) { sourceEngine!.Execute(seed); targetEngine!.Execute($"PRAGMA page_size={pageSize}"); }
            else
            {
                source!.Open(); target!.Open(); using var c = source.CreateCommand(); c.CommandText = seed; c.ExecuteNonQuery();
                using var setup = target.CreateCommand(); setup.CommandText = $"PRAGMA page_size={pageSize}"; setup.ExecuteNonQuery();
            }
            measure($"backup-{bytes}-page{pageSize}", 5, () =>
            {
                if (direct) { using var backup = sourceEngine!.BeginBackup(targetEngine!); if (backup.Step(-1) != ResultCode.Done) throw new Exception("backup"); }
                else if (source is Managed.SqliteConnection m) m.BackupDatabase((Managed.SqliteConnection)target!);
                else ((Reference.SqliteConnection)source!).BackupDatabase((Reference.SqliteConnection)target!);
                return bytes;
            });
            if (direct)
            {
                if (targetEngine!.Query("SELECT length(b) FROM payload")[0][0].ToInteger() != bytes) throw new Exception("backup contents");
            }
            else
            {
                using var verify = target!.CreateCommand(); verify.CommandText = "SELECT length(b) FROM payload";
                if ((long)verify.ExecuteScalar()! != bytes) throw new Exception("backup contents");
            }
        }
    }

    private sealed class Sum : AggregateFunction
    {
        private long _sum;
        public override void Step(FunctionContext context, ReadOnlySpan<SqlValue> arguments) => _sum += arguments[0].ToInteger();
        public override void Finish(FunctionContext context) => context.SetResult(_sum);
    }

    private sealed class ManagedCommand : Managed.SqliteCommand
    {
        public override Managed.SqliteDataReader ExecuteReader(System.Data.CommandBehavior behavior) => base.ExecuteReader(behavior);
    }
    private sealed class ReferenceCommand : Reference.SqliteCommand
    {
        public override Reference.SqliteDataReader ExecuteReader(System.Data.CommandBehavior behavior) => base.ExecuteReader(behavior);
    }
}
