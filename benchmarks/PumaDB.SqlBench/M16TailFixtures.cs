internal static class M16TailFixtures
{
    internal static string Setup(int rows) => PumaDB.BenchmarkFixtures.M16Fixtures.Setup(rows) +
        "CREATE TABLE docs(id INTEGER PRIMARY KEY,j TEXT);" +
        "INSERT INTO docs SELECT id,'{\"a\":'||id||',\"b\":['||id||',2,3],\"escaped\\u006b\":4,\"a\":9}' FROM t;";
    internal static readonly (string Name,string Sql)[] Reads =
    [
        ("short-control","SELECT 1"),
        ("point-control","SELECT v FROM t WHERE id=123"),
        ("between-control","SELECT id FROM t WHERE b BETWEEN 120 AND 122 ORDER BY b"),
        ("ordered-distinct","SELECT DISTINCT a FROM t INDEXED BY ab ORDER BY a LIMIT 3"),
        ("union-pushdown","SELECT id FROM (SELECT id,b FROM t UNION ALL SELECT id,b FROM t) AS d WHERE b=123"),
        ("json-changing","SELECT json_extract(j,'$.a'),json_extract(j,'$.b[0]'),json_extract(j,'$.escapedk') FROM docs"),
        ("json-constant","SELECT json_extract('{\"a\":1,\"b\":[1,2]}','$.a'),json_extract('{\"a\":1,\"b\":[1,2]}','$.b[0]') FROM t"),
        ("json-each-changing","SELECT d.id,e.key,e.value FROM docs d,json_each(d.j) e WHERE e.key='a'"),
        ("json-tree-changing","SELECT d.id,e.atom FROM docs d,json_tree(d.j) e WHERE e.fullkey='$.b[0]'"),
        ("json-each-constant","SELECT t.id,e.value FROM t,json_each('{\"a\":1,\"b\":2}') e"),
        ("json-multiple-consumers","SELECT d.id,e.value,json_extract(d.j,'$.b[0]') FROM docs d,json_each(d.j) e WHERE e.key='a'")
    ];
    internal static string WriteSetup =>
        "PRAGMA foreign_keys=ON;CREATE TABLE ix(id INTEGER PRIMARY KEY,a INT,b INT);CREATE INDEX ixa ON ix(a);INSERT INTO ix VALUES(1,1,1);" +
        "CREATE TABLE gen(id INTEGER PRIMARY KEY,a INT,b INT,g INT AS(a+1),h INT AS(g*2) STORED,CHECK(h>0));CREATE UNIQUE INDEX gi ON gen(h+1) WHERE b>0;INSERT INTO gen(id,a,b) VALUES(1,1,1);" +
        "CREATE TABLE audit(a INT);CREATE TABLE tr(id INTEGER PRIMARY KEY,a INT);INSERT INTO tr VALUES(1,1);CREATE TRIGGER tu AFTER UPDATE ON tr BEGIN INSERT INTO audit VALUES(new.a);END;" +
        "CREATE TABLE p(id INTEGER PRIMARY KEY,a TEXT COLLATE NOCASE,b INT,UNIQUE(b,a));INSERT INTO p VALUES(1,'key',1),(2,'other',100000),(3,'empty',1);" +
        "CREATE TABLE c(id INTEGER PRIMARY KEY,a TEXT,b INT,payload BLOB,FOREIGN KEY(a,b) REFERENCES p(a,b) ON UPDATE CASCADE);CREATE INDEX ci ON c(b,a COLLATE NOCASE);" +
        "WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<1000) INSERT INTO c SELECT i,CASE WHEN i<=4 THEN 'KEY' ELSE 'other' END,CASE WHEN i<=4 THEN 1 ELSE 100000 END,zeroblob(256) FROM n;" +
        "CREATE TABLE pw(a TEXT COLLATE NOCASE,b INT,PRIMARY KEY(b,a)) WITHOUT ROWID;INSERT INTO pw VALUES('key',1);CREATE TABLE cw(id INTEGER PRIMARY KEY,a TEXT,b INT,FOREIGN KEY(a,b) REFERENCES pw(a,b));" +
        "CREATE TABLE delplain(id INTEGER PRIMARY KEY,a INT,payload BLOB);CREATE TABLE delindex(id INTEGER PRIMARY KEY,a INT,payload BLOB);CREATE INDEX delix ON delindex(a);"+
        "WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<1000) INSERT INTO delplain SELECT i,i%17,zeroblob(256) FROM n;INSERT INTO delindex SELECT * FROM delplain;";
    internal static readonly (string,string)[] Writes =
    [
        ("plain","UPDATE plain SET a=a+1 WHERE id=1"),
        ("indexed-unchanged","UPDATE ix SET b=b+1 WHERE id=1"),
        ("indexed-changing","UPDATE ix SET a=a+1 WHERE id=1"),
        ("plain-delete","DELETE FROM delplain WHERE id=(SELECT min(id) FROM delplain)"),
        ("indexed-delete","DELETE FROM delindex WHERE id=(SELECT min(id) FROM delindex)"),
        ("generated-expression-partial","UPDATE gen SET a=a+1 WHERE id=1"),
        ("partial-membership","UPDATE gen SET b=1-b WHERE id=1"),
        ("trigger-audit","UPDATE tr SET a=a+1 WHERE id=1"),
        ("fk-cascade","UPDATE p SET b=b+1 WHERE id=1"),
        ("fk-empty","UPDATE p SET b=b+1 WHERE id=3"),
        ("fk-composite-parent","INSERT INTO cw(a,b) VALUES('KEY',1)")
    ];
    internal const string Verify = "SELECT 'plain',id,a,0 FROM plain UNION ALL SELECT 'ix',id,a,b FROM ix UNION ALL SELECT 'gen',id,a,h FROM gen UNION ALL SELECT 'tr',id,a,0 FROM tr UNION ALL SELECT 'audit',count(*),sum(a),0 FROM audit UNION ALL SELECT 'c',count(*),sum(b),sum(length(payload)) FROM c UNION ALL SELECT 'cw',count(*),sum(b),0 FROM cw UNION ALL SELECT 'p',id,b,0 FROM p UNION ALL SELECT 'delplain',count(*),sum(id),sum(a) FROM delplain UNION ALL SELECT 'delindex',count(*),sum(id),sum(a) FROM delindex ORDER BY 1,2";
}
