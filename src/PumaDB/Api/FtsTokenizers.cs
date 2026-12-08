using PumaDB.Core;
using PumaDB.Extensions;
using PumaDB.Schema;
using PumaDB.Values;
namespace PumaDB.Api;
[Flags] public enum FtsTokenizeFlags { Query=1,Prefix=2,Document=4,Auxiliary=8 }
[Flags] public enum FtsTokenFlags { None=0,Colocated=1 }
public readonly record struct FtsTokenizeContext(FtsTokenizeFlags Flags,string? Locale=null,int LanguageId=0);
public delegate void FtsTokenCallback(ReadOnlySpan<byte> token,int startByte,int endByte,FtsTokenFlags flags);
public abstract class FtsTokenizer:IDisposable
{
    public abstract void Tokenize(ReadOnlySpan<byte> text,FtsTokenizeContext context,FtsTokenCallback emit);
    public virtual void Dispose(){}
}
public sealed partial class Database
{
    internal long FtsCursorSequence;
    private sealed class TokenizerRegistration(Func<IReadOnlyList<string>,FtsTokenizer> factory,Action? destroy)
    {internal readonly Func<IReadOnlyList<string>,FtsTokenizer> Factory=factory;internal Action? Destroy=destroy;internal bool Active=true;internal int References;}
    private Dictionary<string,TokenizerRegistration>? _tokenizers;
    internal bool TestHasFtsTokenizer(string name)=>_tokenizers?.ContainsKey(name)==true ||
        name.ToLowerInvariant() is "unicode61" or "ascii" or "porter" or "trigram";
    /// <summary>Create an owned tokenizer. Dispose it after use; serialize calls with this connection.</summary>
    public FtsTokenizer CreateFtsTokenizer(string name,IReadOnlyList<string>? arguments=null,bool fts5=true)
    {lock(Gate){CheckOpen();return OpenTokenizer(name,arguments??[],fts5);}}
    public CallbackRegistration RegisterFtsTokenizer(string name,Func<IReadOnlyList<string>,FtsTokenizer> factory,Action? destroy=null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);ArgumentNullException.ThrowIfNull(factory);
        lock(Gate)
        {
            CheckOpen();CheckRegistrationChange();_tokenizers??=new(SchemaNames.Comparer);
            if(_tokenizers.Remove(name,out var old))RetireTokenizer(old);
            var registration=new TokenizerRegistration(factory,destroy);_tokenizers.Add(name,registration);
            return new(()=>{lock(Gate){if(_tokenizers.GetValueOrDefault(name)==registration){CheckRegistrationChange();_tokenizers.Remove(name);RetireTokenizer(registration);}}});
        }
    }
    private void RetireTokenizer(TokenizerRegistration registration)
    {registration.Active=false;if(registration.References==0){var destroy=registration.Destroy;registration.Destroy=null;if(destroy is not null)ReleaseCallback(destroy);}}
    internal FtsTokenizer OpenTokenizer(string name,IReadOnlyList<string> arguments,bool fts5)
    {
        if(_tokenizers?.TryGetValue(name,out var registered)==true)
        {var instance=VirtualCall(()=>registered.Factory(arguments))??throw new EngineException(ResultCode.Error,"Tokenizer factory returned null");registered.References++;return new TokenizerLease(this,registered,instance);}
        return BuiltinFtsTokenizer.Create(name,arguments,fts5,this);
    }
    private sealed class TokenizerLease(Database database,TokenizerRegistration registration,FtsTokenizer tokenizer):FtsTokenizer
    {
        private bool _disposed;
        public override void Tokenize(ReadOnlySpan<byte> text,FtsTokenizeContext context,FtsTokenCallback emit)
        {
            ObjectDisposedException.ThrowIf(_disposed,this);
            database.CheckOpen();
            int length=text.Length;
            try{database.CallbackDepth++;tokenizer.Tokenize(text,context,(token,start,end,flags)=>{if(start<0 || end<start || end>length || (flags&~FtsTokenFlags.Colocated)!=0)throw new EngineException(ResultCode.Error,"invalid tokenizer output");emit(token,start,end,flags);});}
            catch(Exception e)when(!IsEngineFailure(e)){throw new EngineException(e is OperationCanceledException?ResultCode.Interrupt:ResultCode.Error,"Tokenizer failed: "+e.Message,e);}
            finally{database.CallbackDepth--;}
        }
        public override void Dispose(){if(_disposed)return;_disposed=true;try{database.VirtualCall(tokenizer.Dispose);}finally{if(--registration.References==0 && !registration.Active)database.RetireTokenizer(registration);}}
    }
    private void CloseTokenizers(){if(_tokenizers is not null){foreach(var item in _tokenizers.Values)RetireTokenizer(item);_tokenizers.Clear();}}
}
