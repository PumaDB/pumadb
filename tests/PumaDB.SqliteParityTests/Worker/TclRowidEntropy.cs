using System.Buffers.Binary;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.SqliteParity;

// Rowid collisions and FTS prefix equivalence select this VFS. Repeatable entropy
// stream replaces the private native PRNG controls, not any insert or seek.
internal sealed class TclRowidEntropy(IVfs inner) : IVfs
{
    private ulong _state = 0x764136209bc15725UL, _saved;
    private bool _active, _hasSaved;

    internal void Save() { _saved = _state; _active = _hasSaved = true; }
    internal void Restore()
    {
        if (!_hasSaved) throw new InvalidDataException("Rowid entropy state was not saved");
        _state = _saved;
    }

    public IVfsFile Open(string path, bool readOnly = false, bool create = true) => inner.Open(path, readOnly, create);
    public bool Exists(string path) => inner.Exists(path);
    public void Delete(string path) => inner.Delete(path);
    public void SyncDirectory(string path) => inner.SyncDirectory(path);
    public DateTimeOffset UtcNow => inner.UtcNow;
    public VfsCapabilities Capabilities => inner.Capabilities;
    public void FillRandom(Span<byte> destination)
    {
        if (!_active) { inner.FillRandom(destination); return; }
        Span<byte> bytes = stackalloc byte[8];
        while (!destination.IsEmpty)
        {
            // SplitMix64 supplies an independent deterministic fixture stream.
            // The engine still applies its own rowid mask and collision limit.
            ulong value = unchecked(_state += 0x9e3779b97f4a7c15UL);
            value = unchecked((value ^ (value >> 30)) * 0xbf58476d1ce4e5b9UL);
            value = unchecked((value ^ (value >> 27)) * 0x94d049bb133111ebUL);
            BinaryPrimitives.WriteUInt64LittleEndian(bytes, value ^ (value >> 31));
            int count = Math.Min(bytes.Length, destination.Length);
            bytes[..count].CopyTo(destination);
            destination = destination[count..];
        }
    }
}
