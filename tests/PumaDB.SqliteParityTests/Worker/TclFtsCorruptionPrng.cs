using System.Numerics;
using PumaDB.Api;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private FtsCorruptionPrng? _ftsCorruptionPrng;

    private void ResetFtsCorruptionPrng(string name)
    {
        _ftsCorruptionPrng = new();
        InstallFtsCorruptionPrng(_databases[name]);
        Send(new { kind = "result", code = 0 });
    }

    private void InstallFtsCorruptionPrng(Database database)
    {
        if (_ftsCorruptionPrng is null) return;
        database.RegisterScalar("randomblob", 1, (context, args) =>
        {
            long length = Math.Max(1, args[0].ToInteger());
            if (length > 65536) throw new InvalidDataException("Unreviewed corruption random input size");
            byte[] bytes = new byte[(int)length];
            _ftsCorruptionPrng.Fill(bytes);
            context.SetResult(SqlValue.FromBlob(bytes));
        });
    }

    // random.c and SQLITE_TEST's zero-filled VFS seed. This is fixture input
    // generation only; database I/O and production random() keep their VFS.
    private sealed class FtsCorruptionPrng
    {
        private readonly uint[] _state = [0x61707865, 0x3320646e, 0x79622d32, 0x6b206574,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        private readonly byte[] _output = new byte[64];
        private int _remaining;

        internal void Fill(Span<byte> bytes)
        {
            Span<uint> x = stackalloc uint[16];
            while (!bytes.IsEmpty)
            {
                if (_remaining == 0)
                {
                    _state[12]++;
                    _state.CopyTo(x);
                    for (int i = 0; i < 10; i++)
                    {
                        Quarter(x, 0, 4, 8, 12); Quarter(x, 1, 5, 9, 13);
                        Quarter(x, 2, 6, 10, 14); Quarter(x, 3, 7, 11, 15);
                        Quarter(x, 0, 5, 10, 15); Quarter(x, 1, 6, 11, 12);
                        Quarter(x, 2, 7, 8, 13); Quarter(x, 3, 4, 9, 14);
                    }
                    for (int i = 0; i < 16; i++)
                        BitConverter.TryWriteBytes(_output.AsSpan(i * 4), unchecked(x[i] + _state[i]));
                    _remaining = 64;
                }
                int take = Math.Min(bytes.Length, _remaining);
                // SQLite consumes a short final request from the end of the
                // remaining block, retaining its prefix for the next call.
                _output.AsSpan(_remaining - take, take).CopyTo(bytes);
                _remaining -= take;
                bytes = bytes[take..];
            }
        }

        private static void Quarter(Span<uint> x, int a, int b, int c, int d)
        {
            unchecked
            {
                x[a] += x[b]; x[d] = BitOperations.RotateLeft(x[d] ^ x[a], 16);
                x[c] += x[d]; x[b] = BitOperations.RotateLeft(x[b] ^ x[c], 12);
                x[a] += x[b]; x[d] = BitOperations.RotateLeft(x[d] ^ x[a], 8);
                x[c] += x[d]; x[b] = BitOperations.RotateLeft(x[b] ^ x[c], 7);
            }
        }
    }
}
