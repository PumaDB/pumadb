using PumaDB.Core;
using PumaDB.Values;
using System.Runtime.CompilerServices;

namespace PumaDB.Vm;

internal sealed partial class ProjectionProgram
{
    // vdbe.c arithmetic: integer first; REAL promotion/coercion belongs to the
    // existing value helpers. Scratch is private to a live execution, never a
    // template. No output register is committed until speculation succeeds.
    // Source is a one-based original register for unchanged inputs/copies.
    // It fits the existing slot's padding and preserves bind/no-change flags
    // without carrying full SqlValue metadata through arithmetic operations.
    private struct IntegerSlot { internal long Value; internal int Source; internal bool Null; }
    private int[]? _integerInputs;
    private IntegerSlot[]? _integers;
    private bool _integerReady;
    internal int RegisterCount=>_registerCount;
    internal bool HasIntegerLane=>_integerInputs is not null;
    private void PrepareIntegerLane(bool template)
    {
        if(_operations.Length<6 || _operations.Length>64 || _registerCount>128)return;
        foreach(var operation in _operations)
            if(operation.Code is Code.Function or Code.Concat)return;
        int count=_rowid?1:0;
        foreach(bool required in RequiredColumns)if(required)count++;
        var inputs=new int[count];int at=0;
        for(int i=0;i<_columnCount;i++)if(RequiredColumns[i])inputs[at++]=_columnStart+i;
        if(_rowid)inputs[at++]=_columnStart+_columnCount;
        _integerInputs=inputs;
        if(!template)_integers=new IntegerSlot[_registerCount];
    }
    private void StartIntegerLane()
    {
        if(_integers is null)return;_integerReady=true;
        foreach(var constant in _constants)Load(constant.Register);
        foreach(var parameter in _parameters)Load(parameter.Register);
        void Load(int register)
        {
            var value=_registers[register];
            if(value.Type is not (StorageClass.Integer or StorageClass.Null) || value.Subtype!=0){_integerReady=false;return;}
            _integers[register]=new(){Value=value.Type==StorageClass.Integer?value.Integer:0,Source=register+1,Null=value.Type==StorageClass.Null};
        }
    }
    // This small bounded interpreter otherwise remains in instrumented Tier0
    // across complete short queries, even after the generic loop has tiered.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private bool TryExecuteIntegers()
    {
        if(!_integerReady)return false;
        WorkDiagnostics.Count(WorkCounter.NumericAttempts);
        var slots=_integers!;
        foreach(int input in _integerInputs!)
        {
            ref readonly var value=ref _registers[input];
            if(value.Type is not (StorageClass.Integer or StorageClass.Null) || value.Subtype!=0)
            {WorkDiagnostics.Count(WorkCounter.NumericFallbacks);return false;}
            slots[input]=new(){Value=value.Type==StorageClass.Integer?value.Integer:0,Source=input+1,Null=value.Type==StorageClass.Null};
        }
        foreach(var operation in _operations)
        {
            var a=slots[operation.Left];var b=slots[operation.Right];long value=0;
            if(operation.Code==Code.Copy){slots[operation.Destination]=a;continue;}
            if(a.Null || b.Null){slots[operation.Destination]=new(){Null=true};continue;}
            bool success=true;
            switch(operation.Code)
            {
                case Code.Add:success=IntegerArithmetic.TryAdd(a.Value,b.Value,out value);break;
                case Code.Subtract:success=IntegerArithmetic.TrySubtract(a.Value,b.Value,out value);break;
                case Code.Multiply:success=IntegerArithmetic.TryMultiply(a.Value,b.Value,out value);break;
                case Code.Divide:
                    if(b.Value==0){slots[operation.Destination]=new(){Null=true};continue;}
                    if(a.Value==long.MinValue && b.Value==-1)success=false;else value=a.Value/b.Value;
                    break;
                case Code.Remainder:
                    if(b.Value==0){slots[operation.Destination]=new(){Null=true};continue;}
                    value=b.Value==-1?0:a.Value%b.Value;break;
                case Code.Equal:value=a.Value==b.Value?1:0;break;
                case Code.NotEqual:value=a.Value!=b.Value?1:0;break;
                case Code.Less:value=a.Value<b.Value?1:0;break;
                case Code.LessEqual:value=a.Value<=b.Value?1:0;break;
                case Code.Greater:value=a.Value>b.Value?1:0;break;
                case Code.GreaterEqual:value=a.Value>=b.Value?1:0;break;
            }
            if(!success){WorkDiagnostics.Count(WorkCounter.NumericFallbacks);return false;}
            slots[operation.Destination]=new(){Value=value};
        }
        foreach(int output in _outputs)
        {
            var slot=slots[output];
            _registers[output]=slot.Source!=0?_registers[slot.Source-1]:slot.Null?SqlValue.Null:SqlValue.FromInteger(slot.Value);
        }
        WorkDiagnostics.Count(WorkCounter.NumericOperations,_operations.Length);
        return true;
    }
}
