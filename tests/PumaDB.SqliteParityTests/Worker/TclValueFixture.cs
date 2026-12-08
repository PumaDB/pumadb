using PumaDB.Core;
using PumaDB.Api;
using PumaDB.Values;
using System.Text.Json;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private int _testFunctionCounter;

    private void RegisterFunctionV2Fixture(string database, JsonElement request)
    {
        string name=request.GetProperty("name").GetString()!;
        int arity=request.GetProperty("arity").GetInt32();
        string kind=request.GetProperty("kind").GetString()!;
        string destroy=request.GetProperty("destroy").GetString()!;
        var key=(database,name,arity);
        if(kind=="delete")
        {
            if(_callbacks.Remove(key,out var prior))prior.Dispose();
        }
        else
        {
            // test1.c's cf2Func/Step/Final are empty; only its destructor
            // invokes Tcl. Registration and destruction are real API calls.
            Action<object?>? cleanup=destroy.Length==0?null:_=>
                Callback(new {kind="function",callback=destroy,args=Array.Empty<Cell>()});
            _callbacks[key]=kind=="scalar"?
                _databases[database].RegisterScalar(name,arity,(_,_)=>{},destroy:cleanup):
                _databases[database].RegisterAggregate(name,arity,()=>new EmptyFixtureAggregate(),destroy:cleanup);
        }
        Send(new {kind="result",code=0});
    }

    private sealed class EmptyFixtureAggregate : AggregateFunction
    {
        public override void Step(FunctionContext context,ReadOnlySpan<SqlValue> arguments) { }
        public override void Finish(FunctionContext context) { }
    }

    private void RegisterFunctionBoundaryFixture(string database)
    {
        var db=_databases[database];
        // C accepts five invalid scalar/aggregate callback combinations that
        // separate managed registration methods cannot express. Their public
        // counterpart is rejection of a missing callback/factory.
        foreach(Action missing in new Action[] {
            () => db.RegisterScalar("tx",1,null!),
            () => db.RegisterAggregate("tx",1,null!),
            () => db.RegisterWindow("tx",1,null!) })
        {
            try { missing(); throw new InvalidDataException("Missing callback was accepted"); }
            catch(ArgumentNullException) { }
        }
        string suffix=string.Concat(Enumerable.Repeat("_123456789",25));
        foreach(var invalid in new[]{("tx",-2),("tx",32768),("funcxx"+suffix,1)})
        {
            try { db.RegisterScalar(invalid.Item1,invalid.Item2,(_,_)=>{});throw new InvalidDataException("Invalid function signature was accepted"); }
            catch(EngineException error)when(error.Code==ResultCode.Misuse) { }
        }
        db.Limits.Set(LimitCategory.FunctionArguments,1_000_000);
        string name="nullx"+suffix;int count=db.Limits[LimitCategory.FunctionArguments];
        _callbacks[(database,name,count)]=db.RegisterScalar(name,count,(_,_)=>{});
        Send(new {kind="result",code=0});
    }

    private void RegisterTestFunction(string database, string function)
    {
        var db = _databases[database];
        void Register(string name, int count, ScalarFunction callback)
        { _callbacks[(database, name, count)] = db.RegisterScalar(name, count, callback); }
        Register(function, -1, (context, args) =>
        {
            for (int i = 0; i + 1 < args.Length; i += 2)
            {
                var value = args[i + 1];
                switch (args[i].GetText().ToLowerInvariant())
                {
                    case "int": context.SetResult(unchecked((int)value.ToInteger())); break;
                    case "int64": context.SetResult(value.ToInteger()); break;
                    case "double": context.SetResult(value.ToReal()); break;
                    case "null": context.SetNull(); break;
                    case "value": context.SetResult(args[checked(i + (int)value.ToInteger())]); break;
                    case "string":
                        if (value.Type == StorageClass.Null) context.SetNull();
                        else context.SetText(SqlitePrintf.ZeroTerminated(value.Cast(Affinity.Text).Bytes));
                        break;
                    default: context.SetError(ResultCode.Error, "first argument should be one of: int int64 string double null value"); return;
                }
            }
        });
        Register("test_auxdata", -1, (context, args) =>
        {
            byte[] text = new byte[Math.Max(0, args.Length * 2)];
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].Type == StorageClass.Null) continue;
                string value = args[i].GetText().Split('\0')[0];
                string? previous = context.GetAuxData<string>(i);
                if (previous is not null && previous != value) throw new InvalidDataException("Auxiliary value changed without invalidation");
                text[i * 2] = (byte)(previous is null ? '0' : '1'); text[i * 2 + 1] = (byte)' ';
                if (_ftsFaultVfs is null) context.SetAuxData(i, value);
                else
                {
                    _ftsFaultVfs.Faults.Hit("auxdata-create");
                    _faultAuxDataOwners++;
                    bool released = false;
                    void Release(string _)
                    {
                        if (released) throw new InvalidDataException("Auxiliary data released twice");
                        released = true; _faultAuxDataOwners--;
                    }
                    try { context.SetAuxData(i, value, Release); }
                    catch { if (!released) Release(value); throw; }
                    // A callback failure after transfer must destroy the real
                    // statement-owned auxiliary value during error cleanup.
                    _ftsFaultVfs.Faults.Hit("auxdata-transferred");
                }
            }
            context.SetText(text.AsSpan(0, Math.Max(0, text.Length - 1)));
        });
        Register("test_error", -1, (context, args) => context.SetError(args.Length == 2 ? (ResultCode)args[1].ToInteger() : ResultCode.Error,
            args[0].Type == StorageClass.Null ? "" : args[0].GetText().Split('\0')[0]));
        Register("test_isolation", 2, (context, args) =>
        {
            for (int i = 0; i < 2; i++) { _ = args[0].Cast(Affinity.Text, NativeUtf16); _ = args[0].GetText(); }
            context.SetResult(args[1]);
        });
        Register("test_frombind", -1, (context, args) =>
        {
            long bits = 0;
            for (int i = 0; i < Math.Min(63, args.Length); i++) if (args[i].FromBind) bits |= 1L << i;
            context.SetResult(bits);
        });
        Register("test_destructor", 1, (context, args) => context.SetResult(args[0].Cast(Affinity.Text).OwnedCopy()));
        Register("test_destructor16", 1, (context, args) => context.SetResult(args[0].Cast(Affinity.Text, NativeUtf16).OwnedCopy()));
        Send(new { kind = "result", code = 0 });
    }

    private void RegisterTestSubtypes(string database)
    {
        var db=_databases[database];
        _callbacks[(database,"test_getsubtype",1)]=db.RegisterScalar("test_getsubtype",1,
            (context,args)=>context.SetResult(args[0].Subtype),FunctionFlags.Subtype);
        _callbacks[(database,"test_setsubtype",2)]=db.RegisterScalar("test_setsubtype",2,
            (context,args)=>{context.SetResult(args[0]);context.SetSubtype(unchecked((byte)args[1].ToInteger()));},
            FunctionFlags.Subtype|FunctionFlags.ResultSubtype);
        Send(new {kind="result",code=0});
    }

    private void RegisterTestValueConversions(string database)
    {
        foreach (string name in new[] { "add_text_type", "add_int_type", "add_real_type" })
        {
            var key = (database, name, 1);
            _callbacks.TryGetValue(key, out var previous);
            // test1.c requests a converted representation, then returns the
            // original value. Managed SqlValue is immutable; these public
            // conversions must likewise preserve its original storage class.
            _callbacks[key] = _databases[database].RegisterScalar(name, 1, (context, arguments) =>
            {
                switch (name)
                {
                    case "add_text_type": _ = arguments[0].GetText(); break;
                    case "add_int_type": _ = arguments[0].ToInteger(); break;
                    case "add_real_type": _ = arguments[0].ToReal(); break;
                }
                context.SetResult(arguments[0]);
            });
            previous?.Dispose();
        }
        foreach(string name in new[]{"counter1","counter2"})
        {
            var key=(database,name,-1);
            _callbacks.TryGetValue(key,out var previous);
            _callbacks[key]=_databases[database].RegisterScalar(name,-1,
                (context,args)=>context.SetResult(_testFunctionCounter++),
                name=="counter2"?FunctionFlags.Deterministic:FunctionFlags.None);
            previous?.Dispose();
        }
        var intrealKey=(database,"intreal",1);
        _callbacks.TryGetValue(intrealKey,out var oldIntreal);
        // Native MEM_IntReal is a private representation. The retained public
        // contract is REAL storage class with the integer-converted value.
        _callbacks[intrealKey]=_databases[database].RegisterScalar("intreal",1,
            (context,args)=>context.SetResult((double)args[0].ToInteger()));
        oldIntreal?.Dispose();
        var coalesceKey=(database,"x_coalesce",-1);
        _callbacks.TryGetValue(coalesceKey,out var oldCoalesce);
        _callbacks[coalesceKey]=_databases[database].RegisterScalar("x_coalesce",-1,(context,args)=>
        {
            foreach(var value in args)if(value.Type!=StorageClass.Null){context.SetResult(value.Cast(Affinity.Text));break;}
        });
        oldCoalesce?.Dispose();
        var execKey = (database, "x_sqlite_exec", 1);
        _callbacks.TryGetValue(execKey, out var oldExec);
        _callbacks[execKey] = _databases[database].RegisterScalar("x_sqlite_exec", 1, (context, args) =>
        {
            // test1.c accumulates cells and deliberately ignores the nested
            // execution result. Keep empty-result NULL and embedded NUL rules.
            var text = new System.Text.StringBuilder();
            bool any = false;
            _databases[database].TryExecute(args[0].GetText(), (row, _) =>
            {
                foreach (var value in row)
                {
                    string cell = value.Type == StorageClass.Null ? "NULL" : value.Cast(Affinity.Text).GetText();
                    int nul = cell.IndexOf('\0');
                    if (nul >= 0) cell = cell[..nul];
                    if (text.Length != 0) text.Append(' ');
                    text.Append(cell);
                    any = true;
                }
                return true;
            });
            if (any) context.SetText(text.ToString());
        });
        oldExec?.Dispose();
        var db = _databases[database];
        _callbacks[(database, "tkt2213func", 1)] = db.RegisterScalar("tkt2213func", 1, (context, args) =>
        {
            // test1.c repeats conversion on the same value and returns a copy.
            // Owned spans replace native NUL-termination/destructor flags.
            var text = args[0].Cast(Affinity.Text);
            byte[] copy = text.Bytes.ToArray();
            if (!copy.AsSpan().SequenceEqual(args[0].Cast(Affinity.Text).Bytes) ||
                !copy.AsSpan().SequenceEqual(args[0].Cast(Affinity.Text).Bytes))
                throw new InvalidDataException("Repeated value conversion changed content");
            context.SetResult(SqlValue.FromText(copy));
        });
        foreach (var pair in new[] { ("hex_to_utf16be", TextEncoding.Utf16BigEndian), ("hex_to_utf16le", TextEncoding.Utf16LittleEndian) })
            _callbacks[(database, pair.Item1, 1)] = db.RegisterScalar(pair.Item1, 1,
                (context, args) => context.SetResult(SqlValue.FromText(Convert.FromHexString(args[0].GetText()), pair.Item2)));
        RegisterFloatingReference(database);
        Send(new { kind = "result", code = 0, value = (int)ResultCode.Ok });
    }
}
