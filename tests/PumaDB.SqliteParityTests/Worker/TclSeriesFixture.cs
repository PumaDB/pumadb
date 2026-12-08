using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    // Test input for with2's CTE regression, not a production extension. Match
    // ext/misc/series.c's hidden equality inputs, rowid and signed stepping.
    // Other predicates remain real engine residuals; no result rows are canned.
    private sealed class SeriesFixtureModule:VirtualTableModule
    {
        public override bool EponymousOnly=>true;
        public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)=>new SeriesFixtureTable();
    }
    private sealed class SeriesFixtureTable:VirtualTable
    {
        public override string Declaration=>"CREATE TABLE x(value,start HIDDEN,stop HIDDEN,step HIDDEN)";
        public override void BestIndex(VirtualIndexInfo info)
        {
            int argument=0,unusable=0;bool start=false;
            for(int column=1;column<=3;column++)
            {
                VirtualConstraint? chosen=null;
                foreach(var constraint in info.Constraints)
                {
                    if(constraint.Column!=column)continue;
                    if(column==1 && constraint.Operator==VirtualConstraintOperator.Equal)start=true;
                    if(!constraint.Usable){unusable|=1<<(column-1);continue;}
                    if(constraint.Operator==VirtualConstraintOperator.Equal)chosen=constraint;
                }
                if(chosen is null)continue;
                // The pinned testfixture enables SQLITE_SERIES_CONSTRAINT_VERIFY:
                // hidden arguments are checked again by the engine (including
                // zero-step coercion and non-integral stop values).
                chosen.ArgumentIndex=++argument;info.IndexNumber|=1<<(column-1);
            }
            VirtualConstraint? lower=null, upper=null;
            int lowerBit=0, upperBit=0;
            foreach(var constraint in info.Constraints)
            {
                if(!constraint.Usable || constraint.Column is not (0 or -1))continue;
                switch(constraint.Operator)
                {
                    case VirtualConstraintOperator.Equal:
                    case VirtualConstraintOperator.Is:
                        lower=constraint;lowerBit=0x80;upper=null;upperBit=0;start=true;break;
                    case VirtualConstraintOperator.GreaterOrEqual when lowerBit!=0x80:
                        lower=constraint;lowerBit=0x100;start=true;break;
                    case VirtualConstraintOperator.GreaterThan when lowerBit!=0x80:
                        lower=constraint;lowerBit=0x200;start=true;break;
                    case VirtualConstraintOperator.LessOrEqual when lowerBit!=0x80:
                        upper=constraint;upperBit=0x1000;break;
                    case VirtualConstraintOperator.LessThan when lowerBit!=0x80:
                        upper=constraint;upperBit=0x2000;break;
                }
            }
            if(lower is not null){lower.ArgumentIndex=++argument;lower.Omit=true;info.IndexNumber|=lowerBit;}
            if(upper is not null){upper.ArgumentIndex=++argument;upper.Omit=true;info.IndexNumber|=upperBit;}
            if(!start)throw new EngineException(ResultCode.Error,"first argument to \"generate_series()\" missing or unusable");
            if((unusable&~info.IndexNumber)!=0)throw new EngineException(ResultCode.Constraint,"unusable generate_series input");
            bool bounded=(info.IndexNumber&3)==3;
            info.EstimatedCost=bounded?((info.IndexNumber&4)!=0?1:2):2147483647;
            info.EstimatedRows=bounded?1000:2147483647;
            if(bounded && info.OrderBy.Count>0 && info.OrderBy[0].Column==0)
            {info.IndexNumber|=info.OrderBy[0].Descending?8:16;info.OrderByConsumed=true;}
        }
        public override VirtualTableCursor Open()=>new SeriesFixtureCursor();
    }
    private sealed class SeriesFixtureCursor:VirtualTableCursor
    {
        private long _start,_stop,_step;
        private Int128 _current,_last,_increment;
        private bool _done;
        public override bool Eof=>_done;
        public override long RowId=>(long)_current;
        public override SqlValue Column(int ordinal)=>SqlValue.FromInteger(ordinal switch
            {0=>(long)_current,1=>_start,2=>_stop,3=>_step,_=>throw new InvalidDataException("Unknown series column")});
        public override void Filter(int number,string? text,IReadOnlyList<VirtualTableArgument> arguments)
        {
            int position=0;_done=false;
            long Input(int bit,long fallback)
            {
                if((number&bit)==0)return fallback;
                var argument=arguments[position++];
                if(argument.InValues is not null)throw new InvalidDataException("Series IN inputs must use the engine's ordinary repeated-filter path");
                if(argument.Value.Type==StorageClass.Null)_done=true;
                return argument.Value.ToInteger();
            }
            _start=Input(1,0);_stop=Input(2,uint.MaxValue);_step=Input(4,1);
            if(_step==0)_step=1;
            if((number&5)==0 && (number&0x380)!=0)_start=long.MinValue;
            if((number&6)==0 && (number&0x3080)!=0)_stop=long.MaxValue;
            _current=_start;_increment=_step;
            if(_step>0?_start>_stop:_start<_stop){_done=true;return;}
            Int128 minimum=long.MinValue, maximum=long.MaxValue;
            SqlValue Bound()
            {
                var value=arguments[position++].Value.WithNumericType();
                if(value.Type==StorageClass.Null)_done=true;
                return value;
            }
            // Match series.c's REAL-to-I64 boundary rules, including the
            // rounded representation of INT64_MAX. Int128 keeps step alignment
            // defined across the entire signed 64-bit span.
            static long RealInteger(double real)=>real<-9223372036854774784.0?long.MinValue:
                real>9223372036854774784.0?long.MaxValue:(long)real;
            if((number&0x80)!=0)
            {
                var value=Bound();
                if(value.Type==StorageClass.Real)
                {
                    double real=value.Real;
                    if(real!=Math.Ceiling(real) || real<(double)long.MinValue || real>(double)long.MaxValue)_done=true;
                    minimum=maximum=RealInteger(real);
                }
                else minimum=maximum=value.ToInteger();
            }
            else
            {
                if((number&0x300)!=0)
                {
                    var value=Bound();bool strict=(number&0x200)!=0;
                    if(value.Type==StorageClass.Real)
                    {
                        double real=value.Real;
                        if(real<=(double)long.MinValue)minimum=long.MinValue;
                        else if(real>(double)long.MaxValue)_done=true;
                        else minimum=(Int128)RealInteger(Math.Ceiling(real))+(strict && real==Math.Ceiling(real)?1:0);
                    }
                    else minimum=(Int128)value.ToInteger()+(strict?1:0);
                }
                if((number&0x3000)!=0)
                {
                    var value=Bound();bool strict=(number&0x2000)!=0;
                    if(value.Type==StorageClass.Real)
                    {
                        double real=value.Real;
                        if(real>=(double)long.MaxValue)maximum=long.MaxValue;
                        else if(real<=(double)long.MinValue)_done=true;
                        else maximum=(Int128)RealInteger(Math.Floor(real))-(strict && real==Math.Floor(real)?1:0);
                    }
                    else maximum=(Int128)value.ToInteger()-(strict?1:0);
                }
            }
            Int128 end=_stop, step=Int128.Abs((Int128)_step);
            if(_step>0)
            {
                if(_current<minimum)_current+=((minimum-_current+step-1)/step)*step;
                end=Int128.Min(end,maximum);
                if(_current>end){_done=true;return;}
            }
            else
            {
                if(_current>maximum)_current-=((_current-maximum+step-1)/step)*step;
                end=Int128.Max(end,minimum);
                if(_current<end){_done=true;return;}
            }
            if(minimum>maximum){_done=true;return;}
            _last=_current+(end-_current)/_step*_step;
            if((number&8)!=0 && _step>0 || (number&16)!=0 && _step<0)
            {(_current,_last)=(_last,_current);_increment=-_increment;}
        }
        public override void Next()
        {
            if(_current==_last)_done=true;
            else _current+=_increment;
        }
    }
}
