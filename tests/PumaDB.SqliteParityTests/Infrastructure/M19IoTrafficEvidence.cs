using System.Text.Json;

namespace PumaDB.SqliteParityTests;

internal static class M19IoTrafficEvidence
{
    internal static void Check(string path, string profile, JsonElement[] rows)
    {
        if (path != "test/io.test" || profile == "original/native") return;
        (string Characteristics,int Sector)[] expected = [("",512),("sequential",0),("safe_append",512),("safe_append",512),
            ("",512),("",1024),("",2048),("",8192),("",16384),("atomic",512),("atomic512",512),
            ("atomic2K",512),("atomic2K",4096),("atomic2K atomic",512),("atomic64K",512),("atomic",512),("",0)];
        var devices=rows.Where(r=>r.GetProperty("kind").GetString()=="storage-io-device").ToArray();
        Assert.That(devices.Length,Is.EqualTo(expected.Length));
        for (int i=0;i<devices.Length;i++)
        {
            using var parsed=JsonDocument.Parse(devices[i].GetProperty("detail").GetString()!);
            var value=parsed.RootElement;
            Assert.That(value.GetProperty("characteristics").GetString(),Is.EqualTo(expected[i].Characteristics));
            Assert.That(value.GetProperty("requestedSector").GetInt32(),Is.EqualTo(expected[i].Sector));
            Assert.That(value.GetProperty("sector").GetInt32(),Is.EqualTo(Math.Max(512,expected[i].Sector)));
        }
        var frames=rows.Where(r=>r.GetProperty("kind").GetString()=="storage-io-frames").ToArray();
        Assert.That(frames.Select(r=>r.GetProperty("id").GetString()),Is.EqualTo(new[]
            {"io-1.1","io-1.2","io-1.2","io-1.2","io-1.2","io-1.3","io-1.4","io-1.4","io-1.4","io-1.5"}));
        int pad=profile.StartsWith("Full/",StringComparison.Ordinal)?1:0;
        Assert.That(frames.Select(r=>int.Parse(r.GetProperty("detail").ToString())),
            Is.EqualTo(new[]{2,1,1,1,1,4,1,1,1,3}.Select(n=>n+pad)));
        var cold=rows.Where(r=>r.GetProperty("kind").GetString()=="storage-io-cold-corruption").ToArray();
        Assert.That(cold.Select(r=>r.GetProperty("id").GetString()),Is.EqualTo(new[]{"io-6.2.1.3","io-6.2.2.3"}));
        foreach (var row in cold)
        {
            using var parsed=JsonDocument.Parse(row.GetProperty("detail").GetString()!);
            Assert.That(parsed.RootElement.GetProperty("failed").GetInt32(),Is.AnyOf(0,1));
            Assert.That(parsed.RootElement.GetProperty("diagnostic").GetString(),Is.Not.Null.And.Not.Empty.And.Not.EqualTo("ok"));
            var warm=rows.Single(r=>r.GetProperty("kind").GetString()=="assertion-end" && r.GetProperty("id").GetString()==row.GetProperty("id").GetString());
            Assert.That(warm.GetProperty("status").GetString(),Is.EqualTo("passed"));
            Assert.That(warm.GetProperty("sequence").GetInt64(),Is.GreaterThan(row.GetProperty("sequence").GetInt64()));
        }
    }
}
