using System.Collections;
using NUnit.Framework;
using Assert = NUnit.Framework.Assert;

namespace PumaDB.Data.Sqlite.Tests;

// Small assertion translation for the preserved xUnit source tests. Each test
// retains its original method and parameter identities in the coverage ledger.
internal static class UpstreamAssert
{
    internal static void Equal(object? expected, object? actual) => Assert.That(actual, Is.EqualTo(expected));
    internal static void NotEqual(object? expected, object? actual) => Assert.That(actual, Is.Not.EqualTo(expected));
    internal static void Equal<T>(T[] expected, T[] actual) => Assert.That(actual, Is.EqualTo(expected));
    internal static void Equal(byte[] expected, byte[] actual) => Assert.That(actual, Is.EqualTo(expected));
    internal static void Same(object? expected, object? actual) => Assert.That(actual, Is.SameAs(expected));
    internal static void NotSame(object? expected, object? actual) => Assert.That(actual, Is.Not.SameAs(expected));
    internal static void StartsWith(string expected, string actual) => Assert.That(actual, Does.StartWith(expected));
    internal static void DoesNotContain(object value, IEnumerable items) => Assert.That(items, Does.Not.Contain(value));
    internal static void Null(object? value) => Assert.That(value, Is.Null);
    internal static void NotNull(object? value) => Assert.That(value, Is.Not.Null);
    internal static void Empty(IEnumerable? value) => Assert.That(value, Is.Empty);
    internal static void True(bool? value) => Assert.That(value, Is.True);
    internal static void False(bool value) => Assert.That(value, Is.False);
    internal static void Contains(object value, IEnumerable items) => Assert.That(items, Does.Contain(value));
    internal static void Contains(string value, string text) => Assert.That(text, Does.Contain(value));
    internal static T IsType<T>(object? value) { Assert.That(value, Is.TypeOf<T>()); return (T)value!; }
    internal static void Fail(string? message = null) => Assert.Fail(message ?? "Expected test failure");
    internal static T Single<T>(IEnumerable<T> values) { var items = values.ToArray(); Assert.That(items, Has.Length.EqualTo(1)); return items[0]; }
    internal static object Single(IEnumerable values) => Single(values.Cast<object>());
    internal static void Contains<T>(IEnumerable<T> values, Predicate<T> match) => Assert.That(values.Any(v => match(v)), Is.True);
    internal static void Collection<T>(IEnumerable<T> values, params Action<T>[] checks)
    { var items = values.ToArray(); Assert.That(items, Has.Length.EqualTo(checks.Length)); for (int i = 0; i < checks.Length; i++) checks[i](items[i]); }
    internal static void InRange(long value, long low, long high) => Assert.That(value, Is.InRange(low, high));
    internal static T Throws<T>(TestDelegate action) where T : Exception => Assert.Throws<T>(action)!;
    internal static T Throws<T>(Func<object?> action) where T : Exception => Assert.Throws<T>(() => { _ = action(); })!;
    internal static T ThrowsAny<T>(TestDelegate action) where T : Exception => Assert.Catch<T>(action)!;
    internal static T ThrowsAny<T>(Func<object?> action) where T : Exception => Assert.Catch<T>(() => { _ = action(); })!;
}
