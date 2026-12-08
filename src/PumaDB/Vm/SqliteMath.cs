using PumaDB.Values;

namespace PumaDB.Vm;

// func.c ceilFunc/logFunc/math1Func/math2Func. Numeric affinity deliberately
// accepts numeric TEXT but not BLOB, and FromReal maps domain NaNs to SQL NULL.
internal static class SqliteMath
{
    internal enum Operation : byte { None, Ceil, Floor, Trunc, Ln, Log10, Log2, Exp, Pow, Mod, Acos, Asin, Atan, Atan2, Cos, Sin, Tan, Cosh, Sinh, Tanh, Acosh, Asinh, Atanh, Sqrt, Radians, Degrees, Pi }
    internal static Operation Resolve(string name) => name switch
    {
        "ceil" or "ceiling"=>Operation.Ceil,"floor"=>Operation.Floor,"trunc"=>Operation.Trunc,
        "ln"=>Operation.Ln,"log" or "log10"=>Operation.Log10,"log2"=>Operation.Log2,
        "exp"=>Operation.Exp,"pow" or "power"=>Operation.Pow,"mod"=>Operation.Mod,
        "acos"=>Operation.Acos,"asin"=>Operation.Asin,"atan"=>Operation.Atan,"atan2"=>Operation.Atan2,
        "cos"=>Operation.Cos,"sin"=>Operation.Sin,"tan"=>Operation.Tan,"cosh"=>Operation.Cosh,"sinh"=>Operation.Sinh,"tanh"=>Operation.Tanh,
        "acosh"=>Operation.Acosh,"asinh"=>Operation.Asinh,"atanh"=>Operation.Atanh,"sqrt"=>Operation.Sqrt,
        "radians"=>Operation.Radians,"degrees"=>Operation.Degrees,"pi"=>Operation.Pi,_=>Operation.None
    };
    internal static bool IsFunction(string name)=>name is "ceil" or "ceiling" or "floor" or "trunc" or "ln" or "log" or "log10" or "log2" or
        "exp" or "pow" or "power" or "mod" or "acos" or "asin" or "atan" or "atan2" or "cos" or "sin" or "tan" or
        "cosh" or "sinh" or "tanh" or "acosh" or "asinh" or "atanh" or "sqrt" or "radians" or "degrees" or "pi";

    internal static SqlValue Invoke(string name,ReadOnlySpan<SqlValue> args)=>Invoke(Resolve(name),args);
    // Keep the general scalar dispatcher from inlining this adapter into its
    // constant-result branch. It otherwise increases that shared stack frame
    // and zeroed GC slots even for non-math calls. Prepared register calls below
    // bypass the adapter entirely.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    internal static SqlValue Invoke(Operation operation,ReadOnlySpan<SqlValue> args)
    {
        if(operation==Operation.Pi)return SqlValue.FromReal(Math.PI);
        return Invoke(operation,in args[0],in args[args.Length==2?1:0],args.Length);
    }
    internal static SqlValue Invoke(Operation operation,in SqlValue first,in SqlValue second,int arguments)
    {
        // sqlite3_value_numeric_type inspects an existing numeric cell. Do not
        // copy complete tagged cells (including GC references) through numeric
        // affinity on the ordinary INTEGER/REAL path. Text conversion remains
        // separate, with exactly the same acceptance and result-type rules.
        if(first.Type is not (StorageClass.Integer or StorageClass.Real))return InvokeConverted(operation,first,second,arguments);
        if(first.Type==StorageClass.Integer && operation is Operation.Ceil or Operation.Floor or Operation.Trunc)return first;
        double x=first.ToReal();
        if(operation is Operation.Ln or Operation.Log10 or Operation.Log2)
        {
            if(x<=0)return SqlValue.Null;
            if(arguments==2)
            {
                // SQLite tests the base's numeric type twice. The second
                // argument uses sqlite3_value_double, including numeric prefixes.
                double basis=Math.Log(x),y=second.ToReal();
                return basis<=0 || y<=0?SqlValue.Null:SqlValue.FromReal(Math.Log(y)/basis);
            }
            return SqlValue.FromReal(operation switch {Operation.Ln=>Math.Log(x),Operation.Log2=>Math.Log2(x),_=>Math.Log10(x)});
        }
        if(arguments==2)
        {
            double y;
            if(second.Type is StorageClass.Integer or StorageClass.Real)y=second.ToReal();
            else if(!TryConvertedDouble(second,out y))return SqlValue.Null;
            return SqlValue.FromReal(operation switch {Operation.Atan2=>Math.Atan2(x,y),Operation.Mod=>x%y,_=>Math.Pow(x,y)});
        }
        return SqlValue.FromReal(operation switch
        {
            Operation.Ceil=>Math.Ceiling(x),Operation.Floor=>Math.Floor(x),Operation.Trunc=>Math.Truncate(x),
            Operation.Exp=>Math.Exp(x),Operation.Acos=>Math.Acos(x),Operation.Asin=>Math.Asin(x),Operation.Atan=>Math.Atan(x),
            Operation.Cos=>Math.Cos(x),Operation.Sin=>Math.Sin(x),Operation.Tan=>Math.Tan(x),
            Operation.Cosh=>Math.Cosh(x),Operation.Sinh=>Math.Sinh(x),Operation.Tanh=>Math.Tanh(x),
            Operation.Acosh=>Math.Acosh(x),Operation.Asinh=>Math.Asinh(x),Operation.Atanh=>Math.Atanh(x),
            Operation.Sqrt=>Math.Sqrt(x),Operation.Radians=>x*(Math.PI/180.0),Operation.Degrees=>x*(180.0/Math.PI),
            _=>throw new InvalidOperationException(operation.ToString())
        });
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static SqlValue InvokeConverted(Operation operation,in SqlValue first,in SqlValue second,int arguments)
    {
        var converted=first.WithNumericType();
        return converted.Type is StorageClass.Integer or StorageClass.Real?Invoke(operation,converted,second,arguments):SqlValue.Null;
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static bool TryConvertedDouble(in SqlValue value,out double number)
    {
        var converted=value.WithNumericType();
        if(converted.Type is StorageClass.Integer or StorageClass.Real){number=converted.ToReal();return true;}
        number=0;return false;
    }
}
