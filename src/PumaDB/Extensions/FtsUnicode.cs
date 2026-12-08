namespace PumaDB.Extensions;
internal static partial class FtsUnicode
{
    internal static bool IsAlnum(int c)
    {
        if((uint)c<128){ReadOnlySpan<uint> masks=[0xffffffff,0xfc00ffff,0xf8000001,0xf8000001];return (masks[c>>5]&(1u<<(c&31)))==0;}
        uint key=((uint)c<<10)|1023;int lo=0,hi=Alnum.Length-1,at=0;
        while(lo<=hi){int mid=(lo+hi)/2;if(Alnum[mid]<=key){at=mid;lo=mid+1;}else hi=mid-1;}
        return c>=((Alnum[at]>>10)+(Alnum[at]&1023));
    }
    internal static bool IsDiacritic(int c)=>c>=768 && c<=817 && (c<800?(0x08029fdfu&(1u<<(c-768)))!=0:(0x000361f8u&(1u<<(c-800)))!=0);
    internal static int Fold(int c,int remove)
    {
        if(c<128)return c is >=65 and <=90?c+32:c;
        if(c>=65536)return c is >=66560 and <66600?c+40:c;
        int lo=0,hi=FoldRules.Length/3-1,at=0;
        while(lo<=hi){int mid=(lo+hi)/2;if(FoldRules[mid*3]<=c){at=mid;lo=mid+1;}else hi=mid-1;}
        int code=FoldRules[at*3],flags=FoldRules[at*3+1],range=FoldRules[at*3+2];
        if(c<code+range && (1&flags&(code^c))==0)c=(c+FoldOffsets[flags>>1])&65535;
        if(remove==0)return c;
        int key=(c<<3)|7;lo=0;hi=Diacritics.Length-1;at=0;
        while(lo<=hi){int mid=(lo+hi)/2;if(Diacritics[mid]<=key){at=mid;lo=mid+1;}else hi=mid-1;}
        if(remove!=2 && (DiacriticChars[at]&128)!=0)return c;
        return c>(Diacritics[at]>>3)+(Diacritics[at]&7)?c:DiacriticChars[at]&127;
    }
    internal static int Category(int c)
    {
        if((uint)c>=(1<<20))return 0;int lo=Block[c>>16],hi=Block[1+(c>>16)],at=-1,key=c&65535;
        while(lo<hi){int mid=(lo+hi)/2;if(key>=Map[mid]){at=mid;lo=mid+1;}else hi=mid;}
        if(at<0 || key>=Map[at]+(Data[at]>>5))return 0;int result=Data[at]&31;return result==30?((key-Map[at])&1)==0?9:5:result;
    }
}
