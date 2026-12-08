using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Vm;

// func.c SumCtx: preserve integer overflow and approximate state across inverse
// steps. Large integers enter compensated summation in exactly representable parts.
internal struct SumAccumulator
{
    private long _integer, _count;
    private double _sum, _error;
    private bool _approximate, _overflow;
    private void AddReal(double value)
    {
        double sum=_sum, next=sum+value;
        _error+=Math.Abs(sum)>Math.Abs(value)?(sum-next)+value:(value-next)+sum;
        _sum=next;
    }
    private void AddInteger(long value)
    {
        if(value<=-4503599627370496L || value>=4503599627370496L)
        {long small=value%16384;AddReal(value-small);AddReal(small);}
        else AddReal(value);
    }
    private void Approximate()
    {
        _approximate=true;
        if(_integer<=-4503599627370496L || _integer>=4503599627370496L)
        {long small=_integer%16384;_sum=_integer-small;_error=small;}
        else {_sum=_integer;_error=0;}
    }
    internal void Step(in SqlValue input)
    {
        // sqlite3_value_numeric_type converts text, but leaves numeric Mem
        // cells in place. Borrow ordinary input cells instead of copying the
        // full value into and back out of NumericAffinity on every step.
        SqlValue converted;
        scoped ref readonly SqlValue value=ref input;
        if(input.Type==StorageClass.Text){converted=input.NumericAffinity();value=ref converted;}
        if(value.Type==StorageClass.Null)return;
        _count++;
        if(!_approximate)
        {
            if(value.Type!=StorageClass.Integer){Approximate();AddReal(value.ToReal());return;}
            long next=unchecked(_integer+value.Integer);
            if(((_integer^next)&(value.Integer^next))>=0){_integer=next;return;}
            _overflow=true;Approximate();AddInteger(value.Integer);return;
        }
        if(value.Type==StorageClass.Integer)AddInteger(value.Integer);
        else {_overflow=false;AddReal(value.ToReal());}
    }
    internal void Inverse(SqlValue value)
    {
        value=value.NumericAffinity();if(value.Type==StorageClass.Null)return;
        _count--;
        if(!_approximate)
        {
            long next=unchecked(_integer-value.Integer);
            if(((_integer^value.Integer)&(_integer^next))>=0){_integer=next;return;}
            _overflow=true;Approximate();
        }
        if(value.Type!=StorageClass.Integer)AddReal(-value.ToReal());
        else if(value.Integer==long.MinValue){AddInteger(long.MaxValue);AddInteger(1);}
        else AddInteger(-value.Integer);
    }
    internal SqlValue Value(string function)
    {
        double real=_approximate?_sum+(double.IsFinite(_error)?_error:0):_integer;
        return function switch
        {
            "total"=>SqlValue.FromReal(real),
            "avg"=>_count==0?SqlValue.Null:SqlValue.FromReal(real/_count),
            _=>_count==0?SqlValue.Null:_approximate
                ?_overflow?throw new EngineException(ResultCode.Error,"integer overflow"):SqlValue.FromReal(real)
                :SqlValue.FromInteger(_integer)
        };
    }
}
