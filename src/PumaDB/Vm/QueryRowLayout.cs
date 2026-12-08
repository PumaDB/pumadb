using PumaDB.Values;

namespace PumaDB.Vm;

// Spill row ownership without losing the null-extension bit or source rowids.
internal sealed class QueryRowLayout(RowPart[] parts, int[]? widths = null)
{
    private readonly int _width = parts.Select((part, i) => (widths?[i] ?? part.Table.Columns.Count) + 1).Sum();
    internal SqlValue[] Pack(SqlRow row)
    {
        var values=new SqlValue[_width];int at=0;
        foreach(var part in row.Parts)
        {values[at++]=part.NullExtended?SqlValue.Null:SqlValue.FromInteger(part.RowId);part.Values.CopyTo(values,at);at+=part.Values.Length;}
        return values;
    }
    internal SqlRow Unpack(SqlValue[] values,SqlRow? outer)
    {
        var result=new RowPart[parts.Length];int at=0;
        for(int i=0;i<parts.Length;i++)
        {
            var part=parts[i];var rowid=values[at++];int width=widths?[i]??part.Table.Columns.Count;
            bool nullExtended=rowid.Type==StorageClass.Null;
            result[i]=new(part.Table,part.Alias,nullExtended?0:rowid.Integer,values[at..(at+width)]){NullExtended=nullExtended};at+=width;
        }
        return new(result,outer);
    }
}
