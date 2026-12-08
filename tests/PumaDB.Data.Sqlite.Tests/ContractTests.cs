using System.Data;
using System.Data.Common;
using System.Text.Json;
using NUnit.Framework;
using PumaDB.ProviderReference;
using Native = Microsoft.Data.Sqlite;

namespace PumaDB.Data.Sqlite.Tests;

[TestFixture]
public class ContractTests
{
    [Test]
    public async Task SameConsumerCompilesAndExecutesAgainstSeparateProviderAssemblies()
    {
        Assert.That(typeof(ProviderMigration.Reference.Consumer).Assembly, Is.Not.SameAs(typeof(ProviderMigration.Managed.Consumer).Assembly));
        Assert.That(await ProviderMigration.Managed.Consumer.Run(), Is.EqualTo(await ProviderMigration.Reference.Consumer.Run()));
    }
    [Test]
    public void ApiMatchesPinnedManagedSurface()
    {
        var reference = ApiContract.Capture(typeof(Native.SqliteConnection).Assembly, "Microsoft.Data.Sqlite");
        var expected = JsonSerializer.Deserialize<SortedDictionary<string, string>>(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "Reference/api.json")))!;
        Assert.That(reference, Is.EqualTo(expected), "Pinned package API drift");
        var actual = ApiContract.Capture(typeof(SqliteConnection).Assembly, "PumaDB.Data.Sqlite");
        using var boundaryFile = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "Reference/native-signature-boundaries.json")));
        var nativeBoundaries = boundaryFile.RootElement.EnumerateArray().Select(e => e.GetProperty("key").GetString()!).ToArray();
        Assert.That(nativeBoundaries.Distinct().Count(), Is.EqualTo(nativeBoundaries.Length));
        Assert.That(nativeBoundaries, Is.EquivalentTo(reference.Where(p => p.Value.Contains("SQLitePCL.") || p.Key.Contains("SQLitePCL.")).Select(p => p.Key)));
        Assert.That(nativeBoundaries.Length, Is.EqualTo(5), "Review any change in the native handle boundary");
        foreach (var key in nativeBoundaries) reference.Remove(key);
        using var additions = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "Reference/managed-api-additions.json")));
        foreach (var addition in additions.RootElement.EnumerateArray())
        {
            string key = addition.GetProperty("key").GetString()!;
            if (addition.TryGetProperty("referenceSignature", out var original))
                Assert.That(reference[key], Is.EqualTo(original.GetString()), "Stale implementation-attribute disposition");
            else Assert.That(reference.ContainsKey(key), Is.False, "Stale managed API addition");
            Assert.That(addition.GetProperty("reason").GetString(), Is.Not.Empty);
            reference[key] = addition.GetProperty("signature").GetString()!;
        }
        var differences = reference.Keys.Union(actual.Keys).Where(key => reference.GetValueOrDefault(key) != actual.GetValueOrDefault(key))
            .Select(key => key + "\nEXPECTED " + reference.GetValueOrDefault(key) + "\nACTUAL " + actual.GetValueOrDefault(key));
        Assert.That(differences, Is.Empty);
    }

    [Test]
    public void FactoryAndBaseDispatchUseManagedProvider()
    {
        Assert.That(typeof(SqliteConnection).Assembly, Is.Not.SameAs(typeof(Native.SqliteConnection).Assembly));
        DbProviderFactories.RegisterFactory("PumaDB.Data.Sqlite", SqliteFactory.Instance);
        var factory = DbProviderFactories.GetFactory("PumaDB.Data.Sqlite");
        Assert.That(factory, Is.SameAs(SqliteFactory.Instance));
        using DbConnection connection = factory.CreateConnection()!;
        connection.ConnectionString = "Data Source=:memory:";
        connection.Open();
        using DbCommand command = connection.CreateCommand();
        command.CommandText = "SELECT 42";
        using DbDataReader reader = command.ExecuteReader();
        Assert.That(reader, Is.TypeOf<SqliteDataReader>());
        Assert.That(reader.Read(), Is.True);
        Assert.That(reader.GetInt64(0), Is.EqualTo(42));
        Assert.That(factory.CanCreateDataAdapter, Is.False);
        Assert.That(factory.CanCreateCommandBuilder, Is.False);
    }

    [Test]
    public void StateHandlerExceptionsLeaveObservableStateMatchingReference()
    {
        foreach (DbConnection connection in new DbConnection[] { new Native.SqliteConnection("Data Source=:memory:"), new SqliteConnection("Data Source=:memory:") })
        {
            using (connection)
            {
                StateChangeEventHandler handler = (_, _) => throw new ApplicationException("state handler");
                connection.StateChange += handler;
                Assert.Throws<ApplicationException>(connection.Open);
                Assert.That(connection.State, Is.EqualTo(ConnectionState.Open));
                Assert.Throws<ApplicationException>(connection.Close);
                Assert.That(connection.State, Is.EqualTo(ConnectionState.Closed));
                connection.StateChange -= handler;
                connection.Open();
            }
        }
    }
}
