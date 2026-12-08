using System.Data;
using System.Data.Common;
using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NUnit.Framework;
using Native = Microsoft.Data.Sqlite;

namespace PumaDB.Data.Sqlite.Tests;

[TestFixture, NonParallelizable]
public class ConsumerReplacementTests
{
    [TestCase(false), TestCase(true)]
    public async Task UnchangedDapperAndDataTableConsumerWorks(bool asynchronous)
    {
        async Task<string> Run(DbProviderFactory factory)
        {
            await using DbConnection connection = factory.CreateConnection()!;
            connection.ConnectionString = "Data Source=:memory:;Pooling=False";
            if (asynchronous) await connection.OpenAsync(); else connection.Open();
            const string schema = "CREATE TABLE t(id INTEGER PRIMARY KEY,name TEXT,b BLOB);";
            if (asynchronous) await connection.ExecuteAsync(schema); else connection.Execute(schema);
            await using var transaction = await connection.BeginTransactionAsync();
            var payload = Enumerable.Range(0, 131072).Select(i => (byte)i).ToArray();
            const string insert = "INSERT INTO t VALUES(@Id,@Name,@Bytes)";
            var row = new { Id = 1L, Name = "hé😀", Bytes = payload };
            if (asynchronous) await connection.ExecuteAsync(insert, row, transaction);
            else connection.Execute(insert, row, transaction);
            if (asynchronous) await transaction.CommitAsync(); else transaction.Commit();
            const string query = "SELECT id AS Id,name AS Name,b AS Bytes FROM t WHERE id=@Id";
            var result = asynchronous ? await connection.QuerySingleAsync<Row>(query, new { Id = 1 })
                : connection.QuerySingle<Row>(query, new { Id = 1 });
            Assert.That(result.Bytes, Is.EqualTo(payload));
            using (var grid = asynchronous ? await connection.QueryMultipleAsync("SELECT id FROM t;SELECT name FROM t")
                : connection.QueryMultiple("SELECT id FROM t;SELECT name FROM t"))
            {
                Assert.That(asynchronous ? (await grid.ReadAsync<long>()).Single() : grid.Read<long>().Single(), Is.EqualTo(1));
                Assert.That(asynchronous ? (await grid.ReadAsync<string>()).Single() : grid.Read<string>().Single(), Is.EqualTo(row.Name));
            }
            using var command = connection.CreateCommand(); command.CommandText = "SELECT id,name FROM t";
            using (var reader = asynchronous ? await command.ExecuteReaderAsync() : command.ExecuteReader())
            {
                var table = new DataTable(); table.Load(reader);
                Assert.That(table.Rows[0]["name"], Is.EqualTo(row.Name));
                Assert.That(table.Columns["id"]!.DataType, Is.EqualTo(typeof(long)));
            }
            command.CommandText = "SELECT b FROM t WHERE id=$id";
            var parameter = command.CreateParameter(); parameter.ParameterName = "$id"; parameter.Value = 1L;
            command.Parameters.Add(parameter); command.Prepare();
            for (int i = 0; i < 3; i++)
            {
                using var reader = asynchronous ? await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess)
                    : command.ExecuteReader(CommandBehavior.SequentialAccess);
                Assert.That(asynchronous ? await reader.ReadAsync() : reader.Read(), Is.True);
                using var stream = reader.GetStream(0); using var copy = new MemoryStream();
                if (asynchronous) await stream.CopyToAsync(copy); else stream.CopyTo(copy);
                Assert.That(copy.ToArray(), Is.EqualTo(payload));
            }
            return result.Id + ":" + result.Name + ":" + result.Bytes.Length;
        }
        Assert.That(await Run(SqliteFactory.Instance), Is.EqualTo(await Run(Native.SqliteFactory.Instance)));
    }

    public sealed class Row
    {
        public long Id { get; set; }
        public string Name { get; set; } = "";
        public byte[] Bytes { get; set; } = [];
    }

    [TestCase("construction"), TestCase("query"), TestCase("transaction"), TestCase("function"), TestCase("migration")]
    public void PinnedEfCoreConcreteConsumerProbe(string operation)
    {
        string Run(bool native)
        {
            using DbConnection connection = native ? new Native.SqliteConnection("Data Source=:memory:") : new SqliteConnection("Data Source=:memory:");
            connection.Open();
            var options = new DbContextOptionsBuilder<ProbeContext>().UseSqlite(connection).Options;
            using var context = new ProbeContext(options);
            try
            {
                if (operation == "construction") return context.Database.ProviderName!;
                if (operation == "migration")
                {
                    context.Database.Migrate();
                    context.Database.ExecuteSqlRaw("INSERT INTO Items VALUES(1,'first')");
                    return context.Items.Single().Name;
                }
                context.Database.ExecuteSqlRaw("CREATE TABLE Items(Id INTEGER PRIMARY KEY,Name TEXT);INSERT INTO Items VALUES(1,'first')");
                if (operation == "transaction")
                {
                    using var transaction = context.Database.BeginTransaction();
                    context.Items.Add(new Item { Id = 2, Name = "second" }); context.SaveChanges(); transaction.Rollback();
                    return context.Items.Count().ToString();
                }
                if (operation == "function")
                    return context.Database.SqlQueryRaw<int>("SELECT ef_compare('1.5','1.0') AS Value").Single().ToString();
                return context.Items.Where(item => item.Id == 1).Single().Name;
            }
            catch (Exception error) { return error.GetType().Name + ": " + error.Message; }
        }
        string reference = Run(true), actual = Run(false);
        TestContext.Out.WriteLine($"EF 10.0.14 {operation}: reference={reference}; provider={actual}");
        Assert.That(reference, Is.EqualTo(operation switch
        {
            "construction" => "Microsoft.EntityFrameworkCore.Sqlite",
            "transaction" or "function" => "1",
            _ => "first"
        }));
        if (operation == "function")
            Assert.That(actual, Is.EqualTo("SqliteException: SQLite Error 1: 'no such function: ef_compare'."),
                "EF Core registers its support functions only on Microsoft.Data.Sqlite.SqliteConnection; a separate integration adapter is required.");
        else Assert.That(actual, Is.EqualTo(reference));
    }

    public sealed class Item { public long Id { get; set; } public string Name { get; set; } = ""; }
    public sealed class ProbeContext(DbContextOptions<ProbeContext> options) : DbContext(options)
    {
        public DbSet<Item> Items => Set<Item>();
        protected override void OnModelCreating(ModelBuilder builder) => builder.Entity<Item>().ToTable("Items");
    }

    [DbContext(typeof(ProbeContext)), Migration("202611020001_Initial")]
    public sealed class InitialMigration : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
            => migrationBuilder.Sql("CREATE TABLE Items(Id INTEGER PRIMARY KEY,Name TEXT)");
        protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("Items");
    }
}
