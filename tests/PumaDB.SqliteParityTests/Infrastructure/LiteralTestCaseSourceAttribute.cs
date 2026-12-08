using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;

namespace PumaDB.SqliteParityTests;

/// <summary>Keep source identities containing Tcl braces literal in NUnit reports.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
internal sealed class LiteralTestCaseSourceAttribute(string source) : NUnitAttribute, ITestBuilder
{
    internal const string NameProperty = "PumaDB.OriginalTestName";
    public IEnumerable<TestMethod> BuildFrom(IMethodInfo method, Test? suite)
    {
        foreach (var test in new TestCaseSourceAttribute(source).BuildFrom(method, suite))
        {
            RestoreName(test);
            yield return test;
        }
    }

    internal static void RestoreName(TestMethod test)
    {
        // NUnit interprets {a}, {c}, {2}, etc. in SetName as format tokens.
        // The ledger's names are identities, never display-name templates.
        if (test.Properties.Get(NameProperty) is not string name) return;
        test.FullName = test.FullName[..^test.Name.Length] + name;
        test.Name = name;
    }
}
