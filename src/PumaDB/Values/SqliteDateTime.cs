using System.Buffers.Text;
using System.Globalization;
using System.Text;
using PumaDB.Api;
using PumaDB.Core;

namespace PumaDB.Values;

// Direct representation/algorithms from pinned date.c. Julian milliseconds
// cover negative years and calendar overflows that System.DateTime cannot.
internal struct SqliteDateTime
{
    private const long Day=86400000,Epoch=210866760000000,Maximum=464269060799999;
    private long jd;
    private int y,mo,d,h,mi,tz,floor;
    private double s;
    private enum DateError : byte { None, Invalid, Impure }
    private bool validJd,validYmd,validHms,raw,subsec,utc,local;
    private DateError error;
    internal static SqlValue Function(Database db,string name,ReadOnlySpan<SqlValue> args)
    {
        if(name=="timediff")return Difference(db,args[0],args[1]);
        if(name=="strftime" && (args.IsEmpty || args[0].Type==StorageClass.Null))return SqlValue.Null;
        var date=new SqliteDateTime();
        if(!date.Parse(db,name=="strftime"?args[1..]:args,name))return SqlValue.Null;
        if(name=="julianday")return SqlValue.FromReal(date.jd/(double)Day);
        if(name=="unixepoch")return date.subsec?SqlValue.FromReal((date.jd-Epoch)/1000.0):SqlValue.FromInteger(date.jd/1000-Epoch/1000);
        date.YmdHms();
        if(name=="strftime")return date.Strftime(args[0],db.Limits[LimitCategory.Length]);
        return date.Result(name);
    }
    private bool Parse(Database db,ReadOnlySpan<SqlValue> args,string name)
    {
        if(ParseValue(db,args))return true;
        if(error==DateError.Impure)
        {
            // vdbeaux.c/sqlite3NotPureFunc names the active function and the
            // schema expression owning its OP_PureFunc. Keep this diagnostic
            // off successful date parsing and preserve NULL for invalid input.
            string context=db.PureContext switch
            {
                Database.PureFunctionContext.Check=>"a CHECK constraint",
                Database.PureFunctionContext.GeneratedColumn=>"a generated column",
                _=>"an index"
            };
            throw new EngineException(ResultCode.Error,$"non-deterministic use of {name}() in {context}");
        }
        return false;
    }
    private bool ParseValue(Database db,ReadOnlySpan<SqlValue> args)
    {
        if(args.IsEmpty){if(!Now(db))return false;}
        else if(args[0].Type is StorageClass.Integer or StorageClass.Real)Raw(args[0].ToReal());
        else if(args[0].Type==StorageClass.Null || !ParseText(db,Text(args[0])))return false;
        for(int i=1;i<args.Length;i++)if(args[i].Type==StorageClass.Null || !Modifier(db,Text(args[i]),i))return false;
        Jd();if(error!=DateError.None || jd<0 || jd>Maximum)return false;
        if(args.Length==1 && validYmd && d>28)validYmd=false;
        return true;
    }
    private static ReadOnlySpan<byte> Text(SqlValue value)=>SqlitePrintf.ZeroTerminated(value.Cast(Affinity.Text).Bytes);
    private bool Now(Database db)
    {
        if(!PermitNonDeterministic(db))return false;
        if(db.ExecutingScope is {ClockMilliseconds:>0} scope)jd=scope.ClockMilliseconds;
        else{jd=(db.Options.Clock?.Invoke()??db.Options.Vfs?.UtcNow??DateTimeOffset.UtcNow).ToUnixTimeMilliseconds()+Epoch;if(db.ExecutingScope is {} owner)owner.ClockMilliseconds=jd;}
        validJd=true;utc=true;local=false;Clear();return jd>0;
    }
    private void Raw(double value){s=value;raw=true;if(value>=0 && value<5373484.5){jd=(long)(value*Day+0.5);validJd=true;}}
    private bool ParseText(Database db,ReadOnlySpan<byte> text)
    {
        if(ParseYmd(text) || ParseHms(text))return true;
        if(Ascii.EqualsIgnoreCase(text,"now"u8))return Now(db);
        if(SqliteNumeric.ParseReal(text,out double value)>0){Raw(value);return true;}
        if(Ascii.EqualsIgnoreCase(text,"subsec"u8) || Ascii.EqualsIgnoreCase(text,"subsecond"u8)){subsec=true;return Now(db);}
        return false;
    }
    private static bool Digits(ReadOnlySpan<byte> text,int at,int count,int min,int max,out int value)
    {value=0;if(at+count>text.Length)return false;for(int i=0;i<count;i++){byte c=text[at+i];if(!Digit(c))return false;value=value*10+c-'0';}return value>=min && value<=max;}
    private static bool Digit(byte c)=>c is >=(byte)'0' and <=(byte)'9';
    private static bool Space(byte c)=>c==' ' || c is >= (byte)'\t' and <= (byte)'\r';
    private bool ParseYmd(ReadOnlySpan<byte> text)
    {
        bool negative=!text.IsEmpty && text[0]=='-';int at=negative?1:0;
        if(!Digits(text,at,4,0,9999,out int year) || at+10>text.Length || text[at+4]!='-' || text[at+7]!='-' || !Digits(text,at+5,2,1,12,out int month) || !Digits(text,at+8,2,1,31,out int day))return false;
        at+=10;while(at<text.Length && (Space(text[at]) || text[at]=='T'))at++;
        if(at==text.Length)validHms=false;else if(!ParseHms(text[at..]))return false;
        validJd=false;validYmd=true;y=negative?-year:year;mo=month;d=day;Floor();if(tz!=0)Jd();return true;
    }
    private bool ParseHms(ReadOnlySpan<byte> text)
    {
        if(text.Length<5 || text[2]!=':' || !Digits(text,0,2,0,24,out int hour) || !Digits(text,3,2,0,59,out int minute))return false;
        int at=5,sec=0;double fraction=0;
        if(at<text.Length && text[at]==':')
        {at++;if(!Digits(text,at,2,0,59,out sec))return false;at+=2;if(at+1<text.Length && text[at]=='.' && Digit(text[at+1])){at++;double scale=1;while(at<text.Length && Digit(text[at])){fraction=fraction*10+text[at++]-'0';scale*=10;}fraction=Math.Min(0.999,fraction/scale);}}
        if(hour==24 && (minute!=0 || sec!=0 || fraction!=0))return false;
        validJd=false;raw=false;validHms=true;h=hour;mi=minute;s=sec+fraction;
        while(at<text.Length && Space(text[at]))at++;tz=0;
        if(at==text.Length)return true;
        if(text[at] is (byte)'z' or (byte)'Z'){at++;local=false;utc=true;}
        else if(text[at] is (byte)'+' or (byte)'-')
        {int sign=text[at++]=='-'?-1:1;if(at+5>text.Length || text[at+2]!=':' || !Digits(text,at,2,0,14,out int th) || !Digits(text,at+3,2,0,59,out int tm))return false;at+=5;tz=sign*(th*60+tm);if(tz==0){utc=true;local=false;}}
        else return false;
        while(at<text.Length && Space(text[at]))at++;return at==text.Length;
    }
    private void Jd()
    {
        if(validJd)return;int yy,mm,dd;
        if(validYmd){yy=y;mm=mo;dd=d;}else{yy=2000;mm=dd=1;if(validHms && h==24){h=0;dd=2;}}
        if(yy < -4713 || yy>9999 || raw){this=new(){error=DateError.Invalid};return;}
        if(mm<=2){yy--;mm+=12;}
        int a=(yy+4800)/100,b=38-a+a/4,x1=36525*(yy+4716)/100,x2=306001*(mm+1)/10000;
        jd=(long)((x1+x2+dd+b-1524.5)*Day);validJd=true;
        if(validHms){jd+=h*3600000L+mi*60000L+(long)(s*1000+0.5);if(tz!=0){jd-=tz*60000L;Clear();utc=true;local=false;}}
    }
    private void Floor()
    {if(validHms && h==24){h=0;d++;}floor=d<=28 || ((1<<mo)&0x15aa)!=0?0:mo!=2?(d==31?1:0):y%4!=0 || y%100==0 && y%400!=0?d-28:d-29;}
    private void Ymd()
    {
        if(validYmd)return;
        if(!validJd){y=2000;mo=d=1;}
        else if(jd<0 || jd>Maximum){this=new(){error=DateError.Invalid};return;}
        else{int z=(int)((jd+43200000)/Day),alpha=(int)((z+32044.75)/36524.25)-52,a=z+1+alpha-(alpha+100)/4+25,b=a+1524,c=(int)((b-122.1)/365.25),dd=36525*(c&32767)/100,e=(int)((b-dd)/30.6001),x1=(int)(30.6001*e);d=b-dd-x1;mo=e<14?e-1:e-13;y=mo>2?c-4716:c-4715;}
        validYmd=true;
    }
    private void Hms(){if(validHms)return;Jd();int ms=(int)((jd+43200000)%Day);s=ms%60000/1000.0;int minutes=ms/60000;mi=minutes%60;h=minutes/60;raw=false;validHms=true;}
    private void YmdHms(){Ymd();Hms();}
    private void Clear(){validYmd=validHms=false;tz=0;}
    private bool ToLocal(Database db)
    {
        Jd();int yearDiff=0;SqliteDateTime x=this;
        if(jd<210866760000000 || jd>213014145600000){x.YmdHms();yearDiff=2000+x.y%4-x.y;x.y+=yearDiff;x.validJd=false;x.Jd();}
        try{long seconds=x.jd/1000-Epoch/1000;var date=db.TestLocalTime is { } localTime?localTime(seconds):TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(seconds),db.Options.TimeZone??TimeZoneInfo.Local);y=date.Year-yearDiff;mo=date.Month;d=date.Day;h=date.Hour;mi=date.Minute;s=date.Second+jd%1000*0.001;validYmd=validHms=true;validJd=raw=false;error=DateError.None;tz=0;return true;}
        catch(ArgumentException){throw new EngineException(ResultCode.Error,"local time unavailable");}
    }
    private bool Modifier(Database db,ReadOnlySpan<byte> z,int index)
    {
        // date.c consumes sqlite3_value_text directly. Keep ASCII parsing on
        // the SQL UTF-8 span, without strings, lowercasing or re-encoding.
        if(Ascii.EqualsIgnoreCase(z,"auto"u8))
        {if(index>1)return false;if(!raw || validJd){raw=false;return true;}if(s>=-210866760000 && s<=253402300799){jd=(long)(s*1000+Epoch+0.5);Clear();validJd=true;raw=false;}return true;}
        if(Ascii.EqualsIgnoreCase(z,"julianday"u8)){if(index>1 || !validJd || !raw)return false;raw=false;return true;}
        if(Ascii.EqualsIgnoreCase(z,"unixepoch"u8))
        {if(index>1 || !raw)return false;double epoch=s*1000+Epoch;if(epoch<0 || epoch>=Maximum+1.0)return false;jd=(long)(epoch+0.5);Clear();validJd=true;raw=false;return true;}
        if(Ascii.EqualsIgnoreCase(z,"ceiling"u8)){Jd();Clear();floor=0;return true;}
        if(Ascii.EqualsIgnoreCase(z,"floor"u8)){Jd();jd-=floor*Day;Clear();return true;}
        if(Ascii.EqualsIgnoreCase(z,"subsec"u8) || Ascii.EqualsIgnoreCase(z,"subsecond"u8)){subsec=true;return true;}
        if(Ascii.EqualsIgnoreCase(z,"localtime"u8)){if(!PermitNonDeterministic(db) || !local && !ToLocal(db))return false;utc=false;local=true;return true;}
        if(Ascii.EqualsIgnoreCase(z,"utc"u8))
        {
            if(!PermitNonDeterministic(db))return false;
            if(!utc){Jd();long original=jd,guess=jd,err=0;int tries=0;do{guess-=err;var x=new SqliteDateTime{jd=guess,validJd=true};x.ToLocal(db);x.Jd();err=x.jd-original;}while(err!=0 && tries++<3);this=new(){jd=guess,validJd=true,utc=true};}return true;
        }
        bool endOf=z.Length>=7 && Ascii.EqualsIgnoreCase(z[..7],"end of "u8);
        if(endOf || z.Length>=9 && Ascii.EqualsIgnoreCase(z[..9],"start of "u8))
        {
            ReadOnlySpan<byte> unit=z[(endOf?7:9)..];if(!validJd && !validYmd && !validHms)return false;
            Ymd();validHms=true;h=endOf?23:0;mi=endOf?59:0;s=endOf?59.999:0;raw=false;tz=0;validJd=false;
            if(Ascii.EqualsIgnoreCase(unit,"day"u8))return true;
            if(Ascii.EqualsIgnoreCase(unit,"year"u8)){mo=endOf?12:1;d=endOf?31:1;return true;}
            if(!Ascii.EqualsIgnoreCase(unit,"month"u8))return false;d=1;if(endOf){mo++;if(mo>12){y++;mo=1;}Floor();Jd();jd-=(floor+1)*Day;Clear();}return true;
        }
        if(z.Length>=8 && Ascii.EqualsIgnoreCase(z[..8],"weekday "u8))
        {
            if(SqliteNumeric.ParseReal(z[8..],out double n)<=0 || n < -6 || n>6 || n!=(int)n)return false;
            YmdHms();tz=0;validJd=false;Jd();long weekday=(jd+129600000)/Day%7;int target=Math.Abs((int)n);
            if(weekday!=target){if(weekday>target)weekday-=7;jd+=(target-weekday)*Day;if(z[8..].Contains((byte)'-'))jd-=7*Day;}Clear();return true;
        }
        if(z.Length==0 || !(Digit(z[0]) || z[0] is (byte)'+' or (byte)'-'))return false;
        int numberEnd=1;
        for(;numberEnd<z.Length;numberEnd++){byte ch=z[numberEnd];if(ch==':' || Space(ch) || ch=='-' && numberEnd is 5 or 6)break;}
        if(SqliteNumeric.ParseReal(z[..numberEnd],out double amount)<=0)return false;
        int timeStart=0;bool negative=z[0]=='-';
        if(numberEnd<z.Length && z[numberEnd]=='-')
        {
            int digits=numberEnd-1;if(z[0] is not ((byte)'+' or (byte)'-') || !Digits(z,1,digits,0,14712,out int years) || numberEnd+6>z.Length || z[numberEnd+3]!='-' || !Digits(z,numberEnd+1,2,0,11,out int months) || !Digits(z,numberEnd+4,2,0,30,out int days))return false;
            YmdHms();validJd=false;y+=negative?-years:years;mo+=negative?-months:months;int x=mo>0?(mo-1)/12:(mo-12)/12;y+=x;mo-=x*12;Floor();Jd();validHms=validYmd=false;jd+=(negative?-days:days)*Day;
            int end=numberEnd+6;if(z.Length==end)return true;if(!Space(z[end]))return false;timeStart=end+1;numberEnd=timeStart+2;if(z.Length<=numberEnd || z[numberEnd]!=':')return false;
        }
        if(numberEnd<z.Length && z[numberEnd]==':')
        {
            if(z[timeStart] is (byte)'+' or (byte)'-')timeStart++;var shift=new SqliteDateTime();if(!shift.ParseHms(z[timeStart..]))return false;shift.Jd();long delta=(shift.jd-43200000)%Day;if(negative)delta=-delta;Jd();Clear();jd+=delta;return true;
        }
        while(numberEnd<z.Length && Space(z[numberEnd]))numberEnd++;
        ReadOnlySpan<byte> suffix=z[numberEnd..];if(!suffix.IsEmpty && (suffix[^1]|32)=='s')suffix=suffix[..^1];
        int unitKind=Ascii.EqualsIgnoreCase(suffix,"second"u8)?0:Ascii.EqualsIgnoreCase(suffix,"minute"u8)?1:Ascii.EqualsIgnoreCase(suffix,"hour"u8)?2:Ascii.EqualsIgnoreCase(suffix,"day"u8)?3:Ascii.EqualsIgnoreCase(suffix,"month"u8)?4:Ascii.EqualsIgnoreCase(suffix,"year"u8)?5:-1;
        (double bound,double scale)=unitKind switch{0=>(4.6427e14f,1),1=>(7.7379e12f,60),2=>(1.2897e11f,3600),3=>(5373485,86400),4=>(176546,2592000),5=>(14713,31536000),_=>(0,0)};
        if(!(amount > -bound && amount<bound))return false;Jd();floor=0;double rounding=amount<0?-0.5:0.5;
        if(unitKind>=4)
        {YmdHms();if(unitKind==5)y+=(int)amount;else{mo+=(int)amount;int x=mo>0?(mo-1)/12:(mo-12)/12;y+=x;mo-=x*12;}Floor();validJd=false;amount-=(int)amount;}
        Jd();jd+=(long)(amount*1000*scale+rounding);Clear();return true;
    }
    private bool PermitNonDeterministic(Database db)
    {if(!db.PureFunctions)return true;error=DateError.Impure;return false;}
    private static string Number(int n,int width)=>n<0?"-"+(-n).ToString("D"+Math.Max(1,width-1),CultureInfo.InvariantCulture):n.ToString("D"+width,CultureInfo.InvariantCulture);
    private SqlValue Result(string name)
    {
        bool date=name is not ("time" or "current_time"),time=name is not ("date" or "current_date");
        int dateLength=y<0?11:10,timeLength=subsec?12:8;
        byte[] result=new byte[(date?dateLength:0)+(time?timeLength:0)+(date && time?1:0)];
        Span<byte> output=result;int at=0;
        if(date)
        {
            int year=Math.Abs(y);if(y<0)output[at++]=(byte)'-';
            Pair(output[at..],year/100);Pair(output[(at+2)..],year%100);output[at+4]=(byte)'-';Pair(output[(at+5)..],mo);output[at+7]=(byte)'-';Pair(output[(at+8)..],d);at+=10;
        }
        if(time)
        {
            if(date)output[at++]=(byte)' ';Pair(output[at..],h);output[at+2]=(byte)':';Pair(output[(at+3)..],mi);output[at+5]=(byte)':';
            int seconds=subsec?(int)(s*1000+0.5):(int)s;Pair(output[(at+6)..],subsec?seconds/1000:seconds);
            if(subsec){output[at+8]=(byte)'.';output[at+9]=(byte)('0'+seconds/100%10);Pair(output[(at+10)..],seconds%100);}
        }
        return SqlValue.FromOwnedBytes(StorageClass.Text,result);
    }
    private static void Pair(Span<byte> output,int value){output[0]=(byte)('0'+value/10%10);output[1]=(byte)('0'+value%10);}
    private int YearDay(){var first=this;first.validJd=false;first.mo=first.d=1;first.Jd();return (int)((jd-first.jd+43200000)/Day);}
    private int Monday()=>(int)((jd+43200000)/Day%7);
    private int Sunday()=>(int)((jd+129600000)/Day%7);
    private ref struct DateOutput(Span<byte> storage,int limit)
    {
        private Span<byte> buffer=storage;
        private byte[]? owned;
        private int count;
        private Span<byte> Reserve(int length)
        {
            if(length>limit-count)throw new EngineException(ResultCode.TooBig,"string or blob too big");
            if(length>buffer.Length-count)
            {
                byte[] next=new byte[(int)Math.Min(limit,Math.Max((long)count+length,buffer.Length*2L))];
                buffer[..count].CopyTo(next);owned=next;buffer=next;
            }
            var result=buffer.Slice(count,length);count+=length;return result;
        }
        internal void Add(byte value)=>Reserve(1)[0]=value;
        internal void Add(scoped ReadOnlySpan<byte> value)=>value.CopyTo(Reserve(value.Length));
        internal void Number(long value,int width=0,byte pad=(byte)'0')
        {
            Span<byte> digits=stackalloc byte[20];Utf8Formatter.TryFormat(value,digits,out int length);
            var target=Reserve(Math.Max(width,length));int padding=target.Length-length;
            if(pad=='0' && value<0 && padding>0){target[0]=(byte)'-';target.Slice(1,padding).Fill(pad);digits[1..length].CopyTo(target[(padding+1)..]);}
            else{target[..padding].Fill(pad);digits[..length].CopyTo(target[padding..]);}
        }
        internal void AsciiText(string text,int width=0)
        {
            var target=Reserve(Math.Max(width,text.Length));int padding=target.Length-text.Length;target[..padding].Fill((byte)'0');
            for(int i=0;i<text.Length;i++)target[padding+i]=(byte)text[i];
        }
        internal SqlValue Result()=>owned is null?SqlValue.FromOwnedBytes(StorageClass.Text,buffer[..count].ToArray()):SqlValue.FromOwnedMemory(StorageClass.Text,owned.AsMemory(0,count));
    }
    private SqlValue Strftime(SqlValue format,int limit)
    {
        // sqlite3_str_append copies literal byte runs and formats fields into
        // one buffer. Keep invalid UTF-8 literal bytes unchanged as well.
        // date.c's StrAccum budget also includes its terminal NUL byte.
        ReadOnlySpan<byte> f=Text(format);Span<byte> storage=stackalloc byte[128];var output=new DateOutput(storage,limit-1);
        for(int i=0;i<f.Length;i++)
        {
            int percent=f[i..].IndexOf((byte)'%');
            if(percent<0){output.Add(f[i..]);break;}
            output.Add(f.Slice(i,percent));i+=percent;if(++i==f.Length)return SqlValue.Null;
            byte c=f[i];
            switch((char)c)
            {
                case 'd':case 'e':output.Number(d,2,c=='d'?(byte)'0':(byte)' ');break;
                case 'f':output.AsciiText(SqliteNumeric.PrintfReal(Math.Min(s,59.999),'f',3,false,false,false,'\0',false),6);break;
                case 'F':output.Number(y,4);output.Add((byte)'-');output.Number(mo,2);output.Add((byte)'-');output.Number(d,2);break;
                case 'G':case 'g':case 'V':var iso=this;iso.jd+=(3-Monday())*Day;iso.validYmd=false;iso.Ymd();output.Number(c=='V'?iso.YearDay()/7+1:c=='g'?iso.y%100:iso.y,c=='G'?4:2);break;
                case 'H':case 'k':output.Number(h,2,c=='H'?(byte)'0':(byte)' ');break;
                case 'I':case 'l':output.Number(h>12?h-12:h==0?12:h,2,c=='I'?(byte)'0':(byte)' ');break;
                case 'j':output.Number(YearDay()+1,3);break;
                case 'J':output.AsciiText(SqliteNumeric.PrintfReal(jd/(double)Day,'g',16,false,false,false,'\0',false));break;
                case 'm':output.Number(mo,2);break;case 'M':output.Number(mi,2);break;
                case 'p':case 'P':output.Add(c=='P'?(h>=12?"pm"u8:"am"u8):(h>=12?"PM"u8:"AM"u8));break;
                case 'R':output.Number(h,2);output.Add((byte)':');output.Number(mi,2);break;
                case 's':if(subsec)output.AsciiText(SqliteNumeric.PrintfReal((jd-Epoch)/1000.0,'f',3,false,false,false,'\0',false));else output.Number(jd/1000-Epoch/1000);break;
                case 'S':output.Number((int)s,2);break;
                case 'T':output.Number(h,2);output.Add((byte)':');output.Number(mi,2);output.Add((byte)':');output.Number((int)s,2);break;
                case 'u':output.Number(Sunday()==0?7:Sunday());break;case 'w':output.Number(Sunday());break;
                case 'U':output.Number((YearDay()-Sunday()+7)/7,2);break;case 'W':output.Number((YearDay()-Monday()+7)/7,2);break;
                case 'Y':output.Number(y,4);break;case '%':output.Add((byte)'%');break;default:return SqlValue.Null;
            }
        }
        return output.Result();
    }
    private static SqlValue Difference(Database db,SqlValue a,SqlValue b)
    {
        var d1=new SqliteDateTime();var d2=new SqliteDateTime();if(!d1.Parse(db,[a],"timediff") || !d2.Parse(db,[b],"timediff"))return SqlValue.Null;
        d1.YmdHms();d2.YmdHms();bool positive=d1.jd>=d2.jd;int years=positive?d1.y-d2.y:d2.y-d1.y;
        if(years!=0){d2.y=d1.y;d2.validJd=false;d2.Jd();}
        int months=positive?d1.mo-d2.mo:d2.mo-d1.mo;if(months<0){years--;months+=12;}
        if(months!=0){d2.mo=d1.mo;d2.validJd=false;d2.Jd();}
        while(positive?d1.jd<d2.jd:d1.jd>d2.jd)
        {months--;if(months<0){months=11;years--;}d2.mo+=positive?-1:1;if(d2.mo<1){d2.mo=12;d2.y--;}if(d2.mo>12){d2.mo=1;d2.y++;}d2.validJd=false;d2.Jd();}
        long delta=Math.Abs(d1.jd-d2.jd);int days=(int)(delta/Day);delta%=Day;int hours=(int)(delta/3600000);delta%=3600000;int minutes=(int)(delta/60000);delta%=60000;
        return SqlValue.FromText((positive?"+":"-")+Number(years,4)+"-"+Number(months,2)+"-"+Number(days,2)+" "+Number(hours,2)+":"+Number(minutes,2)+":"+SqliteNumeric.PrintfReal(delta/1000.0,'f',3,false,false,false,'\0',false).PadLeft(6,'0'));
    }
}
