using System.Buffers.Binary;

namespace PumaDB.Values;

/// <summary>Declared type-name affinity rules from build.c sqlite3AffinityType.</summary>
public static class SqliteAffinity
{
    public static Affinity FromDeclaration(ReadOnlySpan<byte> typeName)
    {
        if (typeName.Length < 4)
        {
            if (typeName.IsEmpty) return Affinity.Blob;
            return typeName.Length == 3 && (typeName[0] | 0x20) == 'i' &&
                (typeName[1] | 0x20) == 'n' && (typeName[2] | 0x20) == 't' ? Affinity.Integer : Affinity.Numeric;
        }
        // No four-byte marker can match until the first word is complete.
        // Admit those bytes together while retaining both possible INT windows.
        uint folded = BinaryPrimitives.ReadUInt32BigEndian(typeName) | 0x20202020U;
        if ((folded >> 8) == 0x00696e74) return Affinity.Integer;
        Affinity affinity = Affinity.Numeric;
        for (int i = 4;; i++)
        {
            // Every sought byte is an ASCII letter: setting the case bit cannot
            // make punctuation/non-ASCII bytes match any of these words.
            if ((folded & 0x00ffffff) == 0x00696e74) return Affinity.Integer; // INT
            if (folded is 0x63686172 or 0x636c6f62 or 0x74657874) // CHAR/CLOB/TEXT
            {
                // build.c gives TEXT precedence over every remaining match
                // except INT. None of these words ends in I or IN, so only
                // the unconsumed suffix can contain an overriding integer tag.
                return ContainsInteger(typeName[i..]) ? Affinity.Integer : Affinity.Text;
            }
            else if (folded == 0x626c6f62) affinity = Affinity.Blob; // BLOB
            else if (affinity == Affinity.Numeric && folded is 0x7265616c or 0x666c6f61 or 0x646f7562) affinity = Affinity.Real; // REAL/FLOA/DOUB
            if (i == typeName.Length) return affinity;
            folded = (folded << 8) | (uint)(typeName[i] | 0x20);
        }
    }

    private static bool ContainsInteger(ReadOnlySpan<byte> suffix)
    {
        while (suffix.Length >= 3)
        {
            int start = suffix[..^2].IndexOfAny((byte)'i', (byte)'I');
            if (start < 0) return false;
            if ((suffix[start + 1] | 0x20) == 'n' && (suffix[start + 2] | 0x20) == 't') return true;
            suffix = suffix[(start + 1)..];
        }
        return false;
    }
}
