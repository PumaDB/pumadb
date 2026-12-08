using System.Runtime.CompilerServices;

namespace PumaDB.Storage;

// Constrained ref-struct calls specialize the same publication/undo path for
// one payload range or three structural ranges. No boxing, retained spans or
// empty-range copies are needed for btreeOverwriteContent-style writes.
internal interface IPagePatch
{
    void Validate(int pageSize);
    void Apply(scoped Span<byte> page);
}

internal readonly ref struct SinglePagePatch(int offset, ReadOnlySpan<byte> data) : IPagePatch
{
    private readonly ReadOnlySpan<byte> _data = data;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Validate(int pageSize)
    {
        if (offset < 0 || offset > pageSize - _data.Length)
            throw new ArgumentOutOfRangeException(nameof(offset));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Apply(scoped Span<byte> page) => _data.CopyTo(page[offset..]);
}

internal readonly ref struct ThreePagePatches(int firstOffset, ReadOnlySpan<byte> first,
    int secondOffset, ReadOnlySpan<byte> second, int thirdOffset, ReadOnlySpan<byte> third) : IPagePatch
{
    private readonly ReadOnlySpan<byte> _first = first, _second = second, _third = third;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Validate(int pageSize)
    {
        if (firstOffset < 0 || firstOffset > pageSize - _first.Length ||
            secondOffset < 0 || secondOffset > pageSize - _second.Length ||
            thirdOffset < 0 || thirdOffset > pageSize - _third.Length)
            throw new ArgumentOutOfRangeException(nameof(firstOffset));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Apply(scoped Span<byte> page)
    {
        _first.CopyTo(page[firstOffset..]);
        _second.CopyTo(page[secondOffset..]);
        _third.CopyTo(page[thirdOffset..]);
    }
}
