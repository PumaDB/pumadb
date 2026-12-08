using PumaDB.Core;

namespace PumaDB.Memory;

/// <summary>Operation-local pooled scratch with nested LIFO scopes. Not thread-safe.</summary>
public sealed class ScratchArena : IDisposable
{
    /// <summary>Only fixed small buffers at or below this size should use stackalloc.</summary>
    public const int MaximumStackBytes = 512;
    private readonly ResourceBudget budget;
    private readonly List<BufferLease> leases = [];
    private readonly List<Scope> scopes = [];
    private bool disposed;
    public ScratchArena(ResourceBudget budget) => this.budget = budget ?? throw new ArgumentNullException(nameof(budget));
    public Memory<byte> Rent(int length, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        BufferLease lease = BufferLease.Rent(length, budget, cancellationToken: cancellationToken);
        try { leases.Add(lease); return lease.Memory; }
        catch { lease.Dispose(); throw; }
    }
    public Scope BeginScope()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        Scope scope = new(this, leases.Count);
        scopes.Add(scope);
        return scope;
    }
    private void EndScope(Scope scope)
    {
        if (disposed) return;
        if (scopes.Count == 0 || !ReferenceEquals(scopes[^1], scope))
            throw new EngineException(ResultCode.Misuse, "Scratch scopes must be disposed in reverse creation order.");
        ReleaseAfter(scope.Mark);
        scopes.RemoveAt(scopes.Count - 1);
    }
    private void ReleaseAfter(int mark)
    {
        for (int i = leases.Count - 1; i >= mark; i--) leases[i].Dispose();
        leases.RemoveRange(mark, leases.Count - mark);
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        ReleaseAfter(0);
        scopes.Clear();
    }
    public sealed class Scope : IDisposable
    {
        private ScratchArena? arena;
        internal Scope(ScratchArena arena, int mark) { this.arena = arena; Mark = mark; }
        internal int Mark { get; }
        public void Dispose()
        {
            if (arena == null) return;
            arena.EndScope(this);
            arena = null;
        }
    }
}
