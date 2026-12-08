using PumaDB.SqliteParity;
namespace PumaDB.SqliteParityTests;
[SetUpFixture]
internal sealed class PinnedOracle
{
    [OneTimeSetUp]
    public void RequirePinnedEngine()
    {
        Oracle.Load();
        TestContext.Progress.WriteLine("SQLite parity oracle SHA-256: " + Oracle.BinarySha256);
    }
}
