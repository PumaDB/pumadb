using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private void RegisterConversionFixture(string database)
    {
        var db = _databases[database];
        _callbacks[(database, "m19_conversion_content", 4)] = db.RegisterScalar("m19_conversion_content", 4, (context, args) =>
        {
            // Exercise the real column APIs and retain both owned copies
            // across every subsequent conversion and statement finalization.
            SqlValue original = args[0].OwnedCopy();
            byte[] expectedOriginal = original.Bytes.ToArray();
            var statement = db.Prepare("SELECT ?1").Statement!;
            string first, last;
            int count;
            using (statement)
            {
                statement.BindValue(1, args[0]);
                if (statement.Step() != ResultCode.Row) throw new InvalidDataException("Conversion input produced no row");
                first = Observe(args[1].GetText());
                count = args[2].GetText() switch
                {
                    "bytes" => statement.GetByteCount(0),
                    "bytes16" => statement.GetByteCount(0, NativeUtf16),
                    "noop" => -1,
                    _ => throw new InvalidDataException("Unreviewed middle conversion")
                };
                last = Observe(args[3].GetText());
                string Observe(string method) => Convert.ToHexString(method switch
                {
                    "text" => statement.GetTextUtf8(0),
                    "text16" => statement.GetText(0, NativeUtf16),
                    "blob" => statement.GetBlob(0),
                    _ => throw new InvalidDataException("Unreviewed value conversion")
                });
            }
            if (!original.Bytes.SequenceEqual(expectedOriginal) || original.Type != args[0].Type)
                throw new InvalidDataException("Owned value changed after conversion/finalization");
            context.SetResult(SqlValue.FromText(first + "/" + last + "/" + count));
        });
        Send(new {kind="result",code=0});
    }
}
