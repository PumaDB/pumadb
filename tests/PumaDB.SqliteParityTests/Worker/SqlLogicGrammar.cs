using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace PumaDB.SqliteParity;

public sealed record LogicRecord(int Start, int End, string Kind, string Sql, string Types, string Sort,
    string? Label, string[] Expected, int Threshold, bool Active, string Disposition);

// Bounded reader of the original SLT grammar, not a Tcl interpreter. Controls and
// inactive records remain visible to the admission audit; unknown syntax fails.
public static class SqlLogicGrammar
{
    public static LogicRecord[] Parse(string text, int maximumBytes = 8 * 1024 * 1024, int maximumRecords = 50000, int maximumValues = 1_000_000)
    {
        if (Encoding.UTF8.GetByteCount(text) > maximumBytes) throw new InvalidDataException("SLT byte budget");
        string[] lines = text.Replace("\r\n", "\n").Split('\n');
        var records = new List<LogicRecord>(); var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        int threshold = 8; bool halted = false;
        for (int i = 0; i < lines.Length;)
        {
            if (string.IsNullOrWhiteSpace(lines[i]) || lines[i].StartsWith('#')) { i++; continue; }
            int start = i + 1; var block = new List<string>();
            while (i < lines.Length && !string.IsNullOrWhiteSpace(lines[i]))
            { if (!lines[i].StartsWith('#')) block.Add(lines[i]); i++; }
            int end = i; bool skip = false;
            while (block.Count > 0 && Regex.IsMatch(block[0], @"^(skipif|onlyif)\s"))
            {
                string[] condition = Header(block[0]);
                if (condition.Length != 2) throw new InvalidDataException("SLT conditional");
                bool sqlite = condition[1].Equals("sqlite", StringComparison.OrdinalIgnoreCase);
                skip |= condition[0] == "skipif" ? sqlite : !sqlite; block.RemoveAt(0);
            }
            if (block.Count == 0) throw new InvalidDataException("Dangling SLT conditional");
            string[] header = Header(block[0]); bool active = !skip && !halted;
            string disposition = halted ? "after-halt" : skip ? "sqlite-conditional" : "active";
            string kind = header[0], sql = "", types = "", sort = "nosort"; string? label = null; string[] expected = [];
            switch (kind)
            {
                case "halt":
                    if (header.Length != 1 || block.Count != 1) throw new InvalidDataException("SLT halt");
                    if (active) halted = true;
                    break;
                case "hash-threshold":
                    if (header.Length != 2 || block.Count != 1 || !int.TryParse(header[1], out int n) || n < 0 || n > maximumValues)
                        throw new InvalidDataException("SLT hash threshold");
                    if (active) threshold = n;
                    break;
                case "statement":
                    if (header.Length != 2 || header[1] is not ("ok" or "error")) throw new InvalidDataException("SLT statement outcome");
                    kind = header[1]; sql = string.Join('\n', block.Skip(1));
                    break;
                case "query":
                    if (header.Length is < 2 or > 4 || !Regex.IsMatch(header[1], "^[ITR]{1,64}$")) throw new InvalidDataException("SLT query types");
                    types = header[1]; if (header.Length >= 3) sort = header[2];
                    if (sort is not ("nosort" or "rowsort" or "valuesort")) throw new InvalidDataException("SLT sort mode");
                    if (header.Length == 4) { label = header[3]; if (Encoding.UTF8.GetByteCount(label) > 20) throw new InvalidDataException("SLT legacy label bound"); }
                    int separator = block.IndexOf("----");
                    sql = string.Join('\n', separator < 0 ? block.Skip(1) : block.Skip(1).Take(separator - 1));
                    expected = separator < 0 ? [] : block.Skip(separator + 1).ToArray();
                    if (expected.Length > maximumValues) throw new InvalidDataException("SLT expected value budget");
                    var hash = expected.Length == 1 ? HashLine(expected[0]) : null;
                    if (hash is not null && (hash.Value.Count > maximumValues || hash.Value.Count % types.Length != 0)) throw new InvalidDataException("SLT hash count/shape");
                    if (hash is null && expected.Length % types.Length != 0) throw new InvalidDataException("SLT expected row shape");
                    if (expected.Any(x => x.Contains(" values hashing to ")) && hash is null) throw new InvalidDataException("Malformed SLT hash");
                    if (label is not null && expected.Length != 0 && !halted)
                    {
                        string fingerprint = hash?.Digest ?? Hash(expected);
                        if (labels.TryGetValue(label, out string? prior) && prior != fingerprint) throw new InvalidDataException("Conflicting SLT label: " + label);
                        labels[label] = fingerprint;
                    }
                    break;
                default: throw new InvalidDataException("Unknown SLT record: " + kind);
            }
            if (kind is "ok" or "error" or "query" && string.IsNullOrWhiteSpace(sql)) throw new InvalidDataException("Empty SLT SQL");
            records.Add(new(start, end, kind, sql, types, sort, label, expected, threshold, active, disposition));
            if (records.Count > maximumRecords) throw new InvalidDataException("SLT record budget");
        }
        return records.ToArray();
    }
    private static string[] Header(string s) => s.Split('#')[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    public static (int Count, string Digest)? HashLine(string line)
    {
        var m = Regex.Match(line, @"^([0-9]+) values hashing to ([0-9a-f]{32})$");
        return m.Success && int.TryParse(m.Groups[1].Value, out int n) ? (n, m.Groups[2].Value) : null;
    }
    public static string Hash(IEnumerable<string> values) => Convert.ToHexStringLower(MD5.HashData(Encoding.ASCII.GetBytes(string.Concat(values.Select(v => v + "\n")))));
    public static string[] Sort(string[][] rows, string mode)
    {
        if (mode == "rowsort") rows = rows.Order(Comparer<string[]>.Create((a,b) =>
        { for (int i=0;i<Math.Min(a.Length,b.Length);i++) { int c=StringComparer.Ordinal.Compare(a[i],b[i]); if(c!=0)return c; } return a.Length.CompareTo(b.Length); })).ToArray();
        var values = rows.SelectMany(r => r);
        if (mode == "valuesort") values = values.Order(StringComparer.Ordinal);
        else if (mode is not ("nosort" or "rowsort")) throw new InvalidDataException("SLT sort mode");
        return values.ToArray();
    }
    public static void CheckValues(LogicRecord record, string[] values, int maximumValues = 1_000_000)
    {
        if (values.Length > maximumValues || values.Length % record.Types.Length != 0) throw new InvalidDataException("SLT result shape/budget");
        if (record.Threshold > 0 && values.Length > record.Threshold)
        {
            var expected = record.Expected.Length == 1 ? HashLine(record.Expected[0]) : null;
            if (expected is null || values.Length != expected.Value.Count || Hash(values) != expected.Value.Digest)
                throw new InvalidDataException($"Original SLT hash: expected {string.Join(";", record.Expected)}, got {values.Length} values hashing to {Hash(values)}");
        }
        else if (!values.SequenceEqual(record.Expected)) throw new InvalidDataException($"Original SLT values: expected {string.Join(";", record.Expected.Take(20))}, got {string.Join(";", values.Take(20))}");
    }
}

