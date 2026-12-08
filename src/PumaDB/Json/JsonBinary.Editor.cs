using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Json;

internal sealed partial class JsonBinary
{
    // jsonBlobEdit owns one mutable output for all path/value pairs. The parsed
    // input (including a cached parse or a caller's blob) remains immutable.
    internal struct Editor(JsonBinary document)
    {
        internal JsonBinary Document { get; private set; } = document;
        private byte[]? _buffer;
        private int _length = document.Data.Length;

        private void Replace(int at, int count, ReadOnlySpan<byte> value)
        {
            long size = (long)_length - count + value.Length;
            if (size > DatabaseConstants.MaximumAllocationSize) throw new EngineException(ResultCode.TooBig, "string or blob too big");
            int length = (int)size, tail = _length - at - count;
            if (_buffer is null || length > _buffer.Length)
            {
                int capacity = (int)Math.Min(DatabaseConstants.MaximumAllocationSize,
                    Math.Max(length, _buffer is null ? (long)length + 8 : _buffer.Length * 2L));
                var output = new byte[capacity];
                ReadOnlySpan<byte> source = _buffer is null ? Document.Data.Span : _buffer.AsSpan(0, _length);
                source[..at].CopyTo(output);
                source[(at + count)..].CopyTo(output.AsSpan(at + value.Length));
                WorkDiagnostics.Count(WorkCounter.JsonBufferCopiedBytes, at + tail);
                _buffer = output;
            }
            else if (count != value.Length)
            {
                _buffer.AsSpan(at + count, tail).CopyTo(_buffer.AsSpan(at + value.Length));
                WorkDiagnostics.Count(WorkCounter.JsonBufferCopiedBytes, tail);
            }
            value.CopyTo(_buffer.AsSpan(at));
            WorkDiagnostics.Count(WorkCounter.JsonBufferCopiedBytes, value.Length);
            _length = length;
        }

        internal void Edit(ReadOnlySpan<byte> path, JsonBinary? value, string mode)
        {
            if (path.IsEmpty || path[0] != '$') throw BadPath(System.Text.Encoding.UTF8.GetString(path));
            if (path.Length == 1)
            {
                if (mode is not ("set" or "replace")) return;
                Replace(0, _length, PadReplacement(_length, value!).Data.Span);
            }
            else
            {
                try {EditNode(0, path[1..], value, mode, 0, out _);}
                catch(EngineException error) when(error.Data.Contains("json-path"))
                {throw BadPath(System.Text.Encoding.UTF8.GetString(path));}
                catch(EngineException error) when(error.Data.Contains("json-array"))
                {
                    // json.c reports the original complete path, not the
                    // recursive suffix where the non-array target was found.
                    string text=System.Text.Encoding.UTF8.GetString(path).Replace("'","''",StringComparison.Ordinal);
                    throw new EngineException(ResultCode.Error,"not an array element: '"+text+"'");
                }
            }
            if (_buffer is not null) Document = new(_buffer.AsMemory(0, _length));
        }

        // Called only after the final edit. Transfer the private buffer to the
        // result instead of copying it again; no editor survives this call.
        internal SqlValue Finish(bool binary)
        {
            if (!binary || _buffer is null) return Document.Result(0, binary);
            ReadOnlyMemory<byte> result = Document.Data;
            // A late removal may leave a tiny result in a large scratch buffer.
            // Keep ordinary growth slack, but bound what retained values pin.
            if (_buffer.Length - _length > Math.Max(128, _length))
            {
                result = result.ToArray();
                WorkDiagnostics.Count(WorkCounter.JsonBufferCopiedBytes, _length);
            }
            return SqlValue.FromOwnedMemory(StorageClass.Blob, result);
        }

        private int EditNode(int at, ReadOnlySpan<byte> path, JsonBinary? value, string mode, int depth, out bool removed)
        {
            removed = false;
            if (depth >= 1000) throw TooDeep();
            var doc = Document;
            int header = doc.Header(at, out int size), end = at + header + size;
            byte type = doc.Type(at);
            if (path.IsEmpty)
            {
                if (mode == "insert") return 0;
                removed = mode == "remove";
                ReadOnlySpan<byte> replacement = removed ? [] : PadReplacement(end - at, value!).Data.Span;
                Replace(at, end - at, replacement);
                return replacement.Length - (end - at);
            }

            int consumed = 0, target = -1, label = -1, j = at + header;
            bool objectPath = path[0] == '.', raw = true;
            ReadOnlySpan<byte> key = default;
            if (objectPath)
            {
                key = Key(path, ref consumed, out raw);
                if (type != Object) return 0;
                // Decode an escaped path label once, not once per object member.
                if (!raw) { key = Unescape(key).Span; raw = true; }
                while (j < end)
                {
                    byte labelType = doc.Type(j);
                    if (labelType < Text || labelType > TextRaw) throw Malformed();
                    int labelStart = j + doc.Header(j, out int labelSize), v = labelStart + labelSize;
                    if (v >= end) throw Malformed();
                    if (LabelEquals(labelType, doc.Data.Span.Slice(labelStart, labelSize), key, raw)) { target = v; label = j; break; }
                    j = doc.End(v);
                }
            }
            else if (path[0] == '[')
            {
                if (type != Array) return 0;
                long index = doc.Index(at, path, out consumed);
                if (index < 0) return 0;
                while (j < end && index > 0) { j = doc.End(j); index--; }
                if (index > 0) return 0;
                if (j < end) target = j;
            }
            else throw BadPath(System.Text.Encoding.UTF8.GetString(path));
            if (j > end) throw Malformed();
            ReadOnlySpan<byte> tail = path[consumed..];
            if (mode == "array_insert" && tail.IsEmpty && objectPath) throw ArrayPathError();
            if (target < 0 && mode is "replace" or "remove") return 0;

            int delta;
            if (target >= 0)
            {
                if (mode == "array_insert" && tail.IsEmpty)
                { Replace(target, 0, value!.Data.Span); delta = value.Data.Length; }
                else
                {
                    delta = EditNode(target, tail, value, mode, depth + 1, out bool deleted);
                    if (deleted && label >= 0) { Replace(label, target - label, []); delta -= target - label; }
                }
            }
            else
            {
                if (mode == "array_insert" && objectPath && (tail.IsEmpty || tail[^1] != ']')) throw ArrayPathError();
                JsonBinary inserted;
                if (tail.IsEmpty) inserted = value!;
                else
                {
                    var child = new Editor(new(new byte[] { tail[0] == '.' ? Object : Array }));
                    child.EditNode(0, tail, value, mode, depth + 1, out _);
                    if (child._buffer is null) return 0;
                    inserted = new(child._buffer.AsMemory(0, child._length));
                }
                if (objectPath)
                {
                    // Preserve the path's escaped spelling in new labels, as json.c does.
                    key = Key(path, ref consumed, out raw);
                    var pair = new Builder(); pair.Node(raw ? TextRaw : Text5, key); pair.Add(inserted.Data.Span);
                    Replace(end, 0, pair.Memory.Span); delta = pair.Count;
                }
                else { Replace(end, 0, inserted.Data.Span); delta = inserted.Data.Length; }
            }
            if (delta == 0) return 0; // Preserve nonminimal native headers on equal-size replacements.
            return delta + ResizeHeader(at, header, type, checked(size + delta));
        }

        private static EngineException ArrayPathError()
        {
            var error=new EngineException(ResultCode.Error,"not an array");
            error.Data["json-array"]=true;
            return error;
        }

        private int ResizeHeader(int at, int header, byte type, int size)
        {
            // Keep localloc out of recursive traversal so the default runtime
            // can quick-JIT it; this helper confines the stack scratch.
            Span<byte> encoded = stackalloc byte[5];
            int newHeader = Builder.WriteHeader(encoded, type, size);
            Replace(at, header, encoded[..newHeader]);
            return newHeader - header;
        }
    }
}
