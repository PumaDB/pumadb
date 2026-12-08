using System.Runtime.CompilerServices;
using PumaDB.Core;

namespace PumaDB.Memory;

// Managed adaptation of SQLite's allocator limits: account for live pooled
// buffer capacity, not the GC heap or unrelated application allocations.
internal static class ManagedBufferLimits
{
    internal static readonly object Gate=new();
    private static readonly ConditionalWeakTable<ResourceBudget,object> Budgets=new();
    internal static long Soft,Hard;
    internal static void Register(ResourceBudget budget)=>Budgets.Add(budget,new object());
    internal static long Used=>Budgets.Sum(pair=>pair.Key.UsedBytes);
    internal static long Peak=>Budgets.Sum(pair=>pair.Key.PeakBytes);
    internal static void SetHard(long bytes){if(bytes<0)return;lock(Gate){Hard=bytes;if(Hard>0 && (Soft==0 || Soft>Hard))Soft=Hard;}}
    internal static void Check(long bytes)
    {if(Hard>0 && bytes>Hard-Used)throw new EngineException(ResultCode.NoMemory,"managed buffer limit exceeded");}
    internal static long Configure(long value,bool hard)
    {
        lock(Gate)
        {
            if(value>=0)
            {
                if(hard){if(value>0 && (Hard==0 || value<Hard))Hard=value;}
                else Soft=value;
                if(Hard>0 && (Soft==0 || Soft>Hard))Soft=Hard;
            }
            return hard?Hard:Soft;
        }
    }
}
