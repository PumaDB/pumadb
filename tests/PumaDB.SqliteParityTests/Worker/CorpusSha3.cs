using System.Buffers.Binary;
using System.Numerics;

namespace PumaDB.SqliteParity;

// Test-only SHA3-224 for the public shell .selftest goldens. .NET exposes
// SHA3-256/384/512, but the original fixtures use 224. The row framing is
// implemented separately, following ext/misc/shathree.c (not its endian typo).
internal sealed class CorpusSha3
{
    private readonly ulong[] state = new ulong[25];
    private int position;
    public void Append(ReadOnlySpan<byte> bytes)
    {
        foreach (byte value in bytes)
        {
            state[position / 8] ^= (ulong)value << (8 * (position % 8));
            if (++position == 144) { Permute(); position = 0; }
        }
    }

    public string Finish()
    {
        state[position / 8] ^= 6UL << (8 * (position % 8));
        state[17] ^= 0x8000000000000000UL;
        Permute();
        Span<byte> result = stackalloc byte[32];
        for (int i = 0; i < 4; i++) BinaryPrimitives.WriteUInt64LittleEndian(result[(i * 8)..], state[i]);
        return Convert.ToHexString(result[..28]);
    }

    private void Permute()
    {
        ReadOnlySpan<ulong> constants = [1, 0x8082, 0x800000000000808a, 0x8000000080008000,
            0x808b, 0x80000001, 0x8000000080008081, 0x8000000000008009, 0x8a, 0x88,
            0x80008009, 0x8000000a, 0x8000808b, 0x800000000000008b, 0x8000000000008089,
            0x8000000000008003, 0x8000000000008002, 0x8000000000000080, 0x800a,
            0x800000008000000a, 0x8000000080008081, 0x8000000000008080, 0x80000001,
            0x8000000080008008];
        ReadOnlySpan<int> rotations = [0, 1, 62, 28, 27, 36, 44, 6, 55, 20,
            3, 10, 43, 25, 39, 41, 45, 15, 21, 8, 18, 2, 61, 56, 14];
        Span<ulong> columns = stackalloc ulong[5], temporary = stackalloc ulong[25];
        foreach (ulong constant in constants)
        {
            for (int x = 0; x < 5; x++) columns[x] = state[x] ^ state[x + 5] ^ state[x + 10] ^ state[x + 15] ^ state[x + 20];
            for (int x = 0; x < 5; x++)
            for (int y = 0; y < 5; y++)
                state[x + 5 * y] ^= columns[(x + 4) % 5] ^ BitOperations.RotateLeft(columns[(x + 1) % 5], 1);
            for (int x = 0; x < 5; x++)
            for (int y = 0; y < 5; y++)
                temporary[y + 5 * ((2 * x + 3 * y) % 5)] = BitOperations.RotateLeft(state[x + 5 * y], rotations[x + 5 * y]);
            for (int x = 0; x < 5; x++)
            for (int y = 0; y < 5; y++)
                state[x + 5 * y] = temporary[x + 5 * y] ^ (~temporary[(x + 1) % 5 + 5 * y] & temporary[(x + 2) % 5 + 5 * y]);
            state[0] ^= constant;
        }
    }
}
