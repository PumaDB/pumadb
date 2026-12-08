using PumaDB.Core;
using PumaDB.Extensions;
using PumaDB.Schema;
using PumaDB.Values;
namespace PumaDB.Api;
public readonly record struct FtsMatchInstance(int Phrase,int Column,int TokenOffset);
public sealed record FtsPhraseMatch(long RowId,IReadOnlyList<FtsMatchInstance> Instances);
public delegate SqlValue FtsExtensionFunction(FtsFunctionContext context,ReadOnlySpan<SqlValue> arguments);
/// <summary>Managed Fts5ExtensionApi. Valid only during an auxiliary callback.</summary>
public sealed class FtsFunctionContext
{
    private readonly FtsTable.Cursor _cursor;
    private readonly object _identity;
    private bool _active=true;
    internal FtsFunctionContext(FtsTable.Cursor cursor,object identity,object? userData){_cursor=cursor;_identity=identity;UserData=userData;}
    private void Check(){if(!_active)throw new InvalidOperationException("FTS callback context has expired.");}
    internal void Deactivate()=>_active=false;
    public object? UserData{get;}
    public Database Database{get{Check();return _cursor.Table.Db;}}
    public long RowId{get{Check();return _cursor.RowId;}}
    public int ColumnCount{get{Check();return _cursor.Table.Count;}}
    public int PhraseCount{get{Check();return _cursor.Query?.Phrases.Count??0;}}
    public long RowCount{get{Check();return _cursor.Table.Totals()[0];}}
    public int PhraseSize(int phrase){Check();return _cursor.Query!.Phrases[phrase].Terms.Count;}
    public long ColumnSize(int column=-1){Check();var sizes=_cursor.Table.Sizes(RowId);return column<0?sizes.Sum():sizes[column];}
    public long ColumnTotalSize(int column=-1)
    {
        Check();
        // Totals also stores private bookkeeping after the column counts.
        // As in fts5ApiColumnTotalSize, validate the public column boundary
        // before reading that array. A negative index means all columns.
        if(column>=_cursor.Table.Count)throw new ArgumentOutOfRangeException(nameof(column));
        var totals=_cursor.Table.Totals();return column<0?totals.Skip(1).Take(ColumnCount).Sum():totals[column+1];
    }
    public SqlValue ColumnValue(int column){Check();return _cursor.Values[column].OwnedCopy();}
    public string? ColumnLocale(int column){Check();return _cursor.Table.Locale(RowId,column);}
    public IReadOnlyList<FtsMatchInstance> Instances{get{Check();return _cursor.Hits.OrderBy(h=>h.Column).ThenBy(h=>h.Start).ThenBy(h=>h.Phrase).Select(h=>new FtsMatchInstance(h.Phrase,h.Column,h.Start)).ToArray();}}
    /// <summary>Returns matching columns in ascending order, including columns
    /// retained by a contentless detail=column index that has no token offsets.</summary>
    public IReadOnlyList<int> PhraseColumns(int phrase)
    {
        Check();if((uint)phrase>=(uint)PhraseCount)throw new ArgumentOutOfRangeException(nameof(phrase));
        return _cursor.ColumnHits.Where(hit=>hit.Phrase==phrase).Select(hit=>hit.Column).Distinct().Order().ToArray();
    }
    public IReadOnlyList<FtsPhraseMatch> QueryPhrase(int phrase)
    {Check();return FtsQuery.Match(_cursor.Query!.Phrases[phrase],_cursor.SearchIndex!,0).OrderBy(p=>p.Key).Select(p=>new FtsPhraseMatch(p.Key,p.Value.Select(h=>new FtsMatchInstance(h.Phrase,h.Column,h.Start)).ToArray())).ToArray();}
    /// <summary>Visits matches for one phrase in rowid order. Return false to stop.
    /// Each borrowed context expires when its callback returns.</summary>
    public void QueryPhrase(int phrase,Func<FtsFunctionContext,bool> callback)
    {
        Check();ArgumentNullException.ThrowIfNull(callback);
        if((uint)phrase>=(uint)PhraseCount)throw new ArgumentOutOfRangeException(nameof(phrase));
        var cursor=_cursor.OpenPhrase(phrase);
        try
        {
            while(!cursor.Eof)
            {
                var context=new FtsFunctionContext(cursor,_identity,UserData);
                bool next;
                try{next=callback(context);}finally{context.Deactivate();}
                if(!next)break;
                cursor.Next();
            }
        }
        finally{cursor.Reset();}
    }
    public void Tokenize(ReadOnlySpan<byte> text,FtsTokenCallback emit,string? locale=null)
    {Check();_cursor.Table.Tokenizer.Tokenize(text,new(FtsTokenizeFlags.Auxiliary,locale),emit);}
    public byte[] QueryToken(int phrase,int token)
    {Check();return FtsIndex.Bytes(_cursor.Query!.Phrases[phrase].Terms[token][0]);}
    public byte[] InstanceToken(int instance,int token)
    {
        Check();var hits=_cursor.Hits.OrderBy(h=>h.Column).ThenBy(h=>h.Start).ThenBy(h=>h.Phrase).ToArray();var hit=hits[instance];if(token<0 || token>=hit.Length)throw new ArgumentOutOfRangeException(nameof(token));
        var phrase=_cursor.Query!.Phrases[hit.Phrase];bool Matches(string candidate)=>phrase.Terms[token].Any(term=>{int zero=phrase.TokenData?term.IndexOf('\0'):-1;if(zero>=0)term=term[..zero];return candidate.StartsWith(term,StringComparison.Ordinal) && (phrase.PrefixTerms.Contains(token) || candidate.Length==term.Length || phrase.TokenData && candidate[term.Length]=='\0');});
        if(_cursor.Table.Config.Detail=="full")foreach(var entry in _cursor.InstanceIndex.Terms)if(entry.Key.Index==0 && Matches(entry.Key.Term) && entry.Value.TryGetValue(RowId,out var positions) && positions.Contains(new(hit.Column,hit.Start+token)))return FtsIndex.Bytes(entry.Key.Term);
        byte[]? found=null;int position=-1;_cursor.Table.Tokenizer.Tokenize(_cursor.Values[hit.Column].Cast(Affinity.Text).Bytes,new(_cursor.Table.Config.Detail=="full"?FtsTokenizeFlags.Auxiliary:FtsTokenizeFlags.Document,ColumnLocale(hit.Column)),(term,start,end,flags)=>{if((flags&FtsTokenFlags.Colocated)==0)position++;if(position==hit.Start+token && Matches(FtsIndex.Key(term)))found=term.ToArray();});
        if(found is not null)
        {
            // Reduced-detail positions come from current content, but token
            // data still belongs to the stored index. A shadow content edit
            // must not invent an origin token absent from that row's postings.
            if(phrase.TokenData && _cursor.Table.Config.Detail!="full" &&
                (!_cursor.InstanceIndex.Terms.TryGetValue(new(0,0,FtsIndex.Key(found)),out var docs) || !docs.ContainsKey(RowId)))return [];
            return found;
        }
        throw new EngineException(ResultCode.Range,"instance token is unavailable");
    }
    public T? GetAuxData<T>(bool clear=false) where T:class
    {Check();if(!_cursor.AuxData.TryGetValue(_identity,out var state))return null;if(clear)_cursor.AuxData.Remove(_identity);return state.Value as T;}
    public void SetAuxData<T>(T? value,Action<T>? destroy=null) where T:class
    {Check();if(_cursor.AuxData.Remove(_identity,out var old) && old.Destroy is not null)Database.ReleaseCallback(()=>old.Destroy(old.Value));if(value is not null)_cursor.AuxData[_identity]=(value,destroy is null?null:v=>destroy((T)v));}
}
internal sealed class FtsFunctionRegistration(FtsExtensionFunction function,object? userData,Action<object?>? destroy)
{internal readonly FtsExtensionFunction Function=function;internal readonly object? UserData=userData;internal Action<object?>? Destroy=destroy;internal bool Active=true;}
public sealed partial class Database
{
    private Dictionary<string,FtsFunctionRegistration>? _ftsFunctions;
    public CallbackRegistration RegisterFtsFunction(string name,FtsExtensionFunction function,object? userData=null,Action<object?>? destroy=null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);ArgumentNullException.ThrowIfNull(function);
        lock(Gate)
        {
            CheckOpen();CheckRegistrationChange();_ftsFunctions??=new(SchemaNames.Comparer);if(_ftsFunctions.Remove(name,out var old))RetireFtsFunction(old);
            var registration=new FtsFunctionRegistration(function,userData,destroy);_ftsFunctions[name]=registration;InvalidateRegistrations();
            return new(()=>{lock(Gate){if(_ftsFunctions.GetValueOrDefault(name)==registration){CheckRegistrationChange();_ftsFunctions.Remove(name);RetireFtsFunction(registration);InvalidateRegistrations();}}});
        }
    }
    private void RetireFtsFunction(FtsFunctionRegistration f){f.Active=false;var destroy=f.Destroy;f.Destroy=null;if(destroy is not null)ReleaseCallback(()=>destroy(f.UserData));}
    internal FtsFunctionRegistration? FindFtsFunction(string name)=>_ftsFunctions?.GetValueOrDefault(name);
    internal SqlValue InvokeFtsFunction(FtsFunctionRegistration registration,FtsTable.Cursor cursor,ReadOnlySpan<SqlValue> arguments)
    {
        if(!registration.Active)throw new EngineException(ResultCode.Error,"FTS function registration has expired");var context=new FtsFunctionContext(cursor,registration,registration.UserData);
        try{CallbackDepth++;return registration.Function(context,arguments);}
        catch(Exception error)when(!IsEngineFailure(error)){throw new EngineException(error is OperationCanceledException?ResultCode.Interrupt:ResultCode.Error,"FTS callback failed: "+error.Message,error);}
        finally{CallbackDepth--;context.Deactivate();}
    }
    private void CloseFtsFunctions(){if(_ftsFunctions is not null){foreach(var f in _ftsFunctions.Values)RetireFtsFunction(f);_ftsFunctions.Clear();}}
}
