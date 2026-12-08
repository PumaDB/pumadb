using System.Text.Json;

namespace PumaDB.SqliteParityTests;

internal static class M19IncrementalEvidence
{
    internal static void Check(string path, string profile, JsonElement[] events)
    {
        if (path == "test/incrvacuum2.test" && profile != "original/native")
        {
            CheckLayout(profile, events);
            return;
        }
        if (path != "test/incrvacuum.test" || profile == "original/native") return;
        var actual = events.Where(e => e.GetProperty("kind").GetString() == "storage-incremental-step")
            .Select(e => (e.GetProperty("id").GetString(), e.GetProperty("detail").GetString())).ToArray();
        var expected = new List<(string, string)>();
        for (int step = 0; step < 2; step++)
            expected.Add(("incrvacuum-4.3", $"{step} {2-step} {1-step} {5-step} {4-step}"));
        // Each original insertion position consumes one free page. Keep all
        // sixteen complete vacuums, including the last-position insertion.
        for (int write = 1; write <= 16; write++)
        for (int step = 0; step < 16; step++)
        {
            int before = 17-step-(step >= write ? 1 : 0);
            expected.Add(($"incrvacuum-7.{write}.2", $"{step} {before} {before-1} {36-step} {35-step}"));
        }
        Assert.That(actual, Is.EqualTo(expected), "Every callback must follow actual one-page progress");
    }

    private static void CheckLayout(string profile, JsonElement[] events)
    {
        var rows = events.Where(e => e.GetProperty("kind").GetString()!
            .StartsWith("storage-incrvacuum2-", StringComparison.Ordinal)).ToArray();
        Assert.That(rows, Is.Not.Empty);
        Assert.That(rows[0].GetProperty("kind").GetString(), Is.EqualTo("storage-incrvacuum2-start"));
        Assert.That(rows[0].GetProperty("id").GetString(), Is.EqualTo("incrvacuum2-4.2"));
        int[] initial = Numbers(rows[0]);
        Assert.That(initial, Has.Length.EqualTo(2));
        int prior = initial[0], remaining = initial[1];
        Assert.That(prior, Is.GreaterThan(remaining));
        Assert.That(remaining, Is.GreaterThan(4096));
        Assert.That(rows, Has.Length.EqualTo(remaining + 2), "Every original vacuum position and terminal no-op must run");
        bool managed = profile.EndsWith("/puma", StringComparison.Ordinal);
        bool full = profile.StartsWith("Full/", StringComparison.Ordinal);
        int maximum = 0;
        for (int round = 0; round < rows.Length - 1; round++)
        {
            var row = rows[round + 1];
            Assert.That(row.GetProperty("kind").GetString(), Is.EqualTo("storage-incrvacuum2-step"));
            Assert.That(row.GetProperty("id").GetString(), Is.EqualTo(round == 0 ? "incrvacuum2-4.2" : "incrvacuum2-4.3"));
            int[] values = Numbers(row);
            Assert.That(values, Has.Length.EqualTo(10));
            int pages = values[2], free = values[4], total = values[5], backfilled = values[6];
            int changed = values[7], unchanged = values[8], duplicates = values[9];
            Assert.That((values[0], values[1], values[3]), Is.EqualTo((round, prior, remaining)));
            Assert.That(backfilled, Is.InRange(0, total));
            Assert.That(new[] { changed, unchanged, duplicates }, Is.All.GreaterThanOrEqualTo(0));
            int frames = total - backfilled;
            Assert.That(frames, Is.EqualTo(changed + unchanged + duplicates));
            if (remaining != 0)
            {
                int expected = prior - 1;
                // The 512-byte fixture has 102 pointer-map entries per page
                // and tester.tcl reserves the page at the 64 KiB boundary.
                while (expected == 129 || (expected - 2) % 103 == 0) expected--;
                Assert.That((pages, free), Is.EqualTo((expected, remaining - 1)));
                Assert.That(changed, Is.InRange(1, 3), "Sector protection must not rewrite the freelist");
                if (!managed) Assert.That((unchanged, duplicates), Is.EqualTo((0, 0)));
            }
            else Assert.That((pages, free, frames), Is.EqualTo((3, 0, 0)));
            if (round == 0) Assert.That(frames, Is.EqualTo(managed ? (full ? 23 : 16) : 2));
            maximum = Math.Max(maximum, frames);
            (prior, remaining) = (pages, free);
        }
        Assert.That((prior, remaining), Is.EqualTo((3, 0)));
        Assert.That(maximum, Is.EqualTo(managed ? (full ? 31 : 24) : 3));

        static int[] Numbers(JsonElement row) => row.GetProperty("detail").GetString()!
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
    }
}
