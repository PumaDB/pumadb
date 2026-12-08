using System.Text.Json;
using System.Text.RegularExpressions;

namespace PumaDB.SqliteParityTests;

internal sealed class M19SqlDetailEvidence
{
    private readonly List<string> _kinds = [];

    internal void Observe(JsonElement row)
    {
        string kind = row.GetProperty("kind").GetString()!;
        if (kind is not ("sql-start" or "sql-end" or "typed-row")) return;
        string detail = row.GetProperty("detail").GetString()!;
        if (!detail.Contains("\"retainedSqlDetail", StringComparison.Ordinal)) return;
        using var document = JsonDocument.Parse(detail);
        var value = document.RootElement;
        if (value.TryGetProperty("retainedSqlDetailId", out var definition))
        {
            Assert.That(definition.GetInt32(), Is.EqualTo(_kinds.Count + 1), "Missing or duplicate SQL payload definition");
            Assert.That(value.EnumerateObject().Count(), Is.GreaterThan(1));
            Assert.That(value.TryGetProperty("retainedSqlDetailRef", out _), Is.False);
            Assert.That(kind, Is.EqualTo("sql-start"));
            Assert.That(value.EnumerateObject().Select(p => p.Name), Is.EquivalentTo(
                new[] { "call", "connection", "sql", "sqlHex", "parameters", "retainedSqlDetailId" }));
            Assert.That(value.GetProperty("call").GetInt64(), Is.Positive);
            Assert.That(value.GetProperty("connection").GetString(), Is.Not.Empty);
            Assert.That(value.GetProperty("sql").ValueKind, Is.EqualTo(JsonValueKind.String));
            Assert.That(value.GetProperty("parameters").ValueKind, Is.EqualTo(JsonValueKind.Array));
            Assert.That(Regex.IsMatch(value.GetProperty("sqlHex").GetString()!, @"\A(?:[0-9A-Fa-f]{2})*\z"), Is.True);
            _kinds.Add(kind);
        }
        else if (value.TryGetProperty("retainedSqlDetailRef", out var reference))
        {
            Assert.That(value.EnumerateObject().Count(), Is.EqualTo(2));
            Assert.That(value.GetProperty("call").GetInt64(), Is.Positive);
            int identity = reference.GetInt32();
            Assert.That(identity, Is.InRange(1, _kinds.Count), "SQL payload reference precedes its definition");
            Assert.That(_kinds[identity - 1], Is.EqualTo(kind));
        }
    }
}
