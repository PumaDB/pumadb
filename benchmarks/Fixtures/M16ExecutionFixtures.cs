namespace PumaDB.BenchmarkFixtures;

// M16.6–.10 supplements. The original M16 read cohort and original 448 stay fixed.
internal static class M16ExecutionFixtures
{
    internal static string Setup(int rows,int width)=>M16Fixtures.Setup(rows,width)+
        "CREATE INDEX jkv ON j(k DESC,v);"+
        "CREATE VIRTUAL TABLE spatial USING rtree(id,x0,x1,y0,y1);"+
        "INSERT INTO spatial SELECT id,b,b+1,v,v+1 FROM t;ANALYZE;";
    internal static readonly (string Name,string Sql)[] Reads=
    [
        ("numeric-small","SELECT b+v FROM t NOT INDEXED"),
        ("numeric-very-long","SELECT "+string.Join('+',Enumerable.Range(1,32).Select(i=>$"(b*{i}+{i+3})"))+" FROM t NOT INDEXED"),
        ("numeric-long","SELECT ((b+v)*3-b/2+v*7)%101+(b*3-v*2)/5 FROM t NOT INDEXED"),
        ("numeric-dense","SELECT ((b+v)*3-b/2+v*7)%101+(b*3-v*2)/5 FROM t NOT INDEXED WHERE v>=0"),
        ("numeric-sparse","SELECT ((b+v)*3-b/2+v*7)%101+(b*3-v*2)/5 FROM t NOT INDEXED WHERE v=1"),
        ("numeric-mixed","SELECT ((a+3)*2-a/2+7*3)%101+(a*3-2)/5 FROM mixed NOT INDEXED"),
        ("numeric-point","SELECT ((b+v)*3-b/2+v*7)%101+(b*3-v*2)/5 FROM t WHERE id=123"),
        ("group-low","SELECT a,sum(v),count(*),avg(v) FROM t NOT INDEXED GROUP BY a"),
        ("group-high","SELECT b,sum(v),count(*) FROM t NOT INDEXED GROUP BY b"),
        ("group-expression","SELECT a,sum(v*3+b%7) FILTER(WHERE v>3) FROM t NOT INDEXED GROUP BY a HAVING count(*)>1"),
        ("group-mixed","SELECT a,count(*),sum(id) FROM mixed NOT INDEXED GROUP BY a"),
        ("group-desc","SELECT k,sum(v),count(*) FROM j INDEXED BY jkv GROUP BY k"),
        ("group-range","SELECT k,sum(v) FILTER(WHERE v>3) FROM j INDEXED BY jkv WHERE k>2 AND k<8 GROUP BY k"),
        ("window-control","SELECT id,sum(v) OVER(PARTITION BY a ORDER BY b ROWS 3 PRECEDING) FROM t ORDER BY id"),
        ("sort-ascending","SELECT id,b FROM t NOT INDEXED ORDER BY b,id LIMIT 100"),
        ("sort-descending","SELECT id,b FROM t NOT INDEXED ORDER BY b DESC,id LIMIT 100"),
        ("sort-ties","SELECT id,a FROM t NOT INDEXED ORDER BY a,id LIMIT 100"),
        ("sort-mixed","SELECT id,a FROM mixed NOT INDEXED ORDER BY a DESC NULLS LAST,id LIMIT 100"),
        ("sort-expression","SELECT id,b*7%101 AS k FROM t NOT INDEXED ORDER BY k,id LIMIT 100"),
        ("sort-hidden","SELECT id FROM t NOT INDEXED ORDER BY v DESC,id LIMIT 100"),
        ("sort-offset","SELECT id,v FROM t NOT INDEXED ORDER BY v,id LIMIT 100 OFFSET 177"),
        ("sort-wide","SELECT id,v,p FROM t NOT INDEXED ORDER BY v,id LIMIT 100"),
        ("sort-full","SELECT id,v FROM t NOT INDEXED ORDER BY v,id"),
        ("rtree-selective","SELECT id FROM spatial WHERE x0>=120 AND x1<=140 AND y0>=3"),
        ("rtree-empty","SELECT id FROM spatial WHERE x0>9999999"),
        ("rtree-broad","SELECT id FROM spatial WHERE x0>=0"),
        ("rtree-limit","SELECT 1 FROM spatial WHERE x0>=0 LIMIT 1"),
        ("rtree-coordinates","SELECT id,x0,x1,y0,y1 FROM spatial WHERE x0>=0"),
        ("rtree-aux-control","SELECT id FROM spatial WHERE id=123"),
        ("record-length","SELECT id,length(p),octet_length(p),typeof(p) FROM t"),
        ("record-type","SELECT typeof(v),typeof(p) FROM t"),
        ("record-projection","SELECT v FROM t NOT INDEXED"),
        ("record-owned","SELECT id,p FROM t NOT INDEXED"),
        ("record-set","SELECT id,v FROM t WHERE id IN(1,3,7,17,41,97,123,177,239,311,503,733,997) ORDER BY id"),
        ("record-set-limit","SELECT id,v FROM t WHERE id IN(1,3,7,17,41,97,123,177,239,311,503,733,997) ORDER BY id LIMIT 3")
    ];
}
