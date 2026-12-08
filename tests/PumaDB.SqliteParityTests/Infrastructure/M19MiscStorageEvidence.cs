using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PumaDB.SqliteParityTests;

internal static class M19MiscStorageEvidence
{
    private static readonly string[] Excluded = ["misc7-1-misuse", "misc7-2", "misc7-3", "misc7-8",
        "misc7-17.1", "misc7-17.2", "misc7-19.1", "misc7-19.2", "misc7-20.1", "misc7-22.3", "misc7-22.4"];
    internal static bool Descriptor(string name) => Regex.IsMatch(name, @"^misc7-6\.[12]\.[1-9][0-9]*$");
    internal static string[] Native(string[] names)
    {
        foreach (int group in new[] { 1, 2 })
        {
            string prefix = $"misc7-6.{group}.";
            string[] positions = names.Where(n => Descriptor(n) && n.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
            if (OperatingSystem.IsWindows())
            {
                Assert.That(positions, Is.Empty, "Original misc7-6 is explicitly Unix-only.");
                continue;
            }
            Assert.That(positions.Length, Is.GreaterThanOrEqualTo(2));
            Assert.That(positions, Is.EqualTo(Enumerable.Range(1, positions.Length).Select(n => prefix + n)));
        }
        return names.Where(n => !Descriptor(n) && !Excluded.Contains(n)).ToArray();
    }

    internal static void Check(JsonElement[] rows)
    {
        var proofs = rows.Where(r => r.GetProperty("kind").GetString() == "storage-descriptor-exhaustion").ToArray();
        if (OperatingSystem.IsWindows())
        {
            Assert.That(proofs, Is.Empty);
            Assert.That(rows.Where(r => r.GetProperty("kind").GetString() is
                "storage-misc7-rollback" or "storage-misc7-directory"), Is.Empty,
                "The original permission/directory branches explicitly exclude Windows.");
            return;
        }
        Assert.That(proofs.Select(r => r.GetProperty("id").GetString()), Is.EqualTo(new[] { "misc7-6.1", "misc7-6.2" }));
        HashSet<int> processes = [];
        foreach (var proof in proofs)
        {
            string identity = proof.GetProperty("id").GetString()!;
            using var document = JsonDocument.Parse(proof.GetProperty("detail").GetString()!);
            var value = document.RootElement;
            int pid = value.GetProperty("pid").GetInt32();
            Assert.That(pid, Is.Positive);
            Assert.That(processes.Add(pid), Is.True);
            Assert.That(value.GetProperty("limit").GetInt32(), Is.EqualTo(256));
            Assert.That(value.GetProperty("held").GetInt32(), Is.InRange(1, 255));
            Assert.That(value.GetProperty("exhaustedError").GetInt32(), Is.EqualTo(24));
            Assert.That(value.GetProperty("openFiles").GetInt32(), Is.Zero);
            Assert.That(value.GetProperty("integrity").GetString(), Is.EqualTo("ok"));
            Assert.That(value.GetProperty("contents").EnumerateArray().Select(v => v.GetInt64()),
                Is.EqualTo(new long[] { 1,2,3,2,3,4,3,2,3,4,3,4 }));
            var attempts = value.GetProperty("attempts").EnumerateArray().ToArray();
            Assert.That(attempts.Length, Is.GreaterThan(1));
            for (int i = 0; i < attempts.Length; i++)
            {
                var attempt = attempts[i];
                bool terminal = i == attempts.Length - 1;
                int code = attempt.GetProperty("code").GetInt32();
                Assert.That(attempt.GetProperty("position").GetInt32(), Is.EqualTo(i + 1));
                Assert.That(attempt.GetProperty("released").GetInt32(), Is.EqualTo(i));
                Assert.That(attempt.GetProperty("openFiles").GetInt32(), Is.Zero);
                Assert.That(attempt.GetProperty("stage").GetString(), Is.AnyOf("open", "sql"));
                Assert.That(code, terminal ? Is.Zero : Is.AnyOf(14, 1290));
                Assert.That(attempt.GetProperty("nativeError").GetInt32(), Is.EqualTo(terminal ? 0 : 24));
                Assert.That(attempt.GetProperty("message").GetString(), Is.EqualTo(terminal ? null :
                    code == 1290 ? "disk I/O error" : "unable to open database file"));
            }
            var assertions = rows.Where(r => r.GetProperty("kind").GetString() == "assertion-end" &&
                r.GetProperty("id").GetString()!.StartsWith(identity + ".", StringComparison.Ordinal)).ToArray();
            Assert.That(assertions.Select(r => r.GetProperty("id").GetString()),
                Is.EqualTo(Enumerable.Range(1, attempts.Length).Select(n => identity + "." + n)));
            foreach (var assertion in assertions)
            {
                Assert.That(assertion.GetProperty("status").GetString(), Is.EqualTo("passed"));
                Assert.That(assertion.GetProperty("sequence").GetInt64(), Is.GreaterThan(proof.GetProperty("sequence").GetInt64()));
            }
            string sql = Encoding.UTF8.GetString(Convert.FromHexString(value.GetProperty("sqlHex").GetString()!));
            Assert.That(Regex.Replace(sql.Trim(), @"\s+", " "), Is.EqualTo(identity.EndsWith(".1", StringComparison.Ordinal)
                ? "BEGIN; INSERT INTO abc VALUES(1, 2, 3); INSERT INTO abc VALUES(2, 3, 4); INSERT INTO abc SELECT a+2, b, c FROM abc; COMMIT;"
                : "PRAGMA temp.cache_size = 1000;"));
        }
        var rollback = rows.Single(r => r.GetProperty("kind").GetString() == "storage-misc7-rollback");
        Assert.That(rollback.GetProperty("detail").ToString(), Is.EqualTo("32"));
        var directory = rows.Single(r => r.GetProperty("kind").GetString() == "storage-misc7-directory");
        Assert.That(directory.GetProperty("detail").GetString(), Is.EqualTo("1544 1544 {1 2} ok {1 2 ok} 0"));
    }
}
