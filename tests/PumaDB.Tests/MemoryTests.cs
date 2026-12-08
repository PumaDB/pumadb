using System.Buffers;
using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Memory;

namespace PumaDB.Tests;

[TestFixture]
public sealed class MemoryTests
{
    [Test]
    public void BudgetUsesPoolCapacityAndReturnsExactlyOnce()
    {
        ResourceBudget budget = new(64);
        CountingPool pool = new(64);
        BufferLease lease = BufferLease.Rent(3, budget, pool: pool);
        Assert.That(budget.UsedBytes, Is.EqualTo(64));
        Assert.That(lease.Memory.Length, Is.EqualTo(3));
        Assert.That(lease.Span.ToArray(), Is.EqualTo(new byte[3]));
        lease.Span.Fill(45);
        lease.Dispose(); lease.Dispose();
        Assert.That(pool.Returns, Is.EqualTo(1));
        Assert.That(budget.UsedBytes, Is.Zero);
        Assert.That(budget.PeakBytes, Is.EqualTo(64));
        Assert.Throws<ObjectDisposedException>(() => _ = lease.Memory);
    }

    [Test]
    public void FailedAndInterruptedAllocationsReleaseBothBufferAndBudget()
    {
        ResourceBudget budget = new(8);
        CountingPool pool = new(64);
        EngineException? failure = Assert.Throws<EngineException>(() => BufferLease.Rent(1, budget, pool: pool));
        Assert.That(failure!.Code, Is.EqualTo(ResultCode.NoMemory));
        Assert.That(pool.Returns, Is.EqualTo(1));
        Assert.That(budget.UsedBytes, Is.Zero);
        Assert.Throws<OutOfMemoryException>(() => BufferLease.Rent(4, budget, pool: new CountingPool(4) { Fail = true }));
        Assert.That(budget.UsedBytes, Is.Zero);
        using CancellationTokenSource cancellation = new();
        CountingPool interrupting = new(8) { AfterRent = cancellation.Cancel };
        Assert.Throws<OperationCanceledException>(() => BufferLease.Rent(4, budget, cancellationToken: cancellation.Token, pool: interrupting));
        Assert.That(interrupting.Returns, Is.EqualTo(1));
        Assert.That(budget.UsedBytes, Is.Zero);
    }

    [Test]
    public void ScratchScopesUnwindFailuresAndEnforceNesting()
    {
        ResourceBudget budget = new(128);
        using ScratchArena arena = new(budget);
        arena.Rent(16);
        var outer = arena.BeginScope();
        arena.Rent(32);
        var inner = arena.BeginScope();
        arena.Rent(64);
        Assert.Throws<EngineException>(outer.Dispose);
        inner.Dispose();
        Assert.That(budget.UsedBytes, Is.EqualTo(48));
        outer.Dispose();
        Assert.That(budget.UsedBytes, Is.EqualTo(16));
        try
        {
            using var scope = arena.BeginScope();
            arena.Rent(64);
            throw new OperationCanceledException();
        }
        catch (OperationCanceledException) { }
        Assert.That(budget.UsedBytes, Is.EqualTo(16));
        arena.Dispose();
        Assert.That(budget.UsedBytes, Is.Zero);
        Assert.Throws<ObjectDisposedException>(() => arena.Rent(1));
    }

    [Test]
    public void PagePinReleaseIsExactlyOnceEvenWhenCallbackThrows()
    {
        int releases = 0;
        PageLease page = new(1, new byte[512], () => { releases++; throw new IOException("simulated cache close"); });
        Assert.Throws<IOException>(page.Dispose);
        page.Dispose();
        Assert.That(releases, Is.EqualTo(1));
        Assert.Throws<ObjectDisposedException>(() => _ = page.Memory);
    }

    [Test]
    public void ConcurrentBudgetReservationsStayBounded()
    {
        ResourceBudget budget = new(1024);
        Parallel.For(0, 1000, i =>
        {
            try { using var lease = BufferLease.Rent(64, budget); lease.Span[0] = (byte)i; }
            catch (EngineException ex) when (ex.Code == ResultCode.NoMemory) { }
        });
        Assert.That(budget.UsedBytes, Is.Zero);
        Assert.That(budget.PeakBytes, Is.LessThanOrEqualTo(1024));
    }

    [Test]
    public void FailedRentReleasesReservationEvenWhenPoolReturnThrows()
    {
        ResourceBudget budget = new(8);
        CountingPool pool = new(64) { FailReturn = true };
        Assert.Throws<IOException>(() => BufferLease.Rent(1, budget, pool: pool));
        Assert.That(pool.Returns, Is.EqualTo(1));
        Assert.That(budget.UsedBytes, Is.Zero);
        using BufferLease successful = BufferLease.Rent(8, budget, pool: new CountingPool(8));
        Assert.That(budget.UsedBytes, Is.EqualTo(8), "The failed rent must not consume future capacity.");
    }

    [Test]
    public void ExactCapacityAndEmptyRentsMaintainBudgetAccounting()
    {
        ResourceBudget budget = new(16);
        using (BufferLease lease = BufferLease.Rent(16, budget, pool: new CountingPool(16)))
        {
            Assert.That(lease.Capacity, Is.EqualTo(16));
            Assert.That(budget.UsedBytes, Is.EqualTo(16));
            Assert.That(budget.PeakBytes, Is.EqualTo(16));
        }
        using (BufferLease empty = BufferLease.Rent(0, budget, pool: new CountingPool(0)))
        {
            Assert.That(empty.Memory.IsEmpty, Is.True);
            Assert.That(budget.UsedBytes, Is.Zero);
            Assert.That(budget.PeakBytes, Is.EqualTo(16));
        }
        Assert.That(budget.UsedBytes, Is.Zero);
    }

    private sealed class CountingPool(int capacity) : ArrayPool<byte>
    {
        public int Returns { get; private set; }
        public bool Fail { get; init; }
        public bool FailReturn { get; init; }
        public Action? AfterRent { get; init; }
        public override byte[] Rent(int minimumLength)
        {
            if (Fail) throw new OutOfMemoryException();
            AfterRent?.Invoke();
            return Enumerable.Repeat((byte)77, Math.Max(capacity, minimumLength)).ToArray();
        }
        public override void Return(byte[] array, bool clearArray = false)
        {
            Returns++;
            if (FailReturn) throw new IOException("simulated pool return failure");
            if (clearArray) Array.Clear(array);
        }
    }
}
