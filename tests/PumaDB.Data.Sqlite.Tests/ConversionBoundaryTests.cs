using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using Native = Microsoft.Data.Sqlite;
using static PumaDB.Data.Sqlite.Tests.ConnectionTests;
using static PumaDB.Data.Sqlite.Tests.ParameterAndReaderContractTests;

namespace PumaDB.Data.Sqlite.Tests;

[TestFixture, NonParallelizable]
public class ConversionBoundaryTests
{
    [Test]
    public void DerivedParameterAccessorsFollowReferenceDispatch()
    {
        string Observe(bool native)
        {
            using DbConnection c = native ? new Native.SqliteConnection("Data Source=:memory:") : new SqliteConnection("Data Source=:memory:"); c.Open();
            using var command = c.CreateCommand(); command.CommandText = "SELECT $v";
            DbParameter parameter = native ? new ReferenceParameter() : new ManagedParameter();
            parameter.ParameterName = "$v"; parameter.Value = 42L; command.Parameters.Add(parameter);
            object? result = command.ExecuteScalar();
            return result + "|" + parameter.Value + "|" + (native ? ((ReferenceParameter)parameter).Reads : ((ManagedParameter)parameter).Reads);
        }
        Assert.That(Observe(false), Is.EqualTo(Observe(true)));
    }

    [Test]
    public void ReaderConstructionHasTheSameExternalSubclassBoundary()
    {
        foreach (Type type in new[] { typeof(SqliteDataReader), typeof(Native.SqliteDataReader) })
            Assert.That(type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Any(c => c.IsPublic || c.IsFamily || c.IsFamilyOrAssembly), Is.False);
    }

    [TestCase("utf8"), TestCase("utf8-bom"), TestCase("utf16-bom"), TestCase("invalid-utf8")]
    public void ChunkedCharacterOffsetsAndValidationPreserveDecoderContracts(string kind)
    {
        string text = string.Concat(Enumerable.Repeat("é😀\0ab", 2300));
        byte[] bytes = kind switch
        {
            "utf8-bom" => [..Encoding.UTF8.GetPreamble(), ..Encoding.UTF8.GetBytes(text)],
            "utf16-bom" => [..Encoding.Unicode.GetPreamble(), ..Encoding.Unicode.GetBytes(text)],
            "invalid-utf8" => [0xff, 0xc3, 0x28, ..Encoding.UTF8.GetBytes(text)],
            _ => Encoding.UTF8.GetBytes(text)
        };
        string[] Observe(bool native)
        {
            using DbConnection c = native ? new Native.SqliteConnection("Data Source=:memory:") : new SqliteConnection("Data Source=:memory:"); c.Open();
            using var command = c.CreateCommand(); command.CommandText = "SELECT $v";
            var p = command.CreateParameter(); p.ParameterName = "$v"; p.Value = bytes; command.Parameters.Add(p);
            using var reader = command.ExecuteReader(); reader.Read(); var results = new List<string>();
            long count = reader.GetChars(0, 0, null, 0, 0); results.Add(count.ToString());
            foreach (long offset in new long[] { count + 1, 1023, 0, 1, 512, 4096, count, -1 })
            foreach (int length in new[] { 0, 1, 7, 1024 })
            {
                char[] buffer = new char[1026];
                results.Add(Outcome(() => reader.GetChars(0, offset, buffer, 1, length)) + ":" + new string(buffer));
            }
            results.Add(Outcome(() => reader.GetChars(0, count + 1, new char[1], -1, -1)));
            results.Add(Outcome(() => reader.GetChars(0, -1, null, -1, -1)));
            return results.ToArray();
        }
        Assert.That(Observe(false), Is.EqualTo(Observe(true)));
    }

    [TestCase(false), TestCase(true)]
    public void StreamLifetimeAcrossResultsAndSqlUpdatesMatches(bool includeRowId)
    {
        string[] Observe(bool native)
        {
            using DbConnection c = native ? new Native.SqliteConnection("Data Source=:memory:") : new SqliteConnection("Data Source=:memory:"); c.Open();
            Execute(c, "CREATE TABLE t(id INTEGER PRIMARY KEY,b);INSERT INTO t VALUES(1,x'01020304')");
            using var command = c.CreateCommand(); command.CommandText = "SELECT b" + (includeRowId ? ",id" : "") + " FROM t; SELECT 42";
            using var reader = command.ExecuteReader(); reader.Read();
            using var stream = reader.GetStream(0);
            string first = Outcome(() => stream.ReadByte()); reader.NextResult(); reader.Read();
            string next = Outcome(() => stream.ReadByte());
            Execute(c, "UPDATE t SET b=x'05060708'");
            string updated = Outcome(() => stream.ReadByte()); reader.Close();
            return [first, next, updated, Outcome(() => stream.ReadByte())];
        }
        Assert.That(Observe(false), Is.EqualTo(Observe(true)));
    }

    private sealed class ManagedParameter : SqliteParameter
    {
        public int Reads;
        [AllowNull] public override object Value { get { Reads++; return (long)base.Value! + 100; } set => base.Value = value; }
    }
    private sealed class ReferenceParameter : Native.SqliteParameter
    {
        public int Reads;
        [AllowNull] public override object Value { get { Reads++; return (long)base.Value! + 100; } set => base.Value = value; }
    }
}
