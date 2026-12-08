using System.Reflection;
using System.Reflection.Emit;
using NUnit.Framework;
using PumaDB.Api;

namespace PumaDB.Tests;

public sealed class M16DiagnosticsTests
{
    [Test]
    public void OrdinaryEngineHasNoWorkCounterCallSites()
    {
        var codes=typeof(OpCodes).GetFields(BindingFlags.Public|BindingFlags.Static).Select(f=>(OpCode)f.GetValue(null)!).ToDictionary(c=>unchecked((ushort)c.Value));
        int inspected=0;
        foreach(var type in typeof(Database).Assembly.GetTypes())
        foreach(var method in type.GetMethods(BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly).Cast<MethodBase>().Concat(type.GetConstructors(BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic)))
        {
            byte[]? il=method.GetMethodBody()?.GetILAsByteArray();if(il is null)continue;inspected++;
            for(int i=0;i<il.Length;)
            {
                ushort code=il[i++];if(code==0xfe)code=(ushort)(0xfe00|il[i++]);var op=codes[code];
                if(op==OpCodes.Call)
                {
                    var target=method.Module.ResolveMethod(BitConverter.ToInt32(il,i),type.IsGenericType?type.GetGenericArguments():null,method.IsGenericMethod?method.GetGenericArguments():null);
                    Assert.That(target?.DeclaringType?.FullName,Is.Not.EqualTo("PumaDB.Core.WorkDiagnostics"),method.ToString());
                }
                i+=op.OperandType switch
                {
                    OperandType.InlineNone=>0,OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar=>1,
                    OperandType.InlineVar=>2,OperandType.InlineI8 or OperandType.InlineR=>8,OperandType.InlineSwitch=>4+4*BitConverter.ToInt32(il,i),_=>4
                };
            }
        }
        Assert.That(inspected,Is.GreaterThan(1000));
    }
}
