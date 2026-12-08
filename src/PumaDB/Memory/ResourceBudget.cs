using PumaDB.Core;

namespace PumaDB.Memory;

/// <summary>Thread-safe accounting for live managed buffers, including pool bucket capacity.</summary>
public sealed class ResourceBudget
{
    private long used;
    private long peak;
    public ResourceBudget(long maximumBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumBytes);
        MaximumBytes = maximumBytes;
        ManagedBufferLimits.Register(this);
    }
    public long MaximumBytes { get; private set; }
    internal void SetMaximum(long bytes)
    { ArgumentOutOfRangeException.ThrowIfNegative(bytes); MaximumBytes=bytes; }
    public long UsedBytes => Interlocked.Read(ref used);
    public long PeakBytes => Interlocked.Read(ref peak);
    internal void Acquire(long bytes)
    {
        if(ManagedBufferLimits.Hard==0){AcquireCore(bytes);return;}
        lock(ManagedBufferLimits.Gate){ManagedBufferLimits.Check(bytes);AcquireCore(bytes);}
    }
    private void AcquireCore(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        if (bytes == 0) return;
        long old, next;
        do
        {
            old = Interlocked.Read(ref used);
            if (bytes > MaximumBytes - old) throw new EngineException(ResultCode.NoMemory, "The operation exceeded its memory budget.");
            next = old + bytes;
        } while (Interlocked.CompareExchange(ref used, next, old) != old);
        long observed;
        while ((observed = Interlocked.Read(ref peak)) < next && Interlocked.CompareExchange(ref peak, next, observed) != observed) { }
    }
    internal void Release(long bytes) => Interlocked.Add(ref used, -bytes);
}
