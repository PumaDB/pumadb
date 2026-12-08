using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;

namespace PumaDB.Tests;

[TestFixture]
public sealed class StatementOptimizationTests
{
    [Test]
    public void SharedImmutableSyntaxKeepsEachStatementsBindingsAndNamesIndependent()
    {
        using var first = Database.Open(":memory:"); using var second = Database.Open(":memory:");
        using var a = first.Prepare("SELECT :a+3,?32,?33,NULL,9").Statement!;
        using var b = first.Prepare("SELECT :b + 3,?32,?33,NULL,9").Statement!;
        using var c = second.Prepare("SELECT :c/*name*/+3,?32,?33,NULL,9").Statement!;
        Statement[] statements = [a, b, c];
        string[] names = [":a+3", ":b + 3", ":c/*name*/+3"];
        for (int pass = 0; pass < 8; pass++)
        {
            for (int i = 0; i < statements.Length; i++)
            {
                var statement = statements[i];
                Assert.That(statement.Bind(1, pass * 10 + i), Is.EqualTo(ResultCode.Ok));
                Assert.That(statement.Bind(32, pass + i + .5), Is.EqualTo(ResultCode.Ok));
                Assert.That(statement.BindNull(33), Is.EqualTo(ResultCode.Ok));
            }
            for (int i = statements.Length - 1; i >= 0; i--)
            {
                var statement = statements[i];
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
                Assert.That(statement.GetColumnName(0), Is.EqualTo(names[i]));
                Assert.That(statement.GetInt64(0), Is.EqualTo(pass * 10 + i + 3));
                Assert.That(statement.GetDouble(1), Is.EqualTo(pass + i + .5));
                Assert.That(statement.GetColumnType(2), Is.EqualTo(ColumnType.Null));
                Assert.That(statement.GetColumnType(3), Is.EqualTo(ColumnType.Null));
                Assert.That(statement.GetInt64(4), Is.EqualTo(9));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                Assert.That(statement.ClearBindings(), Is.EqualTo(ResultCode.Ok));
            }
        }
    }

    [TestCase(0), TestCase(1), TestCase(2)]
    public void DeferredCloseTracksActiveStatementsFinalizedInDifferentOrders(int order)
    {
        using var db = Database.Open(":memory:");
        Statement[] statements = Enumerable.Range(0, 4).Select(i => db.Prepare($"SELECT {i}").Statement!).ToArray();
        foreach (Statement statement in statements.Take(3)) Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(db.TryClose(), Is.EqualTo(ResultCode.Busy));
        db.Dispose();
        Assert.That(db.Prepare("SELECT 1").Code, Is.EqualTo(ResultCode.Misuse));
        int[] sequence = order switch { 0 => [0, 1, 2, 3], 1 => [3, 2, 1, 0], _ => [1, 3, 0, 2] };
        for (int i = 0; i < sequence.Length; i++)
        {
            Statement statement = statements[sequence[i]];
            Assert.That(statement.FinalizeStatement(), Is.EqualTo(ResultCode.Ok));
            Assert.That(statement.FinalizeStatement(), Is.EqualTo(ResultCode.Ok));
            Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Misuse));
            Assert.That(db.TryClose(), Is.EqualTo(i == sequence.Length - 1 ? ResultCode.Ok : ResultCode.Busy));
        }
    }

    [Test]
    public void ParameterMetadataUsesFirstNameAndHandlesSparseSlots()
    {
        using var db = Database.Open(":memory:");
        using var statement = db.Prepare("SELECT ?3,?03,:name,?4,?,@Name").Statement!;
        Assert.That(statement.ParameterCount, Is.EqualTo(6));
        Assert.That(Enumerable.Range(0, 8).Select(statement.GetParameterName),
            Is.EqualTo(new string?[] { null, null, null, "?3", ":name", null, "@Name", null }));
        Assert.That(statement.FindParameter("?3"u8), Is.EqualTo(3));
        Assert.That(statement.FindParameter("?03"u8), Is.Zero);
        Assert.That(statement.FindParameter("?4"u8), Is.Zero);
        Assert.That(statement.FindParameter(":name"u8), Is.EqualTo(4));
        Assert.That(statement.FindParameter("@Name"u8), Is.EqualTo(6));
        Assert.That(statement.FindParameter("@name"u8), Is.Zero);
        Assert.That(statement.FindParameter("?"u8), Is.Zero);
    }

    [Test]
    public void ParameterMetadataDoesNotAllocatePerLookupOrDecodeInvalidUtf8Names()
    {
        using var db = Database.Open(":memory:");
        using var statement = db.Prepare("SELECT ?,?01,?1,:é,:\uFFFD,?32766").Statement!;
        Assert.That(statement.GetParameterName(1), Is.EqualTo("?01"));
        Assert.That(statement.GetParameterName(32765), Is.Null);
        Assert.That(statement.GetParameterName(32766), Is.EqualTo("?32766"));
        Assert.That(statement.FindParameter(":é"u8), Is.EqualTo(2));
        Assert.That(statement.FindParameter(":\uFFFD"u8), Is.EqualTo(3));
        Assert.That(statement.FindParameter(new byte[] { (byte)':', 0xff }), Is.Zero);
        long before = GC.GetAllocatedBytesForCurrentThread(); long sum = 0;
        for (int i = 0; i < 512; i++)
        { sum += statement.FindParameter(":é"u8); sum += statement.GetParameterName(32766)!.Length; }
        long allocation = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(sum, Is.EqualTo(512 * 8));
        Assert.That(allocation, Is.Zero);
    }

    [Test]
    public void RepeatedConstantExecutionDoesNotOpenStorageAndBindingsSurviveReset()
    {
        var vfs = new MemoryVfs();
        using var db = Database.Open("/constant-step", new() { Vfs = vfs });
        using var statement = db.Prepare("SELECT ?1+2, 'text'").Statement!;
        vfs.ClearOperations();
        for (int i = 0; i < 3; i++)
        {
            Assert.That(statement.Bind(1, i), Is.EqualTo(ResultCode.Ok));
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
            Assert.That(statement.GetInt64(0), Is.EqualTo(i + 2));
            Assert.That(statement.GetText(1), Is.EqualTo("text"));
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
            Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
        }
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(statement.GetInt64(0), Is.EqualTo(4));
        Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
        Assert.That(vfs.Operations, Is.Empty);
        Assert.That(db.GetTransactionState(), Is.EqualTo(TransactionState.None));
        Assert.That(statement.ClearBindings(), Is.EqualTo(ResultCode.Ok));
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(statement.GetColumnType(0), Is.EqualTo(ColumnType.Null));
    }

    [Test]
    public void ExecutionHonorsLoweredSchemaLimitAfterConstantPrepare()
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE TABLE t(a)");
        using var statement = db.Prepare("SELECT 1").Statement!;
        db.Limits.Set(LimitCategory.Schema, 0);
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Error));
        Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Error));
        db.Limits.Set(LimitCategory.Schema, 100);
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(statement.GetInt64(0), Is.EqualTo(1));
    }
}
