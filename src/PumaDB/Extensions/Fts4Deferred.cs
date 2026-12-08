using PumaDB.Api;
using PumaDB.Values;

namespace PumaDB.Extensions;

internal sealed partial class FtsTable
{
    private bool TryReadDeferred4(FtsQuery query, HashSet<Fts4Lookup> lookups,
        ref IReadOnlyList<SqlValue[]>? directory, out FtsIndex result)
    {
        result = null!;
        int pageSize = Db.Schemas[Schema].Pager.PageSize;
        Dictionary<Fts4Lookup, long> costs = [];
        foreach (var lookup in lookups)
        {
            if (_reads4.TryGetValue(lookup, out var cached) && cached.OverflowPages >= 0)
            {
                costs.Add(lookup, cached.OverflowPages);
                continue;
            }
            directory ??= Fts4Index.ReadDirectory(Sql, Table);
            long pages = 0;
            foreach (var row in directory)
            {
                long level = row[0].ToInteger();
                int indexes = Config.Prefix.Length + 1;
                if (level < 0) throw FtsVarint.Corrupt();
                if (level / 1024 / indexes != lookup.Language ||
                    level / 1024 % indexes != lookup.Lookup.Index || row[2].ToInteger() == 0) continue;
                var (first, last) = Fts4Index.LookupLeaves(Sql, Table, row, lookup.Lookup);
                foreach (var leaf in Sql.Read("SELECT blockid,length(block) FROM " + Table("segments") +
                    " WHERE blockid>=?1 AND blockid<=?2 ORDER BY blockid", I(first), I(last)))
                {
                    if (leaf[0].ToInteger() != first++) throw FtsVarint.Corrupt();
                    long size = leaf[1].ToInteger();
                    // sqlite3Fts3MsrOvfl includes the record/header allowance.
                    if (size + 35 > pageSize) pages += (size + 34) / pageSize;
                }
                if (first != last + 1) throw FtsVarint.Corrupt();
            }
            costs.Add(lookup, pages);
            if (cached.Index is not null) _reads4[lookup] = (cached.Index, cached.Bytes, pages);
        }
        if (costs.Values.All(pages => pages == 0)) return false;

        var clusters = query.DeferredClusters4();
        HashSet<(FtsPhrase Phrase, int Token)> deferred = [];
        FtsIndex loaded = new();
        HashSet<Fts4Lookup> read = [];
        // Keep the same directory snapshot for every lookup in this execution.
        var snapshot = directory;
        void Load(Fts4Lookup lookup)
        {
            if (!read.Add(lookup)) return;
            foreach (var entry in ReadLookup4(lookup, snapshot, costs[lookup]).Terms)
                loaded.Terms.TryAdd(entry.Key, entry.Value);
        }

        long[]? totals = null;
        foreach (var cluster in clusters)
        {
            if (cluster.Count < 2 || !cluster.Any(t => costs[t.Lookup] > 0)) continue;
            totals ??= Totals();
            if (totals[0] <= 0 || totals[^1] <= 0) throw FtsVarint.Corrupt();
            long documentPages = 1 + totals[^1] / totals[0] / pageSize;
            long minimum = 0, load4 = 1;
            HashSet<(FtsPhrase Phrase, int Token)> included = [];
            // OrderBy is stable: native equal-cost tokens retain query order.
            var ordered = cluster.OrderBy(t => costs[t.Lookup]).ToArray();
            for (int i = 0; i < ordered.Length; i++)
            {
                var term = ordered[i];
                if (i > 0 && costs[term.Lookup] >= ((minimum + load4 / 4 - 1) / (load4 / 4)) * documentPages)
                {
                    deferred.Add((term.Phrase, term.Token));
                    continue;
                }
                if (i < 12) load4 *= 4;
                included.Add((term.Phrase, term.Token));
                Load(term.Lookup);
                if (i == 0 || term.Phrase.Terms.Count > 1 && i != ordered.Length - 1)
                {
                    int count = FtsQuery.PartialMatches4(term.Phrase, loaded, term.Lookup.Language,
                        t => included.Contains((term.Phrase, t))).Count;
                    if (i == 0 || count < minimum) minimum = count;
                }
            }
        }
        if (deferred.Count == 0) return false;

        var deferredLookups = clusters.SelectMany(c => c)
            .Where(t => deferred.Contains((t.Phrase, t.Token))).Select(t => t.Lookup).ToHashSet();
        foreach (var term in clusters.SelectMany(c => c))
            if (!deferred.Contains((term.Phrase, term.Token))) Load(term.Lookup);
        foreach (var lookup in lookups)
            if (!deferredLookups.Contains(lookup)) Load(lookup);

        // A NEAR group's global matchinfo is evaluated independently of outer
        // AND terms. Include its non-deferred candidates as well as row matches.
        HashSet<long> candidates = [];
        foreach (var phrase in query.Phrases)
            if (phrase.Terms.Count > 0 && !Enumerable.Range(0, phrase.Terms.Count).All(t => deferred.Contains((phrase, t))))
                candidates.UnionWith(FtsQuery.PartialMatches4(phrase, loaded, query.Language4,
                    t => !deferred.Contains((phrase, t))).Keys);
        var missing = deferredLookups.Where(lookup => !read.Contains(lookup)).ToArray();
        foreach (long id in candidates)
        {
            var content = Content(id) ?? throw FtsVarint.Corrupt();
            for (int col = 0; col < Count; col++)
            {
                if (!Config.Indexed[col]) continue;
                int column = col, position = -1;
                Tokenizer.Tokenize(IndexText(content[col]), new(FtsTokenizeFlags.Document, LanguageId: query.Language4),
                    (token, start, end, flags) =>
                    {
                        if ((flags & FtsTokenFlags.Colocated) == 0 || position < 0) position++;
                        string text = FtsIndex.Key(token);
                        bool addedMain = false;
                        foreach (var lookup in missing)
                        {
                            bool prefix = lookup.Lookup.Index > 0 || lookup.Lookup.Prefix;
                            if (prefix ? text.StartsWith(lookup.Lookup.Term, StringComparison.Ordinal) : text == lookup.Lookup.Term)
                            {
                                if (lookup.Lookup.Index == 0 && addedMain) continue;
                                loaded.Add(new(lookup.Language, lookup.Lookup.Index,
                                    lookup.Lookup.Index > 0 ? lookup.Lookup.Term : text), id, new(column, position));
                                addedMain |= lookup.Lookup.Index == 0;
                            }
                        }
                    });
            }
        }
        query.DeferredTokens4 = deferred;
        result = loaded;
        return true;
    }
}

internal sealed partial class FtsQuery
{
    internal HashSet<(FtsPhrase Phrase, int Token)>? DeferredTokens4;
    internal int Language4 => _context.LanguageId;

    internal List<List<(FtsPhrase Phrase, int Token, Fts4Lookup Lookup)>> DeferredClusters4()
    {
        List<List<(FtsPhrase, int, Fts4Lookup)>> clusters = [[]];
        void Visit(Node? node, List<(FtsPhrase, int, Fts4Lookup)> cluster)
        {
            if (node is PhraseNode p)
            {
                for (int t = 0; t < p.Phrase.Terms.Count; t++)
                {
                    if (p.Phrase.Terms[t].Length != 1) continue;
                    string term = p.Phrase.Terms[t][0];
                    bool prefix = p.Phrase.PrefixTerms.Contains(t);
                    int index = prefix ? Array.IndexOf(_config.Prefix, term.Length) + 1 : 0;
                    cluster.Add((p.Phrase, t, new(_context.LanguageId, new(index, term, prefix && index == 0))));
                }
            }
            else if (node is Near near)
                foreach (var child in near.Phrases) Visit(child, cluster);
            else if (node is Binary { Operator: "AND" } and)
            { Visit(and.Left, cluster); Visit(and.Right, cluster); }
            else if (node is Binary { Operator: "OR" } or)
            {
                List<(FtsPhrase, int, Fts4Lookup)> left = [], right = [];
                clusters.Add(left); clusters.Add(right);
                Visit(or.Left, left); Visit(or.Right, right);
            }
            // Native fts3EvalTokenCosts leaves the complete NOT subtree alone.
        }
        Visit(_root, clusters[0]);
        return clusters;
    }

    internal bool FullyDeferred4(FtsPhrase phrase) => DeferredTokens4 is not null && NearGroup4(phrase) is null &&
        Enumerable.Range(0, phrase.Terms.Count).All(t => DeferredTokens4.Contains((phrase, t)));

    internal Dictionary<long, List<FtsHit>> GlobalMatches4(FtsPhrase phrase, FtsIndex index, int language)
    {
        if (DeferredTokens4 is null || NearGroup4(phrase) is not null ||
            !Enumerable.Range(0, phrase.Terms.Count).Any(t => DeferredTokens4.Contains((phrase, t))))
            return PhraseMatches(phrase, index, language);
        return PartialMatches4(phrase, index, language, t => !DeferredTokens4.Contains((phrase, t)));
    }

    internal static Dictionary<long, List<FtsHit>> PartialMatches4(FtsPhrase phrase, FtsIndex index,
        int language, Func<int, bool> include)
    {
        Dictionary<long, List<FtsHit>>? result = null;
        for (int t = 0; t < phrase.Terms.Count; t++)
        {
            if (!include(t)) continue;
            bool prefix = phrase.PrefixTerms.Contains(t);
            var token = new FtsPhrase(phrase.Number, [phrase.Terms[t]], prefix,
                phrase.Initial && t == 0, phrase.Columns, prefix ? [0] : [])
                { PrefixIndexes = phrase.PrefixIndexes };
            var matches = Match(token, index, language);
            if (result is null)
            {
                result = matches;
                foreach (var hits in result.Values)
                    for (int h = 0; h < hits.Count; h++)
                        hits[h] = hits[h] with { Start = hits[h].Start - t, Length = phrase.Terms.Count };
            }
            else foreach (long id in result.Keys.ToArray())
            {
                if (!matches.TryGetValue(id, out var offsets)) { result.Remove(id); continue; }
                result[id].RemoveAll(hit => !offsets.Any(p => p.Column == hit.Column && p.Start == hit.Start + t));
                if (result[id].Count == 0) result.Remove(id);
            }
        }
        return result ?? [];
    }
}
