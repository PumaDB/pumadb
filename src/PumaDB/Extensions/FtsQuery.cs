using System.Text;
using PumaDB.Api;
namespace PumaDB.Extensions;
internal readonly record struct FtsHit(int Phrase,int Column,int Start,int Length);
internal sealed class FtsPhrase(int number,List<string[]> terms,bool prefix,bool initial,HashSet<int>? columns,HashSet<int> prefixTerms)
{internal int Number=number;internal readonly List<string[]> Terms=terms;internal readonly bool Prefix=prefix,Initial=initial;internal HashSet<int>? Columns=columns;internal bool TokenData,Five;internal int[] PrefixIndexes=[];internal readonly HashSet<int> PrefixTerms=prefixTerms;}
internal sealed partial class FtsQuery
{
    private abstract record Node;
    private sealed record PhraseNode(FtsPhrase Phrase):Node;
    private sealed record Binary(string Operator,Node Left,Node Right):Node;
    private sealed record Near(List<Node> Phrases,int Distance):Node;
    private record Token(string Text,bool Quoted=false);
    private sealed record TokenizedTerm(string[] Alternatives,bool Prefix,bool Initial,int Column):Token("",true);
    private readonly FtsConfig _config;
    private readonly FtsTokenizer _tokenizer;
    private readonly FtsTokenizeContext _context;
    private readonly bool _byteText;
    private readonly List<Token> _tokens=[];
    private int _at;
    private int _parseDepth;
    private Node? _root;
    internal readonly List<FtsPhrase> Phrases=[];
    internal FtsQuery(string text,FtsConfig config,FtsTokenizer tokenizer,int column=-1,string? locale=null,int language=0,bool byteText=false)
    {
        _config=config;_tokenizer=tokenizer;_context=new(FtsTokenizeFlags.Query,locale,language);_byteText=byteText;
        // Both native MATCH parsers consume a nul-terminated expression.
        // Counted auxiliary callbacks have their own text boundary.
        int nul=text.IndexOf('\0');if(nul>=0)text=text[..nul];
        try
        {
            Lex(text);if(config.Five && _tokens.Count==0)throw Error();
            _root=!config.Five && text.Contains('-')?ParseBasic():_tokens.Count==0?null:Balance(Parse(0),0);
            if(_at!=_tokens.Count)throw Error();
        }
        catch(PumaDB.Core.EngineException error)when(!config.Five && error.Message=="fts syntax error")
        {throw FtsConfig.Error("malformed MATCH expression: ["+DisplayText(text)+"]");}
        if(column>=0)
        {
            if(config.Five)Restrict(_root,[column],false);
            // fts3_expr.c uses MATCH's column as the parser default. An
            // explicit column on a term replaces that default (FTS5 intersects).
            else foreach(var phrase in Phrases)phrase.Columns??=[column];
        }
        if(config.Five)for(int i=0;i<Phrases.Count;i++)Phrases[i].Number=i;
        if(!config.Five)
        {
            var positive=new HashSet<FtsPhrase>();
            void Visit(Node? node){if(node is PhraseNode p)positive.Add(p.Phrase);else if(node is Binary b){Visit(b.Left);if(b.Operator!="NOT")Visit(b.Right);}else if(node is Near n)foreach(var child in n.Phrases)Visit(child);}
            Visit(_root);Phrases.RemoveAll(p=>!positive.Contains(p));for(int i=0;i<Phrases.Count;i++)Phrases[i].Number=i;
        }
    }
    private Exception Error(string? near=null)=>FtsConfig.Error(_config.Five?"fts5: syntax error near \""+(near??(_at<_tokens.Count?_tokens[_at].Text:""))+"\"":"fts syntax error");
    private FtsQuery(FtsQuery source,int phrase)
    {
        _config=source._config;_tokenizer=source._tokenizer;_context=source._context;_byteText=source._byteText;
        var original=source.Phrases[phrase];
        var copy=new FtsPhrase(0,original.Terms,original.Prefix,original.Initial,original.Columns,original.PrefixTerms)
        {TokenData=original.TokenData,Five=original.Five,PrefixIndexes=original.PrefixIndexes};
        Phrases.Add(copy);_root=new PhraseNode(copy);
    }
    internal FtsQuery SinglePhrase(int phrase)=>new(this,phrase);
    internal void And(FtsQuery other)
    {
        foreach(var phrase in other.Phrases){phrase.Number=Phrases.Count;Phrases.Add(phrase);}
        _root=_root is null || other._root is null?null:new Binary("AND",_root,other._root);
    }
    private Node? ParseBasic(bool balance=true)
    {
        // fts3ExprParse collects unary exclusions separately and attaches
        // them to the complete positive expression. Their position does not
        // change OR precedence, and an all-exclusion query is malformed.
        List<Node>? excluded=null;
        for(int i=0;i<_tokens.Count;)
        {
            if(_tokens[i].Quoted || _tokens[i].Text!="-"){i++;continue;}
            // Basic grammar accepts either -^token or ^-token.
            if(i>0 && !_tokens[i-1].Quoted && _tokens[i-1].Text=="^")
            {(_tokens[i-1],_tokens[i])=(_tokens[i],_tokens[i-1]);i--;}
            _at=i+1;while(Eat("-")){}
            var node=BasicPhrase();(excluded??=[]).Add(node);
            _tokens.RemoveRange(i,_at-i);
        }
        _at=0;Node? root=_tokens.Count==0?null:Parse(0);
        if(excluded is not null)
        {
            if(root is null)throw Error();
            foreach(var node in excluded)root=new Binary("NOT",root,node);
        }
        return root is null || !balance?root:Balance(root,0);
    }
    private void Lex(string text)
    {
        if(!_config.Five){LexBasic(text);return;}
        for(int i=0;i<text.Length;)
        {
            char c=text[i];if(c is ' ' or '\t' or '\r' or '\n' or '\f'){i++;continue;}
            if(c=='"'){var b=new StringBuilder();i++;bool closed=false;while(i<text.Length){c=text[i++];if(c=='"'){if(i<text.Length && text[i]=='"'){i++;b.Append(c);}else{closed=true;break;}}else b.Append(c);}if(!closed)throw _config.Five?FtsConfig.Error("unterminated string"):Error();_tokens.Add(new(b.ToString(),true));continue;}
            if("():*^{}+,-".Contains(c)){_tokens.Add(new(c.ToString()));i++;continue;}
            int start=i;
            // fts5ExprGetToken validates barewords while advancing.
            while(i<text.Length && FtsConfig.Bareword5(text[i]))i++;
            if(i==start)throw Error(text[i].ToString());
            _tokens.Add(new(text[start..i]));
        }
    }
    private bool Is(string text)=>_at<_tokens.Count && !_tokens[_at].Quoted && _tokens[_at].Text==text;
    private bool Eat(string text){if(!Is(text))return false;_at++;return true;}
    private Node Parse(int minimum)
    {
        if(++_parseDepth>256)throw FtsConfig.Error(_config.Five?"fts5: parser stack overflow":"FTS expression tree is too large");
        try{return ParseCore(minimum);}finally{_parseDepth--;}
    }
    private Node ParseCore(int minimum)
    {
        Node left=Atom();
        while(_at<_tokens.Count && !Is(")") && !Is(","))
        {
            string op=Is("OR")?"OR":_config.Five && Is("NOT")?"NOT":_config.Five && Is("AND")?"AND":!_config.Five && !_tokens[_at].Quoted && (_tokens[_at].Text=="NEAR" || _tokens[_at].Text.StartsWith("NEAR/",StringComparison.Ordinal))?"NEAR":"AND";
            bool implicitAnd=op=="AND" && !(_config.Five && Is("AND"));
            int precedence=op=="NEAR"?5:_config.Five?implicitAnd?4:op=="OR"?1:op=="AND"?2:3:op=="OR"?3:2;
            if(precedence<minimum)break;bool explicitOperator=op!="AND" || _config.Five && Is("AND");
            if(_config.Five && implicitAnd && (Is("(") || _at>0 && _tokens[_at-1].Text==")" && !PreviousClosesNear()))throw Error();
            int distance=10;if(op=="NEAR"){var value=_tokens[_at].Text;if(value!="NEAR" && (!value.StartsWith("NEAR/",StringComparison.Ordinal) || !int.TryParse(value[5..],out distance) || distance<0))op="AND";}
            if(explicitOperator)_at++;
            var right=Parse(precedence+1);
            if(_config.Five && implicitAnd)
            {
                // sqlite3Fts5ParseImplicitAnd discards empty tokenized strings
                // only for implicit conjunctions. Explicit AND retains them.
                if(right is PhraseNode {Phrase.Terms.Count:0} empty){Phrases.Remove(empty.Phrase);continue;}
                if(left is PhraseNode {Phrase.Terms.Count:0} previous){Phrases.Remove(previous.Phrase);left=right;continue;}
            }
            left=op=="NEAR"?new Near([left,right],distance):new Binary(op,left,right);
        }
        return left;
    }
    private bool PreviousClosesNear()
    {
        int depth=0;
        for(int i=_at-1;i>=0;i--)
        {
            if(_tokens[i].Quoted)continue;
            if(_tokens[i].Text==")")depth++;
            else if(_tokens[i].Text=="(" && --depth==0)
                return i>0 && !_tokens[i-1].Quoted && _tokens[i-1].Text=="NEAR";
        }
        return false;
    }
    private Node Balance(Node node,int depth)
    {
        if(depth>(_config.Five?256:12))throw FtsConfig.Error(_config.Five?"fts5 expression tree is too large (maximum depth 256)":"FTS expression tree is too large");
        if(node is Binary {Operator:"AND" or "OR"} b)
        {
            List<Node> children=[];Stack<Node> pending=new();pending.Push(node);
            while(pending.TryPop(out var n)){if(n is Binary same && same.Operator==b.Operator){pending.Push(same.Right);pending.Push(same.Left);}else children.Add(Balance(n,depth+1));}
            Node Join(int first,int count)=>count==1?children[first]:new Binary(b.Operator,Join(first,count/2),Join(first+count/2,count-count/2));
            return Join(0,children.Count);
        }
        if(node is Binary other)return new Binary(other.Operator,Balance(other.Left,depth+1),Balance(other.Right,depth+1));
        if(node is Near near)return new Near(near.Phrases.Select(p=>Balance(p,depth+1)).ToList(),near.Distance);return node;
    }
    private Node Atom()
    {
        if(++_parseDepth>256)throw FtsConfig.Error(_config.Five?"fts5: parser stack overflow":"FTS expression tree is too large");
        try{return AtomCore();}finally{_parseDepth--;}
    }
    private Node AtomCore()
    {
        if(_at>=_tokens.Count)throw Error();
        if(_config.Five && Eat("(")){var node=Parse(0);if(!Eat(")"))throw Error();return node;}
        bool exclude=false;if(_config.Five && Is("-")){_at++;exclude=true;}
        if(_config.Five && Eat("{"))
        {
            HashSet<int> columns=[];while(!Eat("}")){if(_at>=_tokens.Count)throw Error();columns.Add(Column(_tokens[_at++].Text));}if(!Eat(":"))throw Error();var node=Atom();Restrict(node,columns,exclude);return node;
        }
        if(_at+1<_tokens.Count && _tokens[_at+1].Text==":")
        {int column=Column(_tokens[_at].Text);_at+=2;var node=Atom();Restrict(node,[column],exclude);return node;}
        if(exclude)throw Error();
        if(_config.Five && _at+1<_tokens.Count && !_tokens[_at+1].Quoted && _tokens[_at+1].Text=="(" && !Is("NEAR"))
            throw Error(_tokens[_at].Quoted?"\""+_tokens[_at].Text.Replace("\"","\"\"",StringComparison.Ordinal)+"\"":_tokens[_at].Text);
        if(_config.Five && Is("NEAR") && _at+1<_tokens.Count && _tokens[_at+1].Text=="(")
        {
            if(_config.Detail!="full")throw FtsConfig.Error("fts5: NEAR queries are not supported (detail!=full)");
            _at+=2;List<Node> nodes=[];
            while(!Is(")") && !Is(","))
            {
                if(_at>=_tokens.Count || Is("^"))throw Error();var phrase=(PhraseNode)Phrase();
                // sqlite3Fts5ParseNearset removes empty tokenized phrases
                // from a mixed nearset, retaining one if all are empty.
                // Keep the public phrase numbers contiguous as native does.
                if(nodes.Count>0)
                {
                    if(phrase.Phrase.Terms.Count==0){Phrases.RemoveAt(Phrases.Count-1);continue;}
                    if(((PhraseNode)nodes[^1]).Phrase.Terms.Count==0)
                    {nodes.RemoveAt(nodes.Count-1);Phrases.RemoveAt(Phrases.Count-2);phrase.Phrase.Number=Phrases.Count-1;}
                }
                nodes.Add(phrase);
            }
            int distance=10;
            if(Eat(","))
            {
                if(_at>=_tokens.Count || Is(")") || Is(","))throw Error();
                var token=_tokens[_at++];distance=0;
                if(token.Quoted || token.Text.Any(c=>c is <'0' or >'9'))
                    throw FtsConfig.Error("expected integer, got \""+(token.Quoted?"\""+token.Text.Replace("\"","\"\"",StringComparison.Ordinal)+"\"":token.Text)+"\"");
                foreach(char digit in token.Text)if(distance<214748363)distance=distance*10+digit-'0';
            }
            if(!Eat(")") || nodes.Count==0)throw Error();return new Near(nodes,distance);
        }
        return _config.Five?Phrase():BasicPhrase();
    }
    private Node BasicPhrase()
    {
        if(_at<_tokens.Count && _tokens[_at] is TokenizedTerm term)
        {
            _at++;
            var phrase=new FtsPhrase(Phrases.Count,[term.Alternatives],term.Prefix,term.Initial,
                term.Column<0?null:[term.Column],term.Prefix?[0]:[])
                {TokenData=_config.TokenData,Five=false,PrefixIndexes=_config.Prefix};
            Phrases.Add(phrase);return new PhraseNode(phrase);
        }
        return Phrase();
    }
    private Node Phrase()
    {
        bool initial=Eat("^");List<string[]> terms=[];HashSet<int> prefixes=[];bool prefix=false,impossibleInitial=false;
        do
        {
            if(_at>=_tokens.Count || !_tokens[_at].Quoted && _tokens[_at].Text is ")" or "(" or ":" or "OR" or "*" || _config.Five && !_tokens[_at].Quoted && _tokens[_at].Text is "AND" or "NOT" or "^" or "+" or "-" or "," or "{" or "}")throw Error();
            var text=_tokens[_at++];
            List<string> current=[];byte[] input=(_byteText?Encoding.Latin1:Encoding.UTF8).GetBytes(text.Text);
            _tokenizer.Tokenize(input,_context with{Flags=FtsTokenizeFlags.Query|(Is("*")?FtsTokenizeFlags.Prefix:0)},(token,start,end,flags)=>
            {
                if(_config.Five && token.Length>32768)token=token[..32768];
                if((flags&FtsTokenFlags.Colocated)==0 && current.Count>0){terms.Add(current.ToArray());current.Clear();}
                if(!_config.Five)
                {
                    if(end<input.Length && input[end]=='*')prefixes.Add(terms.Count);
                    // getNextString marks each quoted token independently.
                    // A later phrase token cannot also be at position zero.
                    if(start>0 && input[start-1]=='^'){if(terms.Count==0)initial=true;else impossibleInitial=true;}
                }
                current.Add(FtsIndex.Key(token));
            });
            if(current.Count>0)terms.Add(current.ToArray());
            prefix=Eat("*");if(prefix)prefixes.Add(terms.Count-1);
        }while(_config.Five && Eat("+"));
        if(_config.Five && _config.Detail!="full" && (terms.Count>1 || initial))throw FtsConfig.Error("fts5: phrase queries are not supported (detail!=full)");
        var phrase=new FtsPhrase(Phrases.Count,terms,prefix,initial,impossibleInitial?[]:null,prefixes){TokenData=_config.TokenData,Five=_config.Five,PrefixIndexes=_config.Prefix};Phrases.Add(phrase);return new PhraseNode(phrase);
    }
    private string DisplayText(string text)=>_byteText?Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(text)):text;
    private int Column(string name){name=DisplayText(name);int index=Array.FindIndex(_config.Columns,c=>c.Equals(name,StringComparison.OrdinalIgnoreCase));if(index<0)throw FtsConfig.Error("no such column: "+name);return index;}
    private void Restrict(Node? node,HashSet<int> columns,bool exclude)
    {
        if(_config.Five && _config.Detail=="none")throw FtsConfig.Error("fts5: column queries are not supported (detail=none)");
        if(node is PhraseNode p){var c=p.Phrase.Columns??Enumerable.Range(0,_config.Columns.Length).ToHashSet();if(exclude)c.ExceptWith(columns);else c.IntersectWith(columns);p.Phrase.Columns=c;}
        else if(node is Binary b){Restrict(b.Left,columns,exclude);Restrict(b.Right,columns,exclude);}else if(node is Near n)foreach(var p2 in n.Phrases)Restrict(p2,columns,exclude);
    }
    internal Dictionary<long,List<FtsHit>> Evaluate(FtsIndex index,int language=0)=>_root is null?[]:Evaluate(_root,index,language);
    internal FtsPhrase? ExactPhrase=>_root is PhraseNode {Phrase:var p} && !p.TokenData && p.PrefixTerms.Count==0 && p.Terms.Count>1 && p.Terms.All(t=>t.Length==1)?p:null;
    internal HashSet<Fts5Lookup> Lookups(bool instanceTokens=false)
    {
        HashSet<Fts5Lookup> result=[];
        foreach(var phrase in Phrases)for(int t=0;t<phrase.Terms.Count;t++)foreach(string alternative in phrase.Terms[t])
        {
            string term=alternative;if(phrase.TokenData && term.IndexOf('\0') is int zero && zero>=0)term=term[..zero];
            bool prefix=phrase.PrefixTerms.Contains(t);int ix=0;
            if(prefix && !instanceTokens){int characters=Encoding.UTF8.GetString(FtsIndex.Bytes(term)).EnumerateRunes().Count();ix=Array.IndexOf(phrase.PrefixIndexes,characters)+1;}
            result.Add(new(ix,term,ix==0 && (prefix || phrase.TokenData)));
        }
        return result;
    }
    // A simple term cursor can borrow a posting list (reseek after mutation). Position
    // instances are only materialized if an auxiliary function requests them.
    internal bool TrySimple(FtsIndex index,int language,out FtsPhrase? phrase,out SortedDictionary<long,List<FtsPosition>>? documents)
    {
        documents=null;if(!TrySimpleKey(language,out phrase,out var key))return false;
        index.Terms.TryGetValue(key,out documents);return true;
    }
    internal bool TrySimpleKey(int language,out FtsPhrase? phrase,out FtsKey key)
    {
        phrase=null;key=default;
        if(_root is not PhraseNode node || !TrySimpleKey(node.Phrase,language,out key))return false;
        phrase=node.Phrase;return true;
    }
    private static bool TrySimpleKey(FtsPhrase p,int language,out FtsKey key)
    {
        key=default;if(p.TokenData || p.Terms.Count!=1 || p.Terms[0].Length!=1)return false;
        string term=p.Terms[0][0];int ix=0;
        if(p.PrefixTerms.Count!=0){int characters=p.Five?Encoding.UTF8.GetString(FtsIndex.Bytes(term)).EnumerateRunes().Count():term.Length;ix=Array.IndexOf(p.PrefixIndexes,characters)+1;if(ix==0)return false;}
        key=new(language,ix,term);return true;
    }
    // fts5CountCb needs document frequency, not an owned hit list for every
    // document. Synonyms, unindexed prefixes and multi-token phrases retain
    // the general matching semantics.
    internal static int CountMatches(FtsPhrase phrase,FtsIndex index,int language)
    {
        if(!TrySimpleKey(phrase,language,out var key))return Match(phrase,index,language).Count;
        if(!index.Terms.TryGetValue(key,out var docs))return 0;
        if(phrase.Columns is null && !phrase.Initial)return docs.Count;
        int count=0;foreach(var positions in docs.Values)foreach(var p in positions)
            if((phrase.Columns is null || phrase.Columns.Contains(p.Column)) && (!phrase.Initial || p.Position==0)){count++;break;}
        return count;
    }
    private Node? NearGroup4(FtsPhrase phrase)
    {
        bool Contains(Node? n)=>n switch{PhraseNode p=>ReferenceEquals(p.Phrase,phrase),Binary b=>Contains(b.Left)||Contains(b.Right),Near near=>near.Phrases.Any(Contains),_=>false};
        Node? Find(Node? n)=>n switch{Near near when Contains(near)=>near,Binary b=>Contains(b.Left)?Find(b.Left):Find(b.Right),_=>null};
        return Find(_root);
    }
    internal Dictionary<long,List<FtsHit>> PhraseMatches(FtsPhrase phrase,FtsIndex index,int language)
    {
        var group=NearGroup4(phrase);if(group is null)return Match(phrase,index,language);
        return Evaluate(group,index,language).ToDictionary(p=>p.Key,p=>p.Value.Where(h=>h.Phrase==phrase.Number).ToList());
    }
    private Dictionary<long,List<FtsHit>> Evaluate(Node node,FtsIndex index,int language)
    {
        if(node is PhraseNode phraseNode)return Match(phraseNode.Phrase,index,language);
        if(node is Binary binary)
        {
            var left=Evaluate(binary.Left,index,language);var right=Evaluate(binary.Right,index,language);
            if(binary.Operator=="OR"){foreach(var (id,hits) in right)if(left.TryGetValue(id,out var old))old.AddRange(hits);else left[id]=hits;}
            else foreach(long id in left.Keys.ToArray()){if(binary.Operator=="NOT"){if(right.ContainsKey(id))left.Remove(id);}else if(right.TryGetValue(id,out var hits))left[id].AddRange(hits);else left.Remove(id);}return left;
        }
        var near=(Near)node;
        List<Node> nearPhrases=[];List<int> distances=[];
        void Flatten(Node n){if(n is Near f){Flatten(f.Phrases[0]);for(int p=1;p<f.Phrases.Count;p++){distances.Add(f.Distance);Flatten(f.Phrases[p]);}}else if(n is PhraseNode)nearPhrases.Add(n);else throw Error();}
        if(_config.Five)nearPhrases.AddRange(near.Phrases);else Flatten(near);
        var parts=nearPhrases.Select(p=>Evaluate(p,index,language)).ToArray();var result=parts[0];
        foreach(long id in result.Keys.ToArray())
        {
            if(parts.Skip(1).Any(p=>!p.ContainsKey(id))){result.Remove(id);continue;}HashSet<FtsHit> accepted=[];
            var lists=parts.Select(p=>p[id].OrderBy(h=>h.Column).ThenBy(h=>h.Start).ToArray()).ToArray();
            if(!_config.Five)
            {
                bool changed;do
                {
                    changed=false;
                    for(int p=0;p<lists.Length-1;p++)
                    {
                        FtsHit[] Trim(FtsHit[] values,FtsHit[] other)
                        {
                            if(other.Length==0)return [];List<FtsHit> kept=[];int length=other[0].Length,distance=distances[p];
                            foreach(var hit in values){int lo=0,hi=other.Length;long minimum=(long)hit.Start-length-distance;while(lo<hi){int mid=(lo+hi)/2;var value=other[mid];if(value.Column<hit.Column || value.Column==hit.Column && value.Start<minimum)lo=mid+1;else hi=mid;}if(lo<other.Length && other[lo].Column==hit.Column && (long)other[lo].Start+length==(long)hit.Start+hit.Length)lo++;if(lo<other.Length && other[lo].Column==hit.Column && other[lo].Start<=(long)hit.Start+hit.Length+distance)kept.Add(hit);}return kept.ToArray();
                        }
                        var a=Trim(lists[p],lists[p+1]);var b=Trim(lists[p+1],a);changed|=a.Length!=lists[p].Length || b.Length!=lists[p+1].Length;lists[p]=a;lists[p+1]=b;
                    }
                }while(changed);
                if(lists.All(l=>l.Length>0))foreach(var list in lists)accepted.UnionWith(list);
            }
            else
            {
                int[] positions=new int[lists.Length];bool eof=lists.Any(l=>l.Length==0);
                long Position(int p,int ahead=0)=>positions[p]+ahead>=lists[p].Length?long.MaxValue:((long)lists[p][positions[p]+ahead].Column<<32)+(uint)lists[p][positions[p]+ahead].Start;
                while(!eof)
                {
                    long max=Position(0);bool match;
                    do{match=true;for(int p=0;p<lists.Length;p++){long min=max-lists[p][0].Length-near.Distance;if(Position(p)<min || Position(p)>max){match=false;while(Position(p)<min){if(++positions[p]>=lists[p].Length){eof=true;break;}}if(eof)break;if(Position(p)>max)max=Position(p);}}}while(!match && !eof);
                    if(eof)break;for(int p=0;p<lists.Length;p++)accepted.Add(lists[p][positions[p]]);
                    int advance=0;for(int p=1;p<lists.Length;p++)if(Position(p,1)<Position(advance,1))advance=p;if(++positions[advance]>=lists[advance].Length)eof=true;
                }
            }
            if(accepted.Count==0)result.Remove(id);else result[id]=accepted.ToList();
        }
        return result;
    }
    internal static Dictionary<long,List<FtsHit>> Match(FtsPhrase phrase,FtsIndex index,int language)
    {
        Dictionary<long,List<FtsHit>> result=[];
        if(phrase.Terms.Count>0 && phrase.Terms.All(t=>t.Length==1) && phrase.PrefixTerms.Count==0 && !phrase.TokenData)
        {
            if(!index.Terms.TryGetValue(new(language,0,phrase.Terms[0][0]),out var docs))return result;
            // Keep the common one-term scan free of phrase arrays and loop
            // checks. Multi-term matching owns its scratch in a separate frame.
            if(phrase.Terms.Count>1)return MatchExactPhrase(phrase,index,language,docs,result);
            foreach(var (id,positions) in docs)
            {
                List<FtsHit> hits=new(positions.Count);
                foreach(var p in positions)
                    if((phrase.Columns is null || phrase.Columns.Contains(p.Column)) && (!phrase.Initial || p.Position==0))
                        hits.Add(new(phrase.Number,p.Column,p.Position,1));
                if(hits.Count>0)result[id]=hits;
            }
            return result;
        }
        if(phrase.Terms.Count==1 && phrase.Terms[0].Length==1 && phrase.PrefixTerms.Count==1 && !phrase.TokenData)
        {
            string term=phrase.Terms[0][0];int characters=phrase.Five?Encoding.UTF8.GetString(FtsIndex.Bytes(term)).EnumerateRunes().Count():term.Length,ix=Array.IndexOf(phrase.PrefixIndexes,characters)+1;
            var entries=ix>0?index.Terms.Where(p=>p.Key.Language==language && p.Key.Index==ix && p.Key.Term==term):index.Terms.Where(p=>p.Key.Language==language && p.Key.Index==0 && p.Key.Term.StartsWith(term,StringComparison.Ordinal));
            foreach(var entry in entries)foreach(var (id,positions) in entry.Value)foreach(var p in positions)
            {
                if(phrase.Columns is not null && !phrase.Columns.Contains(p.Column) || phrase.Initial && p.Position!=0)continue;
                if(!result.TryGetValue(id,out var hits))result[id]=hits=[];hits.Add(new(phrase.Number,p.Column,p.Position,1));
            }
            foreach(var hits in result.Values)if(hits.Count>1){hits.Sort(static(a,b)=>a.Column!=b.Column?a.Column.CompareTo(b.Column):a.Start.CompareTo(b.Start));int write=1;for(int read=1;read<hits.Count;read++)if(hits[read]!=hits[write-1])hits[write++]=hits[read];if(write<hits.Count)hits.RemoveRange(write,hits.Count-write);}
            return result;
        }
        for(int t=0;t<phrase.Terms.Count;t++)
        {
            Dictionary<long,HashSet<FtsPosition>> matches=[];
            foreach(string alternative in phrase.Terms[t])
            {
                string term=alternative;if(phrase.TokenData && term.IndexOf('\0') is int zero && zero>=0)term=term[..zero];bool prefix=phrase.PrefixTerms.Contains(t);
                IEnumerable<KeyValuePair<FtsKey,SortedDictionary<long,List<FtsPosition>>>> entries;
                int characters=prefix && phrase.Five?Encoding.UTF8.GetString(FtsIndex.Bytes(term)).EnumerateRunes().Count():term.Length;
                int prefixIndex=prefix?Array.IndexOf(phrase.PrefixIndexes,characters)+1:0;
                if(prefix && prefixIndex>0)entries=index.Terms.TryGetValue(new(language,prefixIndex,term),out var prefixDocs)?[new(new(language,prefixIndex,term),prefixDocs)]:[];
                else if(prefix || phrase.TokenData)entries=index.Terms.Where(p=>p.Key.Language==language && p.Key.Index==0 && p.Key.Term.StartsWith(term,StringComparison.Ordinal) && (prefix || p.Key.Term.Length==term.Length || p.Key.Term[term.Length]=='\0'));
                else entries=index.Terms.TryGetValue(new(language,0,term),out var docs)?[new(new(language,0,term),docs)]:[];
                foreach(var entry in entries)foreach(var (id,positions) in entry.Value)
                {if(!matches.TryGetValue(id,out var set))matches[id]=set=[];foreach(var pos in positions)if(phrase.Columns is null || phrase.Columns.Contains(pos.Column))set.Add(pos);}
            }
            if(t==0){foreach(var (id,positions) in matches){var hits=positions.Where(p=>!phrase.Initial || p.Position==0).Select(p=>new FtsHit(phrase.Number,p.Column,p.Position,phrase.Terms.Count)).ToList();if(hits.Count>0)result[id]=hits;}}
            else foreach(long id in result.Keys.ToArray()){if(!matches.TryGetValue(id,out var positions)){result.Remove(id);continue;}result[id].RemoveAll(h=>!positions.Contains(new(h.Column,h.Start+t)));if(result[id].Count==0)result.Remove(id);}
        }
        return result;
    }
    private static Dictionary<long,List<FtsHit>> MatchExactPhrase(FtsPhrase phrase,FtsIndex index,int language,
        SortedDictionary<long,List<FtsPosition>> docs,Dictionary<long,List<FtsHit>> result)
    {
        // fts3DoclistPhraseMerge intersects sorted positions before
        // publishing matches. Borrow each token's existing postings and
        // retain only complete phrase hits, not a map of partial hits plus
        // a copied key vector and removal closure for every token/row.
        var tokens=new SortedDictionary<long,List<FtsPosition>>[phrase.Terms.Count];tokens[0]=docs;
        for(int token=1;token<phrase.Terms.Count;token++)
            if(!index.Terms.TryGetValue(new(language,0,phrase.Terms[token][0]),out tokens[token]!))return result;
        var rowPositions=new List<FtsPosition>[tokens.Length];
        foreach(var (id,positions) in docs)
        {
            bool present=true;
            for(int token=1;token<tokens.Length;token++)if(!tokens[token].TryGetValue(id,out rowPositions[token]!)){present=false;break;}
            if(!present)continue;
            List<FtsHit>? hits=null;
            foreach(var p in positions)
            {
                if(phrase.Columns is not null && !phrase.Columns.Contains(p.Column) || phrase.Initial && p.Position!=0)continue;
                bool matched=true;
                for(int token=1;token<tokens.Length;token++)
                {
                    var next=rowPositions[token];int lo=0,hi=next.Count,target=p.Position+token;
                    while(lo<hi){int mid=lo+((hi-lo)>>1);var q=next[mid];if(q.Column<p.Column || q.Column==p.Column && q.Position<target)lo=mid+1;else hi=mid;}
                    if(lo==next.Count || next[lo].Column!=p.Column || next[lo].Position!=target){matched=false;break;}
                }
                if(matched)(hits??=new(positions.Count)).Add(new(phrase.Number,p.Column,p.Position,phrase.Terms.Count));
            }
            if(hits is not null)result[id]=hits;
        }
        return result;
    }
}
