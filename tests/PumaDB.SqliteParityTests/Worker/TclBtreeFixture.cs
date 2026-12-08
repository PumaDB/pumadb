using System.Text.Json;
using PumaDB.Storage;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private readonly Dictionary<string, PagePager> _btrees = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Tree, BtreeCursor Cursor)> _btreeCursors = new(StringComparer.Ordinal);
    private int _nextBtreeHandle;

    // test3.c's read cursor helper inspects actual record payloads, including
    // overflow pages. Its enclosing transaction reserves a writer even though
    // types.test makes no raw mutations; disposal rolls that transaction back.
    private void BtreeFixture(JsonElement request, string operation)
    {
        string handle = request.GetProperty("db").GetString()!;
        object value = "";
        switch (operation)
        {
            case "btree-open":
                string path = Path.GetFullPath(request.GetProperty("path").GetString()!, _root);
                if (!path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    throw new InvalidDataException("B-tree path escapes the owned fixture");
                int cache = request.GetProperty("cache").GetInt32();
                if (cache != 10) throw new InvalidDataException("Unreviewed B-tree cache setting");
                handle = "btree" + ++_nextBtreeHandle;
                _btrees.Add(handle, PagePager.Open(path, new() { CachePages = cache, Create = false, Durability = Durability.Normal }, CampaignVfs()));
                value = handle;
                break;
            case "btree-begin":
                _btrees[handle].BeginWrite();
                break;
            case "btree-cursor":
                var tree = new BtreeDatabase(_btrees[handle]);
                string cursor = "cursor" + ++_nextBtreeHandle;
                _btreeCursors.Add(cursor, (handle, tree.OpenTableCursor(request.GetProperty("root").GetUInt32())));
                value = cursor;
                break;
            case "btree-first": value = _btreeCursors[handle].Cursor.First() ? 0 : 1; break;
            case "btree-next": value = _btreeCursors[handle].Cursor.MoveNext() ? 0 : 1; break;
            case "btree-payload":
                value = (_btreeCursors[handle].Cursor.Current ?? throw new InvalidDataException("B-tree cursor has no row")).Record.Length;
                break;
            case "btree-close-cursor":
                if (!_btreeCursors.Remove(handle)) throw new InvalidDataException("Unknown B-tree cursor");
                break;
            case "btree-close":
                foreach (string owned in _btreeCursors.Where(p => p.Value.Tree == handle).Select(p => p.Key).ToArray())
                    _btreeCursors.Remove(owned);
                if (!_btrees.Remove(handle, out var pager)) throw new InvalidDataException("Unknown B-tree handle");
                pager.Dispose();
                break;
            default: throw new InvalidDataException("Unmapped B-tree operation");
        }
        Send(new { kind = "result", code = 0, value });
    }
}
