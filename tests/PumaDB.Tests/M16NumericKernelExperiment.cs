using System.Diagnostics;
using System.Text.Json;
using NUnit.Framework;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;
using E=System.Linq.Expressions.Expression;

namespace PumaDB.Tests;

// Explicit attribution experiment. No dynamic compilation enters production.
[TestFixture]
public sealed class M16NumericKernelExperiment
{
    [Test,Explicit("Measures optional dynamic compilation separately from production and cold query controls.")]
    public void MeasureStaticAndDynamicPrograms()
    {
        string output=Environment.GetEnvironmentVariable("PUMADB_NUMERIC_EXPERIMENT")??throw new InvalidOperationException("An output path is required.");
        List<object> reports=[];var retained=new List<Func<SqlValue[],SqlValue>>();
        foreach(int terms in new[]{3,12,32})
        {
            string sql=string.Join('+',Enumerable.Range(1,terms).Select(i=>$"(?1*{i}+{i+3})"));
            var tokens=SqlParser.ParseForExecution("SELECT "+sql).Tokens;int at=1;var expression=ExpressionParser.Parse(tokens,ref at);
            var program=ProjectionProgram.TryCreate([expression],null)!;SqlValue[] inputs=[SqlValue.FromInteger(7)];program.Start(inputs);
            var parameter=E.Parameter(typeof(SqlValue[]),"inputs");
            E Compile(SqlExpression e)=>e switch
            {
                LiteralExpression literal=>E.Constant(literal.Value),
                ParameterExpression p=>E.ArrayIndex(parameter,E.Constant(p.Index-1)),
                BinaryExpression binary=>E.Call(typeof(SqlValue).GetMethod(binary.Operator=="+"?nameof(SqlValue.Add):nameof(SqlValue.Multiply))!,Compile(binary.Left),Compile(binary.Right)),
                _=>throw new InvalidOperationException()
            };
            var lambda=E.Lambda<Func<SqlValue[],SqlValue>>(Compile(expression),parameter);
            List<double> compileMs=[],staticNs=[],dynamicNs=[];List<long> compileAlloc=[];
            long memoryBefore=GC.GetTotalMemory(true),ilBefore=System.Runtime.JitInfo.GetCompiledILBytes();
            for(int i=0;i<12;i++)
            {
                long before=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
                var compiled=lambda.Compile();_ = compiled(inputs);compileMs.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                compileAlloc.Add(GC.GetAllocatedBytesForCurrentThread()-before);retained.Add(compiled);
            }
            long retainedBytes=GC.GetTotalMemory(true)-memoryBefore,compiledIl=System.Runtime.JitInfo.GetCompiledILBytes()-ilBefore;
            var kernel=retained[^1];
            foreach(var input in new[]{SqlValue.FromInteger(7),SqlValue.FromInteger(long.MaxValue),SqlValue.Null,SqlValue.FromReal(0.5),SqlValue.FromText("12"),SqlValue.FromReal(double.NaN)})
            {
                inputs[0]=input;program.Start(inputs);Assert.That(kernel(inputs),Is.EqualTo(program.EvaluateValues()[0]));
            }
            inputs[0]=SqlValue.FromInteger(7);program.Start(inputs);
            for(int i=0;i<10000;i++){_ = program.EvaluateValues()[0];_ = kernel(inputs);}
            long checksum=0;const int count=200000;
            for(int run=0;run<7;run++)
            {
                void Static(){long start=Stopwatch.GetTimestamp();for(int i=0;i<count;i++)checksum+=program.EvaluateValues()[0].Integer;staticNs.Add(Stopwatch.GetElapsedTime(start).TotalNanoseconds/count);}
                void Dynamic(){long start=Stopwatch.GetTimestamp();for(int i=0;i<count;i++)checksum+=kernel(inputs).Integer;dynamicNs.Add(Stopwatch.GetElapsedTime(start).TotalNanoseconds/count);}
                if(run%2==0){Static();Dynamic();}else{Dynamic();Static();}
            }
            double Median(IEnumerable<double> values)=>values.Order().ElementAt(values.Count()/2);
            double saved=Median(staticNs)-Median(dynamicNs);
            reports.Add(new{terms,sql,programRegisters=program.RegisterCount,integerLane=program.HasIntegerLane,staticNs,dynamicNs,compileMs,compileAlloc,
                retainedManagedBytesForTwelve=retainedBytes,compiledIlBytesForTwelve=compiledIl,
                breakEvenInvocations=saved>0?Median(compileMs)*1e6/saved:(double?)null,checksum});
        }
        File.WriteAllText(output,JsonSerializer.Serialize(new{kind="isolated-numeric-compilation-experiment",dynamicSupported=System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported,
            limitations="Kernel timings exclude cursor/field/output/API work and are not SQLite slowdown ratios. Retained managed bytes and JIT IL bytes exclude native code heaps; DOTNET_JitDisasm code-size output is preserved separately. No automatic compilation threshold is enabled.",reports},new JsonSerializerOptions{WriteIndented=true})+"\n");
        GC.KeepAlive(retained);
    }
}
