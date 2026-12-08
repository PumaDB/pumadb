// Adapted from SQLite's public-domain memdb.test; provenance is in cases.json.
using PumaDB.SqliteParity;
namespace PumaDB.SqliteParityTests;
internal static partial class Ports
{
    static partial void AddM18Memory(List<PortCase> ports)
    {
        const string schema = "CREATE TABLE t1(a,b,c,UNIQUE(a,b));CREATE TABLE t2(x);";
        ports.Add(new(new("memdb-4.0", [new(schema + "SELECT c FROM t1 ORDER BY c;")], TimeoutMilliseconds:2000), [new(0,[])]));
        string[] commands = ["INSERT", "INSERT OR IGNORE", "INSERT OR REPLACE", "REPLACE", "INSERT OR FAIL", "INSERT OR ABORT", "INSERT OR ROLLBACK"];
        for(int i=0;i<commands.Length;i++)
        {
            bool error = i is 0 or >=4, rollback = i==6;
            var steps = new List<Step> {
                new(schema + "DELETE FROM t1;DELETE FROM t2;INSERT INTO t1 VALUES(1,2,3);BEGIN;INSERT INTO t2 VALUES(1);", "nonquery"),
                new(commands[i] + " INTO t1 VALUES(1,2,4);"), new("COMMIT;") };
            var expected = new List<Original> { new(1, [], Error:error ? 19 : null), new(2,[],Error:rollback ? 1 : null) };
            if(!error) { steps.Add(new("SELECT c FROM t1")); expected.Add(new(3,[i==1 ? "3" : "4"])); }
            expected.Add(new(steps.Count,rollback ? [] : ["1"])); steps.Add(new("SELECT x FROM t2"));
            ports.Add(new(new("memdb-4."+(i+1),steps.ToArray(),TimeoutMilliseconds:2000),expected.ToArray()));
        }
    }
}
