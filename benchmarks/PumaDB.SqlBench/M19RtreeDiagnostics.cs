// Separate diagnostics: the frozen 448-scenario harness remains unchanged.
internal static class M19RtreeDiagnostics
{
    internal static void Run(string root, string output)
    {
        M15ExtensionsDiagnostics.Case[] cases =
        [
            new("rtree_cold_point", "m19_rtree_plain", "SELECT * FROM r WHERE id=19990"),
            new("rtree_cold_range", "m19_rtree_plain", "SELECT id FROM r WHERE x0>=17 AND x1<=25 ORDER BY id"),
            new("rtree_cold_broad", "m19_rtree_plain", "SELECT * FROM r"),
            new("rtree_cold_broad_limit", "m19_rtree_plain", "SELECT * FROM r LIMIT 1"),
            new("rtree_analyzed_prepare", "m19_rtree_analyzed", "SELECT * FROM r WHERE id=19990")
        ];
        M15ExtensionsDiagnostics.RunCases(root, output, "m19-rtree-diagnostics", cases, (key, path) =>
        {
            M15Native.Check(M15Native.Open(path, out var db));
            try
            {
                M15Native.Exec(db, """
                    PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;
                    CREATE VIRTUAL TABLE r USING rtree(id,x0,x1,y0,y1,z0,z1);
                    WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<20000)
                    INSERT INTO r SELECT x,x%200,x%200+1,x%31,x%31+1,x%19,x%19+1 FROM s;
                    """);
                if (key == "m19_rtree_analyzed") M15Native.Exec(db, "ANALYZE");
            }
            finally
            {
                M15Native.Check(M15Native.Close(db));
            }
        });
    }
}
