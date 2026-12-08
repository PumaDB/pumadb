using NUnit.Framework;
using PumaDB.Examples;

namespace PumaDB.Tests;

public sealed class ApiExamplesTests
{
    [Test] public void StringAndUtf8ExamplesRun()
    {Assert.That(ApiExamples.StringQuery(),Is.EqualTo(18));Assert.That(ApiExamples.Utf8AndCallbacks(),Is.EqualTo("[café]"));}
}
