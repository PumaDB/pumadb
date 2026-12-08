using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M19EncodingBackupTests
{
    [TestCase("")]
    [TestCase("CREATE TEMP TABLE retained(x);INSERT INTO retained VALUES('retained')")]
    [TestCase("ATTACH ':memory:' AS aux;CREATE TABLE aux.retained(x);INSERT INTO aux.retained VALUES('retained')")]
    public void BackupEncodingReplacementPreservesRetainedSchemaContracts(string retained)
    {
        using var nativeSource=new NativeDatabase();
        using var nativeDestination=new NativeDatabase();
        using var source=Database.Open(":memory:");
        using var destination=Database.Open(":memory:");
        const string original="CREATE TABLE original(x);INSERT INTO original VALUES(1)";
        const string replacement="PRAGMA encoding='UTF-16be';CREATE TABLE replacement(x);INSERT INTO replacement VALUES('é😀')";
        nativeSource.Execute(replacement);source.Execute(replacement);
        nativeDestination.Execute(original);destination.Execute(original);
        if(retained.Length!=0){nativeDestination.Execute(retained);destination.Execute(retained);}
        Assert.That(nativeSource.BackupTo(nativeDestination),Is.Zero);
        source.BackupTo(destination);
        var native=nativeDestination.Query("SELECT x FROM replacement");
        Assert.That(native.ResultCode,Is.EqualTo(1));
        Assert.That(native.Error,Is.EqualTo("attached databases must use the same text encoding as main database"));
        if(retained.Length==0)
        {
            // The standalone managed backup contract includes encoding and
            // page-size replacement. Retain and assert that deliberate API
            // difference instead of claiming SQLite has the same behavior.
            Assert.That(destination.Query("SELECT x FROM replacement")[0][0].GetText(),Is.EqualTo("é😀"));
        }
        else
        {
            Assert.That(destination.TryExecute("SELECT x FROM replacement"),Is.EqualTo(ResultCode.Error));
            Assert.That(destination.LastError?.Message,Is.EqualTo(native.Error));
        }
    }
}
