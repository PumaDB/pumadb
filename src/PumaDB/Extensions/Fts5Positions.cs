using PumaDB.Core;

namespace PumaDB.Extensions;

// fts5PoslistNext64: an encoded cache entry has one immutable representation.
// Each consumer keeps its own decoder on the stack, including nested queries.
internal ref struct Fts5Positions
{
    private ReadOnlySpan<byte> _bytes;
    private ReadOnlySpan<FtsPosition> _decoded;
    private readonly string? _detail;
    private readonly int _columns;
    private int _at, _column, _position;
    internal Fts5Positions(ReadOnlySpan<byte> bytes, string detail, int columns)
    { _bytes = bytes; _detail = detail; _columns = columns; }
    internal Fts5Positions(ReadOnlySpan<FtsPosition> decoded) { _decoded = decoded; }
    public Fts5Positions GetEnumerator() => this;
    public FtsPosition Current { get; private set; }
    public bool MoveNext()
    {
        if (_detail is null)
        {
            if (_at == _decoded.Length) return false;
            Current = _decoded[_at++]; return true;
        }
        if (_detail == "none")
        {
            if (_at != 0) return false;
            _at = 1; Current = new(0, 0); return true;
        }
        while (_at < _bytes.Length)
        {
            // fts5PoslistNext64 handles single-byte deltas inline. Cached
            // positions are usually these small deltas; reserve the general
            // varint reader for multibyte values.
            int n = _bytes[_at];
            if (n < 128) _at++;
            else n = FtsVarint.Int(_bytes, ref _at, true);
            if (_detail == "column")
            {
                if (n < 2 || n - 2 > int.MaxValue - _column) throw FtsVarint.Corrupt();
                _column += n - 2;
            }
            else if (n == 1)
            {
                int column = FtsVarint.Int(_bytes, ref _at, true);
                if (column <= _column || column >= _columns) throw FtsVarint.Corrupt();
                _column = column; _position = 0; continue;
            }
            else
            {
                if (n < 2 || n - 2 > int.MaxValue - _position) throw FtsVarint.Corrupt();
                _position += n - 2;
            }
            if (_column >= _columns) throw FtsVarint.Corrupt();
            Current = new(_column, _position); return true;
        }
        return false;
    }
    internal static void Validate(ReadOnlySpan<byte> bytes, string detail, int columns)
    {
        WorkDiagnostics.Count(WorkCounter.FtsValidatedPositionBytes, bytes.Length);
        if (detail == "none") return;
        if (bytes.Length == 1 && bytes[0] is >= 2 and < 128)
        { if (detail == "column" && bytes[0] - 2 >= columns) throw FtsVarint.Corrupt(); return; }
        ValidateLong(bytes, detail, columns);
    }
    private static void ValidateLong(ReadOnlySpan<byte> bytes, string detail, int columns)
    {
        // A run of one-byte deltas cannot introduce a column marker or an
        // invalid varint. Bound its worst-case sum before validating the run
        // in bulk; larger/mixed lists keep the complete checked decoder.
        if (detail == "full" && bytes.Length <= int.MaxValue / 125 &&
            bytes.IndexOfAnyExceptInRange((byte)2, (byte)127) < 0) return;
        var positions = new Fts5Positions(bytes, detail, columns);
        while (positions.MoveNext()) { }
    }
}
