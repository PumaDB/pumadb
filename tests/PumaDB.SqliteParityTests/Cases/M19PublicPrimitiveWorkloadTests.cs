extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using SQLitePCL;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("M19Reconciliation"), Category("M19slow")]
internal sealed class M19PublicPrimitiveWorkloadTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void EveryPublicFloatingPointGeneratorInputMatchesSQLite(Durability mode)
    {
        string folder=M19HostDatabase.DirectoryFor("fp-speed");
        try
        {
            using var native=new NativeConnection("Data Source="+Path.Combine(folder,"native.db")+";Pooling=False"); native.Open();
            using var managed=Database.Open(Path.Combine(folder,"puma.db"),new(){Storage=new(){Durability=mode}});
            using(var setup=native.CreateCommand()){setup.CommandText="PRAGMA journal_mode=WAL;PRAGMA synchronous="+(int)mode;setup.ExecuteNonQuery();}
            string source=File.ReadAllText(Path.Combine(Oracle.Root,"vendor/sqlite/source/test/fp-speed-2.c"));
            string array=source.Split("static const char *aVal[] = {")[1].Split("};")[0];
            string[] values=Regex.Matches(array,"\"([^\"]+)\"").Select(m=>m.Groups[1].Value).ToArray();
            Assert.That(values,Has.Length.EqualTo(100));
            Assert.That(source,Does.Contain("ex = i%401;").And.Contain("len = (i/401)%16 + 4;").And.Contain("ix = (i/(401*16))%NN;"));
            using var statement=managed.Prepare("SELECT CAST(?1 AS REAL)").Statement!;
            Assert.That(raw.sqlite3_prepare_v2(native.Handle,"SELECT CAST(?1 AS REAL)",out var reference),Is.Zero);
            using(reference)
            using(var inputs=IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                long nativeTicks=0,managedTicks=0;
                // COUNT is caller-supplied in the C timing program. This is
                // its entire distinct cycle: every mantissa, length and exponent.
                int count=401*16*values.Length;
                for(int i=0;i<count;i++)
                {
                    int exponent=i%401-200,length=(i/401)%16+4,index=(i/(401*16))%values.Length;
                    string text=values[index][..length]+"e"+(exponent<0?"-":"+")+Math.Abs(exponent).ToString("D3",CultureInfo.InvariantCulture);
                    inputs.AppendData(Encoding.UTF8.GetBytes(text+"\n"));
                    long start=Stopwatch.GetTimestamp();
                    raw.sqlite3_bind_text(reference,1,text);
                    int ncode=raw.sqlite3_step(reference); double expected=raw.sqlite3_column_double(reference,0);
                    raw.sqlite3_reset(reference); nativeTicks+=Stopwatch.GetTimestamp()-start;
                    start=Stopwatch.GetTimestamp(); statement.BindText(1,text);
                    ResultCode pcode=statement.Step();double actual=statement.GetDouble(0);statement.Reset();managedTicks+=Stopwatch.GetTimestamp()-start;
                    if(ncode!=raw.SQLITE_ROW || pcode!=ResultCode.Row || BitConverter.DoubleToInt64Bits(actual)!=BitConverter.DoubleToInt64Bits(expected))
                        Assert.Fail($"fp-speed-2 input {i}: {text}: {expected:R} != {actual:R}");
                }
                TestContext.Out.WriteLine(JsonSerializer.Serialize(new{source="test/fp-speed-2.c",mode,count,
                    inputsSha256=Convert.ToHexStringLower(inputs.GetHashAndReset()),nativeTicks,managedTicks,diagnosticSlowdown=(double)managedTicks/nativeTicks}));
            }
            string format=File.ReadAllText(Path.Combine(Oracle.Root,"vendor/sqlite/source/test/fp-speed-1.c"));
            string[] literals=format.Split("static double aVal[] = {")[1].Split("};")[0].Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            Assert.That(literals,Has.Length.EqualTo(100));
            using var print=managed.Prepare("SELECT printf('%.17g',?1)").Statement!;
            Assert.That(raw.sqlite3_prepare_v2(native.Handle,"SELECT printf('%.17g',?1)",out var printNative),Is.Zero);
            using(printNative)foreach(string literal in literals)
            {
                double value=double.Parse(literal,CultureInfo.InvariantCulture);
                raw.sqlite3_bind_double(printNative,1,value);Assert.That(raw.sqlite3_step(printNative),Is.EqualTo(raw.SQLITE_ROW));
                print.Bind(1,value);Assert.That(print.Step(),Is.EqualTo(ResultCode.Row));
                Assert.That(print.GetText(0),Is.EqualTo(raw.sqlite3_column_text(printNative,0).utf8_to_string()),literal);
                print.Reset();raw.sqlite3_reset(printNative);
            }
        }
        finally { Directory.Delete(folder,true); }
    }
}
