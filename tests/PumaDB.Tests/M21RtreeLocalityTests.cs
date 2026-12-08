using System.Collections;
using System.Reflection;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M21RtreeLocalityTests
{
    [TestCase(1, 0), TestCase(2, 0), TestCase(2, 1), TestCase(5, 1)]
    public void CacheQueuesRemainBoundedThroughThrashingSnapshotsMutationAndRollback(int dimensions, int cachePages)
    {
        string directory = Path.Combine(Path.GetTempPath(), "puma-m21-rtree-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "test.db");
            using (var seed = new NativeDatabase(path))
            {
                string columns = string.Join(',', Enumerable.Range(0, dimensions).Select(d => $"x{d},y{d}"));
                string coordinates = string.Join(',', Enumerable.Range(0, dimensions).Select(d => $"i%{37 + d},i%{37 + d}+1"));
                seed.Execute($"PRAGMA page_size=512;PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE r USING rtree(id,{columns});" +
                    $"WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<20000) INSERT INTO r SELECT i,{coordinates} FROM c");
            }
            using (var db = Database.Open(path))
            {
                db.Execute($"PRAGMA cache_size={cachePages}");
                using (var held = db.Prepare("SELECT id,x0 FROM r").Statement!)
                {
                    Assert.That(held.Step(), Is.EqualTo(ResultCode.Row));
                    var retained = held.CopyValue(1);
                    long sum = held.GetInt64(0);
                    for (int i = 0; i < 3; i++)
                    {
                        Assert.That(db.Query("SELECT sum(id) FROM r")[0][0].Integer, Is.EqualTo(20000L * 20001 / 2));
                        CheckQueues(db);
                        Assert.That(db.Query("SELECT id FROM r WHERE id=19999")[0][0].Integer, Is.EqualTo(19999));
                    }
                    while (held.Step() == ResultCode.Row) sum += held.GetInt64(0);
                    Assert.That(sum, Is.EqualTo(20000L * 20001 / 2));
                    Assert.That(retained.ToReal(), Is.InRange(0d, 36d));
                }
                db.Execute("SAVEPOINT changing;DELETE FROM r WHERE id%17=0;UPDATE r SET x0=x0+100,y0=y0+100 WHERE id%19=0;ROLLBACK TO changing;RELEASE changing");
                Assert.That(db.Query("SELECT count(*) FROM r WHERE x0>=100")[0][0].Integer, Is.Zero);
                Assert.That(db.Query("SELECT rtreecheck('r')")[0][0].GetText(), Is.EqualTo("ok"));
                CheckQueues(db);
            }
            using var native = new NativeDatabase(path);
            Assert.That(native.Query("SELECT count(*) FROM r").Rows[0][0].Integer, Is.EqualTo(20000));
            Assert.That(native.Query("SELECT rtreecheck('r')").Rows[0][0].Text, Is.EqualTo("ok"));
        }
        finally { Directory.Delete(directory, true); }
    }

    private static void CheckQueues(Database db)
    {
        var tables = (IDictionary)Member(db, "_virtualTables")!;
        object table = Member(Member(tables.Values.Cast<object>().Single(), "Virtual")!, "Table")!;
        var entries = (IDictionary)Member(table, "_readNodes")!;
        HashSet<object> seen = new(ReferenceEqualityComparer.Instance);
        long charge = 0;
        foreach (string name in new[] { "_readLeaves", "_readBranches" })
        {
            object queue = Member(table, name)!;
            object? previous = null;
            for (object? entry = Member(queue, "First"); entry is not null; entry = Member(entry, "Next"))
            {
                Assert.That(seen.Add(entry), Is.True, "An entry belongs to exactly one acyclic queue.");
                Assert.That(Member(entry, "Previous"), Is.SameAs(previous));
                Assert.That(entries[Member(entry, "Id")!], Is.SameAs(entry));
                Assert.That((int)Member(entry, "Level")! == 0, Is.EqualTo(name == "_readLeaves"));
                charge += (long)Member(entry, "Charge")!;
                previous = entry;
            }
            Assert.That(Member(queue, "Last"), Is.SameAs(previous));
        }
        Assert.That(seen.Count, Is.EqualTo(entries.Count));
        Assert.That(charge, Is.EqualTo(Member(table, "_readBytes")));
        Assert.That(charge, Is.LessThanOrEqualTo((long)Member(table, "ReadBudget")!));
    }

    private static object? Member(object value, string name)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        return value.GetType().GetField(name, flags)?.GetValue(value) ?? value.GetType().GetProperty(name, flags)?.GetValue(value);
    }
}
