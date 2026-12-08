using System.Diagnostics;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Api;

public sealed partial class Statement
{
    // Built-in FTS and RTREE operations already hold their connection's recursive
    // gate. Batch binding and cleanup under that existing ownership. Step,
    // reprepare, authorization, tracing and normal statement scopes remain
    // the same. These methods are never used for application-owned statements.
    // Like SQLITE_STATIC, module input bytes remain valid through Step and
    // ResetModule. Preserve Borrowed so callbacks taking OwnedCopy detach them.
    internal ResultCode BindModuleValues(ReadOnlySpan<SqlValue> values)
    {
        Debug.Assert(ModuleOwned && Monitor.IsEntered(_database.Gate));
        for(int i=0;i<values.Length;i++)
        {
            ResultCode code=BindingStatus(i+1);if(code!=ResultCode.Ok)return code;
            var value=values[i];
            if(Program.BindingSensitive && (value.Type!=StorageClass.Integer || Bindings[i].Type!=StorageClass.Integer || Bindings[i].Integer!=value.Integer))BindingsChanged=true;
            Bindings[i]=SqlValue.Null;
            if(value.ByteLength>_database.Limits.ValueLength)return ResultCode.TooBig;
            Bindings[i]=value.WithFromBind();
        }
        return ResultCode.Ok;
    }
    internal void ResetModule()
    {
        Debug.Assert(ModuleOwned && Monitor.IsEntered(_database.Gate));
        _=ResetLocked();
        if(_disposed || _executing || _database.RestrictedCallback)return;
        Array.Clear(Bindings);BindingsChanged|=Program.BindingSensitive;
    }
}
