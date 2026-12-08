using PumaDB.Values;
using PumaDB.Core;

namespace PumaDB.Vm;

// SELECT DISTINCT/compound sets compare storage classes without applying affinity.
// INTEGER/REAL equality and text collation must agree with the hash partition.
internal sealed class QueryKeyComparer(BuiltinCollation[] collations,TextEncoding encoding=TextEncoding.Utf8) : IEqualityComparer<SqlValue[]>, IComparer<SqlValue[]>
{
    private readonly BoundKeyComparison? _custom=BoundKeyComparison.TryCreate(collations,encoding);
    internal bool HasCustom=>_custom is not null;
    public bool Equals(SqlValue[]? a, SqlValue[]? b)
    {
        WorkDiagnostics.Count(WorkCounter.KeyComparisons);
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null || a.Length != b.Length) return false;
        if(_custom is not null)return Compare(a,b)==0;
        for (int i = 0; i < a.Length; i++) if (SqlValue.Compare(a[i], b[i], i < collations.Length ? collations[i] : BuiltinCollation.Binary,encoding) != 0) return false;
        return true;
    }
    public int Compare(SqlValue[]? a,SqlValue[]? b)
    {
        WorkDiagnostics.Count(WorkCounter.KeyComparisons);
        if(ReferenceEquals(a,b))return 0;
        if(a is null)return -1;if(b is null)return 1;
        for(int i=0;i<Math.Min(a.Length,b.Length);i++)
        {
            int c=_custom is not null?_custom.Compare(i,a[i],b[i]):SqlValue.Compare(a[i],b[i],i<collations.Length?collations[i]:BuiltinCollation.Binary,encoding);
            if(c!=0)return c;
        }
        return a.Length.CompareTo(b.Length);
    }
    public int GetHashCode(SqlValue[] values)
    {
        HashCode hash = new();
        for (int i = 0; i < values.Length; i++)
        {
            SqlValue value = values[i];
            if (value.Type is StorageClass.Integer or StorageClass.Real) { hash.Add(value.ToReal()); continue; }
            hash.Add(value.Type);
            if (value.Type == StorageClass.Null) continue;
            ReadOnlySpan<byte> bytes = value.Type == StorageClass.Text ? value.Reencode(TextEncoding.Utf8).Bytes : value.Bytes;
            BuiltinCollation collation = value.Type == StorageClass.Text && i < collations.Length ? collations[i] : BuiltinCollation.Binary;
            // An arbitrary callback supplies equality, not a compatible hash.
            // Keep all its text keys in one hash partition, including spill.
            if ((int)collation >= 3) continue;
            if (collation == BuiltinCollation.RTrim) while (!bytes.IsEmpty && bytes[^1] == 32) bytes = bytes[..^1];
            // SQLite NOCASE stops comparing at embedded NUL, after checking lengths.
            if (collation == BuiltinCollation.NoCase)
            {
                hash.Add(bytes.Length);
                foreach (byte b in bytes) { if (b == 0) break; hash.Add(b is >= 65 and <= 90 ? (byte)(b + 32) : b); }
            }
            else foreach (byte b in bytes) hash.Add(b);
        }
        return hash.ToHashCode();
    }
}
