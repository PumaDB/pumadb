using System.Buffers;
using System.Runtime.CompilerServices;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    private static bool IndexLeafWouldUnderfill(ReadOnlySpan<byte> bytes, int h, int count,
        int content, int removedSize, int usable)
    {
        // Each remaining local cell uses at least four bytes plus its pointer.
        if ((count - 1) * 18 >= usable) return false;
        int free = content - h - 8 - count * 2 + bytes[h + 7] + removedSize + 2;
        for (int block = U16(bytes, h + 1); block != 0; block = U16(bytes, block)) free += U16(bytes, block + 2);
        return free * 3 > usable * 2;
    }

    // balance_nonroot selects up to three adjacent siblings, packs left first,
    // then moves boundaries left to balance the final pages. This bounded path
    // deletes either an interior divider or a cell in its direct leaf children.
    // Overflow, auto-vacuum and a parent needing a split/collapse retain fallback.
    [SkipLocalsInit]
    private bool TryBalanceThreeIndexLeaves(uint parentPage, int selectedChild, uint selectedPage,
        int usable, ulong maximumPayload, int removedLeafSlot = -1)
    {
        if (AutoVacuum) return false;
        int pageSize = Pager.PageSize;
        byte[] workspaceArray = ArrayPool<byte>.Shared.Rent(8 * pageSize);
        int[]? rentedCells = null;
        try
        {
            Span<byte> workspace = workspaceArray.AsSpan(0, 8 * pageSize);
            Span<byte> parent = workspace[..pageSize];
            ReadValidatedBytes(parentPage, usable, true, maximumPayload).CopyTo(parent);
            int h = parentPage == 1 ? 100 : 0, count = U16(parent, h + 3), pointers = h + 12;
            if (parent[h] != 2 || (uint)selectedChild > (uint)count ||
                removedLeafSlot < 0 && selectedChild == count ||
                (selectedChild == count ? U32(parent, h + 8) : U32(parent, U16(parent, pointers + selectedChild * 2))) != selectedPage)
                throw Corrupt("Invalid index sibling parent.");
            if (count < 2) return false;
            int first = Math.Clamp(selectedChild - 1, 0, count - 2);
            Span<uint> pages = stackalloc uint[3];
            Span<int> counts = stackalloc int[3];
            int totalCells = 1; // Two dividers plus leaf cells, excluding one deleted key.
            for (int i = 0; i < 3; i++)
            {
                int child = first + i;
                uint page = child < count ? U32(parent, U16(parent, pointers + child * 2)) : U32(parent, h + 8);
                if (page == 1 || page == parentPage || pages[..i].Contains(page)) throw Corrupt("Cyclic index siblings.");
                CheckPage(page); pages[i] = page;
                Span<byte> source = workspace.Slice((i + 1) * pageSize, pageSize);
                ReadValidatedBytes(page, usable, true, maximumPayload).CopyTo(source);
                if (source[0] != 10) return false;
                counts[i] = U16(source, 3);
                if (counts[i] == 0) throw Corrupt("Invalid empty index sibling.");
                totalCells += counts[i];
            }
            // Each descriptor owns an offset, padded leaf size and unpadded body
            // size into copied source pages. No borrow survives these reads.
            Span<int> cells = totalCells <= 512 ? stackalloc int[totalCells * 3] :
                (rentedCells = ArrayPool<int>.Shared.Rent(totalCells * 3)).AsSpan(0, totalCells * 3);
            int n = 0, maxLocal = (usable - 12) * 64 / 255 - 23;
            int parentContent = U16(parent, h + 5); if (parentContent == 0) parentContent = 65536;
            for (int i = 0; i < 3; i++)
            {
                int baseOffset = (i + 1) * pageSize;
                ReadOnlySpan<byte> source = workspace.Slice(baseOffset, pageSize);
                int content = U16(source, 5); if (content == 0) content = 65536;
                for (int j = 0; j < counts[i]; j++)
                {
                    if (pages[i] == selectedPage && j == removedLeafSlot) continue;
                    int at = U16(source, 8 + j * 2);
                    if (!TryLocalIndexRecord(source, at, true, content, usable, maxLocal, maximumPayload,
                        out int payload, out int length)) return false;
                    int body = payload - at + length;
                    cells[n * 3] = baseOffset + at; cells[n * 3 + 1] = Math.Max(4, body); cells[n++ * 3 + 2] = body;
                }
                if (i == 2 || removedLeafSlot < 0 && first + i == selectedChild) continue;
                Cell divider = ParseIndexCell(parent, U16(parent, pointers + (first + i) * 2), false,
                    parentContent, usable, maximumPayload, out int dividerPayload);
                if (divider.Overflow != 0) return false;
                int dividerBody = dividerPayload - divider.Offset - 4 + divider.Local;
                cells[n * 3] = divider.Offset + 4; cells[n * 3 + 1] = Math.Max(4, dividerBody); cells[n++ * 3 + 2] = dividerBody;
            }
            if (n != totalCells) throw Corrupt("Invalid index balance cell count.");
            Span<int> ends = stackalloc int[3], sizes = stackalloc int[3];
            int next = 0, outputCount = 0;
            do
            {
                if (outputCount == 3) return false;
                int used = 0, begin = next;
                while (next < n && used + cells[next * 3 + 1] + 2 <= usable - 8)
                { used += cells[next * 3 + 1] + 2; next++; }
                if (next == begin) return false;
                ends[outputCount] = next; sizes[outputCount++] = used;
                if (next == n) break;
                next++; // The next cell becomes the parent divider.
                if (next == n)
                { if (outputCount == 3) return false; ends[outputCount] = n; sizes[outputCount++] = 0; }
            } while (next < n);
            // Match SQLite's right-to-left redistribution, including the case
            // where initial left packing left an empty final sibling.
            for (int i = outputCount - 1; i > 0; i--)
            {
                int right = sizes[i], left = sizes[i - 1];
                int priorStart = i == 1 ? 0 : ends[i - 2] + 1;
                while (ends[i - 1] - 1 > priorStart)
                {
                    int separator = ends[i - 1], candidate = separator - 1;
                    int promotedSize = cells[candidate * 3 + 1], demotedSize = cells[separator * 3 + 1];
                    if (right != 0 && right + demotedSize + 2 > left - (promotedSize + (i == outputCount - 1 ? 0 : 2))) break;
                    right += demotedSize + 2; left -= promotedSize + 2; ends[i - 1]--;
                }
                sizes[i] = right; sizes[i - 1] = left;
            }
            int resultCount = count - 3 + outputCount;
            if (resultCount < 1) return false;
            for (int i = 0; i < outputCount; i++)
            {
                int begin = i == 0 ? 0 : ends[i - 1] + 1;
                if (ends[i] <= begin || sizes[i] > usable - 8) return false;
                Span<byte> output = workspace.Slice((4 + i) * pageSize, pageSize);
                workspace.Slice((1 + i) * pageSize, pageSize).CopyTo(output);
                output[..usable].Clear(); output[0] = 10; Put16(output, 3, ends[i] - begin);
                int end = usable;
                for (int cell = begin; cell < ends[i]; cell++)
                {
                    end -= cells[cell * 3 + 1];
                    workspace.Slice(cells[cell * 3], cells[cell * 3 + 2]).CopyTo(output[end..]);
                    Put16(output, 8 + (cell - begin) * 2, end);
                }
                Put16(output, 5, end);
            }
            Span<byte> outputParent = workspace.Slice(7 * pageSize, pageSize);
            parent.CopyTo(outputParent); outputParent.Slice(h, usable - h).Clear(); outputParent[h] = 2;
            Put16(outputParent, h + 3, resultCount);
            Put32(outputParent, h + 8, first + 2 == count ? pages[outputCount - 1] : U32(parent, h + 8));
            int endParent = usable;
            for (int target = 0; target < resultCount; target++)
            {
                int size;
                if (target >= first && target < first + outputCount - 1)
                {
                    int divider = ends[target - first]; size = 4 + cells[divider * 3 + 2];
                    if (endParent - size < pointers + resultCount * 2) return false;
                    endParent -= size; Put32(outputParent, endParent, pages[target - first]);
                    workspace.Slice(cells[divider * 3], size - 4).CopyTo(outputParent[(endParent + 4)..]);
                }
                else
                {
                    int oldSlot = target < first ? target : target + 3 - outputCount;
                    Cell cell = ParseIndexCell(parent, U16(parent, pointers + oldSlot * 2), false,
                        parentContent, usable, maximumPayload, out _);
                    size = cell.Size;
                    if (endParent - size < pointers + resultCount * 2) return false;
                    endParent -= size; parent.Slice(cell.Offset, size).CopyTo(outputParent[endParent..]);
                    if (target == first + outputCount - 1) Put32(outputParent, endParent, pages[outputCount - 1]);
                }
                Put16(outputParent, pointers + target * 2, endParent);
            }
            Put16(outputParent, h + 5, endParent);
            // Preflight is complete; every output fits before the first edit.
            for (int i = 0; i < outputCount; i++) Pager.WritePage(pages[i], workspace.Slice((4 + i) * pageSize, pageSize));
            Pager.WritePage(parentPage, outputParent);
            for (int i = outputCount; i < 3; i++) FreePage(pages[i]);
            for (int i = 0; i < outputCount; i++) RememberBalancedIndexPage(pages[i], usable);
            RememberBalancedIndexPage(parentPage, usable);
            return true;
        }
        finally
        {
            if (rentedCells is not null) ArrayPool<int>.Shared.Return(rentedCells);
            ArrayPool<byte>.Shared.Return(workspaceArray, clearArray: true);
        }
    }

    private void RememberBalancedIndexPage(uint page, int usable)
    {
        PageReference reference = RememberResidentPage(Pager.RememberBtreeLayout(page, usable));
        if (reference.IsCurrent) reference.RememberIndexRecords();
    }
}
