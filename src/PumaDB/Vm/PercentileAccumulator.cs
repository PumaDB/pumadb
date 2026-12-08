using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Vm;

// func.c Percentile: append during aggregation; select the two required ranks
// at finalization. Windows keep one sorted array and use binary search/memmove
// for incoming and outgoing values instead of rebuilding each frame.
internal sealed class PercentileAccumulator(string name)
{
    private readonly double _maximum=name=="median"?0:name=="percentile"?100:1;
    private double[] _values=[];
    private int _count;
    private double _fraction;
    private bool _fractionValid,_keepSorted,_sorted=true;
    internal static bool IsFunction(string name)=>name is "median" or "percentile" or "percentile_cont" or "percentile_disc";
    internal void Step(SqlValue value,SqlValue fraction)
    {
        double p=Fraction(fraction);
        if(!_fractionValid){_fraction=p;_fractionValid=true;}
        else if(p-_fraction is < -0.001 or > 0.001)throw Error($"the fraction argument to {name}() is not the same for all input rows");
        Add(value);
    }
    // A literal/bound parameter cannot vary within one execution. Defer its
    // validation until the first row (even NULL), as percentStep does, so empty
    // groups still return NULL without evaluating an invalid fraction.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void StepConstant(in SqlValue value,in SqlValue fraction)
    {
        if(!_fractionValid){_fraction=Fraction(fraction);_fractionValid=true;}
        Add(value);
    }
    internal void ResetGroup(){_count=0;_fractionValid=false;_keepSorted=false;_sorted=true;}
    private double Fraction(SqlValue fraction)
    {
        if(_maximum==0)return 0.5;
        fraction=fraction.WithNumericType();double p=fraction.ToReal()/_maximum;
        if(fraction.Type is not (StorageClass.Integer or StorageClass.Real) || p<0 || p>1)
            throw Error($"the fraction argument to {name}() is not between 0.0 and {(_maximum==100?"100.0":"1.0")}");
        return p;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Add(in SqlValue value)
    {
        if(value.Type==StorageClass.Null)return;
        // percentStep accepts only numeric cells. The ordinary append needs
        // neither text conversion nor the sorted-window insertion machinery.
        double y;
        if(value.Type==StorageClass.Integer)y=value.Integer;
        else if(value.Type==StorageClass.Real){y=value.Real;if(!double.IsFinite(y))ThrowInfinite();}
        else {ThrowNonNumeric();return;}
        if(_count==_values.Length)Grow();
        if(_count==0 || !_sorted || y>=_values[_count-1])_values[_count++]=y;
        else if(_keepSorted)InsertSorted(y);
        else {_values[_count++]=y;_sorted=false;}
    }
    private void Grow()=>Array.Resize(ref _values,checked(_count*2+250));
    private void InsertSorted(double y)
    {
        int i=Array.BinarySearch(_values,0,_count,y);if(i<0)i=~i;
        _values.AsSpan(i,_count-i).CopyTo(_values.AsSpan(i+1));_values[i]=y;_count++;
    }
    private void ThrowNonNumeric()=>throw Error($"input to {name}() is not numeric");
    private void ThrowInfinite()=>throw Error($"Inf input to {name}()");
    internal void Inverse(SqlValue value)
    {
        if(value.Type is not (StorageClass.Integer or StorageClass.Real))return;
        Sort();_keepSorted=true;
        int i=Array.BinarySearch(_values,0,_count,value.ToReal());
        if(i>=0){_count--;_values.AsSpan(i+1,_count-i).CopyTo(_values.AsSpan(i));}
    }
    internal SqlValue Value(bool final=true)
    {
        if(!final)_keepSorted=true;
        if(_count==0)return SqlValue.Null;
        double index=_fraction*(_count-1);int lo=(int)index;
        if(!_sorted)
        {
            if(final)Select(_values.AsSpan(0,_count),lo);
            else Sort();
        }
        double first=_values[lo];
        int hi=index==lo || lo==_count-1?lo:lo+1;
        if(name=="percentile_disc")return SqlValue.FromReal(first);
        // percentFinal computes first+(upper-first)*fraction. The pinned ARM64
        // C build contracts it to FMADD; the baseline x64 build uses separate
        // multiply/add instructions. Match each host's arithmetic, including
        // the final rounding bit, without changing the SQLite expression.
        double difference=_values[hi]-first,fraction=index-lo;
        return SqlValue.FromReal(RuntimeInformation.ProcessArchitecture==Architecture.Arm64
            ?Math.FusedMultiplyAdd(difference,fraction,first):first+difference*fraction);
    }
    private void Sort(){if(!_sorted){_values.AsSpan(0,_count).Sort();_sorted=true;}}
    private static void Select(Span<double> a,int required)
    {
        // SQLite 3.54 percentSort's final-only partition selection. Equal
        // partitions guarantee progress even with many repeated values. The
        // loop invariants prove 1 <= lt <= i <= gt < length; use managed refs
        // within that proven slice to avoid repeated bounds checks per swap.
        ref double first=ref MemoryMarshal.GetReference(a);int length=a.Length;
        while(length>=2)
        {
            int last=length-1;ref double end=ref Unsafe.Add(ref first,last);
            if(first>end)(first,end)=(end,first);
            if(length==2)return;
            ref double middle=ref Unsafe.Add(ref first,length/2);
            if(first>middle)(first,middle)=(middle,first);
            else if(middle>end)(middle,end)=(end,middle);
            if(length==3)return;
            double pivot=middle;int lt=1,i=1,gt=last;
            do
            {
                ref double current=ref Unsafe.Add(ref first,i);
                if(current<pivot)
                {if(i>lt){ref double low=ref Unsafe.Add(ref first,lt);(current,low)=(low,current);}lt++;i++;}
                else if(current>pivot)
                {do{gt--;}while(gt>i && Unsafe.Add(ref first,gt)>pivot);ref double high=ref Unsafe.Add(ref first,gt);(current,high)=(high,current);}
                else i++;
            }while(i<gt);
            if(required<lt)length=lt;
            else {first=ref Unsafe.Add(ref first,gt);length-=gt;required=Math.Max(0,required-gt);}
        }
    }
    private static EngineException Error(string message)=>new(ResultCode.Error,message);
}
