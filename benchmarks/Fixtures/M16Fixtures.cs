namespace PumaDB.BenchmarkFixtures;

// Workload ideas from the supplied alternative's M28Read/Boundary tests.
// SQL/API fixtures are maintained here; no dependency on tmp/ or its provider.
internal static class M16Fixtures
{
    internal static string Setup(int rows, int width = 0) =>
        "PRAGMA page_size=4096;PRAGMA cache_size=-2048;PRAGMA temp_store=2;" +
        "CREATE TABLE t(id INTEGER PRIMARY KEY,a INTEGER,b INTEGER,v INTEGER,p BLOB);" +
        "CREATE INDEX ab ON t(a,b);CREATE INDEX ib ON t(b);" +
        $"WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<{rows}) " +
        $"INSERT INTO t SELECT i,i%10,i,(i*7)%43,zeroblob({width}) FROM c;" +
        "CREATE TABLE w(a INTEGER,b INTEGER,v INTEGER,PRIMARY KEY(a,b)) WITHOUT ROWID;INSERT INTO w SELECT a,b,v FROM t;" +
        "CREATE TABLE p(id INTEGER PRIMARY KEY,v INTEGER);CREATE INDEX pv ON p(v) WHERE v IS NOT NULL;INSERT INTO p SELECT id,b FROM t;" +
        "CREATE TABLE j(id INTEGER PRIMARY KEY,k INTEGER,v INTEGER,p BLOB);INSERT INTO j SELECT id,a,v,p FROM t;" +
        "CREATE TABLE chk(id INTEGER PRIMARY KEY,a INTEGER CHECK(a>0),b INTEGER);INSERT INTO chk VALUES(1,1,0);"+
        "CREATE TABLE mixed(id INTEGER PRIMARY KEY,a);CREATE INDEX mixed_a ON mixed(a);INSERT INTO mixed SELECT id,CASE id%5 WHEN 0 THEN NULL WHEN 1 THEN id WHEN 2 THEN id+0.5 WHEN 3 THEN 'x'||(id%11) ELSE x'00ff' END FROM t;ANALYZE;";

    internal static readonly (string Name, string Sql)[] Reads =
    [
        ("composite", "SELECT id,v FROM t WHERE a=3 AND b=123"),
        ("range", "SELECT id FROM t WHERE b>=120 AND b<123 ORDER BY b"),
        ("between", "SELECT id FROM t WHERE b BETWEEN 120 AND 122 ORDER BY b"),
        ("derived", "SELECT id FROM (SELECT id,b,v FROM t) AS d WHERE b=123"),
        ("clustered", "SELECT v FROM w WHERE a=3 AND b=123"),
        ("unique-distinct", "SELECT DISTINCT id FROM t NOT INDEXED ORDER BY id LIMIT 3"),
        ("membership", "SELECT id FROM t WHERE id IN(SELECT b FROM t WHERE b<4) ORDER BY id"),
        ("scalar-once", "SELECT id,(SELECT max(b) FROM t) FROM t ORDER BY id LIMIT 3"),
        ("count", "SELECT count(*) FROM t"),
        ("clustered-count", "SELECT count(*) FROM w"),
        ("block-sort", "SELECT a,v FROM t INDEXED BY ab ORDER BY a,v LIMIT 3"),
        ("block-offset", "SELECT a,v FROM t INDEXED BY ab ORDER BY a,v LIMIT 13 OFFSET 107"),
        ("ordered-distinct", "SELECT DISTINCT a FROM t INDEXED BY ab ORDER BY a LIMIT 3"),
        ("union-pushdown", "SELECT id FROM (SELECT id,b FROM t UNION ALL SELECT id,b FROM t) AS d WHERE b=123"),
        ("partial-not-null", "SELECT id FROM p WHERE v=123"),
        ("max", "SELECT max(b) FROM t"),
        ("min", "SELECT min(b) FROM t WHERE b>=120"),
        ("prefix-max", "SELECT max(b) FROM t WHERE a=3"),
        ("residual-max", "SELECT max(b) FROM t WHERE a=3 AND v<3"),
        ("aggregate-control", "SELECT sum(v),count(*),avg(v) FROM t"),
        ("topk-control", "SELECT id,v FROM t ORDER BY v,id LIMIT 100"),
        ("automatic-join", "SELECT t.id,j.v FROM t CROSS JOIN j ON j.k=t.a WHERE t.id<=10 ORDER BY t.id,j.id"),
        ("left-join", "SELECT t.id,j.v FROM t LEFT JOIN j ON j.k=t.a WHERE t.id<=10 ORDER BY t.id,j.id"),
        ("miss-join", "SELECT t.id,j.v FROM t CROSS JOIN j ON j.k=t.b WHERE t.id<=40 ORDER BY t.id,j.id"),
        ("indexed-join", "SELECT j.id,t.v FROM j JOIN t ON t.b=j.id WHERE j.id<=10 ORDER BY j.id"),
        ("singleton-join", "SELECT t.a FROM t CROSS JOIN j ON j.k=t.a WHERE t.id=1 LIMIT 1"),
        ("early-join", "SELECT t.id FROM t NOT INDEXED CROSS JOIN j ON j.k=t.a LIMIT 3"),
        ("early-offset-join", "SELECT t.id FROM t NOT INDEXED CROSS JOIN j ON j.k=t.a LIMIT 3 OFFSET 17"),
        ("miss-heavy-join", "SELECT t.id,j.v FROM t CROSS JOIN j ON j.k=t.b WHERE t.id<=300 ORDER BY t.id,j.id"),
        ("four-join", "SELECT t.id,j.v,p.v,w.v FROM t JOIN j ON j.k=t.a JOIN p ON p.id=t.id JOIN w ON w.a=t.a AND w.b=t.b WHERE t.id<4 ORDER BY t.id,j.id"),
        ("mixed-distinct", "SELECT DISTINCT a FROM mixed INDEXED BY mixed_a ORDER BY a LIMIT 17"),
        ("mixed-block", "SELECT a,id FROM mixed INDEXED BY mixed_a ORDER BY a,id DESC LIMIT 17 OFFSET 5"),
        ("materialized", "WITH c AS MATERIALIZED(SELECT id,b FROM t) SELECT id FROM c WHERE b=123"),
        ("recursive-control", "WITH RECURSIVE c(n) AS(VALUES(1) UNION ALL SELECT n+1 FROM c WHERE n<8),d(v) AS(SELECT 1 UNION ALL SELECT 2) SELECT n,v FROM c CROSS JOIN d ORDER BY n,v")
    ];
}
