extern alias Native;

using System.Text.RegularExpressions;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19TpchPlanningTests
{
    private static IEnumerable<TestCaseData> OriginalGraphs()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19TpchPlanningTests.cs", StringComparison.Ordinal));
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(OriginalGraphs))]
    public void OriginalRevenueGraphKeepsAllSearchesAndRequiredSorts(JsonElement item, Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both(Setup);
            string sql = item.GetProperty("sql").GetString()!;
            string expected = Words(item.GetProperty("originalPlan").GetString()!);
            Assert.That(Words(NativeGraph(native, sql)), Is.EqualTo(expected));
            using (var explain = db.Prepare("EXPLAIN QUERY PLAN " + sql).Statement!)
                Assert.That(Words(NativeGraph(Read(explain))), Is.EqualTo(expected).IgnoreCase,
                    "The managed diagnostic preserves query identifier case; access order and terms must match");
            using var statement = db.Prepare(sql).Statement!;
            Compare.Rows(Query(native, sql), Read(statement), "ordered");
            Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            Both(Population);
            Compare.Rows(Query(native, sql), Read(statement), "multiset");
            Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.Zero);
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [TestCase(Durability.Normal, false)]
    [TestCase(Durability.Full, false)]
    [TestCase(Durability.Normal, true)]
    [TestCase(Durability.Full, true)]
    public void OriginalTpchJoinOrderKeepsFactPathAndBoundedDimensionLookups(Durability mode, bool populated)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both(Setup);
            // The upstream regression intentionally has empty tables and full
            // TPC-H STAT1 estimates. This second fixture adds real execution
            // work without replacing the original empty-table check.
            if (populated) Both(Population);
            CheckPlan(string.Join('\n', Query(native, "EXPLAIN QUERY PLAN " + MarketShare).Select(r => r[3].ToValue())));
            using var statement = db.Prepare(MarketShare).Statement!;
            Assert.That(statement, Is.Not.Null, db.LastError?.Message);
            CheckPlan(string.Join('\n', statement.GetQueryPlan().Select(p => p.Detail)));
            for (int repeat = 0; repeat < 3; repeat++)
            {
                var expected = Query(native, MarketShare);
                int work = 0; db.SetProgressHandler(1, () => { work++; return false; });
                Cell[][] rows;
                try { rows = Read(statement); }
                finally { db.SetProgressHandler(0, null); }
                Compare.Rows(expected, rows, "ordered");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.LessThan(1000));
                Assert.That(work, Is.LessThan(10000));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                // Exercise the selected plan after mutation and rollback.
                if (repeat == 0) Both("SAVEPOINT change;UPDATE region SET r_name='OTHER' WHERE r_regionkey=0");
                if (repeat == 1) Both("ROLLBACK TO change;RELEASE change");
            }
            using var revenue = db.Prepare(Revenue).Statement!;
            Compare.Rows(Query(native, Revenue), Read(revenue), "multiset");
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }

    private static void CheckPlan(string plan)
    {
        int Position(string name) => Regex.Match(plan, @"\b(?:SCAN|SEARCH) " + name + @"\b").Index;
        foreach (string name in new[] { "part", "lineitem", "customer", "n1", "supplier", "n2" })
            Assert.That(Regex.IsMatch(plan, @"\bSEARCH " + name + @"\b"), Is.True, plan);
        Assert.That(Position("part"), Is.LessThan(Position("lineitem")), plan);
        Assert.That(Position("customer"), Is.LessThan(Position("n1")), plan);
        Assert.That(Position("supplier"), Is.LessThan(Position("n2")), plan);
    }

    // Exact SQL from vendor/sqlite/source/test/tpch01.test, 1.0, 1.1 and 1.2.
    internal const string Setup = """
        CREATE TABLE NATION  ( N_NATIONKEY  INTEGER NOT NULL,
                                      N_NAME       CHAR(25) NOT NULL,
                                      N_REGIONKEY  INTEGER NOT NULL,
                                      N_COMMENT    VARCHAR(152));
          CREATE TABLE REGION  ( R_REGIONKEY  INTEGER NOT NULL,
                                      R_NAME       CHAR(25) NOT NULL,
                                      R_COMMENT    VARCHAR(152));
          CREATE TABLE PART  ( P_PARTKEY     INTEGER NOT NULL,
                                    P_NAME        VARCHAR(55) NOT NULL,
                                    P_MFGR        CHAR(25) NOT NULL,
                                    P_BRAND       CHAR(10) NOT NULL,
                                    P_TYPE        VARCHAR(25) NOT NULL,
                                    P_SIZE        INTEGER NOT NULL,
                                    P_CONTAINER   CHAR(10) NOT NULL,
                                    P_RETAILPRICE DECIMAL(15,2) NOT NULL,
                                    P_COMMENT     VARCHAR(23) NOT NULL );
          CREATE TABLE SUPPLIER ( S_SUPPKEY     INTEGER NOT NULL,
                                       S_NAME        CHAR(25) NOT NULL,
                                       S_ADDRESS     VARCHAR(40) NOT NULL,
                                       S_NATIONKEY   INTEGER NOT NULL,
                                       S_PHONE       CHAR(15) NOT NULL,
                                       S_ACCTBAL     DECIMAL(15,2) NOT NULL,
                                       S_COMMENT     VARCHAR(101) NOT NULL);
          CREATE TABLE PARTSUPP ( PS_PARTKEY     INTEGER NOT NULL,
                                       PS_SUPPKEY     INTEGER NOT NULL,
                                       PS_AVAILQTY    INTEGER NOT NULL,
                                       PS_SUPPLYCOST  DECIMAL(15,2)  NOT NULL,
                                       PS_COMMENT     VARCHAR(199) NOT NULL );
          CREATE TABLE CUSTOMER ( C_CUSTKEY     INTEGER NOT NULL,
                                       C_NAME        VARCHAR(25) NOT NULL,
                                       C_ADDRESS     VARCHAR(40) NOT NULL,
                                       C_NATIONKEY   INTEGER NOT NULL,
                                       C_PHONE       CHAR(15) NOT NULL,
                                       C_ACCTBAL     DECIMAL(15,2)   NOT NULL,
                                       C_MKTSEGMENT  CHAR(10) NOT NULL,
                                       C_COMMENT     VARCHAR(117) NOT NULL);
          CREATE TABLE ORDERS  ( O_ORDERKEY       INTEGER NOT NULL,
                                     O_CUSTKEY        INTEGER NOT NULL,
                                     O_ORDERSTATUS    CHAR(1) NOT NULL,
                                     O_TOTALPRICE     DECIMAL(15,2) NOT NULL,
                                     O_ORDERDATE      DATE NOT NULL,
                                     O_ORDERPRIORITY  CHAR(15) NOT NULL,  
                                     O_CLERK          CHAR(15) NOT NULL, 
                                     O_SHIPPRIORITY   INTEGER NOT NULL,
                                     O_COMMENT        VARCHAR(79) NOT NULL);
          CREATE TABLE LINEITEM ( L_ORDERKEY    INTEGER NOT NULL,
                                       L_PARTKEY     INTEGER NOT NULL,
                                       L_SUPPKEY     INTEGER NOT NULL,
                                       L_LINENUMBER  INTEGER NOT NULL,
                                       L_QUANTITY    DECIMAL(15,2) NOT NULL,
                                       L_EXTENDEDPRICE  DECIMAL(15,2) NOT NULL,
                                       L_DISCOUNT    DECIMAL(15,2) NOT NULL,
                                       L_TAX         DECIMAL(15,2) NOT NULL,
                                       L_RETURNFLAG  CHAR(1) NOT NULL,
                                       L_LINESTATUS  CHAR(1) NOT NULL,
                                       L_SHIPDATE    DATE NOT NULL,
                                       L_COMMITDATE  DATE NOT NULL,
                                       L_RECEIPTDATE DATE NOT NULL,
                                       L_SHIPINSTRUCT CHAR(25) NOT NULL,
                                       L_SHIPMODE     CHAR(10) NOT NULL,
                                       L_COMMENT      VARCHAR(44) NOT NULL);
          CREATE INDEX npki on nation(N_NATIONKEY);
          CREATE INDEX rpki on region(R_REGIONKEY);
          CREATE INDEX ppki on part(P_PARTKEY);
          CREATE INDEX spki on supplier(S_SUPPKEY);
          CREATE INDEX pspki on partsupp(PS_PARTKEY, PS_SUPPKEY);
          CREATE INDEX cpki on customer(C_CUSTKEY);
          CREATE INDEX opki on orders(O_ORDERKEY);
          CREATE INDEX lpki on lineitem(L_ORDERKEY, L_LINENUMBER);
          CREATE INDEX nrki on nation(n_regionkey);
          CREATE INDEX snki on supplier(s_nationkey);
          CREATE INDEX cnki on customer(c_nationkey);
          CREATE INDEX ocki on orders(O_CUSTKEY);
          CREATE INDEX odi on orders(O_ORDERDATE);
          CREATE INDEX lpki2 on lineitem(L_PARTKEY);
          CREATE INDEX lski on lineitem(L_SUPPKEY);
          CREATE INDEX lsdi on lineitem(L_SHIPDATE);
          CREATE INDEX lcdi on lineitem(L_COMMITDATE);
          CREATE INDEX lrdi on lineitem(L_RECEIPTDATE);
          CREATE INDEX bootleg_nni on nation(N_NAME);
          CREATE INDEX bootleg_psi on part(p_size);
          CREATE INDEX bootleg_pti on part(p_type);
          ANALYZE sqlite_master;
          INSERT INTO sqlite_stat1 VALUES('LINEITEM','lrdi','600572 236');
          INSERT INTO sqlite_stat1 VALUES('LINEITEM','lcdi','600572 244');
          INSERT INTO sqlite_stat1 VALUES('LINEITEM','lsdi','600572 238');
          INSERT INTO sqlite_stat1 VALUES('LINEITEM','lski','600572 601');
          INSERT INTO sqlite_stat1 VALUES('LINEITEM','lpki2','600572 31');
          INSERT INTO sqlite_stat1 VALUES('LINEITEM','lpki','600572 5 1');
          INSERT INTO sqlite_stat1 VALUES('ORDERS','odi','150000 63');
          INSERT INTO sqlite_stat1 VALUES('ORDERS','ocki','150000 15');
          INSERT INTO sqlite_stat1 VALUES('ORDERS','opki','150000 1');
          INSERT INTO sqlite_stat1 VALUES('CUSTOMER','cnki','15000 600');
          INSERT INTO sqlite_stat1 VALUES('CUSTOMER','cpki','15000 1');
          INSERT INTO sqlite_stat1 VALUES('PARTSUPP','pspki','80000 4 1');
          INSERT INTO sqlite_stat1 VALUES('SUPPLIER','snki','1000 40');
          INSERT INTO sqlite_stat1 VALUES('SUPPLIER','spki','1000 1');
          INSERT INTO sqlite_stat1 VALUES('PART','bootleg_pti','20000 134');
          INSERT INTO sqlite_stat1 VALUES('PART','bootleg_psi','20000 400');
          INSERT INTO sqlite_stat1 VALUES('PART','ppki','20000 1');
          INSERT INTO sqlite_stat1 VALUES('REGION','rpki','5 1');
          INSERT INTO sqlite_stat1 VALUES('NATION','bootleg_nni','25 1');
          INSERT INTO sqlite_stat1 VALUES('NATION','nrki','25 5');
          INSERT INTO sqlite_stat1 VALUES('NATION','npki','25 1');
          ANALYZE sqlite_master;
        """;

    internal const string MarketShare = """
        select
                       o_year,
                       sum(case
                               when nation = 'EGYPT' then volume
                               else 0
                       end) / sum(volume) as mkt_share
               from
                       (
                               select
                                       strftime('%Y', o_orderdate) as o_year,
                                       l_extendedprice * (1 - l_discount) as volume,
                                       n2.n_name as nation
                               from
                                       part,
                                       supplier,
                                       lineitem,
                                       orders,
                                       customer,
                                       nation n1,
                                       nation n2,
                                       region
                               where
                                       p_partkey = l_partkey
                                       and s_suppkey = l_suppkey
                                       and l_orderkey = o_orderkey
                                       and o_custkey = c_custkey
                                       and c_nationkey = n1.n_nationkey
                                       and n1.n_regionkey = r_regionkey
                                       and r_name = 'MIDDLE EAST'
                                       and s_nationkey = n2.n_nationkey
                                       and o_orderdate between  '1995-01-01' and '1996-12-31'
                                       and p_type = 'LARGE PLATED STEEL'
                       ) as all_nations
               group by
                       o_year
               order by
                       o_year;
        """;

    internal const string Revenue = """
        select
            c_custkey,    c_name,    sum(l_extendedprice * (1 - l_discount)) as revenue,
            c_acctbal,    n_name,    c_address,    c_phone,    c_comment
        from
            customer,    orders,    lineitem,    nation
        where
            c_custkey = o_custkey    and l_orderkey = o_orderkey
            and o_orderdate >=  '1994-08-01'    and o_orderdate < date('1994-08-01', '+3 month')
            and l_returnflag = 'R'    and c_nationkey = n_nationkey
        group by
            c_custkey,    c_name,    c_acctbal,    c_phone,    n_name, c_address,    c_comment
        order by
            revenue desc;
        """;

    private const string Population = """
        BEGIN;
        WITH RECURSIVE n(x) AS(VALUES(0) UNION ALL SELECT x+1 FROM n WHERE x<4)
          INSERT INTO region SELECT x,CASE x WHEN 0 THEN 'MIDDLE EAST' ELSE 'OTHER' END,'' FROM n;
        WITH RECURSIVE n(x) AS(VALUES(0) UNION ALL SELECT x+1 FROM n WHERE x<24)
          INSERT INTO nation SELECT x,CASE x WHEN 0 THEN 'EGYPT' ELSE printf('n%d',x) END,x%5,'' FROM n;
        WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<256)
          INSERT INTO part SELECT x,'part','maker','brand',CASE WHEN x%16=0 THEN 'LARGE PLATED STEEL' ELSE 'OTHER' END,1,'box',16,'' FROM n;
        WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<256)
          INSERT INTO supplier SELECT x,'supplier','address',x%25,'phone',0,'' FROM n;
        WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<512)
          INSERT INTO customer SELECT x,printf('c%d',x),'address',x%25,'phone',0,'segment','' FROM n;
        WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<1024)
          INSERT INTO orders SELECT x,(x-1)%512+1,'O',16,CASE WHEN x%2=0 THEN '1995-04-01' ELSE '1994-09-01' END,'priority','clerk',0,'' FROM n;
        WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<4096)
          INSERT INTO lineitem SELECT (x-1)%1024+1,(x-1)%256+1,(x-1)%256+1,(x-1)/1024+1,1,16,0.25,0,'R','O','1995-05-01','1995-05-01','1995-05-01','instruction','mode','' FROM n;
        COMMIT;
        """;
}
