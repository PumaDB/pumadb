using System.Buffers;
using PumaDB.Core;

namespace PumaDB.Memory;

/// <summary>Exactly-once pooled buffer ownership. Spans must not outlive the lease.</summary>
public sealed class BufferLease : IMemoryOwner<byte>
{
    private byte[]? buffer;
    private readonly ResourceBudget budget;
    private readonly ArrayPool<byte> pool;
    private readonly bool clearOnReturn;
    private BufferLease(byte[] buffer, int length, ResourceBudget budget, ArrayPool<byte> pool, bool clearOnReturn)
    { this.buffer = buffer; Length = length; this.budget = budget; this.pool = pool; this.clearOnReturn = clearOnReturn; }
    public int Length { get; }
    public int Capacity => GetBuffer().Length;
    public Memory<byte> Memory => GetBuffer().AsMemory(0, Length);
    public Span<byte> Span => Memory.Span;
    private byte[] GetBuffer() => Volatile.Read(ref buffer) ?? throw new ObjectDisposedException(nameof(BufferLease));

    public static BufferLease Rent(int length, ResourceBudget budget, bool clear = true,
        CancellationToken cancellationToken = default, ArrayPool<byte>? pool = null)
    {
        ArgumentNullException.ThrowIfNull(budget);
        if (length < 0 || length > DatabaseConstants.MaximumAllocationSize) throw new ArgumentOutOfRangeException(nameof(length));
        cancellationToken.ThrowIfCancellationRequested();
        pool ??= ArrayPool<byte>.Shared;
        budget.Acquire(length);
        long charged = length;
        byte[]? rented = null;
        try
        {
            rented = pool.Rent(length);
            budget.Acquire(rented.Length - length);
            charged = rented.Length;
            cancellationToken.ThrowIfCancellationRequested();
            if (clear) rented.AsSpan(0, length).Clear();
            return new BufferLease(rented, length, budget, pool, clear);
        }
        catch
        {
            try { if (rented != null) pool.Return(rented, clearArray: clear); }
            finally { budget.Release(charged); }
            throw;
        }
    }
    public void Dispose()
    {
        byte[]? rented = Interlocked.Exchange(ref buffer, null);
        if (rented == null) return;
        try { pool.Return(rented, clearArray: clearOnReturn); }
        finally { budget.Release(rented.Length); }
    }
}

/// <summary>A pinned page-cache view. The cache owns the bytes; the lease owns one pin.</summary>
public sealed class PageLease : IDisposable
{
    private Action? release;
    private readonly Memory<byte> memory;
    public PageLease(uint pageNumber, Memory<byte> memory, Action release)
    {
        if (pageNumber == 0) throw new ArgumentOutOfRangeException(nameof(pageNumber));
        ArgumentNullException.ThrowIfNull(release);
        PageNumber = pageNumber; this.memory = memory; this.release = release;
    }
    public uint PageNumber { get; }
    public Memory<byte> Memory => Volatile.Read(ref release) != null ? memory : throw new ObjectDisposedException(nameof(PageLease));
    public void Dispose() => Interlocked.Exchange(ref release, null)?.Invoke();
}
