using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;
using System.Runtime.InteropServices;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private sealed record FtsMatchinfoState(string Format, uint[] Values);

    // Direct port of ext/fts5/fts5_test_mi.c, which is a test extension, not a
    // built-in SQL function. All observations use the owned public FTS API.
    private void RegisterFtsMatchinfo(string name)
    {
        _callbacks[(name, "fts:matchinfo", -1)] = _databases[name].RegisterFtsFunction("matchinfo", (context, args) =>
        {
            string format = args.Length == 0 ? "pcx" : args[0].GetText();
            int nul = format.IndexOf('\0');
            if (nul >= 0) format = format[..nul];
            int columns = context.ColumnCount, phrases = context.PhraseCount;
            int Size(char flag) => flag switch
            {
                'p' or 'c' or 'n' => 1,
                'a' or 'l' or 's' => columns,
                'x' => 3 * columns * phrases,
                'y' => columns * phrases,
                'b' => ((columns + 31) / 32) * phrases,
                _ => throw new EngineException(ResultCode.Error, "unrecognized matchinfo flag: " + flag)
            };
            var state = context.GetAuxData<FtsMatchinfoState>();
            if (state is null || !state.Format.Equals(format, StringComparison.OrdinalIgnoreCase))
            {
                int count = format.Sum(Size);
                state = new(format, new uint[count]);
                int at = 0;
                foreach (char flag in format)
                {
                    var values = state.Values;
                    switch (flag)
                    {
                        case 'p': values[at] = (uint)phrases; break;
                        case 'c': values[at] = (uint)columns; break;
                        case 'n': values[at] = unchecked((uint)context.RowCount); break;
                        case 'a':
                            long rows = context.RowCount;
                            for (int c = 0; c < columns; c++)
                                values[at + c] = rows == 0 ? 0 : unchecked((uint)((2 * context.ColumnTotalSize(c) + rows) / (2 * rows)));
                            break;
                        case 'x':
                            for (int p = 0; p < phrases; p++)
                            {
                                int offset = at + p * columns * 3;
                                context.QueryPhrase(p, nested =>
                                {
                                    int previous = -1;
                                    foreach (var hit in nested.Instances)
                                    {
                                        values[offset + hit.Column * 3 + 1]++;
                                        if (hit.Column != previous) values[offset + hit.Column * 3 + 2]++;
                                        previous = hit.Column;
                                    }
                                    return true;
                                });
                            }
                            break;
                    }
                    at += Size(flag);
                }
                context.SetAuxData(state);
            }

            int start = 0;
            foreach (char flag in state.Format)
            {
                uint[] values = state.Values;
                switch (flag)
                {
                    case 'b':
                        Array.Clear(values, start, Size(flag));
                        for (int p = 0; p < phrases; p++)
                            foreach (int c in context.PhraseColumns(p)) values[start + p * ((columns + 31) / 32) + c / 32] |= 1u << (c % 32);
                        break;
                    case 'x':
                    case 'y':
                        int multiple = flag == 'x' ? 3 : 1;
                        for (int i = 0; i < columns * phrases; i++) values[start + i * multiple] = 0;
                        foreach (var hit in context.Instances) values[start + multiple * (hit.Column + hit.Phrase * columns)]++;
                        break;
                    case 'l':
                        for (int c = 0; c < columns; c++) values[start + c] = unchecked((uint)context.ColumnSize(c));
                        break;
                    case 's':
                        Array.Clear(values, start, columns);
                        var hits = context.Instances;
                        for (int i = 0; i < hits.Count; i++)
                        {
                            var hit = hits[i];
                            int nextPhrase = hit.Phrase + 1, nextOffset = hit.TokenOffset + context.PhraseSize(0);
                            uint sequence = 1;
                            for (int j = i + 1; j < hits.Count; j++)
                            {
                                var next = hits[j];
                                if (next.Column != hit.Column || next.TokenOffset > nextOffset) break;
                                if (next.Phrase == nextPhrase && next.TokenOffset == nextOffset)
                                {
                                    sequence++;
                                    nextPhrase = next.Phrase + 1;
                                    nextOffset = next.TokenOffset + context.PhraseSize(next.Phrase);
                                }
                            }
                            values[start + hit.Column] = Math.Max(values[start + hit.Column], sequence);
                        }
                        break;
                }
                start += Size(flag);
            }
            return SqlValue.FromBlob(MemoryMarshal.AsBytes(state.Values.AsSpan()));
        });
        Send(new { kind = "result", code = 0 });
    }
}
