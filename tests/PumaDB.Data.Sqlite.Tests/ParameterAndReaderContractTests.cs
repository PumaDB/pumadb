using System.Data;
using System.Data.Common;
using System.Globalization;
using NUnit.Framework;
using Native = Microsoft.Data.Sqlite;
using static PumaDB.Data.Sqlite.Tests.ConnectionTests;

namespace PumaDB.Data.Sqlite.Tests;

[TestFixture, NonParallelizable]
public class ParameterAndReaderContractTests
{
    internal static string Outcome(Func<object?> action)
    {
        try
        {
            object? value = action();
            return value is byte[] bytes ? "bytes:" + Convert.ToHexString(bytes)
                : value?.GetType().Name + ":" + Convert.ToString(value, CultureInfo.InvariantCulture);
        }
        catch (Exception error)
        {
            int? code = error is Native.SqliteException n ? n.SqliteExtendedErrorCode
                : error is SqliteException p ? p.SqliteExtendedErrorCode : null;
            return error.GetType().Name + ":" + code + ":" + (error as ArgumentException)?.ParamName;
        }
    }

    [Test]
    public void CollectionOwnershipDuplicateNamesAndInvalidOperationsMatch()
    {
        string[] Observe(DbConnection connection)
        {
            using (connection)
            using (var command = connection.CreateCommand())
            using (var other = connection.CreateCommand())
            {
                var results = new List<string>();
                var p = command.CreateParameter(); p.ParameterName = "v"; p.Value = 1;
                var q = command.CreateParameter(); q.ParameterName = "V"; q.Value = 2;
                var c = command.Parameters;
                results.Add(Outcome(() => c.Add(p)));
                results.Add(Outcome(() => c.Add(p)));
                results.Add(Outcome(() => other.Parameters.Add(p)));
                c.AddRange(new[] { q });
                results.Add(Outcome(() => c.IndexOf("v")));
                results.Add(Outcome(() => c.IndexOf("V")));
                results.Add(Outcome(() => c.IndexOf("$v")));
                results.Add(Outcome(() => c["missing"]));
                results.Add(Outcome(() => { c.Insert(-1, q); return 0; }));
                results.Add(Outcome(() => c.Add("wrong type")));
                results.Add(Outcome(() => { c.RemoveAt("missing"); return 0; }));
                results.Add(Outcome(() => { c.CopyTo(new DbParameter[c.Count + 1], 1); return 0; }));
                var copy = (DbParameter[])Array.CreateInstance(p.GetType(), c.Count + 1); c.CopyTo(copy, 1);
                results.Add(string.Join(',', copy.Skip(1).Select(x => x.ParameterName)));
                c[1] = q; c["v"] = p;
                results.Add(string.Join(',', c.Cast<DbParameter>().Select(x => x.Value)));
                c.Remove(p); c.RemoveAt(0); c.Clear();
                results.Add(c.Count + ":" + other.Parameters.Count);
                results.Add(Outcome(() => c.Add(null!)));
                return results.ToArray();
            }
        }
        Assert.That(Observe(new SqliteConnection()), Is.EqualTo(Observe(new Native.SqliteConnection())));
    }

    [TestCase("A\0B", -1)]
    [TestCase("hé😀", 1)]
    [TestCase("hé😀", 3)]
    [TestCase("\ud800", -1)]
    public void TextBindingLengthAndUnicodeReplacementMatch(string value, int size)
    {
        object[] Observe(DbConnection c)
        {
            using (c)
            {
                c.Open(); using var command = c.CreateCommand(); command.CommandText = "SELECT $v,hex($v),length(CAST($v AS blob))";
                var p = command.CreateParameter(); p.ParameterName = "$v"; p.Value = value; p.Size = size; command.Parameters.Add(p);
                using var r = command.ExecuteReader(); r.Read(); var values = new object[3]; r.GetValues(values); return values;
            }
        }
        Assert.That(Observe(new SqliteConnection("Data Source=:memory:")), Is.EqualTo(Observe(new Native.SqliteConnection("Data Source=:memory:"))));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void MutableBlobBindingsCaptureEachStatementAtExecution(bool prepare)
    {
        foreach (DbConnection c in new DbConnection[] { new SqliteConnection("Data Source=:memory:"), new Native.SqliteConnection("Data Source=:memory:") })
        using (c)
        {
            c.Open(); using var command = c.CreateCommand(); command.CommandText = "SELECT $b;SELECT $b";
            byte[] input = new byte[1024 * 1024]; input[0] = 1;
            var p = command.CreateParameter(); p.ParameterName = "$b"; p.Value = input; command.Parameters.Add(p);
            if (prepare) command.Prepare();
            using var reader = command.ExecuteReader(); input[0] = 2;
            reader.Read(); Assert.That(((byte[])reader.GetValue(0))[0], Is.EqualTo(1));
            reader.NextResult(); reader.Read(); Assert.That(((byte[])reader.GetValue(0))[0], Is.EqualTo(2));
            var owned = reader.GetFieldValue<byte[]>(0); owned[0] = 3;
            Assert.That(reader.GetFieldValue<byte[]>(0)[0], Is.EqualTo(2));
        }
    }

    [TestCaseSource(nameof(Behaviors))]
    public void EveryCommandBehaviorCombinationMatches(int flags)
    {
        string[] Observe(DbConnection c)
        {
            using (c)
            {
                c.Open(); using var command = c.CreateCommand(); command.CommandText = "SELECT 1 UNION ALL SELECT 2;SELECT 3";
                var rows = new List<string>();
                try
                {
                    using var reader = command.ExecuteReader((CommandBehavior)flags);
                    do { rows.Add("result"); while (reader.Read()) rows.Add(reader.GetInt64(0).ToString()); } while (reader.NextResult());
                }
                catch (Exception error) { rows.Add(error.GetType().Name); }
                rows.Add(c.State.ToString()); return rows.ToArray();
            }
        }
        Assert.That(Observe(new SqliteConnection("Data Source=:memory:")), Is.EqualTo(Observe(new Native.SqliteConnection("Data Source=:memory:"))));
    }
    private static IEnumerable<int> Behaviors() => Enumerable.Range(0, 65).Append(-1);

    [TestCase("fts4")]
    [TestCase("fts5")]
    public void SupportedFullTextMetadataMatches(string module)
    {
        string[] Observe(DbConnection c)
        {
            using (c)
            {
                c.Open(); Execute(c, $"CREATE VIRTUAL TABLE docs USING {module}(body); INSERT INTO docs VALUES('hello')");
                using var command = c.CreateCommand(); command.CommandText = "SELECT body FROM docs";
                using var r = command.ExecuteReader();
                return r.GetColumnSchema().Select(x => $"{x.ColumnName}/{x.BaseTableName}/{x.BaseColumnName}/{x.DataTypeName}/{x.DataType}").ToArray();
            }
        }
        Assert.That(Observe(new SqliteConnection("Data Source=:memory:")), Is.EqualTo(Observe(new Native.SqliteConnection("Data Source=:memory:"))));
    }

    [TestCase("CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT,g TEXT AS (v||'!') STORED);INSERT INTO t(id,v) VALUES(1,'a');SELECT id,v,g FROM t")]
    [TestCase("CREATE TABLE t(id TEXT PRIMARY KEY,v TEXT) WITHOUT ROWID;INSERT INTO t VALUES('1','a');SELECT id,v FROM t")]
    [TestCase("CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT);CREATE VIEW view_t AS SELECT id,v FROM t;SELECT id,v FROM view_t")]
    public void SchemaAndMetadataForGeneratedWithoutRowidAndViewColumnsMatch(string sql)
    {
        string[] Observe(DbConnection c)
        {
            using (c)
            {
                c.Open(); using var command = c.CreateCommand(); command.CommandText = sql;
                using var r = command.ExecuteReader();
                var rows = new List<string>();
                foreach (DataRow row in r.GetSchemaTable()!.Rows)
                    rows.Add(string.Join('|', row.ItemArray.Select(x => Convert.ToString(x, CultureInfo.InvariantCulture))));
                return rows.ToArray();
            }
        }
        Assert.That(Observe(new SqliteConnection("Data Source=:memory:")), Is.EqualTo(Observe(new Native.SqliteConnection("Data Source=:memory:"))));
    }
}
