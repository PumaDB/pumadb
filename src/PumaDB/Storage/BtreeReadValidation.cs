namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    // btreeInitPage does not traverse freeblocks or prove key order on reads.
    // Keep bounded cell/payload validation for our managed cursor helpers, but
    // leave free-space/order checks to mutation and integrity paths. Retain
    // our cell-overlap rejection for existing public storage cursor contracts.
    // Separate resident proofs prevent a read from bypassing a later write's
    // full layout validation. Both expire with the same content version.
    private PageReference ReadCursorPage(uint page, int usable)
    {
        uint pages = Pager.PageCount;
        if (_recentPage.PageNumber == page && _recentPage.HasBtreeReadLayout(pages, usable)) return _recentPage;
        PageReference hint = _residentPageHints[(int)(page & (ResidentHintCount - 1))];
        if (hint.PageNumber == page && hint.HasBtreeReadLayout(pages, usable)) return _recentPage = hint;
        PageReference reference = Pager.ReferencePage(page);
        if (reference.HasBtreeReadLayout(pages, usable)) return RememberResidentPage(reference);
        _ = ValidateNode(page, reference.Span, usable, readOnly: true);
        reference.RememberBtreeReadLayout(pages, usable);
        return RememberResidentPage(reference);
    }

    private ReadOnlySpan<byte> ReadCursorBytes(uint page, int usable, uint pages)
    {
        if (_recentPage.PageNumber == page && _recentPage.TryGetBtreeReadSpan(pages, usable, out var bytes)) return bytes;
        PageReference hint = _residentPageHints[(int)(page & (ResidentHintCount - 1))];
        if (hint.PageNumber == page && hint.TryGetBtreeReadSpan(pages, usable, out bytes))
        { _recentPage = hint; return bytes; }
        return ReadCursorPage(page, usable).Span;
    }
}
