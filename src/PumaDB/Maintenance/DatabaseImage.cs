using System.Buffers.Binary;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Maintenance;

/// <summary>Owned database images assembled from a consistent pager snapshot, including committed WAL pages.</summary>
public static class DatabaseImage
{
    public static byte[] Serialize(PagePager source, int maximumBytes = DatabaseConstants.MaximumAllocationSize)
    {
        bool ownRead = source.AutoCommit && source.TransactionState == PagerTransactionState.None;
        try
        {
            int pageSize = source.PageSize;
            uint pages = source.PageCount; long length = (long)pages * pageSize;
            if (length > maximumBytes || length > DatabaseConstants.MaximumAllocationSize) throw new EngineException(ResultCode.TooBig, "Serialized image exceeds its size limit.");
            // Every page is copied before the array can escape, including unused
            // bytes within each page. Avoid a redundant zeroing pass for large images.
            byte[] image = GC.AllocateUninitializedArray<byte>((int)length);
            for (uint page = 1; page <= pages; page++)
            { using var lease = source.ReadPage(page); lease.Span.CopyTo(image.AsSpan(checked((int)(page - 1) * pageSize), pageSize)); }
            // A private, possibly uncommitted image can have an older page count in its header.
            BinaryPrimitives.WriteUInt32BigEndian(image.AsSpan(28), pages);
            return image;
        }
        finally { if (ownRead) source.Rollback(); }
    }

    /// <summary>Copies input ownership into a private memory pager. No file or WAL is borrowed from the caller.</summary>
    public static PagePager Deserialize(ReadOnlySpan<byte> image, bool readOnly = false, int maximumBytes = 64 * 1024 * 1024)
        => Deserialize(image, new PagerOptions(), readOnly, maximumBytes);

    internal static PagePager Deserialize(ReadOnlySpan<byte> image, PagerOptions options, bool readOnly, int maximumBytes)
    {
        options.Validate();
        if (image.Length > maximumBytes) throw new EngineException(ResultCode.TooBig, "Database image exceeds the configured memory limit.");
        if (image.Length < 512 || !image[..16].SequenceEqual(DatabaseConstants.Magic)) throw new EngineException(ResultCode.NotADatabase, "Invalid serialized database image.");
        int pageSize = BinaryPrimitives.ReadUInt16BigEndian(image[16..]); if (pageSize == 1) pageSize = 65536;
        if (!DatabaseConstants.IsPageSize(pageSize) || image.Length % pageSize != 0) throw new EngineException(ResultCode.NotADatabase, "Invalid serialized image page size or length.");
        uint pages = BinaryPrimitives.ReadUInt32BigEndian(image[28..]);
        if (pages != 0 && pages > image.Length / pageSize) throw new EngineException(ResultCode.Corrupt, "Serialized image is missing database pages.");
        if (image[18] is not (1 or 2) || image[19] is not (1 or 2)) throw new EngineException(ResultCode.NotADatabase, "Unsupported serialized image format.");
        var vfs = MemoryVfs.CreateEphemeral(maximumBytes); const string path = "/deserialized.db";
        using (IVfsFile file = vfs.Open(path))
        {
            file.Write(0, image);
            // This is a complete independent image, never a main file missing its external WAL.
            // Its private pager uses WAL internally even when the input was a clean rollback image.
            Span<byte> walMode = stackalloc byte[2] { 2, 2 }; file.Write(18, walMode); file.Sync();
        }
        try{return PagePager.OpenPrivateImage(path, options with { PageSize = pageSize, ReadOnly = readOnly || options.ReadOnly, CheckpointOnClose = false }, vfs);}
        catch{vfs.ReleasePrivateStorage();throw;}
    }
}

/// <summary>Incremental page backup. The source snapshot is held until completion; destination changes publish atomically.</summary>
public sealed class OnlineBackup : IDisposable
{
    private readonly PagePager source;
    private readonly PagePager destination;
    private readonly PagePager? staging;
    private readonly bool ownSourceRead;
    private uint nextPage = 1;
    private readonly uint destinationSchemaCookie;
    private bool finished;
    private bool disposed;
    public uint PageCount { get; }
    public uint RemainingPages => finished ? 0 : PageCount - nextPage + 1;
    public bool Complete => finished;

    public OnlineBackup(PagePager source, PagePager destination)
    {
        if (ReferenceEquals(source, destination))
            throw new EngineException(ResultCode.Error, "Source and destination must be different databases.");
        if (destination.TransactionState != PagerTransactionState.None || !destination.AutoCommit)
            throw new EngineException(ResultCode.Error, "Destination database is in use.");
        if (source.TransactionState == PagerTransactionState.Write) throw new EngineException(ResultCode.Busy, "Source database has an active write transaction.");
        this.source = source; this.destination = destination;
        ownSourceRead = source.TransactionState == PagerTransactionState.None && source.AutoCommit;
        try
        {
            PageCount = source.PageCount; destination.Begin(TransactionMode.Immediate);
            using var header=destination.ReadPage(1);
            destinationSchemaCookie=BinaryPrimitives.ReadUInt32BigEndian(header.Span[40..]);
            if(source.PageSize!=destination.PageSize)
            {
                // WAL page size cannot change in place. Stage an incremental
                // source snapshot, then repack into the destination's geometry
                // under its existing atomic WAL transaction.
                staging=PagePager.CreateTemporary(source.Options with {PageSize=source.PageSize,ReadOnly=false,Immutable=false,Create=true,CheckpointOnClose=false},destination.Vfs);
                staging.Begin(TransactionMode.Immediate);
            }
        }
        catch { try{staging?.Dispose();destination.Rollback();}finally{ReleaseSourceRead();} throw; }
    }

    public ResultCode Step(int pages = -1)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (finished) return ResultCode.Done;
        if (pages == 0) return ResultCode.Ok;
        long stop = pages < 0 ? PageCount + 1L : Math.Min(PageCount + 1L, (long)nextPage + pages);
        try
        {
            while (nextPage < stop)
            {
                // The locking page is a hole in the database image, not a
                // readable B-tree page. backup.c still counts it in the step
                // budget and remaining-page position.
                if (nextPage == source.ReservedPage) { nextPage++; continue; }
                using var lease = source.ReadPage(nextPage); (staging??destination).WritePage(nextPage, lease.Span); nextPage++;
                WorkDiagnostics.Count(WorkCounter.BackupCopiedPages);
            }
            if (nextPage <= PageCount) return ResultCode.Ok;
            if(staging is not null)new BtreeDatabase(staging).CopyTo(new(destination));
            else if (destination.PageCount > PageCount) destination.TruncateImage(PageCount);
            // backup.c advances the destination's old schema cookie, regardless
            // of the source cookie, so existing connections reload their schema.
            using(var header=destination.ReadPage(1))
            {
                byte[] bytes=header.Span.ToArray();
                BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(40),unchecked(destinationSchemaCookie+1));
                destination.WritePage(1,bytes);
            }
            destination.Commit(); finished = true;
            staging?.Dispose();
            ReleaseSourceRead();
            return ResultCode.Done;
        }
        catch
        {
            try { destination.Rollback(); } finally { staging?.Dispose();ReleaseSourceRead(); disposed = true; }
            throw;
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (!finished) try { destination.Rollback(); } finally { staging?.Dispose();ReleaseSourceRead(); }
    }
    private void ReleaseSourceRead()
    {
        if (ownSourceRead && source.AutoCommit && source.TransactionState != PagerTransactionState.Write) source.Rollback();
    }
}
